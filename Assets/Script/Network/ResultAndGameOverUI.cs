using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ResultAndGameOverUI : MonoBehaviour
{
    [Header("画面モード設定（Result/Shop画面ならfalse、GameOver画面ならtrue）")]
    [SerializeField] private bool isGameOverScreen = false;

    [Header("次へ進むボタンの遷移先シーン番号（4=5,Stage(次の日) / 3=4,Base(ショップ)）")]
    [SerializeField] private int nextSceneIndex = NetworkManager.STAGE_SCENE_INDEX;

    [Header("UI要素")]
    [SerializeField] private TMP_Text resultSummaryText;
    [SerializeField] private Button nextDayButton;        // ショップへ / 次の日へボタン（ホストのみ有効）
    [SerializeField] private Button returnToTitleButton;  // タイトルへ戻るボタン

    private void Start()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        bool isHost = NetworkManager.Instance != null &&
                      NetworkManager.Instance.Runner != null &&
                      NetworkManager.Instance.Runner.IsServer;

        if (resultSummaryText != null)
        {
            if (isGameOverScreen)
            {
                string reasonLine = string.IsNullOrEmpty(GameProgressData.LastEndReason)
                    ? ""
                    : $"理由: {GameProgressData.LastEndReason}\n\n";

                resultSummaryText.text =
                    $"GAME OVER\n\n" +
                    reasonLine +
                    $"到達日数: Day {GameProgressData.CurrentDay}\n" +
                    $"最終スコア: {GameProgressData.DeliveredAmount} / 目標 {GameProgressData.CurrentQuota}";
            }
            else
            {
                resultSummaryText.text =
                    $"Day {GameProgressData.CurrentDay - 1} クリア！\n\n" +
                    $"達成スコア: {GameProgressData.PreviousDelivered} / 目標 {GameProgressData.PreviousQuota}\n" +
                    $"現在のチーム所持金: {GameProgressData.TeamCredits}\n" +
                    $"次の目標（Day {GameProgressData.CurrentDay}）: {GameProgressData.CurrentQuota}";
            }
        }

        if (nextDayButton != null)
        {
            nextDayButton.gameObject.SetActive(!isGameOverScreen && isHost);
            nextDayButton.onClick.AddListener(OnClickNextScene);
        }

        if (returnToTitleButton != null)
        {
            returnToTitleButton.onClick.AddListener(OnClickReturnToTitle);
        }
    }

    private void OnClickNextScene()
    {
        nextDayButton.interactable = false;
        NetworkManager.Instance.LoadSceneWithLoadingScreen(nextSceneIndex);
    }

    private async void OnClickReturnToTitle()
    {
        returnToTitleButton.interactable = false;
        GameProgressData.ResetNewGame();
        if (NetworkManager.Instance != null)
        {
            await NetworkManager.Instance.LeaveSessionAndReturnToTitle();
        }
    }
}