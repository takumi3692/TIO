
using UnityEngine;
using UnityEngine.InputSystem;

public class WeaponAttack : MonoBehaviour
{
    [Header("Camera")]
    [SerializeField] private Camera playerCamera;

    [Header("Arm Blade")]
    [SerializeField] private WeaponItem armBlade;

    [Header("Player Animation")]
    [SerializeField] private Animator playerAnimator;

    private PlayerInventory inventory;
    private float nextAttackTime;

    private void Awake()
    {
        // インベントリを取得
        inventory = GetComponent<PlayerInventory>();

        // カメラを自動取得
        if (playerCamera == null)
            playerCamera = GetComponentInChildren<Camera>();

        // プレイヤーのAnimatorを自動取得
        if (playerAnimator == null)
            playerAnimator = GetComponentInChildren<Animator>();
    }

    private void Update()
    {
        if (Mouse.current == null) return;

        // 左クリックで攻撃
        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            TryAttack();
        }
    }

    private void TryAttack()
    {
        // 攻撃クールダウン中は何もしない
        if (Time.time < nextAttackTime) return;

        if (inventory == null || playerCamera == null) return;

        // 現在選択中の通常武器を取得
        WeaponItem weapon = inventory.GetSelectedWeapon();

        // 通常武器を選択している場合
        if (weapon != null)
        {
            nextAttackTime = Time.time + weapon.attackCooldown;

            Debug.Log("通常武器で攻撃！");

            // 通常武器の攻撃を優先
            weapon.Attack(playerCamera.transform);

            return;
        }

        // アイテムを選択している場合
        // 通常アイテムの投げる処理はPlayerInventory側に任せる
        if (inventory.HasSelectedItem())
        {
            return;
        }

        // 何も選択していない場合は腕ブレードで攻撃
        AttackArmBlade();
    }

    private void AttackArmBlade()
    {
        if (armBlade == null)
        {
            Debug.LogWarning("腕ブレードが設定されていません！");
            return;
        }

        // 攻撃クールダウンを設定
        nextAttackTime = Time.time + armBlade.attackCooldown;

        Debug.Log("腕ブレードで攻撃！");

        // 攻撃アニメーションを再生
        if (playerAnimator != null)
        {
            playerAnimator.SetTrigger("ArmBladeAttack");
        }
        else
        {
            Debug.LogWarning("Player Animatorが設定されていません！");
        }

        // 腕ブレードの攻撃処理
        armBlade.Attack(playerCamera.transform);
    }
}
