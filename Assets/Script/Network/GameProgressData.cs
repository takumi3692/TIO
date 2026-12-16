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
        public bool hasBladeUpgrade = false; // 腕ブレード改造
        public bool hasSlotUpgrade = false;  // スロット+1枠拡張改造

        // 0: 通常, 1: ブレード改造のみ, 2: スロット改造のみ, 3: 両方改造
        public int GetVisualPatternIndex()
        {
            if (hasBladeUpgrade && hasSlotUpgrade) return 3;
            if (hasBladeUpgrade) return 1;
            if (hasSlotUpgrade) return 2;
            return 0;
        }
    }

    public static int CurrentDay { get; private set; } = 1;
    public static int CurrentQuota { get; private set; } = 300;
    public static int DeliveredAmount { get; private set; } = 0;
    public static int LastDayEarned { get; private set; } = 0;
    public static int TeamCredits { get; private set; } = 0;

    public static int PreviousQuota { get; private set; } = 300;
    public static int PreviousDelivered { get; private set; } = 0;
    public static string LastEndReason { get; private set; } = "";

    private static int _nextItemUid = 1;
    private static readonly List<PurchasedItemRecord> _purchasedItems = new List<PurchasedItemRecord>();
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

    public static void UpdateHoldersAfterStage(Dictionary<int, List<string>> survivorHeldKeys)
    {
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

    public static void SetPlayerUpgrades(int playerId, bool hasBlade, bool hasSlot)
    {
        PlayerUpgradeState state = GetPlayerUpgrades(playerId);
        state.hasBladeUpgrade = hasBlade;
        state.hasSlotUpgrade = hasSlot;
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
            int b = kvp.Value.hasBladeUpgrade ? 1 : 0;
            int s = kvp.Value.hasSlotUpgrade ? 1 : 0;
            entries.Add($"{kvp.Key}:{b},{s}");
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
                string[] flags = parts[1].Split(',');
                if (flags.Length >= 2 &&
                    int.TryParse(flags[0], out int b) &&
                    int.TryParse(flags[1], out int s))
                {
                    SetPlayerUpgrades(playerId, b == 1, s == 1);
                }
            }
        }
    }
}