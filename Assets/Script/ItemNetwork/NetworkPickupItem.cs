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
    private FieldInfo _isBrokenField;

    private bool _isSpawned = false;
    private bool _wasHeld = false;

    public bool IsReady => _isSpawned && Object != null && Object.IsValid;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody>();
        _floating = GetComponent("FloatingPickup");
        _thrownItem = GetComponent<ThrownItem>();

        if (_thrownItem != null)
        {
            _isBrokenField = typeof(ThrownItem).GetField("isBroken", BindingFlags.NonPublic | BindingFlags.Instance);
        }
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _wasHeld = IsHeld;

        if (HasStateAuthority)
        {
            SyncedPosition = transform.position;
            SyncedRotation = transform.rotation;
        }
        else
        {
            // クライアント側では ThrownItem によるローカル Destroy を無効化する
            if (_thrownItem != null && _isBrokenField != null)
            {
                _isBrokenField.SetValue(_thrownItem, true);
            }

            if (!IsHeld)
            {
                transform.position = SyncedPosition;
                transform.rotation = SyncedRotation;
            }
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
            // 手放された瞬間（投げられた場合）にホスト側で ThrownItem の当たり判定を有効化
            if (_wasHeld && !IsHeld && _thrownItem != null)
            {
                if (_rb != null && !_rb.isKinematic && _rb.linearVelocity.sqrMagnitude > 1.0f)
                {
                    _thrownItem.MarkAsThrown();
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

        if (!HasStateAuthority)
        {
            // クライアント側で投げた場合も、ローカルでの勝手な Destroy を抑止してホスト判定に任せる
            if (_thrownItem != null && _isBrokenField != null)
            {
                _isBrokenField.SetValue(_thrownItem, true);
            }

            if (!IsHeld && (IsMoving || _floating == null))
            {
                transform.position = Vector3.Lerp(transform.position, SyncedPosition, Time.deltaTime * 15f);
                transform.rotation = Quaternion.Slerp(transform.rotation, SyncedRotation, Time.deltaTime * 15f);
            }
        }
    }
}