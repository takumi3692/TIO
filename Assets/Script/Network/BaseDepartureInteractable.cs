using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(NetworkObject))]
public class BaseDepartureInteractable : NetworkBehaviour
{
    [Header("出発インタラクト設定")]
    [Tooltip("インタラクトに使うキー（デフォルト: E）")]
    [SerializeField] private Key interactKey = Key.E;

    [Tooltip("オブジェクトを操作できる最大距離（メートル）")]
    [SerializeField] private float interactDistance = 3.5f;

    [Tooltip("trueならオブジェクトに照準を向けている時だけ反応、falseなら近づくだけで反応")]
    [SerializeField] private bool requireLookAt = true;

    [Tooltip("trueならホストのみ出発操作可能、falseなら参加者誰でも出発可能")]
    [SerializeField] private bool hostOnly = false;

    [Header("遷移先シーン番号（4 = 5,Stage）")]
    [SerializeField] private int nextStageSceneIndex = NetworkManager.STAGE_SCENE_INDEX;

    [Header("操作ガイドUI（任意：照準を合わせた時に表示）")]
    [SerializeField] private GameObject promptUI;
    [SerializeField] private TMP_Text promptText;
    [SerializeField] private string promptMessage = "[E] 次のステージへ出発";

    [Header("アイテム持ち越し用プレハブ登録（StageGameManagerと同じものを設定）")]
    [SerializeField] private List<StageGameManager.RestorableItemEntry> restorableItems = new List<StageGameManager.RestorableItemEntry>();

    [Networked] private NetworkBool IsDeparting { get; set; }

    private bool _isSpawned = false;
    private Camera _localCamera;
    private Transform _localPlayerTransform;
    private readonly HashSet<int> _restoredPlayerIds = new HashSet<int>();

    public override void Spawned()
    {
        _isSpawned = true;
        _restoredPlayerIds.Clear();

        if (HasStateAuthority)
        {
            IsDeparting = false;
        }

        if (promptUI != null)
        {
            promptUI.SetActive(false);
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
    }

    public override void FixedUpdateNetwork()
    {
        if (!_isSpawned || !HasStateAuthority || IsDeparting) return;

        // 前の日から持ち帰ったアイテムをショップ内のプレイヤーインベントリへ復元する
        RestorePlayersItemsInBase();
    }

    private void Update()
    {
        if (!_isSpawned || IsDeparting)
        {
            SetPromptVisible(false);
            return;
        }

        if (hostOnly && Runner != null && !Runner.IsServer)
        {
            SetPromptVisible(false);
            return;
        }

        if (!EnsureLocalPlayerReferences())
        {
            SetPromptVisible(false);
            return;
        }

        bool canInteract = CheckPlayerCanInteract();
        SetPromptVisible(canInteract);

        if (canInteract && Keyboard.current != null && Keyboard.current[interactKey].wasPressedThisFrame)
        {
            if (HasStateAuthority)
            {
                StartDepartureSequence();
            }
            else
            {
                RPC_RequestDeparture();
            }
        }
    }

    private bool EnsureLocalPlayerReferences()
    {
        if (_localCamera != null && _localCamera.enabled && _localPlayerTransform != null)
        {
            return true;
        }

        NetworkPlayerSetup[] players = FindObjectsByType<NetworkPlayerSetup>(FindObjectsSortMode.None);
        foreach (var p in players)
        {
            if (p.Object != null && p.Object.IsValid && p.Object.HasInputAuthority)
            {
                _localCamera = p.GetComponentInChildren<Camera>(true);
                CharacterController cc = p.GetComponentInChildren<CharacterController>(true);
                _localPlayerTransform = (cc != null) ? cc.transform : p.transform;
                return _localCamera != null && _localPlayerTransform != null;
            }
        }
        return false;
    }

    private bool CheckPlayerCanInteract()
    {
        float dist = Vector3.Distance(_localPlayerTransform.position, transform.position);
        if (dist > interactDistance + 1.5f) return false;

        if (!requireLookAt)
        {
            return dist <= interactDistance;
        }

        Ray ray = _localCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (Physics.Raycast(ray, out RaycastHit hit, interactDistance, Physics.AllLayers, QueryTriggerInteraction.Collide))
        {
            return hit.transform == transform || hit.transform.IsChildOf(transform);
        }

        return false;
    }

    private void SetPromptVisible(bool visible)
    {
        if (promptUI != null && promptUI.activeSelf != visible)
        {
            promptUI.SetActive(visible);
        }

        if (visible && promptText != null)
        {
            promptText.text = promptMessage;
        }
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestDeparture()
    {
        StartDepartureSequence();
    }

    private void StartDepartureSequence()
    {
        if (!HasStateAuthority || IsDeparting) return;
        IsDeparting = true;

        // ショップで持っているアイテム（持ち越し品＋購入品）を全員分保存して次のステージへ引き継ぐ
        SaveAllPlayersCurrentItems();

        StartCoroutine(DepartRoutine());
    }

    private IEnumerator DepartRoutine()
    {
        // 全員へ最新の進行データ・所持金を同期してからシーン移動
        RPC_SyncProgressBeforeStage(
            GameProgressData.CurrentDay,
            GameProgressData.CurrentQuota,
            GameProgressData.DeliveredAmount,
            GameProgressData.LastDayEarned,
            GameProgressData.TeamCredits,
            GameProgressData.PreviousQuota,
            GameProgressData.PreviousDelivered,
            GameProgressData.LastEndReason
        );

        yield return new WaitForSeconds(0.2f);

        if (NetworkManager.Instance != null)
        {
            NetworkManager.Instance.LoadSceneWithLoadingScreen(nextStageSceneIndex);
        }
    }

    private void SaveAllPlayersCurrentItems()
    {
        NetworkPlayerSetup[] allPlayers = FindObjectsByType<NetworkPlayerSetup>(FindObjectsSortMode.None);
        FieldInfo itemsField = typeof(PlayerInventory).GetField("items", BindingFlags.NonPublic | BindingFlags.Instance);

        foreach (var playerSetup in allPlayers)
        {
            if (playerSetup.Object == null || !playerSetup.Object.IsValid) continue;

            int playerId = playerSetup.Object.InputAuthority.PlayerId;
            List<string> keys = new List<string>();

            PlayerInventory inv = playerSetup.GetComponentInChildren<PlayerInventory>(true);
            if (inv != null && itemsField != null)
            {
                PickupItem[] items = itemsField.GetValue(inv) as PickupItem[];
                if (items != null)
                {
                    foreach (var item in items)
                    {
                        if (item == null) continue;
                        keys.Add(IdentifyItemKey(item.gameObject));
                    }
                }
            }

            GameProgressData.SetPlayerSavedItems(playerId, keys);
        }
    }

    private string IdentifyItemKey(GameObject itemObj)
    {
        TreasureItem treasure = itemObj.GetComponentInParent<TreasureItem>();
        if (treasure != null) return treasure.ItemKey;

        WeaponItem weapon = itemObj.GetComponentInParent<WeaponItem>();
        if (weapon != null) return "Bat";

        return itemObj.name.Replace("(Clone)", "").Trim();
    }

    private void RestorePlayersItemsInBase()
    {
        if (restorableItems == null || restorableItems.Count == 0) return;

        NetworkPlayerSetup[] allPlayers = FindObjectsByType<NetworkPlayerSetup>(FindObjectsSortMode.None);
        foreach (var playerSetup in allPlayers)
        {
            if (playerSetup.Object == null || !playerSetup.Object.IsValid) continue;

            int playerId = playerSetup.Object.InputAuthority.PlayerId;
            if (_restoredPlayerIds.Contains(playerId)) continue;

            _restoredPlayerIds.Add(playerId);
            List<string> savedKeys = GameProgressData.ConsumePlayerSavedItems(playerId);

            foreach (string key in savedKeys)
            {
                if (TryGetPrefabForKey(key, out NetworkPrefabRef prefab))
                {
                    NetworkObject spawnedItem = Runner.Spawn(prefab, playerSetup.transform.position + Vector3.up * 50f, Quaternion.identity);
                    if (spawnedItem != null)
                    {
                        RPC_GiveRestoredItemToOwner(playerSetup.Object.Id, spawnedItem.Id);
                    }
                }
            }
        }
    }

    private bool TryGetPrefabForKey(string key, out NetworkPrefabRef prefab)
    {
        foreach (var entry in restorableItems)
        {
            if (entry.itemKey == key && entry.prefab.IsValid)
            {
                prefab = entry.prefab;
                return true;
            }
        }
        prefab = default;
        return false;
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_GiveRestoredItemToOwner(NetworkId playerId, NetworkId itemId)
    {
        if (Runner.TryFindObject(playerId, out NetworkObject playerNetObj) &&
            Runner.TryFindObject(itemId, out NetworkObject itemNetObj))
        {
            if (!playerNetObj.HasInputAuthority) return;

            PlayerInventory inv = playerNetObj.GetComponentInChildren<PlayerInventory>(true);
            PickupItem pickup = itemNetObj.GetComponentInChildren<PickupItem>(true);
            if (inv != null && pickup != null)
            {
                inv.AddItem(pickup);
            }
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_SyncProgressBeforeStage(
        int day, int quota, int delivered, int lastEarned,
        int teamCredits, int prevQuota, int prevDelivered, string endReason)
    {
        GameProgressData.ApplySyncedState(
            day, quota, delivered, lastEarned,
            teamCredits, prevQuota, prevDelivered, endReason
        );
    }
}