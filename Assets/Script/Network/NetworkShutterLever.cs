using System.Reflection;
using Fusion;
using UnityEngine;

[RequireComponent(typeof(ShutterLeverController))]
[RequireComponent(typeof(NetworkObject))]
public class NetworkShutterLever : NetworkBehaviour
{
    [Networked] private float SyncedProgress { get; set; }
    [Networked] private NetworkBool SyncedCompleted { get; set; }

    private ShutterLeverController _controller;
    private FieldInfo _holdTimerField;
    private FieldInfo _isCompletedField;
    private MethodInfo _applyProgressMethod;

    private bool _isSpawned = false;
    private float _lastSentProgress = 0f;

    private void Awake()
    {
        _controller = GetComponent<ShutterLeverController>();

        // 友達の ShutterLeverController の内部変数・メソッドを安全に取得
        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        _holdTimerField = typeof(ShutterLeverController).GetField("holdTimer", flags);
        _isCompletedField = typeof(ShutterLeverController).GetField("isCompleted", flags);
        _applyProgressMethod = typeof(ShutterLeverController).GetMethod("ApplyProgress", flags);
    }

    public override void Spawned()
    {
        _isSpawned = true;
        _lastSentProgress = 0f;

        if (HasStateAuthority)
        {
            SyncedProgress = 0f;
            SyncedCompleted = false;
        }
        else if (SyncedProgress > 0f || SyncedCompleted)
        {
            ApplySyncedStateToLocal(SyncedProgress, SyncedCompleted);
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
    }

    private void LateUpdate()
    {
        if (!_isSpawned || _controller == null || Object == null || !Object.IsValid) return;

        float localTimer = (_holdTimerField != null) ? (float)_holdTimerField.GetValue(_controller) : 0f;
        bool localCompleted = (_isCompletedField != null) && (bool)_isCompletedField.GetValue(_controller);
        float duration = Mathf.Max(0.01f, _controller.holdDuration);
        float localProgress = localCompleted ? 1f : Mathf.Clamp01(localTimer / duration);

        // 自分の画面で進捗が進んだらサーバーへ報告
        if (localProgress > SyncedProgress + 0.01f && localProgress > _lastSentProgress + 0.01f)
        {
            _lastSentProgress = localProgress;
            if (HasStateAuthority)
            {
                UpdateServerProgress(localProgress);
            }
            else
            {
                RPC_ReportProgress(localProgress);
            }
        }
        // 他人の操作やサーバー側の進捗が自分より進んでいたら自分の画面にも反映
        else if (SyncedProgress > localProgress + 0.005f || (SyncedCompleted && !localCompleted))
        {
            ApplySyncedStateToLocal(SyncedProgress, SyncedCompleted);
            _lastSentProgress = SyncedProgress;
        }
    }

    [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
    private void RPC_ReportProgress(float progress)
    {
        UpdateServerProgress(progress);
    }

    private void UpdateServerProgress(float progress)
    {
        if (!HasStateAuthority) return;

        if (progress > SyncedProgress)
        {
            SyncedProgress = Mathf.Clamp01(progress);
        }

        if (SyncedProgress >= 0.999f)
        {
            SyncedProgress = 1f;
            SyncedCompleted = true;
        }
    }

    private void ApplySyncedStateToLocal(float progress, bool completed)
    {
        if (_controller == null) return;

        float duration = Mathf.Max(0.01f, _controller.holdDuration);

        if (_holdTimerField != null)
        {
            _holdTimerField.SetValue(_controller, progress * duration);
        }

        if (_isCompletedField != null && completed)
        {
            _isCompletedField.SetValue(_controller, true);
        }

        if (_applyProgressMethod != null)
        {
            _applyProgressMethod.Invoke(_controller, new object[] { progress });
        }
    }
}