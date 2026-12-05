using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

public class StageExitZone : MonoBehaviour
{
    [Header("タグ設定")]
    [SerializeField] private string playerTag = "Player";

    [Header("光らせる足元オブジェクト / エフェクト")]
    [SerializeField] private GameObject glowObject;
    [SerializeField] private Light zoneLight;
    [SerializeField] private Renderer floorRenderer;
    [SerializeField] private Color activeEmissionColor = Color.cyan;
    [SerializeField] private float emissionIntensity = 2.0f;

    [Header("カウントダウン設定")]
    [SerializeField] private float countdownDuration = 5.0f;
    [SerializeField] private bool resetIfPlayerLeaves = true;

    [Header("移動先シーン（任意）")]
    [SerializeField] private string nextSceneName = "";

    [Header("イベント連携（UI表示や演出用）")]
    public UnityEvent onZoneEnabled;
    public UnityEvent onCountdownStarted;
    public UnityEvent onCountdownCancelled;
    public UnityEvent<int> onCountdownTick;
    public UnityEvent onStageTransition;

    private bool isZoneEnabled = false;
    private readonly HashSet<GameObject> playersInZone = new HashSet<GameObject>();
    private Coroutine countdownCoroutine;

    private void Start()
    {
        SetGlowing(false);
    }

    public void EnableZone()
    {
        if (isZoneEnabled) return;
        isZoneEnabled = true;

        Debug.Log("[StageExitZone] 中央ゾーンが有効化されました！");
        SetGlowing(true);
        onZoneEnabled?.Invoke();

        EvaluatePlayersInZone();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!isZoneEnabled) return;

        GameObject player = ResolvePlayerRoot(other);
        if (player != null && playersInZone.Add(player))
        {
            Debug.Log($"[StageExitZone] ゾーン入室: {player.name} (ゾーン内 {playersInZone.Count}/{CountPlayersInMap()})");
            EvaluatePlayersInZone();
        }
    }

    private void OnTriggerExit(Collider other)
    {
        GameObject player = ResolvePlayerRoot(other);
        if (player != null && playersInZone.Remove(player))
        {
            Debug.Log($"[StageExitZone] ゾーン退出: {player.name} (ゾーン内 {playersInZone.Count}/{CountPlayersInMap()})");
            if (resetIfPlayerLeaves && countdownCoroutine != null)
            {
                StopCountdown();
                Debug.Log("[StageExitZone] プレイヤーが抜けたためカウントダウンをキャンセルしました");
                onCountdownCancelled?.Invoke();
            }
        }
    }

    private GameObject ResolvePlayerRoot(Collider col)
    {
        if (col.CompareTag(playerTag))
            return col.gameObject;

        if (col.transform.root != null && col.transform.root.CompareTag(playerTag))
            return col.transform.root.gameObject;

        return null;
    }

    private void EvaluatePlayersInZone()
    {
        if (!isZoneEnabled) return;

        int totalPlayersInMap = CountPlayersInMap();
        CleanDestroyedPlayers();

        Debug.Log($"[StageExitZone] 人数判定: {playersInZone.Count} / {totalPlayersInMap}");

        if (totalPlayersInMap > 0 && playersInZone.Count >= totalPlayersInMap)
        {
            if (countdownCoroutine == null)
            {
                countdownCoroutine = StartCoroutine(CountdownRoutine());
            }
        }
    }

    private int CountPlayersInMap()
    {
        GameObject[] players = GameObject.FindGameObjectsWithTag(playerTag);
        return players.Length;
    }

    private void CleanDestroyedPlayers()
    {
        playersInZone.RemoveWhere(p => p == null);
    }

    private IEnumerator CountdownRoutine()
    {
        Debug.Log("[StageExitZone] 5秒カウントダウン開始！");
        onCountdownStarted?.Invoke();

        float remaining = countdownDuration;
        int lastShownSecond = Mathf.CeilToInt(remaining);
        Debug.Log($"[StageExitZone] カウント: {lastShownSecond}");
        onCountdownTick?.Invoke(lastShownSecond);

        while (remaining > 0f)
        {
            int totalPlayers = CountPlayersInMap();
            CleanDestroyedPlayers();

            if (totalPlayers <= 0 || playersInZone.Count < totalPlayers)
            {
                if (resetIfPlayerLeaves)
                {
                    countdownCoroutine = null;
                    Debug.Log("[StageExitZone] 人数条件を満たさなくなったためカウント中断");
                    onCountdownCancelled?.Invoke();
                    yield break;
                }
            }

            remaining -= Time.deltaTime;
            int currentSecond = Mathf.Max(0, Mathf.CeilToInt(remaining));

            if (currentSecond != lastShownSecond && currentSecond > 0)
            {
                lastShownSecond = currentSecond;
                Debug.Log($"[StageExitZone] カウント: {currentSecond}");
                onCountdownTick?.Invoke(currentSecond);
            }

            yield return null;
        }

        countdownCoroutine = null;
        CompleteStageTransition();
    }

    private void StopCountdown()
    {
        if (countdownCoroutine != null)
        {
            StopCoroutine(countdownCoroutine);
            countdownCoroutine = null;
        }
    }

    private void CompleteStageTransition()
    {
        Debug.Log("[StageExitZone] カウントダウン完了！ステージ移動処理を実行します");
        onStageTransition?.Invoke();

        if (!string.IsNullOrEmpty(nextSceneName))
        {
            SceneManager.LoadScene(nextSceneName);
        }
    }

    private void SetGlowing(bool glow)
    {
        if (glowObject != null)
        {
            glowObject.SetActive(glow);
        }

        if (zoneLight != null)
        {
            zoneLight.enabled = glow;
        }

        if (floorRenderer != null)
        {
            Material mat = floorRenderer.material;
            if (glow)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", activeEmissionColor * emissionIntensity);
            }
            else
            {
                mat.SetColor("_EmissionColor", Color.black);
            }
        }
    }
}