using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(NetworkObject))]
public class ShopManager : NetworkBehaviour
{
    public static ShopManager Instance { get; private set; }

    [Header("共通UI表示")]
    [SerializeField] private TMP_Text creditsText;
    [SerializeField] private TMP_Text feedbackText;

    [Header("闇商人（武器・アイテム購入）UI")]
    [SerializeField] private string weaponItemKey = "Bat";
    [SerializeField] private int weaponPrice = 150;
    [SerializeField] private TMP_Text weaponOwnedCountText;
    [SerializeField] private Button buyWeaponButton;

    [Header("医者（肉体改造）価格設定")]
    [SerializeField] private int healthUpgradeBasePrice = 100;
    [SerializeField] private int speedUpgradeBasePrice = 100;
    [SerializeField] private int damageUpgradeBasePrice = 150;
    [SerializeField] private int priceIncreasePerLevel = 50;
    [SerializeField] private int maxUpgradeLevel = 5;

    [Header("医者（肉体改造）UI")]
    [SerializeField] private TMP_Text healthUpgradeText;
    [SerializeField] private Button buyHealthUpgradeButton;
    [SerializeField] private TMP_Text speedUpgradeText;
    [SerializeField] private Button buySpeedUpgradeButton;
    [SerializeField] private TMP_Text damageUpgradeText;
    [SerializeField] private Button buyDamageUpgradeButton;

    [Networked] private int SyncedCredits { get; set; }
    [Networked] private int SyncedPurchasedBatCount { get; set; }

    private bool _isSpawned = false;

    private void Awake()
    {
        Instance = this;
    }

    public override void Spawned()
    {
        _isSpawned = true;

        if (HasStateAuthority)
        {
            SyncedCredits = GameProgressData.TeamCredits;
            SyncedPurchasedBatCount = GameProgressData.GetPurchasedItemCount(weaponItemKey);
        }

        if (buyWeaponButton != null)
        {
            buyWeaponButton.onClick.RemoveAllListeners();
            buyWeaponButton.onClick.AddListener(() => OnClickBuyItem(weaponItemKey, weaponPrice));
        }

        if (buyHealthUpgradeButton != null)
        {
            buyHealthUpgradeButton.onClick.RemoveAllListeners();
            buyHealthUpgradeButton.onClick.AddListener(() => OnClickBuyUpgrade(0));
        }

        if (buySpeedUpgradeButton != null)
        {
            buySpeedUpgradeButton.onClick.RemoveAllListeners();
            buySpeedUpgradeButton.onClick.AddListener(() => OnClickBuyUpgrade(1));
        }

        if (buyDamageUpgradeButton != null)
        {
            buyDamageUpgradeButton.onClick.RemoveAllListeners();
            buyDamageUpgradeButton.onClick.AddListener(() => OnClickBuyUpgrade(2));
        }

        RefreshAllUI();
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
    }

    private void Update()
    {
        if (!_isSpawned) return;
        RefreshAllUI();
    }

    public void RefreshAllUI()
    {
        int credits = _isSpawned ? SyncedCredits : GameProgressData.TeamCredits;
        int batCount = _isSpawned ? SyncedPurchasedBatCount : GameProgressData.GetPurchasedItemCount(weaponItemKey);

        if (creditsText != null)
        {
            creditsText.text = $"チーム所持金: {credits}";
        }

        if (weaponOwnedCountText != null)
        {
            weaponOwnedCountText.text = $"バット ({weaponPrice}) | 購入済: {batCount}本（次ステージ配置）";
        }

        if (buyWeaponButton != null)
        {
            buyWeaponButton.interactable = credits >= weaponPrice;
        }

        if (Runner != null)
        {
            int localId = Runner.LocalPlayer.PlayerId;
            var upg = GameProgressData.GetPlayerUpgrades(localId);

            UpdateUpgradeRow(healthUpgradeText, buyHealthUpgradeButton, "耐久改造(HP+25)", upg.healthLevel, healthUpgradeBasePrice, credits);
            UpdateUpgradeRow(speedUpgradeText, buySpeedUpgradeButton, "脚力改造(速度+15%)", upg.speedLevel, speedUpgradeBasePrice, credits);
            UpdateUpgradeRow(damageUpgradeText, buyDamageUpgradeButton, "筋力改造(攻撃+10)", upg.damageLevel, damageUpgradeBasePrice, credits);
        }
    }

    private void UpdateUpgradeRow(TMP_Text label, Button btn, string title, int currentLv, int basePrice, int credits)
    {
        bool isMax = currentLv >= maxUpgradeLevel;
        int cost = basePrice + currentLv * priceIncreasePerLevel;

        if (label != null)
        {
            label.text = isMax
                ? $"{title} [Lv.MAX]"
                : $"{title} [Lv.{currentLv}] - {cost}";
        }

        if (btn != null)
        {
            btn.interactable = !isMax && credits >= cost;
        }
    }

    // 闇商人：アイテム購入ボタンから呼ぶ（汎用メソッドなのでアイテムを増やす時もそのまま使える）
    public void OnClickBuyItem(string itemKey, int price)
    {
        if (!_isSpawned || Runner == null) return;
        RPC_RequestBuyItem(itemKey, price);
    }

    // 医者：肉体改造ボタンから呼ぶ（0=HP, 1=速度, 2=攻撃力）
    public void OnClickBuyUpgrade(int upgradeType)
    {
        if (!_isSpawned || Runner == null) return;
        RPC_RequestBuyUpgrade(Runner.LocalPlayer.PlayerId, upgradeType);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestBuyItem(string itemKey, int price, RpcInfo info = default)
    {
        if (!HasStateAuthority) return;

        if (!GameProgressData.SpendTeamCredits(price))
        {
            RPC_NotifyFeedback(info.Source, "所持金が不足しています！");
            return;
        }

        GameProgressData.RegisterPurchasedItem(itemKey);
        SyncedCredits = GameProgressData.TeamCredits;
        SyncedPurchasedBatCount = GameProgressData.GetPurchasedItemCount(weaponItemKey);

        RPC_SyncShopDataToAll(
            SyncedCredits,
            GameProgressData.SerializePurchasedItems(),
            GameProgressData.SerializeUpgrades()
        );
        RPC_NotifyFeedback(info.Source, $"{itemKey} を購入しました！（次のステージで配置されます）");
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestBuyUpgrade(int targetPlayerId, int upgradeType, RpcInfo info = default)
    {
        if (!HasStateAuthority) return;

        var upg = GameProgressData.GetPlayerUpgrades(targetPlayerId);
        int currentLv = upgradeType == 0 ? upg.healthLevel : (upgradeType == 1 ? upg.speedLevel : upg.damageLevel);

        if (currentLv >= maxUpgradeLevel)
        {
            RPC_NotifyFeedback(info.Source, "すでに最大レベルです！");
            return;
        }

        int basePrice = upgradeType == 0 ? healthUpgradeBasePrice : (upgradeType == 1 ? speedUpgradeBasePrice : damageUpgradeBasePrice);
        int cost = basePrice + currentLv * priceIncreasePerLevel;

        if (!GameProgressData.SpendTeamCredits(cost))
        {
            RPC_NotifyFeedback(info.Source, "所持金が不足しています！");
            return;
        }

        if (upgradeType == 0) upg.healthLevel++;
        else if (upgradeType == 1) upg.speedLevel++;
        else upg.damageLevel++;

        SyncedCredits = GameProgressData.TeamCredits;

        RPC_SyncShopDataToAll(
            SyncedCredits,
            GameProgressData.SerializePurchasedItems(),
            GameProgressData.SerializeUpgrades()
        );
        RPC_NotifyFeedback(info.Source, "肉体改造が完了しました！");
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_SyncShopDataToAll(int credits, string purchasedData, string upgradesData)
    {
        GameProgressData.ApplySyncedState(
            GameProgressData.CurrentDay,
            GameProgressData.CurrentQuota,
            GameProgressData.DeliveredAmount,
            GameProgressData.LastDayEarned,
            credits,
            GameProgressData.PreviousQuota,
            GameProgressData.PreviousDelivered,
            GameProgressData.LastEndReason
        );
        GameProgressData.DeserializePurchasedItems(purchasedData);
        GameProgressData.DeserializeUpgrades(upgradesData);
        RefreshAllUI();
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_NotifyFeedback([RpcTarget] PlayerRef target, string message)
    {
        if (feedbackText != null)
        {
            feedbackText.text = message;
        }
    }
}