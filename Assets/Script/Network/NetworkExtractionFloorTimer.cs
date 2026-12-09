using System.Collections.Generic;
using System.Reflection;
using Fusion;
using UnityEngine;

[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(ExtractionFloorTimer))]
[RequireComponent(typeof(NetworkObject))]
public class NetworkExtractionFloorTimer : NetworkBehaviour
{
    public static NetworkExtractionFloorTimer Instance { get; private set; }

    [Networked] private NetworkBool SyncedTimerStarted { get; set; }
    [Networked] private NetworkBool SyncedTimerFinished { get; set; }
    [Networked] private float SyncedRemainingTime { get; set; }

    private ExtractionFloorTimer _floorTimer;
    private FieldInfo _durationField;
    private MethodInfo _setVisibleMethod;
    private MethodInfo _updateTextMethod;

    private readonly HashSet<int> _visitedPlayerIds = new HashSet<int>();
    private bool _isSpawned = false;
    private bool _localUiVisible = false;

    public bool HasPlayerVisited(int playerId) => _visitedPlayerIds.Contains(playerId);

    private void Awake()
    {
        Instance = this;
        _floorTimer = GetComponent<ExtractionFloorTimer>();

        if (_floorTimer != null)
        {
            _floorTimer.enabled = false;
        }

        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        _durationField = typeof(ExtractionFloorTimer).GetField("countdownDuration", flags);
        _setVisibleMethod = typeof(ExtractionFloorTimer).GetMethod("SetTimerVisible", flags);
        _updateTextMethod = typeof(ExtractionFloorTimer).GetMethod("UpdateTimerText", flags);
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _visitedPlayerIds.Clear();
        _localUiVisible = false;

        SetUiVisible(false);

        if (HasStateAuthority)
        {
            SyncedTimerStarted = false;
            SyncedTimerFinished = false;
            SyncedRemainingTime = GetDuration();
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
        if (Instance == this) Instance = null;
    }

    private float GetDuration()
    {
        return (_durationField != null) ? (float)_durationField.GetValue(_floorTimer) : 10.0f;
    }

    private void OnTriggerEnter(Collider other)
    {
        HandleLocalContact(other.gameObject);
    }

    private void OnTriggerStay(Collider other)
    {
        HandleLocalContact(other.gameObject);
    }

    private void OnCollisionEnter(Collision collision)
    {
        HandleLocalContact(collision.gameObject);
    }

    private void HandleLocalContact(GameObject hitObj)
    {
        if (!_isSpawned || SyncedTimerFinished || hitObj == null) return;

        NetworkPlayerSetup setup = hitObj.GetComponentInParent<NetworkPlayerSetup>();
        if (setup == null || setup.Object == null || !setup.Object.IsValid) return;

        if (!setup.Object.HasInputAuthority) return;

        int playerId = setup.Object.InputAuthority.PlayerId;
        if (HasStateAuthority)
        {
            RegisterPlayerStepped(playerId);
        }
        else
        {
            RPC_ReportPlayerStepped(playerId);
        }
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_ReportPlayerStepped(int playerId)
    {
        RegisterPlayerStepped(playerId);
    }

    private void RegisterPlayerStepped(int playerId)
    {
        if (!HasStateAuthority || SyncedTimerFinished) return;

        _visitedPlayerIds.Add(playerId);

        if (!SyncedTimerStarted)
        {
            SyncedTimerStarted = true;
            SyncedRemainingTime = GetDuration();
        }
    }

    public override void FixedUpdateNetwork()
    {
        if (!_isSpawned || !HasStateAuthority || !SyncedTimerStarted || SyncedTimerFinished) return;

        SyncedRemainingTime -= Runner.DeltaTime;

        if (SyncedRemainingTime <= 0f)
        {
            SyncedRemainingTime = 0f;
            SyncedTimerFinished = true;

            // 1. 床を踏まなかったプレイヤーを即死させる
            KillUnvisitedPlayersOnServer();

            // 2. その場で即座にステージ終了・脱出処理（シーン遷移）を開始する
            if (StageGameManager.Instance != null && !StageGameManager.Instance.IsDayEnded)
            {
                StageGameManager.Instance.EndDaySequence();
            }
        }
    }

    private void Update()
    {
        if (!_isSpawned) return;

        bool shouldShow = SyncedTimerStarted && !SyncedTimerFinished;
        if (shouldShow != _localUiVisible)
        {
            _localUiVisible = shouldShow;
            SetUiVisible(shouldShow);
        }

        if (shouldShow)
        {
            UpdateUiText(Mathf.Max(0f, SyncedRemainingTime));
        }
    }

    private void KillUnvisitedPlayersOnServer()
    {
        if (!HasStateAuthority) return;

        NetworkPlayerSetup[] players = FindObjectsByType<NetworkPlayerSetup>(FindObjectsSortMode.None);
        foreach (var p in players)
        {
            if (p == null || p.Object == null || !p.Object.IsValid) continue;

            int pid = p.Object.InputAuthority.PlayerId;
            if (_visitedPlayerIds.Contains(pid)) continue;

            RPC_KillUnvisitedPlayer(p.Object.Id);
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
    private void RPC_KillUnvisitedPlayer(NetworkId playerNetId)
    {
        if (Runner != null && Runner.TryFindObject(playerNetId, out NetworkObject netObj))
        {
            PlayerHealth health = netObj.GetComponentInChildren<PlayerHealth>(true);
            if (health != null && !health.IsDead && !health.IsDowned)
            {
                health.Kill();
            }
        }
    }

    private void SetUiVisible(bool visible)
    {
        if (_floorTimer != null && _setVisibleMethod != null)
        {
            _setVisibleMethod.Invoke(_floorTimer, new object[] { visible });
        }
    }

    private void UpdateUiText(float time)
    {
        if (_floorTimer != null && _updateTextMethod != null)
        {
            _updateTextMethod.Invoke(_floorTimer, new object[] { time });
        }
    }
}