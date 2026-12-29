using System.Collections.Generic;
using System.Reflection;
using Fusion;
using UnityEngine;
using UnityEngine.UI;

public class NetworkItemSync : NetworkBehaviour
{
    [Header("他人から見た時にお宝を持つ位置（体の右手付近）")]
    [SerializeField] private Vector3 thirdPersonHoldOffset = new Vector3(0.35f, 1.1f, 0.45f);

    private PlayerInventory _inventory;
    private int _lastSelectedSlot = 0;

    private Dictionary<NetworkId, int> _heldItems = new Dictionary<NetworkId, int>();
    private Dictionary<NetworkId, NetworkPickupItem> _heldItemRefs = new Dictionary<NetworkId, NetworkPickupItem>();

    public override void Spawned()
    {
        _inventory = GetComponentInChildren<PlayerInventory>(true);
        if (_inventory == null) return;

        if (!HasInputAuthority)
        {
            FieldInfo slotImagesField = typeof(PlayerInventory).GetField("slotImages", BindingFlags.NonPublic | BindingFlags.Instance);
            if (slotImagesField != null)
            {
                slotImagesField.SetValue(_inventory, null);
            }

            GameObject tpHold = new GameObject("ThirdPersonHoldPoint");
            tpHold.transform.SetParent(_inventory.transform, false);
            tpHold.transform.localPosition = thirdPersonHoldOffset;

            FieldInfo holdPointField = typeof(PlayerInventory).GetField("holdPoint", BindingFlags.NonPublic | BindingFlags.Instance);
            if (holdPointField != null)
            {
                holdPointField.SetValue(_inventory, tpHold.transform);
            }
        }
        else
        {
            FieldInfo slotImagesField = typeof(PlayerInventory).GetField("slotImages", BindingFlags.NonPublic | BindingFlags.Instance);
            if (slotImagesField != null)
            {
                Image[] currentSlots = slotImagesField.GetValue(_inventory) as Image[];
                if (currentSlots == null || currentSlots.Length == 0)
                {
                    GameObject canvasObj = GameObject.Find("InventoryCanvas");
                    if (canvasObj != null)
                    {
                        List<Image> foundSlots = new List<Image>();
                        foreach (var img in canvasObj.GetComponentsInChildren<Image>(true))
                        {
                            if (img.gameObject != canvasObj && foundSlots.Count < _inventory.MaxSlots)
                            {
                                foundSlots.Add(img);
                            }
                        }
                        if (foundSlots.Count > 0)
                        {
                            slotImagesField.SetValue(_inventory, foundSlots.ToArray());
                        }
                    }
                }
            }
        }
    }

    private void LateUpdate()
    {
        if (!HasInputAuthority || _inventory == null || Object == null || !Object.IsValid) return;

        if (_inventory.SelectedSlot != _lastSelectedSlot)
        {
            _lastSelectedSlot = _inventory.SelectedSlot;
            RPC_SyncSelectSlot(_lastSelectedSlot);
        }

        PickupItem[] currentChildren = _inventory.GetComponentsInChildren<PickupItem>(true);
        HashSet<NetworkId> currentIds = new HashSet<NetworkId>();

        foreach (var item in currentChildren)
        {
            NetworkPickupItem netItem = item.GetComponent<NetworkPickupItem>();
            if (netItem == null || netItem.Object == null || !netItem.Object.IsValid) continue;

            NetworkId id = netItem.Object.Id;
            currentIds.Add(id);

            if (!_heldItems.ContainsKey(id))
            {
                if (netItem.IsHeld)
                {
                    _inventory.DropItem();
                }
                else
                {
                    _heldItems[id] = _inventory.SelectedSlot;
                    _heldItemRefs[id] = netItem;
                    RPC_RequestPickupToServer(id);
                }
            }
        }

        List<NetworkId> releasedIds = new List<NetworkId>();
        foreach (var kvp in _heldItems)
        {
            if (!currentIds.Contains(kvp.Key))
            {
                releasedIds.Add(kvp.Key);
            }
        }

        foreach (var id in releasedIds)
        {
            int slotIndex = _heldItems[id];
            NetworkPickupItem netItem = _heldItemRefs[id];

            _heldItems.Remove(id);
            _heldItemRefs.Remove(id);

            if (netItem != null)
            {
                UnityEngine.Behaviour batPickup = netItem.GetComponent("BatProximityPickup") as UnityEngine.Behaviour;
                if (batPickup != null) batPickup.enabled = true;

                Rigidbody rb = netItem.GetComponent<Rigidbody>();
                Vector3 velocity = (rb != null) ? rb.linearVelocity : Vector3.zero;
                RPC_SyncReleaseToAll(id, slotIndex, netItem.transform.position, netItem.transform.rotation, velocity);
            }
            else
            {
                // 武器の耐久値0でローカル破壊された場合はサーバー経由で全端末から消去する
                RPC_RequestDespawnBrokenItem(id);
            }
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void RPC_RequestDespawnBrokenItem(NetworkId itemId)
    {
        if (Runner != null && Runner.TryFindObject(itemId, out NetworkObject itemNetObj))
        {
            Runner.Despawn(itemNetObj);
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void RPC_RequestPickupToServer(NetworkId itemId)
    {
        if (Runner.TryFindObject(itemId, out NetworkObject itemNetObj))
        {
            NetworkPickupItem netItem = itemNetObj.GetComponent<NetworkPickupItem>();
            if (netItem != null && !netItem.IsHeld)
            {
                netItem.IsHeld = true;
                RPC_ConfirmPickupToOthers(itemId);
            }
            else
            {
                RPC_RejectPickupToOwner(itemId);
            }
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_ConfirmPickupToOthers(NetworkId itemId)
    {
        if (HasInputAuthority) return;

        if (_inventory == null) _inventory = GetComponentInChildren<PlayerInventory>(true);
        if (Runner.TryFindObject(itemId, out NetworkObject itemNetObj) && _inventory != null)
        {
            PickupItem item = itemNetObj.GetComponent<PickupItem>();
            if (item != null)
            {
                _inventory.AddItem(item);
            }
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
    private void RPC_RejectPickupToOwner(NetworkId itemId)
    {
        if (_inventory == null) _inventory = GetComponentInChildren<PlayerInventory>(true);
        if (_inventory != null)
        {
            _inventory.DropItem();
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.All)]
    private void RPC_SyncSelectSlot(int slotIndex)
    {
        if (HasInputAuthority) return;

        if (_inventory == null) _inventory = GetComponentInChildren<PlayerInventory>(true);
        if (_inventory != null)
        {
            _inventory.SelectSlot(slotIndex);
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.All)]
    private void RPC_SyncReleaseToAll(NetworkId itemId, int slotIndex, Vector3 pos, Quaternion rot, Vector3 velocity)
    {
        if (!HasInputAuthority)
        {
            if (_inventory == null) _inventory = GetComponentInChildren<PlayerInventory>(true);
            if (_inventory != null)
            {
                _inventory.SelectSlot(slotIndex);
                _inventory.DropItem();
            }
        }

        if (Runner.TryFindObject(itemId, out NetworkObject itemNetObj))
        {
            UnityEngine.Behaviour batPickup = itemNetObj.GetComponent("BatProximityPickup") as UnityEngine.Behaviour;
            if (batPickup != null) batPickup.enabled = true;

            itemNetObj.transform.position = pos;
            itemNetObj.transform.rotation = rot;

            Rigidbody rb = itemNetObj.GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic)
            {
                rb.linearVelocity = velocity;
            }

            if (HasStateAuthority)
            {
                NetworkPickupItem netItem = itemNetObj.GetComponent<NetworkPickupItem>();
                if (netItem != null)
                {
                    netItem.IsHeld = false;
                }
            }
        }
    }
}