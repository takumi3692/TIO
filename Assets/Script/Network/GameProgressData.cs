using System.Collections.Generic;
using UnityEngine;

public static class GameProgressData
{
    public static int CurrentDay { get; private set; } = 1;
    public static int CurrentQuota { get; private set; } = 300;
    public static int DeliveredAmount { get; private set; } = 0;
    public static int LastDayEarned { get; private set; } = 0;

    // チーム共有の所持金（ショップでの購入に使用可能）
    public static int TeamCredits { get; private set; } = 0;

    // リザルト・ゲームオーバー表示用
    public static int PreviousQuota { get; private set; } = 300;
    public static int PreviousDelivered { get; private set; } = 0;
    public static string LastEndReason { get; private set; } = "";

    // 生還したプレイヤーの持ち越しアイテム（PlayerId -> アイテムキー一覧）
    private static readonly Dictionary<int, List<string>> _savedInventories = new Dictionary<int, List<string>>();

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
        _savedInventories.Clear();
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

    public static void SetPlayerSavedItems(int playerId, List<string> itemKeys)
    {
        _savedInventories[playerId] = new List<string>(itemKeys);
    }

    public static void ClearPlayerSavedItems(int playerId)
    {
        _savedInventories.Remove(playerId);
    }

    public static List<string> ConsumePlayerSavedItems(int playerId)
    {
        if (_savedInventories.TryGetValue(playerId, out List<string> items))
        {
            _savedInventories.Remove(playerId);
            return items;
        }
        return new List<string>();
    }

    /// <summary>
    /// ホストから全クライアントへ進行データを同期する
    /// </summary>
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

    /// <summary>
    /// 1日終了時の目標達成チェック。達成なら次の日へ進み true、未達ならゲームオーバーで false を返す
    /// </summary>
    public static bool AdvanceDayAndCheckQuota(int nextDayQuota)
    {
        PreviousQuota = CurrentQuota;
        PreviousDelivered = DeliveredAmount;

        if (DeliveredAmount < CurrentQuota)
        {
            LastEndReason = $"目標スコアに届きませんでした ({DeliveredAmount} / {CurrentQuota})";
            return false;
        }

        // 目標達成 -> 次の日へ進む（本日の納品カウントはリセットし、TeamCreditsはショップ用に保持）
        DeliveredAmount = 0;
        CurrentDay++;
        CurrentQuota = nextDayQuota;
        return true;
    }
}