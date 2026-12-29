using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(NetworkObject))]
public class StageGameManager : NetworkBehaviour
{
    [System.Serializable]
    public struct RestorableItemEntry
    {
        public string itemKey;          // 例: "Bat", "Spear", "Whip"
        public NetworkPrefabRef prefab; // 対応するプレハブ（例: BatPickup）
    }

    public static StageGameManager Instance { get; private set; }

    [Header("ゲームルール設定（1日ごとの目標判定）")]
    [SerializeField] private float dayTimeLimit = 180f;
    [SerializeField] private int initialQuota = 300;
    [SerializeField] private int quotaIncrease = 200;
    [SerializeField] private List<int> customDailyQuotas = new List<int>();

    [Header("クリア後の遷移先シーン番号（8=Shop / 5=6,Result）")]
    [SerializeField] private int clearNextSceneIndex = NetworkManager.SHOP_SCENE_INDEX;

    [Header("持ち越し・購入アイテムのプレハブ登録")]
    [SerializeField] private List<RestorableItemEntry> purchasableItemPrefabs = new List<RestorableItemEntry>();

    [Header("未所持の購入アイテムが出現する指定場所（複数指定可）")]
    [SerializeField] private Transform[] purchasedItemSpawnPoints;

    [Header("UI表示（任意）")]
    [SerializeField] private TMP_Text tmpTimerText;
    [SerializeField] private Text legacyTimerText;
    [SerializeField] private TMP_Text dayAndQuotaText;
    [SerializeField] private TMP_Text statusMessageText;

    [Networked] public float RemainingTime { get; set; }
    [Networked] public int SyncedDay { get; set; }
    [Networked] public int SyncedQuota { get; set; }
    [Networked] public int SyncedDelivered { get; set; }
    [Networked] public int SyncedTeamCredits { get; set; }
    [Networked] public NetworkBool IsDayEnded { get; set; }

    private bool _isSpawned = false;
    private bool _hasSpawnedPurchasedItems = false;

    private void Awake()
    {
        Instance = this;
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _hasSpawnedPurchasedItems = false;

        if (HasStateAuthority)
        {
            int day1Quota = GetQuotaForDay(1);

            if (GameProgressData.CurrentDay == 1 && GameProgressData.TeamCredits == 0 && GameProgressData.DeliveredAmount == 0 && GameProgressData.PurchasedItems.Count == 0)
            {
                GameProgressData.ResetNewGame(day1Quota);
            }

            GameProgressData.BeginDay();

            RemainingTime = dayTimeLimit;
            SyncedDay = GameProgressData.CurrentDay;
            SyncedQuota = GetQuotaForDay(SyncedDay);
            SyncedDelivered = GameProgressData.DeliveredAmount;
            SyncedTeamCredits = GameProgressData.TeamCredits;
            IsDayEnded = false;

            BroadcastProgressToAll();
        }
    }

    private int GetQuotaForDay(int day)
    {
        int index = day - 1;
        if (customDailyQuotas != null && index >= 0 && index < customDailyQuotas.Count && customDailyQuotas[index] > 0)
        {
            return customDailyQuotas[index];
        }
        return initialQuota + Mathf.Max(0, index) * quotaIncrease;
    }

    public override void FixedUpdateNetwork()
    {
        if (!_isSpawned || !HasStateAuthority || IsDayEnded) return;

        if (!_hasSpawnedPurchasedItems)
        {
            TrySpawnAndRestorePurchasedItems();
        }

        // プレイヤー全員がダウン・死亡したかチェック
        if (AreAllPlayersDeadOrDowned())
        {
            EndDaySequence(allPlayersWipedOut: true);
            return;
        }

        RemainingTime -= Runner.DeltaTime;

        if (RemainingTime <= 0f)
        {
            RemainingTime = 0f;
            EndDaySequence(allPlayersWipedOut: false);
        }
    }

    private bool AreAllPlayersDeadOrDowned()
    {
        NetworkPlayerSetup[] allPlayers = FindObjectsByType<NetworkPlayerSetup>(FindObjectsSortMode.None);
        int activeCount = 0;
        foreach (var _ in Runner.ActivePlayers) activeCount++;

        // 全プレイヤーのスポーンが完了するまでは判定しない
        if (activeCount <= 0 || allPlayers.Length < activeCount) return false;

        int validCount = 0;
        foreach (var playerSetup in allPlayers)
        {
            if (playerSetup == null || playerSetup.Object == null || !playerSetup.Object.IsValid) continue;
            validCount++;

            PlayerHealth health = playerSetup.GetComponentInChildren<PlayerHealth>(true);
            NetworkPlayerHealth netHealth = playerSetup.GetComponentInChildren<NetworkPlayerHealth>(true);

            bool isDownedOrDead = (health != null && (health.IsDead || health.IsDowned || health.CurrentHealth <= 0)) ||
                                  (netHealth != null && (netHealth.SyncedIsDowned || netHealth.SyncedHealth <= 0));

            // 1人でも生存しているプレイヤーがいれば全滅ではない
            if (!isDownedOrDead)
            {
                return false;
            }
        }

        return validCount > 0;
    }

    private void TrySpawnAndRestorePurchasedItems()
    {
        NetworkPlayerSetup[] allPlayers = FindObjectsByType<NetworkPlayerSetup>(FindObjectsSortMode.None);
        int activeCount = 0;
        foreach (var _ in Runner.ActivePlayers) activeCount++;

        if (activeCount <= 0 || allPlayers.Length < activeCount) return;

        _hasSpawnedPurchasedItems = true;
        StartCoroutine(SpawnAndRestorePurchasedItemsRoutine(allPlayers));
    }

    private IEnumerator SpawnAndRestorePurchasedItemsRoutine(NetworkPlayerSetup[] allPlayers)
    {
        var records = new List<GameProgressData.PurchasedItemRecord>(GameProgressData.PurchasedItems);
        if (records.Count == 0) yield break;

        Dictionary<int, NetworkPlayerSetup> playerMap = new Dictionary<int, NetworkPlayerSetup>();
        foreach (var p in allPlayers)
        {
            if (p != null && p.Object != null && p.Object.IsValid)
            {
                playerMap[p.Object.InputAuthority.PlayerId] = p;
            }
        }

        int unheldSpawnIndex = 0;

        foreach (var rec in records)
        {
            if (!HasStateAuthority || Runner == null || !Runner.IsRunning) yield break;

            if (!TryGetPrefabForKey(rec.itemKey, out NetworkPrefabRef prefab))
            {
                Debug.LogWarning($"[StageGameManager] キー '{rec.itemKey}' に対応するプレハブが Purchasable Item Prefabs に未登録のため復元できませんでした！");
                continue;
            }

            if (rec.holderPlayerId >= 0 && playerMap.TryGetValue(rec.holderPlayerId, out NetworkPlayerSetup ownerSetup))
            {
                if (ownerSetup == null || ownerSetup.Object == null || !ownerSetup.Object.IsValid) continue;

                NetworkSpawnOp op = Runner.SpawnAsync(prefab, ownerSetup.transform.position + Vector3.up * 50f, Quaternion.identity);
                yield return op;

                if (!HasStateAuthority || Runner == null || !Runner.IsRunning) yield break;

                if (op.Object != null)
                {
                    if (ownerSetup != null && ownerSetup.Object != null && ownerSetup.Object.IsValid)
                    {
                        Debug.Log($"[StageGameManager] Player {rec.holderPlayerId} の持ち越しアイテム '{rec.itemKey}' を復元します。");
                        RPC_GiveRestoredItemToOwner(ownerSetup.Object.Id, op.Object.Id);
                    }
                }
                else
                {
                    Debug.LogError($"[StageGameManager] 持ち越しアイテム '{rec.itemKey}' の SpawnAsync に失敗しました。");
                }
            }
            else if (rec.isPurchased)
            {
                (Vector3 pos, Quaternion rot) = GetPurchasedItemSpawnTransform(unheldSpawnIndex);
                unheldSpawnIndex++;

                NetworkSpawnOp op = Runner.SpawnAsync(prefab, pos, rot);
                yield return op;

                if (!HasStateAuthority || Runner == null || !Runner.IsRunning) yield break;

                if (op.Object == null)
                {
                    Debug.LogError($"[StageGameManager] 購入アイテム '{rec.itemKey}' の SpawnAsync に失敗しました。");
                }
            }
        }
    }

    private (Vector3, Quaternion) GetPurchasedItemSpawnTransform(int index)
    {
        if (purchasedItemSpawnPoints != null && purchasedItemSpawnPoints.Length > 0)
        {
            Transform pt = purchasedItemSpawnPoints[index % purchasedItemSpawnPoints.Length];
            if (pt != null)
            {
                int stackOffset = index / purchasedItemSpawnPoints.Length;
                Vector3 pos = pt.position + pt.right * (stackOffset * 0.6f);
                return (pos, pt.rotation);
            }
        }

        if (ReturnVehicleZone.Instance != null)
        {
            Vector3 basePos = ReturnVehicleZone.Instance.transform.position + Vector3.up * 0.5f;
            return (basePos + new Vector3((index % 4) * 0.7f - 1.0f, 0f, (index / 4) * 0.7f), Quaternion.identity);
        }

        return (new Vector3(index * 0.8f, 1.0f, 0f), Quaternion.identity);
    }

    private void Update()
    {
        if (!_isSpawned) return;

        int minutes = Mathf.FloorToInt(RemainingTime / 60f);
        int seconds = Mathf.FloorToInt(RemainingTime % 60f);
        string timeStr = $"残り時間: {minutes:00}:{seconds:00}";

        if (tmpTimerText != null) tmpTimerText.text = timeStr;
        if (legacyTimerText != null) legacyTimerText.text = timeStr;

        if (dayAndQuotaText != null)
        {
            dayAndQuotaText.text = $"Day {SyncedDay}  |  目標スコア: {SyncedDelivered} / {SyncedQuota}  |  所持金: {SyncedTeamCredits}";
        }
    }

    public void AddTeamScore(int amount)
    {
        if (!HasStateAuthority || IsDayEnded) return;

        GameProgressData.AddDeliveredValue(amount);
        SyncedDelivered = GameProgressData.DeliveredAmount;
        SyncedTeamCredits = GameProgressData.TeamCredits;
        BroadcastProgressToAll();
    }

    public void EndDaySequence()
    {
        EndDaySequence(allPlayersWipedOut: false);
    }

    public void EndDaySequence(bool allPlayersWipedOut)
    {
        if (!HasStateAuthority || IsDayEnded) return;
        IsDayEnded = true;

        if (allPlayersWipedOut)
        {
            RPC_ShowWipeoutMessage();
        }

        NetworkPlayerSetup[] allPlayers = FindObjectsByType<NetworkPlayerSetup>(FindObjectsSortMode.None);
        int survivorCount = 0;
        Dictionary<int, List<string>> survivorHeldKeys = new Dictionary<int, List<string>>();

        foreach (var playerSetup in allPlayers)
        {
            NetworkObject playerNetObj = playerSetup.Object;
            if (playerNetObj == null || !playerNetObj.IsValid) continue;

            int playerId = playerNetObj.InputAuthority.PlayerId;
            PlayerHealth health = playerSetup.GetComponentInChildren<PlayerHealth>(true);
            NetworkPlayerHealth netHealth = playerSetup.GetComponentInChildren<NetworkPlayerHealth>(true);
            bool alreadyDeadOrDowned = (health != null && (health.IsDead || health.IsDowned || health.CurrentHealth <= 0)) ||
                                       (netHealth != null && (netHealth.SyncedIsDowned || netHealth.SyncedHealth <= 0));

            bool isInsideVehicle = ReturnVehicleZone.Instance != null && ReturnVehicleZone.Instance.IsPlayerInside(playerSetup);
            bool hasVisitedExtractionFloor = NetworkExtractionFloorTimer.Instance != null && NetworkExtractionFloorTimer.Instance.HasPlayerVisited(playerId);
            bool isExtracted = isInsideVehicle || hasVisitedExtractionFloor;

            if (!alreadyDeadOrDowned && isExtracted)
            {
                survivorCount++;
                List<string> keys = ExtractPlayerItemKeys(playerSetup);
                survivorHeldKeys[playerId] = keys;
                Debug.Log($"[StageGameManager] Player {playerId} 生還！持ち帰りアイテム: [{string.Join(", ", keys)}]");
            }
            else if (!alreadyDeadOrDowned)
            {
                RPC_KillLeftBehindPlayer(playerNetObj.Id);
            }
        }

        GameProgressData.UpdateHoldersAfterStage(survivorHeldKeys);

        string wipeoutReason = allPlayersWipedOut
            ? "全員が力尽きて全滅しました"
            : "誰も脱出できず全滅しました";

        StartCoroutine(TransitionAfterDayEndRoutine(survivorCount, wipeoutReason));
    }

    private List<string> ExtractPlayerItemKeys(NetworkPlayerSetup playerSetup)
    {
        List<string> keys = new List<string>();
        PlayerInventory inv = playerSetup.GetComponentInChildren<PlayerInventory>(true);
        if (inv == null) return keys;

        FieldInfo itemsField = typeof(PlayerInventory).GetField("items", BindingFlags.NonPublic | BindingFlags.Instance);
        if (itemsField != null)
        {
            PickupItem[] items = itemsField.GetValue(inv) as PickupItem[];
            if (items != null)
            {
                foreach (var item in items)
                {
                    if (item == null) continue;
                    if (item.gameObject.name == "BladeDedicatedSlotBlocker") continue;
                    if (item.GetComponentInParent<TreasureItem>() != null) continue;

                    keys.Add(IdentifyItemKey(item.gameObject));
                }
            }
        }
        return keys;
    }

    private string IdentifyItemKey(GameObject itemObj)
    {
        WeaponItem weapon = itemObj.GetComponentInParent<WeaponItem>();
        if (weapon == null)
        {
            weapon = itemObj.GetComponentInChildren<WeaponItem>(true);
        }

        if (weapon != null)
        {
            FieldInfo attackTypeField = typeof(WeaponItem).GetField("attackType", BindingFlags.NonPublic | BindingFlags.Instance);
            if (attackTypeField != null)
            {
                WeaponItem.AttackType type = (WeaponItem.AttackType)attackTypeField.GetValue(weapon);
                return type.ToString();
            }
            return "Bat";
        }

        return NormalizeItemKey(itemObj.name.Replace("(Clone)", "").Trim());
    }

    private string NormalizeItemKey(string rawKey)
    {
        if (rawKey.Equals("BatPickup", StringComparison.OrdinalIgnoreCase)) return "Bat";
        if (rawKey.Equals("SpearPickup", StringComparison.OrdinalIgnoreCase)) return "Spear";
        if (rawKey.Equals("WhipPickup", StringComparison.OrdinalIgnoreCase)) return "Whip";
        return rawKey;
    }

    private bool TryGetPrefabForKey(string key, out NetworkPrefabRef prefab)
    {
        string normalized = NormalizeItemKey(key);
        foreach (var entry in purchasableItemPrefabs)
        {
            if ((entry.itemKey == key || entry.itemKey == normalized) && entry.prefab.IsValid)
            {
                prefab = entry.prefab;
                return true;
            }
        }
        prefab = default;
        return false;
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_ShowWipeoutMessage()
    {
        if (statusMessageText != null)
        {
            statusMessageText.text = "全員が力尽きて全滅しました...";
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_GiveRestoredItemToOwner(NetworkId playerId, NetworkId itemId)
    {
        StartCoroutine(GiveRestoredItemRoutine(playerId, itemId));
    }

    private IEnumerator GiveRestoredItemRoutine(NetworkId playerId, NetworkId itemId)
    {
        float timeout = 3.0f;
        while (timeout > 0f)
        {
            if (Runner != null &&
                Runner.TryFindObject(playerId, out NetworkObject playerNetObj) &&
                Runner.TryFindObject(itemId, out NetworkObject itemNetObj))
            {
                if (!playerNetObj.HasInputAuthority) yield break;

                PlayerInventory inv = playerNetObj.GetComponentInChildren<PlayerInventory>(true);
                PickupItem pickup = itemNetObj.GetComponentInChildren<PickupItem>(true);
                if (inv != null && pickup != null)
                {
                    foreach (var b in itemNetObj.GetComponentsInChildren<UnityEngine.Behaviour>(true))
                    {
                        if (b != null && b.GetType().Name == "BatProximityPickup")
                        {
                            b.enabled = false;
                        }
                    }

                    inv.AddItem(pickup);
                    Debug.Log($"[StageGameManager] 持ち越しアイテム '{pickup.name}' をインベントリへ復元完了！");
                }
                yield break;
            }

            timeout -= Time.deltaTime;
            yield return null;
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_KillLeftBehindPlayer(NetworkId playerId)
    {
        if (Runner.TryFindObject(playerId, out NetworkObject playerNetObj))
        {
            PlayerHealth health = playerNetObj.GetComponentInChildren<PlayerHealth>(true);
            if (health != null && !health.IsDead && !health.IsDowned)
            {
                health.Kill();
            }

            if (playerNetObj.HasInputAuthority && statusMessageText != null)
            {
                statusMessageText.text = "時間切れ！脱出に間に合わなかったため死亡しました...";
            }
        }
    }

    private IEnumerator TransitionAfterDayEndRoutine(int survivorCount, string wipeoutReason)
    {
        yield return new WaitForSeconds(3.5f);

        if (NetworkManager.Instance == null) yield break;

        if (survivorCount <= 0)
        {
            GameProgressData.SetGameOverReason(wipeoutReason);
            BroadcastProgressToAll();
            yield return new WaitForSeconds(0.2f);
            NetworkManager.Instance.LoadSceneWithLoadingScreen(NetworkManager.GAMEOVER_SCENE_INDEX);
            yield break;
        }

        int nextDayQuota = GetQuotaForDay(GameProgressData.CurrentDay + 1);
        bool isCleared = GameProgressData.AdvanceDayAndCheckQuota(nextDayQuota);

        BroadcastProgressToAll();
        yield return new WaitForSeconds(0.2f);

        if (!isCleared)
        {
            NetworkManager.Instance.LoadSceneWithLoadingScreen(NetworkManager.GAMEOVER_SCENE_INDEX);
        }
        else
        {
            NetworkManager.Instance.LoadSceneWithLoadingScreen(clearNextSceneIndex);
        }
    }

    public void BroadcastProgressToAll()
    {
        RPC_SyncProgressData(
            GameProgressData.CurrentDay,
            GameProgressData.CurrentQuota,
            GameProgressData.DeliveredAmount,
            GameProgressData.LastDayEarned,
            GameProgressData.TeamCredits,
            GameProgressData.PreviousQuota,
            GameProgressData.PreviousDelivered,
            GameProgressData.LastEndReason,
            GameProgressData.SerializePurchasedItems(),
            GameProgressData.SerializeUpgrades()
        );
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_SyncProgressData(
        int day, int quota, int delivered, int lastEarned,
        int teamCredits, int prevQuota, int prevDelivered, string endReason,
        string purchasedItemsData, string upgradesData)
    {
        GameProgressData.ApplySyncedState(
            day, quota, delivered, lastEarned,
            teamCredits, prevQuota, prevDelivered, endReason
        );
        GameProgressData.DeserializePurchasedItems(purchasedItemsData);
        GameProgressData.DeserializeUpgrades(upgradesData);
    }
}