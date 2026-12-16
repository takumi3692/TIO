using System.Reflection;
using Fusion;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(EnemyAIController))]
[RequireComponent(typeof(EnemyHealth))]
[RequireComponent(typeof(NetworkObject))]
public class NetworkEnemy : NetworkBehaviour
{
    // EnemyHealthがクライアント側等で勝手にDestroy(gameObject)するのを防ぐための安全バッファ
    private const int HEALTH_BUFFER = 10000;

    [Networked] private Vector3 SyncedPosition { get; set; }
    [Networked] private Quaternion SyncedRotation { get; set; }
    [Networked] private int SyncedHealth { get; set; }

    private EnemyAIController _aiController;
    private NavMeshAgent _navAgent;
    private EnemyHealth _enemyHealth;

    private FieldInfo _maxHealthField;
    private FieldInfo _currentHealthField;

    private int _actualHealth;
    private bool _isSpawned = false;
    private bool _isDead = false;

    private void Awake()
    {
        _aiController = GetComponent<EnemyAIController>();
        _navAgent = GetComponent<NavMeshAgent>();
        _enemyHealth = GetComponent<EnemyHealth>();

        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        _maxHealthField = typeof(EnemyHealth).GetField("maxHealth", flags);
        _currentHealthField = typeof(EnemyHealth).GetField("currentHealth", flags);
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _isDead = false;

        int maxHp = (_maxHealthField != null) ? (int)_maxHealthField.GetValue(_enemyHealth) : 100;

        if (HasStateAuthority)
        {
            // ホストだけがAI思考とNavMesh移動を行う
            if (_aiController != null) _aiController.enabled = true;
            if (_navAgent != null) _navAgent.enabled = true;

            _actualHealth = maxHp;
            SyncedHealth = maxHp;
            SyncedPosition = transform.position;
            SyncedRotation = transform.rotation;
        }
        else
        {
            // クライアントはローカルAIとNavMeshを止めてホストの座標に追従する
            if (_aiController != null) _aiController.enabled = false;
            if (_navAgent != null) _navAgent.enabled = false;

            transform.position = SyncedPosition;
            transform.rotation = SyncedRotation;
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
        }
    }

    private void Update()
    {
        if (!_isSpawned || _isDead) return;

        if (!HasStateAuthority)
        {
            transform.position = Vector3.Lerp(transform.position, SyncedPosition, Time.deltaTime * 15f);
            transform.rotation = Quaternion.Slerp(transform.rotation, SyncedRotation, Time.deltaTime * 15f);
        }
    }

    private void LateUpdate()
    {
        if (!_isSpawned || _isDead || _currentHealthField == null) return;

        int currentDisplayHp = HasStateAuthority ? _actualHealth : SyncedHealth;
        int expectedRaw = HEALTH_BUFFER + currentDisplayHp;
        int rawHealth = (int)_currentHealthField.GetValue(_enemyHealth);

        // EnemyHealth.Start() で maxHealth にリセットされた直後ならバッファを再設定
        if (rawHealth < HEALTH_BUFFER - 5000)
        {
            SetBufferedHealth(currentDisplayHp);
            return;
        }

        // バット攻撃や投擲アイテムによってローカルHPが減ったことを検知
        if (rawHealth < expectedRaw)
        {
            int damageTaken = expectedRaw - rawHealth;

            if (HasStateAuthority)
            {
                ApplyServerDamage(damageTaken);
            }
            else
            {
                // クライアント側はローカルHPを戻し、ホストへダメージを報告する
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

        if (_actualHealth <= 0)
        {
            _isDead = true;
            Debug.Log($"[NetworkEnemy] {gameObject.name} を撃破しました！");

            if (Object != null && Object.IsValid)
            {
                Runner.Despawn(Object);
            }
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