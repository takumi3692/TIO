using System.Collections;
using System.Reflection;
using Fusion;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
public class NetworkShopDeparture : NetworkBehaviour
{
    [Header("友達が作成したギミックの参照（空欄なら自動検索）")]
    [SerializeField] private WallSwitchTrigger wallSwitch;
    [SerializeField] private StageExitZone exitZone;

    [Header("動作モード（false = ショップからステージへ出発 / true = ステージから帰還）")]
    [SerializeField] private bool isStageReturnZone = false;

    [Header("カウントダウンと遷移先設定")]
    [SerializeField] private float countdownDuration = 5.0f;
    [SerializeField] private int nextStageSceneIndex = NetworkManager.STAGE_SCENE_INDEX;

    [Networked] private NetworkBool SyncedSwitchPressed { get; set; }
    [Networked] private NetworkBool SyncedIsCounting { get; set; }
    [Networked] private int SyncedDisplaySecond { get; set; }
    [Networked] private NetworkBool SyncedIsDeparting { get; set; }

    private Collider _zoneCollider;
    private FieldInfo _isPressedField;
    private MethodInfo _setGlowingMethod;

    private float _remainingTime;
    private bool _isSpawned = false;

    private bool _localSwitchApplied = false;
    private bool _localCountingApplied = false;
    private int _localShownSecond = -1;
    private bool _localTransitionApplied = false;

    private void Awake()
    {
        if (wallSwitch == null) wallSwitch = FindFirstObjectByType<WallSwitchTrigger>();
        if (exitZone == null) exitZone = GetComponent<StageExitZone>() ?? FindFirstObjectByType<StageExitZone>();

        if (exitZone != null)
        {
            _zoneCollider = exitZone.GetComponent<Collider>();
            _setGlowingMethod = typeof(StageExitZone).GetMethod("SetGlowing", BindingFlags.NonPublic | BindingFlags.Instance);
        }

        _isPressedField = typeof(WallSwitchTrigger).GetField("isPressed", BindingFlags.NonPublic | BindingFlags.Instance);
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _localSwitchApplied = false;
        _localCountingApplied = false;
        _localShownSecond = -1;
        _localTransitionApplied = false;

        if (exitZone != null)
        {
            exitZone.enabled = false;
            if (_setGlowingMethod != null)
            {
                _setGlowingMethod.Invoke(exitZone, new object[] { false });
            }
        }

        if (HasStateAuthority)
        {
            SyncedSwitchPressed = false;
            SyncedIsCounting = false;
            SyncedDisplaySecond = Mathf.CeilToInt(countdownDuration);
            SyncedIsDeparting = false;
            _remainingTime = countdownDuration;
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
    }

    public override void FixedUpdateNetwork()
    {
        if (!_isSpawned || !HasStateAuthority || SyncedIsDeparting || !SyncedSwitchPressed) return;

        bool allInside = AreAllPlayersInZone();

        if (allInside)
        {
            if (!SyncedIsCounting)
            {
                SyncedIsCounting = true;
                _remainingTime = countdownDuration;
                SyncedDisplaySecond = Mathf.Max(1, Mathf.CeilToInt(_remainingTime));
            }
            else
            {
                _remainingTime -= Runner.DeltaTime;
                int sec = Mathf.Max(1, Mathf.CeilToInt(_remainingTime));
                if (sec != SyncedDisplaySecond)
                {
                    SyncedDisplaySecond = sec;
                }

                if (_remainingTime <= 0f)
                {
                    SyncedIsDeparting = true;
                    StartCoroutine(DepartRoutine());
                }
            }
        }
        else if (SyncedIsCounting)
        {
            SyncedIsCounting = false;
            _remainingTime = countdownDuration;
        }
    }

    private void Update()
    {
        if (!_isSpawned || Object == null || !Object.IsValid) return;

        if (!SyncedSwitchPressed && wallSwitch != null && _isPressedField != null)
        {
            bool localPressed = (bool)_isPressedField.GetValue(wallSwitch);
            if (localPressed)
            {
                if (HasStateAuthority)
                {
                    SyncedSwitchPressed = true;
                }
                else
                {
                    RPC_RequestPressSwitch();
                }
            }
        }

        if (SyncedSwitchPressed && !_localSwitchApplied)
        {
            _localSwitchApplied = true;
            if (wallSwitch != null) wallSwitch.PressSwitch();
            if (exitZone != null)
            {
                if (_setGlowingMethod != null)
                {
                    _setGlowingMethod.Invoke(exitZone, new object[] { true });
                }
                exitZone.onZoneEnabled?.Invoke();
            }
        }

        if (SyncedIsCounting && !SyncedIsDeparting)
        {
            if (!_localCountingApplied)
            {
                _localCountingApplied = true;
                _localShownSecond = -1;
                if (exitZone != null) exitZone.onCountdownStarted?.Invoke();
            }

            if (SyncedDisplaySecond != _localShownSecond)
            {
                _localShownSecond = SyncedDisplaySecond;
                if (exitZone != null) exitZone.onCountdownTick?.Invoke(SyncedDisplaySecond);
            }
        }
        else if (!SyncedIsCounting && _localCountingApplied && !SyncedIsDeparting)
        {
            _localCountingApplied = false;
            _localShownSecond = -1;
            if (exitZone != null) exitZone.onCountdownCancelled?.Invoke();
        }

        if (SyncedIsDeparting && !_localTransitionApplied)
        {
            _localTransitionApplied = true;
            if (exitZone != null) exitZone.onStageTransition?.Invoke();
        }
    }

    private bool AreAllPlayersInZone()
    {
        if (_zoneCollider == null) return false;

        NetworkPlayerSetup[] players = FindObjectsByType<NetworkPlayerSetup>(FindObjectsSortMode.None);
        if (players == null || players.Length == 0) return false;

        int validPlayerCount = 0;

        foreach (var p in players)
        {
            if (p == null || p.Object == null || !p.Object.IsValid) continue;

            // ステージ帰還モード時は生存しているプレイヤーのみカウント対象にする
            if (isStageReturnZone)
            {
                PlayerHealth hp = p.GetComponentInChildren<PlayerHealth>(true);
                if (hp != null && (hp.IsDead || hp.IsDowned)) continue;
            }

            validPlayerCount++;

            CharacterController cc = p.GetComponentInChildren<CharacterController>(true);
            Transform target = (cc != null) ? cc.transform : p.transform;

            if (!IsPointInsideZone(target.position) && !IsPointInsideZone(target.position + Vector3.up * 0.5f))
            {
                return false;
            }
        }

        return validPlayerCount > 0;
    }

    private bool IsPointInsideZone(Vector3 worldPos)
    {
        if (_zoneCollider is BoxCollider box)
        {
            Vector3 localPos = box.transform.InverseTransformPoint(worldPos) - box.center;
            Vector3 halfSize = new Vector3(
                Mathf.Abs(box.size.x) * 0.5f + 0.1f,
                Mathf.Abs(box.size.y) * 0.5f + 0.5f,
                Mathf.Abs(box.size.z) * 0.5f + 0.1f
            );

            return Mathf.Abs(localPos.x) <= halfSize.x &&
                   Mathf.Abs(localPos.y) <= halfSize.y &&
                   Mathf.Abs(localPos.z) <= halfSize.z;
        }

        Vector3 closest = _zoneCollider.ClosestPoint(worldPos);
        return Vector3.Distance(closest, worldPos) <= 0.15f;
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_RequestPressSwitch()
    {
        if (!HasStateAuthority) return;
        SyncedSwitchPressed = true;
    }

    private IEnumerator DepartRoutine()
    {
        if (isStageReturnZone && StageGameManager.Instance != null)
        {
            StageGameManager.Instance.EndDaySequence();
            yield break;
        }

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