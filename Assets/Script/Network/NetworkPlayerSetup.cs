using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;

public class NetworkPlayerSetup : NetworkBehaviour
{
    [Header("実際に移動・回転するキャラクター本体（子のFirstPersonControllerを指定）")]
    [SerializeField] private Transform characterRoot;

    [Header("キャラクターのAnimator（PrototypeCharacterのAnimatorを指定）")]
    [SerializeField] private Animator characterAnimator;

    [Header("自分のキャラの時だけONにするオブジェクト（CameraParent, 自分用UI Canvasなど）")]
    [SerializeField] private GameObject[] localOnlyObjects;

    [Header("自分のキャラの時だけONにするスクリプト（手動追加用）")]
    [SerializeField] private UnityEngine.Behaviour[] localOnlyComponents;

    [Networked] private Vector3 SyncedPosition { get; set; }
    [Networked] private Quaternion SyncedRotation { get; set; }
    [Networked] private float SyncedSpeed { get; set; }
    [Networked] private NetworkBool SyncedIsSprinting { get; set; }
    [Networked] private NetworkBool SyncedIsGrounded { get; set; }

    private bool _isInitialized = false;

    public void InitializeSpawnTransform(Vector3 pos, Quaternion rot)
    {
        SyncedPosition = pos;
        SyncedRotation = rot;
    }

    public override void Spawned()
    {
        if (characterRoot == null)
        {
            CharacterController cc = GetComponentInChildren<CharacterController>(true);
            characterRoot = (cc != null) ? cc.transform : transform;
        }

        if (characterAnimator == null)
        {
            characterAnimator = GetComponentInChildren<Animator>(true);
        }

        bool isLocalPlayer = HasInputAuthority;

        if (localOnlyObjects != null)
        {
            foreach (var obj in localOnlyObjects)
            {
                if (obj != null) obj.SetActive(isLocalPlayer);
            }
        }

        if (localOnlyComponents != null)
        {
            foreach (var comp in localOnlyComponents)
            {
                if (comp != null) comp.enabled = isLocalPlayer;
            }
        }

        MonoBehaviour[] allScripts = GetComponentsInChildren<MonoBehaviour>(true);
        foreach (var script in allScripts)
        {
            if (script == null) continue;
            if (script is NetworkBehaviour) continue;

            string ns = script.GetType().Namespace;
            if (!string.IsNullOrEmpty(ns) && (ns.StartsWith("UnityEngine") || ns.StartsWith("TMPro") || ns.StartsWith("Fusion")))
            {
                continue;
            }

            script.enabled = isLocalPlayer;
        }

        if (characterAnimator != null)
        {
            characterAnimator.enabled = true;
        }

        Camera[] cameras = GetComponentsInChildren<Camera>(true);
        foreach (var cam in cameras)
        {
            if (isLocalPlayer)
            {
                Transform current = cam.transform;
                while (current != null && current != transform)
                {
                    if (!current.gameObject.activeSelf)
                    {
                        current.gameObject.SetActive(true);
                    }
                    current = current.parent;
                }
            }

            cam.enabled = isLocalPlayer;
            var listener = cam.GetComponent<AudioListener>();
            if (listener != null) listener.enabled = isLocalPlayer;

            if (!isLocalPlayer)
            {
                cam.gameObject.SetActive(false);
            }
        }

        ApplyTransformSafely(SyncedPosition, SyncedRotation);
        _isInitialized = true;

        if (isLocalPlayer)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void ApplyTransformSafely(Vector3 targetPos, Quaternion targetRot)
    {
        var cc = characterRoot.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        characterRoot.position = targetPos;
        characterRoot.rotation = targetRot;
        Physics.SyncTransforms();

        if (cc != null) cc.enabled = true;
    }

    public override void FixedUpdateNetwork()
    {
        if (!_isInitialized) return;

        if (HasInputAuthority && characterRoot != null)
        {
            float currentSpeed = 0f;
            bool currentSprint = false;
            bool currentGrounded = true;

            if (characterAnimator != null)
            {
                currentSpeed = characterAnimator.GetFloat("Speed");
                currentSprint = characterAnimator.GetBool("IsSprinting");
                currentGrounded = characterAnimator.GetBool("IsGrounded");
            }

            if (HasStateAuthority)
            {
                SyncedPosition = characterRoot.position;
                SyncedRotation = characterRoot.rotation;
                SyncedSpeed = currentSpeed;
                SyncedIsSprinting = currentSprint;
                SyncedIsGrounded = currentGrounded;
            }
            else
            {
                RPC_UpdateState(characterRoot.position, characterRoot.rotation, currentSpeed, currentSprint, currentGrounded);
            }
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void RPC_UpdateState(Vector3 pos, Quaternion rot, float speed, NetworkBool isSprinting, NetworkBool isGrounded)
    {
        SyncedPosition = pos;
        SyncedRotation = rot;
        SyncedSpeed = speed;
        SyncedIsSprinting = isSprinting;
        SyncedIsGrounded = isGrounded;
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.All)]
    private void RPC_TriggerJump()
    {
        if (HasInputAuthority) return;
        if (characterAnimator != null)
        {
            characterAnimator.SetTrigger("Jump");
        }
    }

    private void Update()
    {
        if (!_isInitialized) return;

        if (HasInputAuthority)
        {
            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame && SyncedIsGrounded)
            {
                RPC_TriggerJump();
            }
        }
        else if (characterRoot != null)
        {
            characterRoot.position = Vector3.Lerp(characterRoot.position, SyncedPosition, Time.deltaTime * 15f);
            characterRoot.rotation = Quaternion.Slerp(characterRoot.rotation, SyncedRotation, Time.deltaTime * 15f);

            if (characterAnimator != null)
            {
                characterAnimator.SetFloat("Speed", SyncedSpeed);
                characterAnimator.SetBool("IsSprinting", SyncedIsSprinting);
                characterAnimator.SetBool("IsGrounded", SyncedIsGrounded);
            }
        }
    }
}