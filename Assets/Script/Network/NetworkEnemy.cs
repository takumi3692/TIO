using System.Collections;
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
    private FieldInfo _keepCorpseField;
    private FieldInfo _destroyDelayField;
    private FieldInfo _isAttackingField;
    private MethodInfo _playHitEffectMethod;
    private MethodInfo _dieMethod;

    private int _actualHealth;
    private bool _originalKeepCorpse = true;
    private float _originalDestroyDelay = 10f;
    private bool _isSpawned = false;
    private bool _isDead = false;
    private bool _wasAttacking = false;
    private float _lastLocalHitEffectTime = -999f;

    private void Awake()
    {
        _aiController = GetComponent<EnemyAIController>();
        _navAgent = GetComponent<NavMeshAgent>();
        _enemyHealth = GetComponent<EnemyHealth>();
        _animator = GetComponentInChildren<Animator>();

        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        _maxHealthField = typeof(EnemyHealth).GetField("maxHealth", flags);
        _currentHealthField = typeof(EnemyHealth).GetField("currentHealth", flags);
        _keepCorpseField = typeof(EnemyHealth).GetField("keepCorpse", flags);
        _destroyDelayField = typeof(EnemyHealth).GetField("destroyDelay", flags);
        _isAttackingField = typeof(EnemyAIController).GetField("isAttacking", flags);
        _playHitEffectMethod = typeof(EnemyHealth).GetMethod("PlayHitEffect", flags);
        _dieMethod = typeof(EnemyHealth).GetMethod("Die", flags);

        // 友達のEnemyHealth側で勝手にDestroy(gameObject)が走らないよう、元の設定を控えた上でkeepCorpseをtrueにする
        if (_enemyHealth != null)
        {
            if (_keepCorpseField != null)
            {
                _originalKeepCorpse = (bool)_keepCorpseField.GetValue(_enemyHealth);
                _keepCorpseField.SetValue(_enemyHealth, true);
            }
            if (_destroyDelayField != null)
            {
                _originalDestroyDelay = (float)_destroyDelayField.GetValue(_enemyHealth);
            }
        }
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _isDead = false;
        _wasAttacking = false;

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

            if (SyncedIsDead)
            {
                _isDead = true;
                InvokeEnemyDie();
            }
        }

        SetBufferedHealth(HasStateAuthority ? _actualHealth : SyncedHealth);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
    }

    public override void FixedUpdateNetwork()
    {
        if (!_isSpawned || _isDead) return;

        if (HasStateAuthority)
        {
            SyncedPosition = transform.position;
            SyncedRotation = transform.rotation;
            SyncedMoveSpeed = (_navAgent != null) ? _navAgent.velocity.magnitude : 0f;
        }
    }

    private void Update()
    {
        if (!_isSpawned || _isDead) return;

        if (HasStateAuthority)
        {
            if (_aiController != null && _isAttackingField != null)
            {
                bool attacking = (bool)_isAttackingField.GetValue(_aiController);
                if (attacking && !_wasAttacking)
                {
                    RPC_PlayAttackAnimation();
                }
                _wasAttacking = attacking;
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
        if (!_isSpawned || _isDead || _currentHealthField == null) return;

        int currentDisplayHp = HasStateAuthority ? _actualHealth : SyncedHealth;
        int expectedRaw = HEALTH_BUFFER + currentDisplayHp;
        int rawHealth = (int)_currentHealthField.GetValue(_enemyHealth);

        if (rawHealth < HEALTH_BUFFER - 5000)
        {
            SetBufferedHealth(currentDisplayHp);
            return;
        }

        if (rawHealth < expectedRaw)
        {
            int damageTaken = expectedRaw - rawHealth;
            // 攻撃したローカル画面ではTakeDamage内で既にPlayHitEffectが再生済み
            _lastLocalHitEffectTime = Time.time;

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

    private void ApplyServerDamage(int damage)
    {
        if (!HasStateAuthority || _isDead || damage <= 0) return;

        _actualHealth = Mathf.Max(0, _actualHealth - damage);
        SyncedHealth = _actualHealth;
        SetBufferedHealth(_actualHealth);

        if (_actualHealth > 0)
        {
            RPC_PlayHitEffect();
        }
        else
        {
            _isDead = true;
            SyncedIsDead = true;
            RPC_PlayDeathEffect();

            if (!_originalKeepCorpse)
            {
                StartCoroutine(DespawnAfterDelayRoutine(_originalDestroyDelay));
            }
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_PlayAttackAnimation()
    {
        if (HasStateAuthority || _isDead) return;
        if (_animator != null)
        {
            _animator.SetTrigger("Attack");
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_PlayHitEffect()
    {
        if (_isDead) return;

        // 自分の画面で直前にローカル再生済みなら二重再生を防ぐ
        if (Time.time - _lastLocalHitEffectTime < 0.15f) return;

        _lastLocalHitEffectTime = Time.time;
        if (_enemyHealth != null && _playHitEffectMethod != null)
        {
            _playHitEffectMethod.Invoke(_enemyHealth, null);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_PlayDeathEffect()
    {
        _isDead = true;
        InvokeEnemyDie();
    }

    private void InvokeEnemyDie()
    {
        if (_enemyHealth != null && _dieMethod != null)
        {
            _dieMethod.Invoke(_enemyHealth, null);
        }
    }

    private IEnumerator DespawnAfterDelayRoutine(float delay)
    {
        yield return new WaitForSeconds(Mathf.Max(0.1f, delay));
        if (HasStateAuthority && Object != null && Object.IsValid && Runner != null)
        {
            Runner.Despawn(Object);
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