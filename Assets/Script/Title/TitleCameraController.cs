using UnityEngine;
using UnityEngine.InputSystem;

public class TitleCameraController : MonoBehaviour
{
    [Header("カメラアングル（空欄なら開始時のカメラ位置を基準にする）")]
    [SerializeField] private Transform titleViewPoint;
    [SerializeField] private Transform serverSelectViewPoint;

    [Header("連動するサーバー選択パネル（TitleSceneUIと同じものを指定）")]
    [SerializeField] private GameObject serverSelectPanel;
    [SerializeField] private float viewTransitionSpeed = 3.5f;

    [Header("マウス追従（パララックス）")]
    [SerializeField] private Vector2 parallaxRotation = new Vector2(1.8f, 2.8f); // 上下・左右の最大角度
    [SerializeField] private Vector2 parallaxPosition = new Vector2(0.15f, 0.08f);
    [SerializeField] private float parallaxSmooth = 4.0f;

    [Header("呼吸するようなカメラの揺れ")]
    [SerializeField] private float swaySpeed = 0.45f;
    [SerializeField] private Vector3 swayPositionAmount = new Vector3(0.05f, 0.07f, 0.02f);
    [SerializeField] private Vector3 swayRotationAmount = new Vector3(0.45f, 0.6f, 0.35f);

    private Vector3 _initialPos;
    private Quaternion _initialRot;
    private Vector3 _currentAnchorPos;
    private Quaternion _currentAnchorRot;
    private Vector2 _smoothedMouse;

    private void Awake()
    {
        _initialPos = transform.position;
        _initialRot = transform.rotation;
        _currentAnchorPos = (titleViewPoint != null) ? titleViewPoint.position : _initialPos;
        _currentAnchorRot = (titleViewPoint != null) ? titleViewPoint.rotation : _initialRot;
    }

    private void Start()
    {
        bool showServerView = serverSelectPanel != null && serverSelectPanel.activeInHierarchy;
        Transform target = GetTargetView(showServerView);
        _currentAnchorPos = (target != null) ? target.position : _initialPos;
        _currentAnchorRot = (target != null) ? target.rotation : _initialRot;
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float t = Time.unscaledTime;

        // 1. パネル表示状態に応じてカメラの基準アングルを滑らかに移動
        bool showServerView = serverSelectPanel != null && serverSelectPanel.activeInHierarchy;
        Transform target = GetTargetView(showServerView);
        Vector3 targetPos = (target != null) ? target.position : _initialPos;
        Quaternion targetRot = (target != null) ? target.rotation : _initialRot;

        float anchorLerp = 1f - Mathf.Exp(-viewTransitionSpeed * dt);
        _currentAnchorPos = Vector3.Lerp(_currentAnchorPos, targetPos, anchorLerp);
        _currentAnchorRot = Quaternion.Slerp(_currentAnchorRot, targetRot, anchorLerp);

        // 2. マウス位置を -1〜1 に正規化して滑らかに追従
        Vector2 targetMouse = Vector2.zero;
        if (Mouse.current != null && Screen.width > 0 && Screen.height > 0)
        {
            Vector2 pos = Mouse.current.position.ReadValue();
            targetMouse.x = Mathf.Clamp((pos.x / Screen.width) * 2f - 1f, -1f, 1f);
            targetMouse.y = Mathf.Clamp((pos.y / Screen.height) * 2f - 1f, -1f, 1f);
        }

        float mouseLerp = 1f - Mathf.Exp(-parallaxSmooth * dt);
        _smoothedMouse = Vector2.Lerp(_smoothedMouse, targetMouse, mouseLerp);

        // 3. 周期が少し違うSin波を重ねて自然な揺れを作る
        Vector3 swayPos = new Vector3(
            Mathf.Sin(t * swaySpeed * 1.13f) * swayPositionAmount.x,
            Mathf.Sin(t * swaySpeed * 0.87f) * swayPositionAmount.y,
            Mathf.Cos(t * swaySpeed * 0.61f) * swayPositionAmount.z
        );

        Vector3 swayRot = new Vector3(
            Mathf.Sin(t * swaySpeed * 0.79f) * swayRotationAmount.x,
            Mathf.Cos(t * swaySpeed * 1.07f) * swayRotationAmount.y,
            Mathf.Sin(t * swaySpeed * 0.53f) * swayRotationAmount.z
        );

        Vector3 localOffset = swayPos + new Vector3(
            _smoothedMouse.x * parallaxPosition.x,
            _smoothedMouse.y * parallaxPosition.y,
            0f
        );

        transform.position = _currentAnchorPos + (_currentAnchorRot * localOffset);

        float pitch = -_smoothedMouse.y * parallaxRotation.x + swayRot.x;
        float yaw = _smoothedMouse.x * parallaxRotation.y + swayRot.y;
        float roll = swayRot.z;
        transform.rotation = _currentAnchorRot * Quaternion.Euler(pitch, yaw, roll);
    }

    private Transform GetTargetView(bool showServerView)
    {
        if (showServerView && serverSelectViewPoint != null)
        {
            return serverSelectViewPoint;
        }
        return titleViewPoint;
    }
}