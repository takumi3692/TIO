using System.Reflection;
using Fusion;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(EnemyAIController))]
[RequireComponent(typeof(EnemyHealth))]
[RequireComponent(typeof(NetworkObject))]
public class NetworkEnemy : NetworkBehaviour
{
    private const int HEALTH_BUFFER = 10000;

    [Networked] private Vector3 SyncedPosition { get; set; }
    [Networked] private Quaternion SyncedRotation { get; set; }
    [Networked] private float SyncedMoveSpeed { get; set; }
    [Networked] private int SyncedHealth { get; set; }
    [Networked] private NetworkBool SyncedIsDead { get; set; }

    private EnemyAIController _aiController;
    private NavMeshAgent _navAgent;
    private EnemyHealth _enemyHealth;
    private Animator _animator;

    private FieldInfo _maxHealthField;
    private FieldInfo _currentHealthField;
    private FieldInfo _lastAttackTimeField;
    private MethodInfo _enemyDieMethod;

    private int _actualHealth;
    private float _lastKnownAttackTime = -999f;
    private bool _isSpawned = false;
    private bool _localDeathApplied = false;

    private void Awake()
    {
        _aiController = GetComponent<EnemyAIController>();
        _navAgent = GetComponent<NavMeshAgent>();
        _enemyHealth = GetComponent<EnemyHealth>();
        _animator = GetComponentInChildren<Animator>(true);

        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        _maxHealthField = typeof(EnemyHealth).GetField("maxHealth", flags);
        _currentHealthField = typeof(EnemyHealth).GetField("currentHealth", flags);
        _enemyDieMethod = typeof(EnemyHealth).GetMethod("Die", flags);
        _lastAttackTimeField = typeof(EnemyAIController).GetField("lastAttackTime", flags);
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _localDeathApplied = false;
        _lastKnownAttackTime = -999f;

        int maxHp = (_maxHealthField != null) ? (int)_maxHealthField.GetValue(_enemyHealth) : 100;

        if (HasStateAuthority)
        {
            if (_aiController != null) _aiController.enabled = true;
            if (_navAgent != null) _navAgent.enabled = true;

            _actualHealth = maxHp;
            SyncedHealth = maxHp;
            SyncedIsDead = false;
            SyncedPosition = transform.position;
            SyncedRotation = transform.rotation;
            SyncedMoveSpeed = 0f;
        }
        else
        {
            if (_aiController != null) _aiController.enabled = false;
            if (_navAgent != null) _navAgent.enabled = false;

            transform.position = SyncedPosition;
            transform.rotation = SyncedRotation;
        }

        SetBufferedHealth(HasStateAuthority ? _actualHealth : SyncedHealth);

        if (SyncedIsDead)
        {
            ApplyDeathLocally();
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
    }

    public override void FixedUpdateNetwork()
    {
        if (!_isSpawned || SyncedIsDead) return;

        if (HasStateAuthority)
        {
            SyncedPosition = transform.position;
            SyncedRotation = transform.rotation;
            SyncedMoveSpeed = (_navAgent != null && _navAgent.enabled) ? _navAgent.velocity.magnitude : 0f;
        }
    }

    private void Update()
    {
        if (!_isSpawned) return;

        if (SyncedIsDead)
        {
            if (!_localDeathApplied)
            {
                ApplyDeathLocally();
            }
            return;
        }

        if (HasStateAuthority)
        {
            // ホスト側で攻撃モーションが開始された瞬間を検知してクライアントへ同期
            if (_aiController != null && _lastAttackTimeField != null)
            {
                float attackTime = (float)_lastAttackTimeField.GetValue(_aiController);
                if (attackTime > _lastKnownAttackTime)
                {
                    _lastKnownAttackTime = attackTime;
                    RPC_PlayEnemyAttack();
                }
            }
        }
        else
        {
            transform.position = Vector3.Lerp(transform.position, SyncedPosition, Time.deltaTime * 15f);
            transform.rotation = Quaternion.Slerp(transform.rotation, SyncedRotation, Time.deltaTime * 15f);

            if (_animator != null)
            {
                _animator.SetFloat("speed", SyncedMoveSpeed);
            }
        }
    }

    private void LateUpdate()
    {
        if (!_isSpawned || SyncedIsDead || _currentHealthField == null) return;

        int currentDisplayHp = HasStateAuthority ? _actualHealth : SyncedHealth;
        int expectedRaw = HEALTH_BUFFER + currentDisplayHp;
        int rawHealth = (int)_currentHealthField.GetValue(_enemyHealth);

        // EnemyHealth.Start() による初期値リセット直後ならバッファを再設定
        if (rawHealth < HEALTH_BUFFER - 5000)
        {
            SetBufferedHealth(currentDisplayHp);
            return;
        }

        if (rawHealth < expectedRaw)
        {
            int damageTaken = expectedRaw - rawHealth;

            if (HasStateAuthority)
            {
                ApplyServerDamage(damageTaken);
            }
            else
            {
                SetBufferedHealth(SyncedHealth);
                RPC_RequestDamage(damageTaken);
            }
        }
        else if (!HasStateAuthority && rawHealth != expectedRaw)
        {
            SetBufferedHealth(SyncedHealth);
        }
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestDamage(int damage)
    {
        ApplyServerDamage(damage);
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_PlayEnemyAttack()
    {
        if (HasInputAuthority && HasStateAuthority) return;
        if (_animator != null && !_localDeathApplied)
        {
            _animator.SetTrigger("Attack");
        }
    }

    private void ApplyServerDamage(int damage)
    {
        if (!HasStateAuthority || SyncedIsDead || damage <= 0) return;

        _actualHealth = Mathf.Max(0, _actualHealth - damage);
        SyncedHealth = _actualHealth;
        SetBufferedHealth(_actualHealth);

        if (_actualHealth <= 0)
        {
            SyncedIsDead = true;
            ApplyDeathLocally();
        }
    }

    private void ApplyDeathLocally()
    {
        if (_localDeathApplied) return;
        _localDeathApplied = true;

        if (_currentHealthField != null && _enemyHealth != null)
        {
            _currentHealthField.SetValue(_enemyHealth, 0);
        }

        if (_enemyDieMethod != null && _enemyHealth != null)
        {
            _enemyDieMethod.Invoke(_enemyHealth, null);
        }
    }

    private void SetBufferedHealth(int logicalHp)
    {
        if (_currentHealthField != null && _enemyHealth != null)
        {
            _currentHealthField.SetValue(_enemyHealth, HEALTH_BUFFER + Mathf.Max(0, logicalHp));
        }
    }
}