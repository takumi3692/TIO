using System.Collections.Generic;
using System.Reflection;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

[DefaultExecutionOrder(-100)]
public class NetworkPlayerUpgrades : NetworkBehaviour
{
    [Header("現在プレイヤー内に配置されている初期見た目オブジェクト")]
    [SerializeField] private GameObject currentVisualObject;

    [Header("改造段階に応じたプレイヤープレハブ（丸ごと指定OK）")]
    [SerializeField] private GameObject normalVisualPrefab;       // 0: 通常 (Player)
    [SerializeField] private GameObject bladeVisualPrefab;        // 1: ブレード改造のみ (Player Bl...)
    [SerializeField] private GameObject slotVisualPrefab;         // 2: スロット改造のみ (Player Le...)
    [SerializeField] private GameObject bothVisualPrefab;         // 3: 両方改造 (Player Bl...)

    [Header("スロット数設定（通常時 / 改造後）")]
    [SerializeField] private int defaultMaxSlots = 5;
    [SerializeField] private int upgradedMaxSlots = 6;

    [Header("ブレード専用枠のUI色（赤系で他スロットと区別）")]
    [SerializeField] private Color bladeSlotUnselectedColor = new Color32(150, 50, 50, 255);
    [SerializeField] private Color bladeSlotSelectedColor = new Color32(235, 70, 70, 255);

    private PlayerInventory _inventory;
    private NetworkPlayerSetup _playerSetup;
    private NetworkCombatSync _combatSync;
    private PlayerHealth _playerHealth;
    private WeaponAttack _weaponAttack;
    private Camera _playerCamera;

    private FieldInfo _setupAnimatorField;
    private FieldInfo _combatSyncAnimatorField;
    private FieldInfo _healthAnimatorField;
    private FieldInfo _weaponAttackAnimatorField;
    private FieldInfo _armBladeField;
    private FieldInfo _durabilityField;

    private FieldInfo _invMaxSlotsField;
    private FieldInfo _invItemsField;
    private FieldInfo _invSlotImagesField;
    private MethodInfo _invRefreshVisualsMethod;
    private MethodInfo _invUpdateSlotVisualMethod;

    private WeaponItem _equippedArmBlade;
    private PickupItem _bladeSlotDummy;
    private int _appliedVisualPattern = -1;
    private int _appliedSlotCount = -1;
    private bool _hasSwappedFromInitial = false;
    private bool _isSpawned = false;

    private void Awake()
    {
        _inventory = GetComponentInChildren<PlayerInventory>(true);
        _playerSetup = GetComponent<NetworkPlayerSetup>();
        _combatSync = GetComponentInChildren<NetworkCombatSync>(true);
        _playerHealth = GetComponentInChildren<PlayerHealth>(true);
        _weaponAttack = GetComponentInChildren<WeaponAttack>(true);
        _playerCamera = GetComponentInChildren<Camera>(true);

        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        _setupAnimatorField = typeof(NetworkPlayerSetup).GetField("characterAnimator", flags);
        _combatSyncAnimatorField = typeof(NetworkCombatSync).GetField("_animator", flags);
        _healthAnimatorField = typeof(PlayerHealth).GetField("playerAnimator", flags);
        _weaponAttackAnimatorField = typeof(WeaponAttack).GetField("playerAnimator", flags);
        _armBladeField = typeof(WeaponAttack).GetField("armBlade", flags);
        _durabilityField = typeof(WeaponItem).GetField("currentDurability", flags);

        _invMaxSlotsField = typeof(PlayerInventory).GetField("maxSlots", flags);
        _invItemsField = typeof(PlayerInventory).GetField("items", flags);
        _invSlotImagesField = typeof(PlayerInventory).GetField("slotImages", flags);
        _invRefreshVisualsMethod = typeof(PlayerInventory).GetMethod("RefreshAllSlotVisuals", flags);
        _invUpdateSlotVisualMethod = typeof(PlayerInventory).GetMethod("UpdateSlotVisual", flags);

        if (currentVisualObject == null || !IsSafeVisualObject(currentVisualObject))
        {
            currentVisualObject = FindSafeVisualChild(transform);
        }
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _appliedVisualPattern = -1;
        _appliedSlotCount = -1;
        _hasSwappedFromInitial = false;
        ApplyUpgradesIfChanged();
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
    }

    private void Update()
    {
        if (!_isSpawned || Object == null || !Object.IsValid) return;

        int playerId = Object.InputAuthority.PlayerId;
        var state = GameProgressData.GetPlayerUpgrades(playerId);

        if (state.hasBladeUpgrade && HasInputAuthority && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
        {
            SyncBladeDedicatedSlot(forceBlockPickup: true);
        }
    }

    private void LateUpdate()
    {
        if (!_isSpawned || Object == null || !Object.IsValid) return;

        ApplyUpgradesIfChanged();

        int playerId = Object.InputAuthority.PlayerId;
        var state = GameProgressData.GetPlayerUpgrades(playerId);

        if (state.hasBladeUpgrade)
        {
            SyncBladeDedicatedSlot(forceBlockPickup: false);
        }

        if (_equippedArmBlade != null && _durabilityField != null)
        {
            if (_equippedArmBlade.CurrentDurability < _equippedArmBlade.MaxDurability)
            {
                _durabilityField.SetValue(_equippedArmBlade, _equippedArmBlade.MaxDurability);
            }
        }
    }

    private void ApplyUpgradesIfChanged()
    {
        int playerId = Object.InputAuthority.PlayerId;
        var state = GameProgressData.GetPlayerUpgrades(playerId);

        // 1. スロット総数とUI枠の適用（通常5枠 / スロット改造時6枠）
        int targetSlots = state.hasSlotUpgrade ? upgradedMaxSlots : defaultMaxSlots;
        if (targetSlots != _appliedSlotCount)
        {
            _appliedSlotCount = targetSlots;
            ApplyInventorySlotCount(targetSlots);
        }

        // 2. 見た目プレハブの切り替え（0:通常 / 1:ブレード / 2:スロット / 3:両方）
        int pattern = state.GetVisualPatternIndex();
        if (pattern != _appliedVisualPattern)
        {
            _appliedVisualPattern = pattern;

            if (pattern == 0 && !_hasSwappedFromInitial)
            {
                if (!state.hasBladeUpgrade && _weaponAttack != null && _armBladeField != null)
                {
                    _armBladeField.SetValue(_weaponAttack, null);
                }
                return;
            }

            SwapVisualFromPlayerPrefab(pattern, state.hasBladeUpgrade);
        }
    }

    private PickupItem GetOrCreateBladeSlotDummy()
    {
        if (_bladeSlotDummy != null) return _bladeSlotDummy;
        if (_inventory == null) return null;

        GameObject dummyObj = new GameObject("BladeDedicatedSlotBlocker");
        dummyObj.transform.SetParent(_inventory.transform, false);

        Rigidbody rb = dummyObj.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;

        _bladeSlotDummy = dummyObj.AddComponent<PickupItem>();
        _bladeSlotDummy.Store();
        dummyObj.SetActive(false);

        return _bladeSlotDummy;
    }

    private void SyncBladeDedicatedSlot(bool forceBlockPickup)
    {
        if (_inventory == null || _invItemsField == null) return;

        PickupItem[] items = _invItemsField.GetValue(_inventory) as PickupItem[];
        if (items == null || items.Length == 0) return;

        PickupItem dummy = GetOrCreateBladeSlotDummy();
        if (dummy == null) return;

        int dedicatedIndex = items.Length - 1;

        for (int i = 0; i < dedicatedIndex; i++)
        {
            if (items[i] == dummy)
            {
                items[i] = null;
                if (HasInputAuthority)
                {
                    _invUpdateSlotVisualMethod?.Invoke(_inventory, new object[] { i });
                }
            }
        }

        if (items[dedicatedIndex] != null && items[dedicatedIndex] != dummy)
        {
            PickupItem intrudingItem = items[dedicatedIndex];
            items[dedicatedIndex] = null;

            bool moved = false;
            for (int i = 0; i < dedicatedIndex; i++)
            {
                if (items[i] == null)
                {
                    items[i] = intrudingItem;
                    intrudingItem.transform.SetParent(_inventory.transform);
                    intrudingItem.gameObject.SetActive(false);
                    moved = true;
                    if (HasInputAuthority)
                    {
                        _invUpdateSlotVisualMethod?.Invoke(_inventory, new object[] { i });
                    }
                    break;
                }
            }

            if (!moved)
            {
                Vector3 dropPos = (_playerCamera != null)
                    ? _playerCamera.transform.position + _playerCamera.transform.forward * 0.6f
                    : transform.position + transform.forward * 0.6f + Vector3.up * 0.5f;
                intrudingItem.transform.position = dropPos;
                intrudingItem.Release(Vector3.zero);
            }
        }

        bool isDedicatedSelected = (_inventory.SelectedSlot == dedicatedIndex);

        if (isDedicatedSelected && !forceBlockPickup)
        {
            if (items[dedicatedIndex] == dummy)
            {
                items[dedicatedIndex] = null;
            }
        }
        else
        {
            if (items[dedicatedIndex] != dummy)
            {
                dummy.Store();
                dummy.transform.SetParent(_inventory.transform, false);
                dummy.gameObject.SetActive(false);
                items[dedicatedIndex] = dummy;
            }
        }

        if (HasInputAuthority && _invSlotImagesField != null)
        {
            Image[] slotImages = _invSlotImagesField.GetValue(_inventory) as Image[];
            if (slotImages != null && dedicatedIndex < slotImages.Length && slotImages[dedicatedIndex] != null)
            {
                slotImages[dedicatedIndex].color = isDedicatedSelected
                    ? bladeSlotSelectedColor
                    : bladeSlotUnselectedColor;
            }
        }
    }

    private void ApplyInventorySlotCount(int targetSlots)
    {
        if (_inventory == null || _invMaxSlotsField == null || _invItemsField == null) return;

        PickupItem[] currentItems = _invItemsField.GetValue(_inventory) as PickupItem[];
        if (currentItems == null || currentItems.Length != targetSlots)
        {
            PickupItem[] newItems = new PickupItem[targetSlots];
            if (currentItems != null)
            {
                for (int i = 0; i < currentItems.Length && i < targetSlots; i++)
                {
                    newItems[i] = currentItems[i];
                }
            }
            _invItemsField.SetValue(_inventory, newItems);
        }

        _invMaxSlotsField.SetValue(_inventory, targetSlots);

        if (!HasInputAuthority || _invSlotImagesField == null) return;

        List<Image> slotList = CollectCurrentSlotImages();

        if (slotList.Count > 0 && slotList.Count < targetSlots)
        {
            Transform slotContainer = slotList[0].transform.parent;
            List<Image> prefabSlots = ExtractSlotsFromUpgradePrefab();

            while (slotList.Count < targetSlots)
            {
                int nextIndex = slotList.Count;
                GameObject createdSlotObj = null;

                if (prefabSlots != null && nextIndex < prefabSlots.Count && prefabSlots[nextIndex] != null)
                {
                    createdSlotObj = Instantiate(prefabSlots[nextIndex].gameObject, slotContainer, false);
                    createdSlotObj.name = prefabSlots[nextIndex].gameObject.name;

                    RectTransform srcRect = prefabSlots[nextIndex].GetComponent<RectTransform>();
                    RectTransform dstRect = createdSlotObj.GetComponent<RectTransform>();
                    if (srcRect != null && dstRect != null)
                    {
                        dstRect.anchorMin = srcRect.anchorMin;
                        dstRect.anchorMax = srcRect.anchorMax;
                        dstRect.pivot = srcRect.pivot;
                        dstRect.sizeDelta = srcRect.sizeDelta;
                        dstRect.anchoredPosition = srcRect.anchoredPosition;
                        dstRect.localRotation = srcRect.localRotation;
                        dstRect.localScale = srcRect.localScale;
                    }
                }
                else
                {
                    Image lastSlot = slotList[slotList.Count - 1];
                    createdSlotObj = Instantiate(lastSlot.gameObject, slotContainer, false);
                    createdSlotObj.name = $"Slot ({nextIndex + 1})";

                    RectTransform lastRect = lastSlot.GetComponent<RectTransform>();
                    RectTransform newRect = createdSlotObj.GetComponent<RectTransform>();
                    if (lastRect != null && newRect != null)
                    {
                        Vector2 step = new Vector2(lastRect.rect.width + 10f, 0f);
                        if (slotList.Count >= 2)
                        {
                            RectTransform prevRect = slotList[slotList.Count - 2].GetComponent<RectTransform>();
                            if (prevRect != null)
                            {
                                step = lastRect.anchoredPosition - prevRect.anchoredPosition;
                            }
                        }
                        newRect.anchoredPosition = lastRect.anchoredPosition + step;
                    }

                    TMP_Text tmp = createdSlotObj.GetComponentInChildren<TMP_Text>(true);
                    if (tmp != null) tmp.text = (nextIndex + 1).ToString();

                    Text legacyText = createdSlotObj.GetComponentInChildren<Text>(true);
                    if (legacyText != null) legacyText.text = (nextIndex + 1).ToString();
                }

                Image newImg = createdSlotObj.GetComponent<Image>();
                if (newImg != null)
                {
                    slotList.Add(newImg);
                }
                else
                {
                    break;
                }
            }
        }

        if (slotList.Count > 0)
        {
            Image[] finalSlots = slotList.ToArray();
            _invSlotImagesField.SetValue(_inventory, finalSlots);

            for (int i = 0; i < finalSlots.Length; i++)
            {
                if (finalSlots[i] != null)
                {
                    finalSlots[i].gameObject.SetActive(i < targetSlots);
                }
            }
        }

        _invRefreshVisualsMethod?.Invoke(_inventory, null);
    }

    private List<Image> CollectCurrentSlotImages()
    {
        List<Image> result = new List<Image>();
        Image[] existing = _invSlotImagesField.GetValue(_inventory) as Image[];

        if (existing != null && existing.Length > 0 && existing[0] != null)
        {
            Transform container = existing[0].transform.parent;
            if (container != null)
            {
                for (int i = 0; i < container.childCount; i++)
                {
                    Image img = container.GetChild(i).GetComponent<Image>();
                    if (img != null) result.Add(img);
                }
            }
            if (result.Count > 0) return result;
        }

        Transform invCanvas = FindChildRecursive(transform, "InventoryCanvas");
        if (invCanvas != null)
        {
            result.AddRange(FindLeafSlotImages(invCanvas));
        }

        return result;
    }

    private List<Image> ExtractSlotsFromUpgradePrefab()
    {
        GameObject refPrefab = slotVisualPrefab != null ? slotVisualPrefab : bothVisualPrefab;
        if (refPrefab == null) return null;

        GameObject temp = new GameObject("TempSlotUIExtractor");
        temp.SetActive(false);
        GameObject root = Instantiate(refPrefab, temp.transform);

        List<Image> extracted = null;
        Transform invCanvas = FindChildRecursive(root.transform, "InventoryCanvas");
        if (invCanvas != null)
        {
            extracted = FindLeafSlotImages(invCanvas);
        }

        if (extracted != null && extracted.Count > 0)
        {
            List<Image> detachedClones = new List<Image>();
            foreach (var img in extracted)
            {
                GameObject clone = Instantiate(img.gameObject);
                clone.SetActive(false);
                DontDestroyOnLoad(clone);
                detachedClones.Add(clone.GetComponent<Image>());
            }
            Destroy(temp);
            StartCoroutine(CleanupDetachedClonesNextFrame(detachedClones));
            return detachedClones;
        }

        Destroy(temp);
        return null;
    }

    private System.Collections.IEnumerator CleanupDetachedClonesNextFrame(List<Image> clones)
    {
        yield return null;
        if (clones == null) yield break;
        foreach (var img in clones)
        {
            if (img != null) Destroy(img.gameObject);
        }
    }

    private List<Image> FindLeafSlotImages(Transform canvasRoot)
    {
        List<Image> found = new List<Image>();
        foreach (var img in canvasRoot.GetComponentsInChildren<Image>(true))
        {
            bool hasChildImage = false;
            foreach (var childImg in img.GetComponentsInChildren<Image>(true))
            {
                if (childImg != img)
                {
                    hasChildImage = true;
                    break;
                }
            }
            if (!hasChildImage)
            {
                found.Add(img);
            }
        }
        return found;
    }

    private Transform FindChildRecursive(Transform parent, string targetName)
    {
        foreach (Transform child in parent)
        {
            if (child.name == targetName) return child;
            Transform found = FindChildRecursive(child, targetName);
            if (found != null) return found;
        }
        return null;
    }

    private void SwapVisualFromPlayerPrefab(int pattern, bool hasBladeUpgrade)
    {
        GameObject targetPrefab = pattern switch
        {
            1 => bladeVisualPrefab,
            2 => slotVisualPrefab,
            3 => bothVisualPrefab,
            _ => normalVisualPrefab
        };

        if (targetPrefab == null) return;

        if (currentVisualObject == null || !IsSafeVisualObject(currentVisualObject))
        {
            currentVisualObject = FindSafeVisualChild(transform);
        }

        if (currentVisualObject == null || !IsSafeVisualObject(currentVisualObject))
        {
            Debug.LogWarning("[NetworkPlayerUpgrades] 安全な見た目子オブジェクトが見つからないため差し替えをスキップしました。Current Visual Object にキャラクターモデルを指定してください。");
            return;
        }

        Transform targetParent = currentVisualObject.transform.parent;
        Vector3 localPos = currentVisualObject.transform.localPosition;
        Quaternion localRot = currentVisualObject.transform.localRotation;
        Vector3 localScale = currentVisualObject.transform.localScale;
        int targetLayer = currentVisualObject.layer;

        GameObject tempContainer = new GameObject("TempVisualExtractor");
        tempContainer.SetActive(false);

        GameObject spawnedRoot = Instantiate(targetPrefab, tempContainer.transform);

        GameObject extractedVisual = FindSafeVisualChild(spawnedRoot.transform);
        if (extractedVisual == null)
        {
            Debug.LogWarning($"[NetworkPlayerUpgrades] {targetPrefab.name} から見た目モデルを抽出できませんでした。");
            Destroy(tempContainer);
            return;
        }

        Animator extractedAnim = extractedVisual.GetComponentInChildren<Animator>(true);
        if (extractedAnim == null)
        {
            extractedAnim = spawnedRoot.GetComponentInChildren<Animator>(true);
        }

        WeaponItem foundArmBlade = null;
        WeaponAttack prefabWeaponAttack = spawnedRoot.GetComponentInChildren<WeaponAttack>(true);
        if (prefabWeaponAttack != null && _armBladeField != null)
        {
            foundArmBlade = _armBladeField.GetValue(prefabWeaponAttack) as WeaponItem;
        }
        if (foundArmBlade == null)
        {
            foundArmBlade = spawnedRoot.GetComponentInChildren<WeaponItem>(true);
        }

        if (foundArmBlade != null && !foundArmBlade.transform.IsChildOf(extractedVisual.transform))
        {
            Transform bladeTargetParent = (_playerCamera != null) ? _playerCamera.transform : targetParent;
            Vector3 bPos = foundArmBlade.transform.localPosition;
            Quaternion bRot = foundArmBlade.transform.localRotation;
            Vector3 bScale = foundArmBlade.transform.localScale;

            foundArmBlade.transform.SetParent(bladeTargetParent, false);
            foundArmBlade.transform.localPosition = bPos;
            foundArmBlade.transform.localRotation = bRot;
            foundArmBlade.transform.localScale = bScale;
            SetLayerRecursively(foundArmBlade.gameObject, targetLayer);
            ApplyScriptEnabledStateForRole(foundArmBlade.gameObject, HasInputAuthority);
        }

        extractedVisual.transform.SetParent(targetParent, false);
        extractedVisual.transform.localPosition = localPos;
        extractedVisual.transform.localRotation = localRot;
        extractedVisual.transform.localScale = localScale;
        SetLayerRecursively(extractedVisual, targetLayer);

        // NetworkPlayerSetup と同じルールで、他プレイヤー側の不要なローカルスクリプトを無効化する
        ApplyScriptEnabledStateForRole(extractedVisual, HasInputAuthority);

        if (_equippedArmBlade != null && !_equippedArmBlade.transform.IsChildOf(currentVisualObject.transform))
        {
            Destroy(_equippedArmBlade.gameObject);
        }
        Destroy(currentVisualObject);
        Destroy(tempContainer);

        currentVisualObject = extractedVisual;
        _hasSwappedFromInitial = true;
        _equippedArmBlade = hasBladeUpgrade ? foundArmBlade : null;

        if (extractedAnim != null)
        {
            extractedAnim.enabled = true;
            if (_playerSetup != null && _setupAnimatorField != null)
            {
                _setupAnimatorField.SetValue(_playerSetup, extractedAnim);
            }
            if (_combatSync != null && _combatSyncAnimatorField != null)
            {
                _combatSyncAnimatorField.SetValue(_combatSync, extractedAnim);
            }
            if (_playerHealth != null && _healthAnimatorField != null)
            {
                _healthAnimatorField.SetValue(_playerHealth, extractedAnim);
            }
            if (_weaponAttack != null && _weaponAttackAnimatorField != null)
            {
                _weaponAttackAnimatorField.SetValue(_weaponAttack, extractedAnim);
            }
        }

        if (_weaponAttack != null && _armBladeField != null)
        {
            _armBladeField.SetValue(_weaponAttack, _equippedArmBlade);
        }
    }

    private void ApplyScriptEnabledStateForRole(GameObject targetRoot, bool isLocalPlayer)
    {
        if (targetRoot == null) return;

        MonoBehaviour[] scripts = targetRoot.GetComponentsInChildren<MonoBehaviour>(true);
        foreach (var script in scripts)
        {
            if (script == null) continue;
            if (script is NetworkBehaviour) continue;

            string ns = script.GetType().Namespace;
            if (!string.IsNullOrEmpty(ns) && (ns.StartsWith("UnityEngine") || ns.StartsWith("TMPro") || ns.StartsWith("Fusion")))
            {
                continue;
            }

            script.enabled = isLocalPlayer;
        }
    }

    private bool IsSafeVisualObject(GameObject obj)
    {
        if (obj == null || obj == gameObject) return false;
        if (obj.GetComponent<CharacterController>() != null) return false;
        if (obj.GetComponentInChildren<Camera>(true) != null) return false;
        return true;
    }

    private GameObject FindSafeVisualChild(Transform root)
    {
        Animator anim = root.GetComponentInChildren<Animator>(true);
        if (anim != null && anim.transform != root && IsSafeVisualObject(anim.gameObject))
        {
            return anim.gameObject;
        }

        SkinnedMeshRenderer smr = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
        if (smr != null)
        {
            Transform current = smr.transform;
            while (current.parent != null && current.parent != root && IsSafeVisualObject(current.parent.gameObject))
            {
                current = current.parent;
            }
            if (current != root && IsSafeVisualObject(current.gameObject))
            {
                return current.gameObject;
            }
        }

        return null;
    }

    private void SetLayerRecursively(GameObject obj, int layer)
    {
        obj.layer = layer;
        foreach (Transform child in obj.transform)
        {
            SetLayerRecursively(child.gameObject, layer);
        }
    }
}