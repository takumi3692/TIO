using System.Reflection;
using Fusion;
using UnityEngine;

public class NetworkPlayerHealth : NetworkBehaviour
{
    [Networked] public int SyncedHealth { get; set; }
    [Networked] public NetworkBool SyncedIsDowned { get; set; }

    private PlayerHealth _playerHealth;
    private FieldInfo _currentHealthField;
    private FieldInfo _isDownedField;
    private MethodInfo _updateHpBarMethod;
    private MethodInfo _enterDownedMethod;

    private bool _isSpawned = false;
    private int _lastLocalHealth = -1;
    private bool _lastLocalDowned = false;

    private void Awake()
    {
        _playerHealth = GetComponentInChildren<PlayerHealth>(true);

        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        _currentHealthField = typeof(PlayerHealth).GetField("currentHealth", flags);
        _isDownedField = typeof(PlayerHealth).GetField("isDowned", flags);
        _updateHpBarMethod = typeof(PlayerHealth).GetMethod("UpdateHPBar", flags);
        _enterDownedMethod = typeof(PlayerHealth).GetMethod("EnterDownedState", flags);
    }

    public override void Spawned()
    {
        _isSpawned = true;
        if (_playerHealth == null) return;

        int maxHp = _playerHealth.MaxHealth;
        _lastLocalHealth = maxHp;
        _lastLocalDowned = false;

        if (HasStateAuthority)
        {
            SyncedHealth = maxHp;
            SyncedIsDowned = false;
        }
        else
        {
            ApplySyncedHealthToLocal(SyncedHealth, SyncedIsDowned);
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
    }

    private void LateUpdate()
    {
        if (!_isSpawned || _playerHealth == null || Object == null || !Object.IsValid) return;

        int localHp = _playerHealth.CurrentHealth;
        bool localDowned = _playerHealth.IsDowned || _playerHealth.IsDead;

        // 1. ホスト（StateAuthority）は敵からのダメージを検知して同期変数へ反映する
        if (HasStateAuthority)
        {
            if (localHp != _lastLocalHealth)
            {
                SyncedHealth = Mathf.Clamp(localHp, 0, _playerHealth.MaxHealth);
                if (SyncedHealth <= 0)
                {
                    SyncedIsDowned = true;
                }
                _lastLocalHealth = SyncedHealth;
            }

            if (localDowned && !SyncedIsDowned)
            {
                SyncedIsDowned = true;
                _lastLocalDowned = true;
            }
        }
        // 2. 操作本人（InputAuthority・クライアント）は落下エリア(AbyssKillZone)や回復・K/Hキーの変化をホストへ報告する
        else if (HasInputAuthority)
        {
            if (localHp != _lastLocalHealth)
            {
                _lastLocalHealth = localHp;
                RPC_ReportHealthFromOwner(localHp);
            }
        }

        // 3. サーバー上の同期値がローカルと食い違っていれば全端末の見た目・状態に反映する
        if (SyncedHealth != localHp || SyncedIsDowned != localDowned)
        {
            ApplySyncedHealthToLocal(SyncedHealth, SyncedIsDowned);
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void RPC_ReportHealthFromOwner(int reportedHealth)
    {
        if (!HasStateAuthority || _playerHealth == null) return;

        int clamped = Mathf.Clamp(reportedHealth, 0, _playerHealth.MaxHealth);
        SyncedHealth = clamped;

        if (clamped <= 0)
        {
            SyncedIsDowned = true;
        }

        ApplySyncedHealthToLocal(SyncedHealth, SyncedIsDowned);
    }

    private void ApplySyncedHealthToLocal(int targetHp, bool targetDowned)
    {
        if (_playerHealth == null) return;

        int prevHp = _playerHealth.CurrentHealth;

        if (_currentHealthField != null)
        {
            _currentHealthField.SetValue(_playerHealth, targetHp);
        }

        if (_updateHpBarMethod != null)
        {
            _updateHpBarMethod.Invoke(_playerHealth, null);
        }

        // 自分の操作キャラでHPが減った場合はダメージフラッシュ演出を再生
        if (HasInputAuthority && targetHp < prevHp)
        {
            MethodInfo flashMethod = typeof(PlayerHealth).GetMethod("PlayDamageEffect", BindingFlags.NonPublic | BindingFlags.Instance);
            if (flashMethod != null)
            {
                flashMethod.Invoke(_playerHealth, null);
            }
        }

        // ダウン状態になった瞬間なら、全端末で EnterDownedState() を呼んで操作停止＆Downアニメーションを再生
        if (targetDowned && !_playerHealth.IsDowned && !_playerHealth.IsDead)
        {
            if (_enterDownedMethod != null)
            {
                _enterDownedMethod.Invoke(_playerHealth, null);
            }
        }

        _lastLocalHealth = targetHp;
        _lastLocalDowned = targetDowned;
    }
}