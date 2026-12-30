using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class TitleButtonHover : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [Header("ägèkÅEåXÇ´")]
    [SerializeField] private float hoverScale = 1.08f;
    [SerializeField] private float pressedScale = 0.96f;
    [SerializeField] private float hoverTiltAngle = -2.0f;
    [SerializeField] private float smoothSpeed = 14f;

    [Header("ï∂éöêFÇÃïœâªÅiîCà”Åj")]
    [SerializeField] private TMP_Text labelText;
    [SerializeField] private Color normalTextColor = Color.white;
    [SerializeField] private Color hoverTextColor = new Color(1f, 0.85f, 0.35f, 1f);

    [Header("å¯â âπÅiîCà”Åj")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip hoverSfx;
    [SerializeField] private AudioClip clickSfx;

    private Button _button;
    private Vector3 _baseScale;
    private Quaternion _baseRotation;
    private bool _isHovered;
    private bool _isPressed;

    private void Awake()
    {
        _button = GetComponent<Button>();
        if (labelText == null) labelText = GetComponentInChildren<TMP_Text>(true);
        _baseScale = transform.localScale;
        _baseRotation = transform.localRotation;
    }

    private void OnDisable()
    {
        _isHovered = false;
        _isPressed = false;
        transform.localScale = _baseScale;
        transform.localRotation = _baseRotation;
        if (labelText != null) labelText.color = normalTextColor;
    }

    private void Update()
    {
        bool interactable = (_button == null || _button.interactable);
        bool activeHover = _isHovered && interactable;
        bool activePress = _isPressed && interactable;

        float targetScaleMul = activePress ? pressedScale : (activeHover ? hoverScale : 1f);
        float targetAngle = activeHover ? hoverTiltAngle : 0f;

        float lerp = 1f - Mathf.Exp(-smoothSpeed * Time.unscaledDeltaTime);
        transform.localScale = Vector3.Lerp(transform.localScale, _baseScale * targetScaleMul, lerp);
        transform.localRotation = Quaternion.Slerp(
            transform.localRotation,
            _baseRotation * Quaternion.Euler(0f, 0f, targetAngle),
            lerp
        );

        if (labelText != null)
        {
            Color targetColor = activeHover ? hoverTextColor : normalTextColor;
            labelText.color = Color.Lerp(labelText.color, targetColor, lerp);
        }
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _isHovered = true;
        if ((_button == null || _button.interactable) && audioSource != null && hoverSfx != null)
        {
            audioSource.PlayOneShot(hoverSfx);
        }
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _isHovered = false;
        _isPressed = false;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        _isPressed = true;
        if ((_button == null || _button.interactable) && audioSource != null && clickSfx != null)
        {
            audioSource.PlayOneShot(clickSfx);
        }
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        _isPressed = false;
    }
}