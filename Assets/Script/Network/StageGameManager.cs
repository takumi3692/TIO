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
        public string itemKey;          // 例: "Bat"
        public NetworkPrefabRef prefab; // 対応するプレハブ（例: BatPickup）
    }

    public static StageGameManager Instance { get; private set; }

    [Header("ゲームルール設定（1日ごとの目標判定）")]
    [SerializeField] private float dayTimeLimit = 180f;
    [SerializeField] private int initialQuota = 300;
    [SerializeField] private int quotaIncrease = 200;
    [SerializeField] private List<int> customDailyQuotas = new List<int>();

    [Header("クリア後の遷移先シーン番号（3=4,Base(ショップ) / 5=6,Result）")]
    [SerializeField] private int clearNextSceneIndex = NetworkManager.BASE_SCENE_INDEX;

    [Header("購入済みアイテムのプレハブ登録")]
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

        // ステージ開始時（プレイヤー全員のスポーン完了後）に1回だけ購入済みアイテムを復元・配置する
        if (!_hasSpawnedPurchasedItems)
        {
            TrySpawnAndRestorePurchasedItems();
        }

        RemainingTime -= Runner.DeltaTime;

        if (RemainingTime <= 0f)
        {
            RemainingTime = 0f;
            EndDaySequence();
        }
    }

    private void TrySpawnAndRestorePurchasedItems()
    {
        NetworkPlayerSetup[] allPlayers = FindObjectsByType<NetworkPlayerSetup>(FindObjectsSortMode.None);
        int activeCount = 0;
        foreach (var _ in Runner.ActivePlayers) activeCount++;

        // 全プレイヤーのスポーンが揃うまで待機
        if (allPlayers.Length < activeCount) return;

        _hasSpawnedPurchasedItems = true;

        var records = GameProgressData.PurchasedItems;
        if (records == null || records.Count == 0) return;

        Dictionary<int, NetworkPlayerSetup> playerMap = new Dictionary<int, NetworkPlayerSetup>();
        foreach (var p in allPlayers)
        {
            if (p.Object != null && p.Object.IsValid)
            {
                playerMap[p.Object.InputAuthority.PlayerId] = p;
            }
        }

        int unheldSpawnIndex = 0;

        foreach (var rec in records)
        {
            if (!TryGetPrefabForKey(rec.itemKey, out NetworkPrefabRef prefab)) continue;

            // 1. 前の日に生還者が持っていたアイテム -> そのプレイヤーのインベントリへ直接復元
            if (rec.holderPlayerId >= 0 && playerMap.TryGetValue(rec.holderPlayerId, out NetworkPlayerSetup ownerSetup))
            {
                NetworkObject spawnedItem = Runner.Spawn(prefab, ownerSetup.transform.position + Vector3.up * 50f, Quaternion.identity);
                if (spawnedItem != null)
                {
                    RPC_GiveRestoredItemToOwner(ownerSetup.Object.Id, spawnedItem.Id);
                }
            }
            // 2. 所持されていなかったアイテム（新規購入品・落とした品・死亡者所持品） -> 指定の場所にスポーン
            else
            {
                (Vector3 pos, Quaternion rot) = GetPurchasedItemSpawnTransform(unheldSpawnIndex);
                unheldSpawnIndex++;
                Runner.Spawn(prefab, pos, rot);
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
                // 同じポイントに複数重なる場合は少し横にずらす
                int stackOffset = index / purchasedItemSpawnPoints.Length;
                Vector3 pos = pt.position + pt.right * (stackOffset * 0.6f);
                return (pos, pt.rotation);
            }
        }

        // 未設定時のフォールバック：帰還車エリアまたはスタート地点付近に出す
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
        if (!HasStateAuthority || IsDayEnded) return;
        IsDayEnded = true;

        NetworkPlayerSetup[] allPlayers = FindObjectsByType<NetworkPlayerSetup>(FindObjectsSortMode.None);
        int survivorCount = 0;
        Dictionary<int, List<string>> survivorHeldKeys = new Dictionary<int, List<string>>();

        foreach (var playerSetup in allPlayers)
        {
            NetworkObject playerNetObj = playerSetup.Object;
            if (playerNetObj == null || !playerNetObj.IsValid) continue;

            int playerId = playerNetObj.InputAuthority.PlayerId;
            PlayerHealth health = playerSetup.GetComponentInChildren<PlayerHealth>(true);
            bool alreadyDeadOrDowned = (health != null && (health.IsDead || health.IsDowned));
            bool isInsideVehicle = ReturnVehicleZone.Instance != null && ReturnVehicleZone.Instance.IsPlayerInside(playerSetup);

            if (!alreadyDeadOrDowned && isInsideVehicle)
            {
                survivorCount++;
                survivorHeldKeys[playerId] = ExtractPlayerItemKeys(playerSetup);
            }
            else if (!alreadyDeadOrDowned)
            {
                RPC_KillLeftBehindPlayer(playerNetObj.Id);
            }
        }

        // 購入済み台帳を更新（生還者が持っていた購入品は所持継続、それ以外の購入品も未所持扱いで引き継ぎ）
        GameProgressData.UpdateHoldersAfterStage(survivorHeldKeys);

        StartCoroutine(TransitionAfterDayEndRoutine(survivorCount));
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
                    keys.Add(IdentifyItemKey(item.gameObject));
                }
            }
        }
        return keys;
    }

    private string IdentifyItemKey(GameObject itemObj)
    {
        WeaponItem weapon = itemObj.GetComponentInParent<WeaponItem>();
        if (weapon != null)
        {
            FieldInfo attackTypeField = typeof(WeaponItem).GetField("attackType", BindingFlags.NonPublic | BindingFlags.Instance);
            if (attackTypeField != null)
            {
                WeaponItem.AttackType type = (WeaponItem.AttackType)attackTypeField.GetValue(weapon);
                return type.ToString(); // "Bat", "Spear", "Whip" を自動で返す
            }
            return "Bat";
        }

        return itemObj.name.Replace("(Clone)", "").Trim();
    }

    private bool TryGetPrefabForKey(string key, out NetworkPrefabRef prefab)
    {
        foreach (var entry in purchasableItemPrefabs)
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
    private void RPC_KillLeftBehindPlayer(NetworkId playerId)
    {
        if (Runner.TryFindObject(playerId, out NetworkObject playerNetObj))
        {
            PlayerHealth health = playerNetObj.GetComponentInChildren<PlayerHealth>(true);
            if (health != null && !health.IsDead)
            {
                health.Kill();
            }

            if (playerNetObj.HasInputAuthority && statusMessageText != null)
            {
                statusMessageText.text = "時間切れ！帰りの車に乗り遅れたため死亡しました...";
            }
        }
    }

    private IEnumerator TransitionAfterDayEndRoutine(int survivorCount)
    {
        yield return new WaitForSeconds(3.5f);

        if (NetworkManager.Instance == null) yield break;

        if (survivorCount <= 0)
        {
            GameProgressData.SetGameOverReason("帰りの車に誰も乗れず全滅しました");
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