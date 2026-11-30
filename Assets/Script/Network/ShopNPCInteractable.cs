using EasyPeasyFirstPersonController;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(NetworkObject))]
public class ShopNPCInteractable : NetworkBehaviour
{
    public enum NPCType
    {
        Doctor,      // 医者（肉体改造）
        BlackMarket  // 闇商人（武器・アイテム購入）
    }

    [Header("NPC種別設定")]
    [SerializeField] private NPCType npcType = NPCType.BlackMarket;
    [SerializeField] private Key interactKey = Key.E;
    [SerializeField] private float interactDistance = 3.5f;

    [Header("開くショップウィンドウUI")]
    [SerializeField] private GameObject shopWindowPanel;

    [Header("照準を合わせた時のガイド表示（任意）")]
    [SerializeField] private GameObject promptUI;
    [SerializeField] private TMP_Text promptText;
    [SerializeField] private string promptMessage = "[E] 話しかける";

    private bool _isSpawned = false;
    private bool _isWindowOpen = false;
    private Camera _localCamera;
    private Transform _localPlayerTransform;
    private FirstPersonController _localFpsController;

    public override void Spawned()
    {
        _isSpawned = true;
        _isWindowOpen = false;
        if (shopWindowPanel != null) shopWindowPanel.SetActive(false);
        if (promptUI != null) promptUI.SetActive(false);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
    }

    private void Update()
    {
        if (!_isSpawned || !EnsureLocalPlayer())
        {
            SetPromptVisible(false);
            return;
        }

        // ウィンドウが開いている時は Esc キーで閉じる
        if (_isWindowOpen)
        {
            SetPromptVisible(false);
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                CloseShopWindow();
            }
            return;
        }

        bool canTalk = CheckLookingAtNPC();
        SetPromptVisible(canTalk);

        if (canTalk && Keyboard.current != null && Keyboard.current[interactKey].wasPressedThisFrame)
        {
            OpenShopWindow();
        }
    }

    public void OpenShopWindow()
    {
        if (shopWindowPanel == null) return;

        _isWindowOpen = true;
        shopWindowPanel.SetActive(true);
        SetPromptVisible(false);

        if (_localFpsController != null) _localFpsController.enabled = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (ShopManager.Instance != null)
        {
            ShopManager.Instance.RefreshAllUI();
        }
    }

    public void CloseShopWindow()
    {
        if (shopWindowPanel != null) shopWindowPanel.SetActive(false);
        _isWindowOpen = false;

        if (_localFpsController != null) _localFpsController.enabled = true;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private bool EnsureLocalPlayer()
    {
        if (_localCamera != null && _localPlayerTransform != null) return true;

        NetworkPlayerSetup[] players = FindObjectsByType<NetworkPlayerSetup>(FindObjectsSortMode.None);
        foreach (var p in players)
        {
            if (p.Object != null && p.Object.IsValid && p.Object.HasInputAuthority)
            {
                _localCamera = p.GetComponentInChildren<Camera>(true);
                _localFpsController = p.GetComponentInChildren<FirstPersonController>(true);
                CharacterController cc = p.GetComponentInChildren<CharacterController>(true);
                _localPlayerTransform = (cc != null) ? cc.transform : p.transform;
                return _localCamera != null && _localPlayerTransform != null;
            }
        }
        return false;
    }

    private bool CheckLookingAtNPC()
    {
        float dist = Vector3.Distance(_localPlayerTransform.position, transform.position);
        if (dist > interactDistance + 1.5f) return false;

        Ray ray = _localCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (Physics.Raycast(ray, out RaycastHit hit, interactDistance, Physics.AllLayers, QueryTriggerInteraction.Collide))
        {
            return hit.transform == transform || hit.transform.IsChildOf(transform);
        }
        return false;
    }

    private void SetPromptVisible(bool visible)
    {
        if (promptUI != null && promptUI.activeSelf != visible) promptUI.SetActive(visible);
        if (visible && promptText != null) promptText.text = promptMessage;
    }
}