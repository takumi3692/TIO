using UnityEngine;

[RequireComponent(typeof(Light))]
public class TitleLightFlicker : MonoBehaviour
{
    [Header("ベース揺れ")]
    [SerializeField] private float pulseAmount = 0.08f;
    [SerializeField] private float pulseSpeed = 2.0f;

    [Header("不定期の明滅（蛍光灯・ランプ感）")]
    [SerializeField] private bool enableFlickerBurst = true;
    [SerializeField] private float minBurstInterval = 2.0f;
    [SerializeField] private float maxBurstInterval = 7.0f;
    [SerializeField] private float minFlickerMultiplier = 0.15f;
    [SerializeField] private float smoothSpeed = 20f;

    private Light _light;
    private float _baseIntensity;
    private float _targetIntensity;
    private float _burstCooldown;
    private float _burstRemaining;
    private float _phaseOffset;

    private void Awake()
    {
        _light = GetComponent<Light>();
        _baseIntensity = _light.intensity;
        _targetIntensity = _baseIntensity;
        _phaseOffset = Random.Range(0f, 100f);
        _burstCooldown = Random.Range(minBurstInterval, maxBurstInterval);
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float t = Time.unscaledTime + _phaseOffset;

        float pulse = 1f + Mathf.Sin(t * pulseSpeed) * pulseAmount;
        _targetIntensity = _baseIntensity * pulse;

        if (enableFlickerBurst)
        {
            _burstCooldown -= dt;
            if (_burstCooldown <= 0f)
            {
                _burstRemaining = Random.Range(0.08f, 0.35f);
                _burstCooldown = Random.Range(minBurstInterval, maxBurstInterval);
            }

            if (_burstRemaining > 0f)
            {
                _burstRemaining -= dt;
                float mul = Random.value > 0.45f ? minFlickerMultiplier : 1.0f;
                _targetIntensity = _baseIntensity * mul;
            }
        }

        float lerp = 1f - Mathf.Exp(-smoothSpeed * dt);
        _light.intensity = Mathf.Lerp(_light.intensity, _targetIntensity, lerp);
    }
}