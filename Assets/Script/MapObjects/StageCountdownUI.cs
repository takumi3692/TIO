using TMPro;
using UnityEngine;

public class StageCountdownUI : MonoBehaviour
{
    [Header("UI参照")]
    [SerializeField] private GameObject rootPanel;        // カウントダウン中だけ表示する親パネル（任意）
    [SerializeField] private TextMeshProUGUI countdownText;

    [Header("表示フォーマット")]
    [SerializeField] private string numberFormat = "発車まで {0}"; // 例: "発車まで {0}" → 発車まで 5, 発車まで 4...
    [SerializeField] private string transitionMessage = "発車！";
    [SerializeField] private bool showTransitionMessage = false;

    private void Awake()
    {
        HideUI();
    }

    public void OnCountdownStarted()
    {
        if (rootPanel != null)
        {
            rootPanel.SetActive(true);
        }

        if (countdownText != null)
        {
            countdownText.gameObject.SetActive(true);
        }
    }

    public void UpdateCountdownNumber(int secondsRemaining)
    {
        if (countdownText == null) return;

        int clamped = Mathf.Max(1, secondsRemaining);
        countdownText.text = string.Format(numberFormat, clamped);
    }

    public void OnCountdownCancelled()
    {
        HideUI();
    }

    public void OnStageTransition()
    {
        if (showTransitionMessage && countdownText != null)
        {
            countdownText.text = transitionMessage;
            return;
        }

        HideUI();
    }

    private void HideUI()
    {
        if (countdownText != null)
        {
            countdownText.text = string.Empty;
            countdownText.gameObject.SetActive(false);
        }

        if (rootPanel != null)
        {
            rootPanel.SetActive(false);
        }
    }
}