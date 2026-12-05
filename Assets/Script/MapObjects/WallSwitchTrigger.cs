using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class WallSwitchTrigger : MonoBehaviour
{
    [Header("連動する中央の移動ゾーン")]
    [SerializeField] private StageExitZone exitZone;

    [Header("インタラクト設定")]
    [SerializeField] private KeyCode interactKey = KeyCode.E;
    [SerializeField] private string playerTag = "Player";
    [SerializeField] private GameObject promptUI;

    [Header("スイッチの見た目（任意）")]
    [SerializeField] private Renderer switchRenderer;
    [SerializeField] private Color pressedColor = Color.green;

    private bool isPressed = false;
    private bool hasPlayerInside = false;

    private void Start()
    {
        if (promptUI != null && !isPressed)
        {
            promptUI.SetActive(false);
        }
    }

    private void Update()
    {
        if (isPressed) return;

        if (hasPlayerInside && IsInteractPressedThisFrame())
        {
            Debug.Log("[WallSwitch] Eキー入力を検知！スイッチを押します");
            PressSwitch();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (isPressed) return;

        if (IsPlayer(other))
        {
            hasPlayerInside = true;
            SetPromptVisible(true);
            Debug.Log($"[WallSwitch] プレイヤーが範囲内に入りました: {other.name}");
        }
    }

    private void OnTriggerStay(Collider other)
    {
        if (isPressed) return;

        if (IsPlayer(other))
        {
            hasPlayerInside = true;
            SetPromptVisible(true);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (IsPlayer(other))
        {
            hasPlayerInside = false;
            SetPromptVisible(false);
        }
    }

    private bool IsInteractPressedThisFrame()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
        {
            return true;
        }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(interactKey))
        {
            return true;
        }
#endif
        return false;
    }

    private bool IsPlayer(Collider col)
    {
        if (col == null) return false;
        if (col.CompareTag(playerTag)) return true;
        if (col.transform.root != null && col.transform.root.CompareTag(playerTag)) return true;
        return false;
    }

    private void SetPromptVisible(bool visible)
    {
        if (promptUI != null)
        {
            promptUI.SetActive(visible);
        }
    }

    public void PressSwitch()
    {
        if (isPressed) return;
        isPressed = true;
        hasPlayerInside = false;

        SetPromptVisible(false);

        if (switchRenderer != null)
        {
            switchRenderer.material.color = pressedColor;
        }

        if (exitZone != null)
        {
            Debug.Log("[WallSwitch] StageExitZone.EnableZone() を呼び出します");
            exitZone.EnableZone();
        }
        else
        {
            Debug.LogWarning("[WallSwitch] exitZone が未設定です！");
        }
    }
}