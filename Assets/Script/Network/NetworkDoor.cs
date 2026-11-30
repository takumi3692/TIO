using System.Reflection;
using Fusion;
using UnityEngine;

[RequireComponent(typeof(DoorController))]
[RequireComponent(typeof(NetworkObject))]
public class NetworkDoor : NetworkBehaviour
{
    [Networked] private NetworkBool SyncedIsOpen { get; set; }
    [Networked] private Quaternion SyncedTargetOpenRotation { get; set; }

    private DoorController _doorController;
    private FieldInfo _isOpenField;
    private FieldInfo _closedRotationField;
    private FieldInfo _targetOpenRotationField;

    private bool _isSpawned = false;
    private bool _lastKnownOpen = false;

    private void Awake()
    {
        _doorController = GetComponent<DoorController>();

        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        _isOpenField = typeof(DoorController).GetField("isOpen", flags);
        _closedRotationField = typeof(DoorController).GetField("closedRotation", flags);
        _targetOpenRotationField = typeof(DoorController).GetField("targetOpenRotation", flags);
    }

    public override void Spawned()
    {
        _isSpawned = true;

        bool initialOpen = GetLocalIsOpen();
        Quaternion initialTargetRot = GetLocalTargetOpenRotation();
        _lastKnownOpen = initialOpen;

        if (HasStateAuthority)
        {
            SyncedIsOpen = initialOpen;
            SyncedTargetOpenRotation = initialTargetRot;
        }
        else
        {
            ApplySyncedDoorState(SyncedIsOpen, SyncedTargetOpenRotation);
            _lastKnownOpen = SyncedIsOpen;
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
    }

    private void LateUpdate()
    {
        if (!_isSpawned || _doorController == null || Object == null || !Object.IsValid) return;

        bool localOpen = GetLocalIsOpen();

        // 1. 自分の操作によってローカルの開閉状態が変わった場合、サーバーへ報告する
        if (localOpen != _lastKnownOpen)
        {
            _lastKnownOpen = localOpen;
            Quaternion localTargetRot = GetLocalTargetOpenRotation();

            if (HasStateAuthority)
            {
                SyncedIsOpen = localOpen;
                SyncedTargetOpenRotation = localTargetRot;
            }
            else
            {
                RPC_RequestDoorState(localOpen, localTargetRot);
            }
        }
        // 2. 他人の操作によってサーバー側の状態が変わっていた場合、自分のドアにも反映する
        else if (SyncedIsOpen != localOpen)
        {
            ApplySyncedDoorState(SyncedIsOpen, SyncedTargetOpenRotation);
            _lastKnownOpen = SyncedIsOpen;
        }
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestDoorState(NetworkBool open, Quaternion targetOpenRot)
    {
        SyncedIsOpen = open;
        SyncedTargetOpenRotation = targetOpenRot;
    }

    private void ApplySyncedDoorState(bool open, Quaternion targetOpenRot)
    {
        if (_isOpenField != null)
        {
            _isOpenField.SetValue(_doorController, open);
        }

        if (open && _targetOpenRotationField != null)
        {
            _targetOpenRotationField.SetValue(_doorController, targetOpenRot);
        }
    }

    private bool GetLocalIsOpen()
    {
        return _isOpenField != null && (bool)_isOpenField.GetValue(_doorController);
    }

    private Quaternion GetLocalTargetOpenRotation()
    {
        if (_targetOpenRotationField != null)
        {
            return (Quaternion)_targetOpenRotationField.GetValue(_doorController);
        }
        return transform.localRotation;
    }
}