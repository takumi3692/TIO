using System.Reflection;
using Fusion;
using UnityEngine;

[RequireComponent(typeof(PickupItem))]
[RequireComponent(typeof(NetworkObject))]
public class NetworkPickupItem : NetworkBehaviour
{
    [Networked] public NetworkBool IsHeld { get; set; }
    [Networked] private Vector3 SyncedPosition { get; set; }
    [Networked] private Quaternion SyncedRotation { get; set; }
    [Networked] private NetworkBool IsMoving { get; set; }

    private Rigidbody _rb;
    private Component _floating;
    private ThrownItem _thrownItem;
    private FieldInfo _isThrownField;
    private FieldInfo _isBrokenField;
    private FieldInfo _impactDamageField;

    private int _impactDamage = 10;
    private bool _isSpawned = false;
    private bool _wasHeld = false;
    private bool _serverArmedThrown = false;
    private bool _serverDespawning = false;

    public bool IsReady => _isSpawned && Object != null && Object.IsValid;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        _floating = GetComponent("FloatingPickup");
        _thrownItem = GetComponent<ThrownItem>();

        if (_thrownItem != null)
        {
            BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            _isThrownField = typeof(ThrownItem).GetField("isThrown", flags);
            _isBrokenField = typeof(ThrownItem).GetField("isBroken", flags);
            _impactDamageField = typeof(ThrownItem).GetField("impactDamage", flags);

            if (_impactDamageField != null)
            {
                _impactDamage = (int)_impactDamageField.GetValue(_thrownItem);
            }
        }
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _wasHeld = IsHeld;
        _serverArmedThrown = false;
        _serverDespawning = false;

        // マルチプレイ時はホスト・クライアント問わず ThrownItem によるローカル Destroy を無効化する
        SuppressThrownItemImmediate();

        if (HasStateAuthority)
        {
            SyncedPosition = transform.position;
            SyncedRotation = transform.rotation;
        }
        else if (!IsHeld)
        {
            transform.position = SyncedPosition;
            transform.rotation = SyncedRotation;
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
    }

    public override void FixedUpdateNetwork()
    {
        if (!IsReady) return;

        if (HasStateAuthority)
        {
            // 拾い直された場合は投擲武装状態を解除する
            if (!_wasHeld && IsHeld)
            {
                _serverArmedThrown = false;
                _serverDespawning = false;
            }
            // 手放された直後に一定速度以上あれば、RPC取りこぼし時の保険として投擲判定を有効化
            else if (_wasHeld && !IsHeld && _thrownItem != null)
            {
                if (_rb != null && !_rb.isKinematic && _rb.linearVelocity.sqrMagnitude > 1.0f)
                {
                    _serverArmedThrown = true;
                }
            }
            _wasHeld = IsHeld;

            if (!IsHeld)
            {
                bool moving = _rb != null && !_rb.isKinematic && _rb.linearVelocity.sqrMagnitude > 0.05f;
                IsMoving = moving;

                if (moving || _floating == null)
                {
                    SyncedPosition = transform.position;
                    SyncedRotation = transform.rotation;
                }
            }
        }
    }

    private void Update()
    {
        if (!IsReady) return;

        if (!HasStateAuthority && !IsHeld && (IsMoving || _floating == null))
        {
            transform.position = Vector3.Lerp(transform.position, SyncedPosition, Time.deltaTime * 15f);
            transform.rotation = Quaternion.Slerp(transform.rotation, SyncedRotation, Time.deltaTime * 15f);
        }
    }

    private void LateUpdate()
    {
        if (!IsReady) return;

        // PlayerInventory.ThrowItem() が Update() で呼んだ MarkAsThrown() を物理判定前に回収・抑止する
        DetectAndSuppressLocalThrownItem();
    }

    private void SuppressThrownItemImmediate()
    {
        if (_thrownItem == null) return;
        if (_isThrownField != null) _isThrownField.SetValue(_thrownItem, false);
        if (_isBrokenField != null) _isBrokenField.SetValue(_thrownItem, true);
    }

    private void DetectAndSuppressLocalThrownItem()
    {
        if (_thrownItem == null || _isThrownField == null || _isBrokenField == null) return;

        bool localThrown = (bool)_isThrownField.GetValue(_thrownItem);
        bool localBroken = (bool)_isBrokenField.GetValue(_thrownItem);

        if (localThrown && !localBroken)
        {
            if (HasStateAuthority)
            {
                _serverArmedThrown = true;
            }
            else
            {
                RPC_NotifyThrownToServer();
            }
        }

        if (localThrown) _isThrownField.SetValue(_thrownItem, false);
        if (!localBroken) _isBrokenField.SetValue(_thrownItem, true);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_NotifyThrownToServer()
    {
        if (!HasStateAuthority || _thrownItem == null || _serverDespawning) return;
        _serverArmedThrown = true;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!IsReady || !HasStateAuthority) return;
        if (_thrownItem == null || !_serverArmedThrown || _serverDespawning || IsHeld) return;

        EnemyHealth enemy = collision.collider.GetComponentInParent<EnemyHealth>();
        if (enemy == null) return;

        _serverDespawning = true;
        _serverArmedThrown = false;

        enemy.TakeDamage(_impactDamage);
        Debug.Log($"[NetworkPickupItem] 投げたアイテム '{name}' が敵 '{enemy.name}' に命中！（{_impactDamage} ダメージ）");

        if (Object != null && Object.IsValid && Runner != null)
        {
            Runner.Despawn(Object);
        }
    }
}