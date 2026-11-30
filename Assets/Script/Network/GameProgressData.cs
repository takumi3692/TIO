using System.Collections.Generic;
using UnityEngine;

public static class GameProgressData
{
    public class PurchasedItemRecord
    {
        public int uid;
        public string itemKey;
        public int holderPlayerId; // -1 = 未所持（指定場所にスポーン）、0以上 = 生還者が所持中
    }

    public class PlayerUpgradeState
    {
        public int healthLevel = 0;
        public int speedLevel = 0;
        public int damageLevel = 0;
    }

    public static int CurrentDay { get; private set; } = 1;
    public static int CurrentQuota { get; private set; } = 300;
    public static int DeliveredAmount { get; private set; } = 0;
    public static int LastDayEarned { get; private set; } = 0;
    public static int TeamCredits { get; private set; } = 0;

    public static int PreviousQuota { get; private set; } = 300;
    public static int PreviousDelivered { get; private set; } = 0;
    public static string LastEndReason { get; private set; } = "";

    // ショップで購入したアイテムの永続台帳（失われない）
    private static int _nextItemUid = 1;
    private static readonly List<PurchasedItemRecord> _purchasedItems = new List<PurchasedItemRecord>();

    // プレイヤーごとの肉体改造レベル（PlayerId -> 強化状態）
    private static readonly Dictionary<int, PlayerUpgradeState> _playerUpgrades = new Dictionary<int, PlayerUpgradeState>();

    public static IReadOnlyList<PurchasedItemRecord> PurchasedItems => _purchasedItems;

    public static void ResetNewGame(int initialQuota = 300)
    {
        CurrentDay = 1;
        CurrentQuota = initialQuota;
        DeliveredAmount = 0;
        LastDayEarned = 0;
        TeamCredits = 0;
        PreviousQuota = initialQuota;
        PreviousDelivered = 0;
        LastEndReason = "";
        _nextItemUid = 1;
        _purchasedItems.Clear();
        _playerUpgrades.Clear();
    }

    public static void BeginDay()
    {
        DeliveredAmount = 0;
        LastDayEarned = 0;
        LastEndReason = "";
    }

    public static void AddDeliveredValue(int amount)
    {
        DeliveredAmount += amount;
        LastDayEarned += amount;
        TeamCredits += amount;
    }

    public static bool SpendTeamCredits(int cost)
    {
        if (cost < 0 || TeamCredits < cost) return false;
        TeamCredits -= cost;
        return true;
    }

    /// <summary>
    /// ショップでアイテムを購入したときに台帳へ登録する（最初は未所持=-1扱い）
    /// </summary>
    public static void RegisterPurchasedItem(string itemKey)
    {
        _purchasedItems.Add(new PurchasedItemRecord
        {
            uid = _nextItemUid++,
            itemKey = itemKey,
            holderPlayerId = -1
        });
    }

    public static int GetPurchasedItemCount(string itemKey = null)
    {
        if (string.IsNullOrEmpty(itemKey)) return _purchasedItems.Count;

        int count = 0;
        foreach (var rec in _purchasedItems)
        {
            if (rec.itemKey == itemKey) count++;
        }
        return count;
    }

    /// <summary>
    /// ステージ終了時：生還者がインベントリに持っていた購入品だけを「所持中」に更新し、
    /// それ以外の購入品は「未所持(-1)」にして失われずに次のステージへ引き継ぐ
    /// </summary>
    public static void UpdateHoldersAfterStage(Dictionary<int, List<string>> survivorHeldKeys)
    {
        // 一旦すべて未所持（指定場所スポーン扱い）にリセット
        foreach (var rec in _purchasedItems)
        {
            rec.holderPlayerId = -1;
        }

        if (survivorHeldKeys == null) return;

        foreach (var kvp in survivorHeldKeys)
        {
            int playerId = kvp.Key;
            List<string> heldKeys = kvp.Value;
            if (heldKeys == null) continue;

            foreach (string key in heldKeys)
            {
                // 台帳の中でまだ持ち主が割り当てられていない同種アイテムを探して紐付ける
                for (int i = 0; i < _purchasedItems.Count; i++)
                {
                    if (_purchasedItems[i].holderPlayerId == -1 && _purchasedItems[i].itemKey == key)
                    {
                        _purchasedItems[i].holderPlayerId = playerId;
                        break;
                    }
                }
            }
        }
    }

    public static PlayerUpgradeState GetPlayerUpgrades(int playerId)
    {
        if (!_playerUpgrades.TryGetValue(playerId, out PlayerUpgradeState state))
        {
            state = new PlayerUpgradeState();
            _playerUpgrades[playerId] = state;
        }
        return state;
    }

    public static void SetPlayerUpgradeLevel(int playerId, int healthLv, int speedLv, int damageLv)
    {
        PlayerUpgradeState state = GetPlayerUpgrades(playerId);
        state.healthLevel = healthLv;
        state.speedLevel = speedLv;
        state.damageLevel = damageLv;
    }

    public static void ApplySyncedState(
        int day, int quota, int delivered, int lastEarned,
        int teamCredits, int prevQuota, int prevDelivered, string endReason)
    {
        CurrentDay = day;
        CurrentQuota = quota;
        DeliveredAmount = delivered;
        LastDayEarned = lastEarned;
        TeamCredits = teamCredits;
        PreviousQuota = prevQuota;
        PreviousDelivered = prevDelivered;
        LastEndReason = endReason;
    }

    public static void SetGameOverReason(string reason)
    {
        LastEndReason = reason;
    }

    public static bool AdvanceDayAndCheckQuota(int nextDayQuota)
    {
        PreviousQuota = CurrentQuota;
        PreviousDelivered = DeliveredAmount;

        if (DeliveredAmount < CurrentQuota)
        {
            LastEndReason = $"目標スコアに届きませんでした ({DeliveredAmount} / {CurrentQuota})";
            return false;
        }

        DeliveredAmount = 0;
        CurrentDay++;
        CurrentQuota = nextDayQuota;
        return true;
    }

    // 通信用のシリアライズ文字列生成・復元
    public static string SerializePurchasedItems()
    {
        List<string> entries = new List<string>();
        foreach (var rec in _purchasedItems)
        {
            entries.Add($"{rec.uid}:{rec.itemKey}:{rec.holderPlayerId}");
        }
        return string.Join("|", entries);
    }

    public static void DeserializePurchasedItems(string data)
    {
        _purchasedItems.Clear();
        _nextItemUid = 1;
        if (string.IsNullOrEmpty(data)) return;

        string[] entries = data.Split('|');
        foreach (string e in entries)
        {
            string[] parts = e.Split(':');
            if (parts.Length == 3 &&
                int.TryParse(parts[0], out int uid) &&
                int.TryParse(parts[2], out int holderId))
            {
                _purchasedItems.Add(new PurchasedItemRecord
                {
                    uid = uid,
                    itemKey = parts[1],
                    holderPlayerId = holderId
                });
                if (uid >= _nextItemUid) _nextItemUid = uid + 1;
            }
        }
    }

    public static string SerializeUpgrades()
    {
        List<string> entries = new List<string>();
        foreach (var kvp in _playerUpgrades)
        {
            entries.Add($"{kvp.Key}:{kvp.Value.healthLevel},{kvp.Value.speedLevel},{kvp.Value.damageLevel}");
        }
        return string.Join("|", entries);
    }

    public static void DeserializeUpgrades(string data)
    {
        _playerUpgrades.Clear();
        if (string.IsNullOrEmpty(data)) return;

        string[] entries = data.Split('|');
        foreach (string e in entries)
        {
            string[] parts = e.Split(':');
            if (parts.Length == 2 && int.TryParse(parts[0], out int playerId))
            {
                string[] levels = parts[1].Split(',');
                if (levels.Length == 3 &&
                    int.TryParse(levels[0], out int h) &&
                    int.TryParse(levels[1], out int s) &&
                    int.TryParse(levels[2], out int d))
                {
                    SetPlayerUpgradeLevel(playerId, h, s, d);
                }
            }
        }
    }
}