using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class LoadingScreenUI : MonoBehaviour
{
    [Header("テキスト表示（任意）")]
    [SerializeField] private TMP_Text loadingTitleText;   // 「Now Loading...」用
    [SerializeField] private TMP_Text subStatusText;      // 「読み込み中...」用
    [SerializeField] private TMP_Text progressPercentText;// 「75%」用
    [SerializeField] private TMP_Text tipsText;           // ワンポイントヒント用

    [Header("アニメーション要素（任意）")]
    [SerializeField] private RectTransform spinnerIcon;   // くるくる回るアイコン
    [SerializeField] private float spinnerSpeed = 240f;
    [SerializeField] private Slider progressSlider;       // 進捗バー（Sliderを使う場合）
    [SerializeField] private Image progressFillImage;     // 進捗バー（Image Filledを使う場合）

    [Header("表示文言設定")]
    [SerializeField] private string baseTitle = "Now Loading";
    [SerializeField] private string baseSubStatus = "読み込み中";

    [TextArea(2, 3)]
    [SerializeField]
    private string[] tipsList = new string[]
    {
        "お宝を納品して目標額を達成しよう！",
        "脱出エリアに入るとカウントダウンが始まる！",
        "ショップの闇商人で武器を購入できる！",
        "ショップの医者で腕ブレードや所持枠を改造できる！",
        "アイテムを投げて敵にぶつけることもできる！",
        "全員が揃ったらスイッチを押して出発しよう！"
    };

    private float _elapsedTime = 0f;
    private float _currentProgress = 0f;

    private void Start()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = false;

        if (tipsText != null && tipsList != null && tipsList.Length > 0)
        {
            int index = Random.Range(0, tipsList.Length);
            tipsText.text = tipsList[index];
        }

        UpdateProgressVisual(0f);
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        _elapsedTime += dt;

        // 1. 回転アイコンを回す
        if (spinnerIcon != null)
        {
            spinnerIcon.Rotate(0f, 0f, -spinnerSpeed * dt);
        }

        // 2. ドットアニメーション（. -> .. -> ...）
        int dotCount = Mathf.FloorToInt(_elapsedTime * 2.5f) % 4;
        string dots = new string('.', dotCount);

        if (loadingTitleText != null)
        {
            loadingTitleText.text = baseTitle + dots;
        }

        if (subStatusText != null)
        {
            subStatusText.text = baseSubStatus + dots;
        }

        // 3. スムーズに伸びるローディングゲージ（92%付近まで自然に上昇）
        float target = (_elapsedTime < 1.2f)
            ? Mathf.Lerp(0f, 0.75f, _elapsedTime / 1.2f)
            : Mathf.Lerp(0.75f, 0.95f, (_elapsedTime - 1.2f) / 3.0f);

        _currentProgress = Mathf.MoveTowards(_currentProgress, Mathf.Clamp(target, 0f, 0.95f), dt * 0.8f);
        UpdateProgressVisual(_currentProgress);
    }

    private void UpdateProgressVisual(float value)
    {
        if (progressSlider != null)
        {
            progressSlider.value = value;
        }

        if (progressFillImage != null)
        {
            progressFillImage.fillAmount = value;
        }

        if (progressPercentText != null)
        {
            progressPercentText.text = $"{Mathf.RoundToInt(value * 100f)}%";
        }
    }
}