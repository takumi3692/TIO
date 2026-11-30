using System.Collections;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(NetworkObject))]
public class BaseDepartureInteractable : NetworkBehaviour
{
    [Header("出発インタラクト設定")]
    [SerializeField] private Key interactKey = Key.E;
    [SerializeField] private float interactDistance = 3.5f;
    [SerializeField] private bool requireLookAt = true;
    [SerializeField] private bool hostOnly = false;

    [Header("遷移先シーン番号（4 = 5,Stage）")]
    [SerializeField] private int nextStageSceneIndex = NetworkManager.STAGE_SCENE_INDEX;

    [Header("操作ガイドUI（任意）")]
    [SerializeField] private GameObject promptUI;
    [SerializeField] private TMP_Text promptText;
    [SerializeField] private string promptMessage = "[E] 次のステージへ出発";

    [Networked] private NetworkBool IsDeparting { get; set; }

    private bool _isSpawned = false;
    private Camera _localCamera;
    private Transform _localPlayerTransform;

    public override void Spawned()
    {
        _isSpawned = true;
        if (HasStateAuthority) IsDeparting = false;
        if (promptUI != null) promptUI.SetActive(false);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
    }

    private void Update()
    {
        if (!_isSpawned || IsDeparting)
        {
            SetPromptVisible(false);
            return;
        }

        if (hostOnly && Runner != null && !Runner.IsServer)
        {
            SetPromptVisible(false);
            return;
        }

        if (!EnsureLocalPlayerReferences())
        {
            SetPromptVisible(false);
            return;
        }

        bool canInteract = CheckPlayerCanInteract();
        SetPromptVisible(canInteract);

        if (canInteract && Keyboard.current != null && Keyboard.current[interactKey].wasPressedThisFrame)
        {
            if (HasStateAuthority)
            {
                StartDepartureSequence();
            }
            else
            {
                RPC_RequestDeparture();
            }
        }
    }

    private bool EnsureLocalPlayerReferences()
    {
        if (_localCamera != null && _localCamera.enabled && _localPlayerTransform != null) return true;

        NetworkPlayerSetup[] players = FindObjectsByType<NetworkPlayerSetup>(FindObjectsSortMode.None);
        foreach (var p in players)
        {
            if (p.Object != null && p.Object.IsValid && p.Object.HasInputAuthority)
            {
                _localCamera = p.GetComponentInChildren<Camera>(true);
                CharacterController cc = p.GetComponentInChildren<CharacterController>(true);
                _localPlayerTransform = (cc != null) ? cc.transform : p.transform;
                return _localCamera != null && _localPlayerTransform != null;
            }
        }
        return false;
    }

    private bool CheckPlayerCanInteract()
    {
        float dist = Vector3.Distance(_localPlayerTransform.position, transform.position);
        if (dist > interactDistance + 1.5f) return false;

        if (!requireLookAt) return dist <= interactDistance;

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

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestDeparture()
    {
        StartDepartureSequence();
    }

    private void StartDepartureSequence()
    {
        if (!HasStateAuthority || IsDeparting) return;
        IsDeparting = true;
        StartCoroutine(DepartRoutine());
    }

    private IEnumerator DepartRoutine()
    {
        RPC_SyncAllBeforeStage(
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

        yield return new WaitForSeconds(0.2f);

        if (NetworkManager.Instance != null)
        {
            NetworkManager.Instance.LoadSceneWithLoadingScreen(nextStageSceneIndex);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_SyncAllBeforeStage(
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