using System.Reflection;
using Fusion;
using UnityEngine;

public class NetworkPlayerHealth : NetworkBehaviour
{
    private const float PENDING_REPORT_TIMEOUT = 0.5f;

    [Networked] public int SyncedHealth { get; set; }
    [Networked] public NetworkBool SyncedIsDowned { get; set; }

    private PlayerHealth _playerHealth;
    private FieldInfo _currentHealthField;
    private MethodInfo _updateHpBarMethod;
    private MethodInfo _enterDownedMethod;
    private MethodInfo _playDamageEffectMethod;

    private bool _isSpawned = false;
    private int _lastLocalHealth = -1;
    private bool _lastLocalDowned = false;

    private bool _hasPendingClientReport = false;
    private int _pendingReportedHealth = -1;
    private float _pendingReportTime = 0f;

    private void Awake()
    {
        _playerHealth = GetComponentInChildren<PlayerHealth>(true);

        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        _currentHealthField = typeof(PlayerHealth).GetField("currentHealth", flags);
        _updateHpBarMethod = typeof(PlayerHealth).GetMethod("UpdateHPBar", flags);
        _enterDownedMethod = typeof(PlayerHealth).GetMethod("EnterDownedState", flags);
        _playDamageEffectMethod = typeof(PlayerHealth).GetMethod("PlayDamageEffect", flags);
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _hasPendingClientReport = false;
        _pendingReportedHealth = -1;
        _pendingReportTime = 0f;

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
        // 2. 操作本人（クライアント）は落下エリア(AbyssKillZone)や回復・K/Hキーの変化をホストへ報告する
        else if (HasInputAuthority)
        {
            if (localHp != _lastLocalHealth || (localDowned && !_lastLocalDowned))
            {
                int reportHp = localDowned ? 0 : localHp;
                _lastLocalHealth = reportHp;
                _lastLocalDowned = localDowned;
                _hasPendingClientReport = true;
                _pendingReportedHealth = reportHp;
                _pendingReportTime = Time.time;
                RPC_ReportHealthFromOwner(reportHp);
            }

            // サーバーから報告が反映されるまでの間、古い同期値による一瞬の巻き戻しを防ぐ
            if (_hasPendingClientReport)
            {
                bool serverAcked = (SyncedHealth == _pendingReportedHealth) && (!localDowned || SyncedIsDowned);
                bool serverForcedDown = SyncedIsDowned && !localDowned;
                bool timedOut = (Time.time - _pendingReportTime) >= PENDING_REPORT_TIMEOUT;

                if (serverAcked || serverForcedDown || timedOut)
                {
                    _hasPendingClientReport = false;
                }
                else
                {
                    return;
                }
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
        if (_playerHealth.IsDowned || _playerHealth.IsDead || SyncedIsDowned) return;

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

        if (HasInputAuthority && targetHp < prevHp && _playDamageEffectMethod != null)
        {
            _playDamageEffectMethod.Invoke(_playerHealth, null);
        }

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