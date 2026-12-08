using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(NetworkObject))]
public class ShopManager : NetworkBehaviour
{
    [System.Serializable]
    public class ShopWeaponEntry
    {
        public string displayName = "バット"; // UIに表示する名前
        public string itemKey = "Bat";        // StageGameManagerと一致させるキー（Bat / Spear / Whip）
        public int price = 150;
        public TMP_Text ownedCountText;
        public Button buyButton;
    }

    public static ShopManager Instance { get; private set; }

    [Header("共通UI表示")]
    [SerializeField] private TMP_Text creditsText;
    [SerializeField] private TMP_Text feedbackText;

    [Header("闇商人（武器・アイテム購入リスト）")]
    [SerializeField]
    private List<ShopWeaponEntry> weaponEntries = new List<ShopWeaponEntry>()
    {
        new ShopWeaponEntry { displayName = "バット", itemKey = "Bat", price = 150 },
        new ShopWeaponEntry { displayName = "槍", itemKey = "Spear", price = 200 },
        new ShopWeaponEntry { displayName = "鞭", itemKey = "Whip", price = 250 }
    };

    [Header("医者（能力改造）価格設定")]
    [SerializeField] private int bladeUpgradePrice = 200;
    [SerializeField] private int slotUpgradePrice = 200;

    [Header("医者（能力改造）UI")]
    [SerializeField] private TMP_Text bladeUpgradeText;
    [SerializeField] private Button buyBladeUpgradeButton;
    [SerializeField] private TMP_Text slotUpgradeText;
    [SerializeField] private Button buySlotUpgradeButton;

    [Networked] private int SyncedCredits { get; set; }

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
            RPC_SyncShopDataToAll(
                SyncedCredits,
                GameProgressData.SerializePurchasedItems(),
                GameProgressData.SerializeUpgrades()
            );
        }

        if (weaponEntries != null)
        {
            foreach (var entry in weaponEntries)
            {
                if (entry == null || entry.buyButton == null) continue;

                string key = entry.itemKey;
                int cost = entry.price;
                string labelName = string.IsNullOrEmpty(entry.displayName) ? entry.itemKey : entry.displayName;

                entry.buyButton.onClick.RemoveAllListeners();
                entry.buyButton.onClick.AddListener(() => OnClickBuyItem(key, cost, labelName));
            }
        }

        if (buyBladeUpgradeButton != null)
        {
            buyBladeUpgradeButton.onClick.RemoveAllListeners();
            buyBladeUpgradeButton.onClick.AddListener(() => OnClickBuyUpgrade(0));
        }

        if (buySlotUpgradeButton != null)
        {
            buySlotUpgradeButton.onClick.RemoveAllListeners();
            buySlotUpgradeButton.onClick.AddListener(() => OnClickBuyUpgrade(1));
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

        if (creditsText != null)
        {
            creditsText.text = $"チーム所持金: {credits}";
        }

        if (weaponEntries != null)
        {
            foreach (var entry in weaponEntries)
            {
                if (entry == null) continue;

                int ownedCount = GameProgressData.GetPurchasedItemCount(entry.itemKey);
                string labelName = string.IsNullOrEmpty(entry.displayName) ? entry.itemKey : entry.displayName;

                if (entry.ownedCountText != null)
                {
                    entry.ownedCountText.text = $"{labelName} ({entry.price}) | 購入済: {ownedCount}本（次ステージ配置）";
                }

                if (entry.buyButton != null)
                {
                    entry.buyButton.interactable = credits >= entry.price;
                }
            }
        }

        if (Runner != null)
        {
            int localId = Runner.LocalPlayer.PlayerId;
            var upg = GameProgressData.GetPlayerUpgrades(localId);

            UpdateUpgradeRow(
                bladeUpgradeText,
                buyBladeUpgradeButton,
                "ブレード改造(腕ブレード化)",
                upg.hasBladeUpgrade,
                bladeUpgradePrice,
                credits
            );

            UpdateUpgradeRow(
                slotUpgradeText,
                buySlotUpgradeButton,
                "スロット改造(所持枠+1)",
                upg.hasSlotUpgrade,
                slotUpgradePrice,
                credits
            );
        }
    }

    private void UpdateUpgradeRow(TMP_Text label, Button btn, string title, bool isOwned, int price, int credits)
    {
        if (label != null)
        {
            label.text = isOwned
                ? $"{title} [改造済]"
                : $"{title} - {price}";
        }

        if (btn != null)
        {
            btn.interactable = !isOwned && credits >= price;
        }
    }

    public void OnClickBuyItem(string itemKey, int price)
    {
        OnClickBuyItem(itemKey, price, itemKey);
    }

    public void OnClickBuyItem(string itemKey, int price, string displayName)
    {
        if (!_isSpawned || Runner == null) return;
        RPC_RequestBuyItem(itemKey, price, displayName);
    }

    // 0 = ブレード改造, 1 = スロット改造
    public void OnClickBuyUpgrade(int upgradeType)
    {
        if (!_isSpawned || Runner == null) return;
        RPC_RequestBuyUpgrade(Runner.LocalPlayer.PlayerId, upgradeType);
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestBuyItem(string itemKey, int price, string displayName, RpcInfo info = default)
    {
        if (!HasStateAuthority) return;

        if (!GameProgressData.SpendTeamCredits(price))
        {
            RPC_NotifyFeedback(info.Source, "所持金が不足しています！");
            return;
        }

        GameProgressData.RegisterPurchasedItem(itemKey);
        SyncedCredits = GameProgressData.TeamCredits;

        RPC_SyncShopDataToAll(
            SyncedCredits,
            GameProgressData.SerializePurchasedItems(),
            GameProgressData.SerializeUpgrades()
        );
        RPC_NotifyFeedback(info.Source, $"{displayName} を購入しました！（次のステージで配置されます）");
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestBuyUpgrade(int targetPlayerId, int upgradeType, RpcInfo info = default)
    {
        if (!HasStateAuthority) return;

        var upg = GameProgressData.GetPlayerUpgrades(targetPlayerId);
        bool alreadyOwned = (upgradeType == 0) ? upg.hasBladeUpgrade : upg.hasSlotUpgrade;

        if (alreadyOwned)
        {
            RPC_NotifyFeedback(info.Source, "すでに改造済みです！");
            return;
        }

        int cost = (upgradeType == 0) ? bladeUpgradePrice : slotUpgradePrice;

        if (!GameProgressData.SpendTeamCredits(cost))
        {
            RPC_NotifyFeedback(info.Source, "所持金が不足しています！");
            return;
        }

        if (upgradeType == 0) upg.hasBladeUpgrade = true;
        else upg.hasSlotUpgrade = true;

        SyncedCredits = GameProgressData.TeamCredits;

        RPC_SyncShopDataToAll(
            SyncedCredits,
            GameProgressData.SerializePurchasedItems(),
            GameProgressData.SerializeUpgrades()
        );
        RPC_NotifyFeedback(info.Source, "改造が完了しました！");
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