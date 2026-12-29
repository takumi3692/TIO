using System.Collections.Generic;
using System.Reflection;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(ExtractionFloorTimer))]
[RequireComponent(typeof(NetworkObject))]
public class NetworkExtractionFloorTimer : NetworkBehaviour
{
    public static NetworkExtractionFloorTimer Instance { get; private set; }

    [Networked] private NetworkBool SyncedTimerStarted { get; set; }
    [Networked] private float SyncedRemainingTime { get; set; }
    [Networked] private NetworkBool SyncedTimerFinished { get; set; }

    private ExtractionFloorTimer _localTimer;
    private float _countdownDuration = 10f;
    private GameObject _timerPanel;
    private Text _timerText;
    private TMP_Text _tmpTimerText;
    private string _prefixText = "残り時間: ";
    private string _suffixText = "s";

    private readonly HashSet<int> _visitedPlayerIds = new HashSet<int>();
    private bool _isSpawned = false;
    private bool _localReportedVisit = false;

    private void Awake()
    {
        Instance = this;
        _localTimer = GetComponent<ExtractionFloorTimer>();

        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        if (_localTimer != null)
        {
            var durField = typeof(ExtractionFloorTimer).GetField("countdownDuration", flags);
            var panelField = typeof(ExtractionFloorTimer).GetField("timerPanel", flags);
            var textField = typeof(ExtractionFloorTimer).GetField("timerText", flags);
            var tmpField = typeof(ExtractionFloorTimer).GetField("tmpTimerText", flags);
            var prefixField = typeof(ExtractionFloorTimer).GetField("prefixText", flags);
            var suffixField = typeof(ExtractionFloorTimer).GetField("suffixText", flags);

            if (durField != null) _countdownDuration = (float)durField.GetValue(_localTimer);
            if (panelField != null) _timerPanel = panelField.GetValue(_localTimer) as GameObject;
            if (textField != null) _timerText = textField.GetValue(_localTimer) as Text;
            if (tmpField != null) _tmpTimerText = tmpField.GetValue(_localTimer) as TMP_Text;
            if (prefixField != null) _prefixText = prefixField.GetValue(_localTimer) as string;
            if (suffixField != null) _suffixText = suffixField.GetValue(_localTimer) as string;
        }
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _localReportedVisit = false;
        _visitedPlayerIds.Clear();

        if (_localTimer != null)
        {
            _localTimer.enabled = false;
        }

        if (HasStateAuthority)
        {
            SyncedTimerStarted = false;
            SyncedRemainingTime = _countdownDuration;
            SyncedTimerFinished = false;
        }

        SetTimerVisible(false);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
    }

    public bool HasPlayerVisited(int playerId)
    {
        return _visitedPlayerIds.Contains(playerId);
    }

    private void OnTriggerEnter(Collider other)
    {
        CheckPlayerStepOn(other.gameObject);
    }

    private void OnTriggerStay(Collider other)
    {
        if (!_localReportedVisit)
        {
            CheckPlayerStepOn(other.gameObject);
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        CheckPlayerStepOn(collision.gameObject);
    }

    private void CheckPlayerStepOn(GameObject hitObj)
    {
        if (!_isSpawned || _localReportedVisit || hitObj == null) return;

        NetworkPlayerSetup playerSetup = hitObj.GetComponentInParent<NetworkPlayerSetup>();
        if (playerSetup == null || playerSetup.Object == null || !playerSetup.Object.IsValid) return;

        if (!playerSetup.Object.HasInputAuthority) return;

        _localReportedVisit = true;
        int playerId = playerSetup.Object.InputAuthority.PlayerId;

        if (HasStateAuthority)
        {
            RegisterPlayerVisitOnServer(playerId);
        }
        else
        {
            RPC_ReportPlayerVisit(playerId);
        }
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_ReportPlayerVisit(int playerId)
    {
        RegisterPlayerVisitOnServer(playerId);
    }

    private void RegisterPlayerVisitOnServer(int playerId)
    {
        if (!HasStateAuthority) return;

        _visitedPlayerIds.Add(playerId);

        if (!SyncedTimerStarted && !SyncedTimerFinished)
        {
            SyncedTimerStarted = true;
            SyncedRemainingTime = _countdownDuration;
        }
    }

    public override void FixedUpdateNetwork()
    {
        if (!_isSpawned || !HasStateAuthority) return;
        if (!SyncedTimerStarted || SyncedTimerFinished) return;

        SyncedRemainingTime -= Runner.DeltaTime;
        if (SyncedRemainingTime <= 0f)
        {
            SyncedRemainingTime = 0f;
            SyncedTimerFinished = true;
            SyncedTimerStarted = false;

            KillUnvisitedPlayersOnServer();

            // 脱出完了として1日を終了し、ノルマ判定＆次のシーンへ遷移する
            if (StageGameManager.Instance != null)
            {
                StageGameManager.Instance.EndDaySequence();
            }
            else
            {
                Debug.LogError("[NetworkExtractionFloorTimer] StageGameManager がシーンに存在しないため帰還遷移できません！");
            }
        }
    }

    private void KillUnvisitedPlayersOnServer()
    {
        NetworkPlayerSetup[] allPlayers = FindObjectsByType<NetworkPlayerSetup>(FindObjectsSortMode.None);
        foreach (var p in allPlayers)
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
        if (Runner != null && Runner.TryFindObject(playerNetId, out NetworkObject playerObj))
        {
            PlayerHealth health = playerObj.GetComponentInChildren<PlayerHealth>(true);
            if (health != null && !health.IsDead && !health.IsDowned)
            {
                health.Kill();
            }
        }
    }

    private void Update()
    {
        if (!_isSpawned) return;

        bool shouldShow = SyncedTimerStarted && !SyncedTimerFinished;
        SetTimerVisible(shouldShow);

        if (shouldShow)
        {
            string value = $"{_prefixText}{Mathf.Max(0f, SyncedRemainingTime):0.0}{_suffixText}";
            if (_timerText != null) _timerText.text = value;
            if (_tmpTimerText != null) _tmpTimerText.text = value;
        }
    }

    private void SetTimerVisible(bool visible)
    {
        if (_timerPanel != null && _timerPanel.activeSelf != visible) _timerPanel.SetActive(visible);
        if (_timerText != null && _timerText.gameObject.activeSelf != visible) _timerText.gameObject.SetActive(visible);
        if (_tmpTimerText != null && _tmpTimerText.gameObject.activeSelf != visible) _tmpTimerText.gameObject.SetActive(visible);
    }
}