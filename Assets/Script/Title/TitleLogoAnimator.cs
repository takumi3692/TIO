using UnityEngine;

public class TitleLogoAnimator : MonoBehaviour
{
    [Header("上下浮遊（UIはピクセル、3Dはメートル単位）")]
    [SerializeField] private float floatAmplitude = 8f;
    [SerializeField] private float floatSpeed = 1.6f;

    [Header("呼吸するような拡縮")]
    [SerializeField] private float scaleAmplitude = 0.03f;
    [SerializeField] private float scaleSpeed = 1.2f;

    [Header("わずかな傾き（度）")]
    [SerializeField] private float tiltAngle = 1.5f;
    [SerializeField] private float tiltSpeed = 0.9f;

    [Header("不定期の一瞬震え・グリッチ演出")]
    [SerializeField] private bool enableGlitch = true;
    [SerializeField] private float glitchMinInterval = 2.5f;
    [SerializeField] private float glitchMaxInterval = 6.0f;
    [SerializeField] private float glitchPositionStrength = 6f; // 3Dなら0.03〜0.08程度に下げる
    [SerializeField] private float glitchRotationStrength = 2.5f;

    private RectTransform _rectTransform;
    private Vector3 _basePosition;
    private Vector3 _baseScale;
    private Quaternion _baseRotation;
    private float _phaseOffset;
    private float _glitchCooldown;
    private float _glitchRemaining;

    private void Awake()
    {
        _rectTransform = GetComponent<RectTransform>();
        _basePosition = (_rectTransform != null) ? (Vector3)_rectTransform.anchoredPosition : transform.localPosition;
        _baseScale = transform.localScale;
        _baseRotation = transform.localRotation;
        _phaseOffset = Random.Range(0f, Mathf.PI * 2f);
        _glitchCooldown = Random.Range(glitchMinInterval, glitchMaxInterval);
    }

    private void OnDisable()
    {
        ApplyTransform(_basePosition, _baseScale, _baseRotation);
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float t = Time.unscaledTime + _phaseOffset;

        float bobY = Mathf.Sin(t * floatSpeed) * floatAmplitude;
        float scaleMul = 1f + Mathf.Sin(t * scaleSpeed) * scaleAmplitude;
        float rotZ = Mathf.Sin(t * tiltSpeed) * tiltAngle;

        Vector3 offset = new Vector3(0f, bobY, 0f);

        if (enableGlitch)
        {
            _glitchCooldown -= dt;
            if (_glitchCooldown <= 0f)
            {
                _glitchRemaining = Random.Range(0.05f, 0.14f);
                _glitchCooldown = Random.Range(glitchMinInterval, glitchMaxInterval);
            }

            if (_glitchRemaining > 0f)
            {
                _glitchRemaining -= dt;
                offset.x += Random.Range(-glitchPositionStrength, glitchPositionStrength);
                offset.y += Random.Range(-glitchPositionStrength, glitchPositionStrength);
                rotZ += Random.Range(-glitchRotationStrength, glitchRotationStrength);
            }
        }

        ApplyTransform(
            _basePosition + offset,
            _baseScale * scaleMul,
            _baseRotation * Quaternion.Euler(0f, 0f, rotZ)
        );
    }

    private void ApplyTransform(Vector3 pos, Vector3 scale, Quaternion rot)
    {
        if (_rectTransform != null)
        {
            _rectTransform.anchoredPosition = pos;
        }
        else
        {
            transform.localPosition = pos;
        }
        transform.localScale = scale;
        transform.localRotation = rot;
    }
}