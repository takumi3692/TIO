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
        public string itemKey;          // 例: "Scrap", "Bat"
        public NetworkPrefabRef prefab; // 対応するプレハブ
    }

    public static StageGameManager Instance { get; private set; }

    [Header("ゲームルール設定（1日ごとの目標判定）")]
    [SerializeField] private float dayTimeLimit = 180f;
    [SerializeField] private int initialQuota = 300;           // 1日目の目標スコア
    [SerializeField] private int quotaIncrease = 200;          // 2日目以降の基本増加量
    [Tooltip("日ごとに個別の目標スコアを指定したい場合はここに登録（空欄なら自動計算）")]
    [SerializeField] private List<int> customDailyQuotas = new List<int>();

    [Header("クリア後の遷移先シーン番号（3=4,Base(ショップ) / 5=6,Result）")]
    [SerializeField] private int clearNextSceneIndex = NetworkManager.BASE_SCENE_INDEX;

    [Header("翌日へ持ち越すアイテムのプレハブ登録")]
    [SerializeField] private List<RestorableItemEntry> restorableItems = new List<RestorableItemEntry>();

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
    private readonly HashSet<int> _restoredPlayerIds = new HashSet<int>();

    private void Awake()
    {
        Instance = this;
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _restoredPlayerIds.Clear();

        if (HasStateAuthority)
        {
            int day1Quota = GetQuotaForDay(1);

            if (GameProgressData.CurrentDay == 1 && GameProgressData.TeamCredits == 0 && GameProgressData.DeliveredAmount == 0)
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

        RestoreSurvivingPlayersItemsIfNeeded();

        RemainingTime -= Runner.DeltaTime;

        if (RemainingTime <= 0f)
        {
            RemainingTime = 0f;
            EndDaySequence();
        }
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
            dayAndQuotaText.text = $"Day {SyncedDay}  |  目標スコア: {SyncedDelivered} / {SyncedQuota}";
        }
    }

    /// <summary>
    /// チーム共通の納品スコアと所持金に加算する（ホスト専用）
    /// </summary>
    public void AddTeamScore(int amount)
    {
        if (!HasStateAuthority || IsDayEnded) return;

        GameProgressData.AddDeliveredValue(amount);
        SyncedDelivered = GameProgressData.DeliveredAmount;
        SyncedTeamCredits = GameProgressData.TeamCredits;
        BroadcastProgressToAll();
    }

    /// <summary>
    /// 制限時間0になった瞬間の処理：
    /// ・乗車エリア内の人：生還＆持っているアイテムをそのまま保持
    /// ・乗車エリア外の人：死亡＆持っているアイテムをロスト
    /// </summary>
    public void EndDaySequence()
    {
        if (!HasStateAuthority || IsDayEnded) return;
        IsDayEnded = true;

        NetworkPlayerSetup[] allPlayers = FindObjectsByType<NetworkPlayerSetup>(FindObjectsSortMode.None);
        int survivorCount = 0;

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
                List<string> heldKeys = ExtractPlayerItemKeys(playerSetup);
                GameProgressData.SetPlayerSavedItems(playerId, heldKeys);
            }
            else
            {
                GameProgressData.ClearPlayerSavedItems(playerId);
                DestroyPlayerHeldItems(playerSetup);

                if (!alreadyDeadOrDowned)
                {
                    RPC_KillLeftBehindPlayer(playerNetObj.Id);
                }
            }
        }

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
        TreasureItem treasure = itemObj.GetComponentInParent<TreasureItem>();
        if (treasure != null) return treasure.ItemKey;

        WeaponItem weapon = itemObj.GetComponentInParent<WeaponItem>();
        if (weapon != null) return "Bat";

        return itemObj.name.Replace("(Clone)", "").Trim();
    }

    private void DestroyPlayerHeldItems(NetworkPlayerSetup playerSetup)
    {
        NetworkPickupItem[] heldNetItems = playerSetup.GetComponentsInChildren<NetworkPickupItem>(true);
        foreach (var netItem in heldNetItems)
        {
            if (netItem != null && netItem.Object != null && netItem.Object.IsValid)
            {
                netItem.Object.Runner.Despawn(netItem.Object);
            }
        }
    }

    private void RestoreSurvivingPlayersItemsIfNeeded()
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
                statusMessageText.text = "時間切れ！帰りの車に乗り遅れたため死亡し、アイテムをロストしました...";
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
            // 目標スコア未達 -> 即ゲームオーバー
            NetworkManager.Instance.LoadSceneWithLoadingScreen(NetworkManager.GAMEOVER_SCENE_INDEX);
        }
        else
        {
            // 目標スコア達成 -> ショップ（4,Base）またはリザルト（6,Result）へ遷移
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
            GameProgressData.LastEndReason
        );
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_SyncProgressData(
        int day, int quota, int delivered, int lastEarned,
        int teamCredits, int prevQuota, int prevDelivered, string endReason)
    {
        GameProgressData.ApplySyncedState(
            day, quota, delivered, lastEarned,
            teamCredits, prevQuota, prevDelivered, endReason
        );
    }
}