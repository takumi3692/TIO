
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class WeaponItem : MonoBehaviour
{
    public enum AttackType
    {
        Bat,
        Spear,
        Whip
    }

    [Header("Attack Type")]
    [SerializeField] private AttackType attackType;

    [Header("Weapon Settings")]
    public int damage = 25;
    public float attackRange = 1.5f;
    public float attackCooldown = 0.7f;

    [Header("Durability Settings")]
    [SerializeField] private int maxDurability = 30;
    private int currentDurability;

    public int CurrentDurability => currentDurability;
    public int MaxDurability => maxDurability;
    public bool IsBroken => currentDurability <= 0;

    [Header("Weapon Model")]
    [SerializeField] private Transform weaponModel;

    [Header("Bat Animation")]
    [SerializeField] private Vector3 batSwingRotation =
        new Vector3(-90f, 0f, 0f);
    [SerializeField] private float batSwingDuration = 0.2f;

    [Header("Spear Settings")]
    [SerializeField] private float spearRange = 3.5f;
    [SerializeField] private float spearRadius = 0.2f;
    [SerializeField] private float spearThrustDistance = 0.5f;
    [SerializeField] private float spearThrustDuration = 0.2f;
    [SerializeField] private Vector3 spearAttackRotation =
        new Vector3(0f, 0f, 90f);
    [SerializeField] private float spearRotateDuration = 0.05f;

    [Header("Whip Settings")]
    [SerializeField] private Vector3 whipHalfExtents =
        new Vector3(1.5f, 0.8f, 1.2f);
    [SerializeField] private float whipSwingAngle = 100f;
    [SerializeField] private float whipSwingDuration = 0.3f;
    [SerializeField] private Vector3 whipSwingAxis =
        new Vector3(0f, 0f, 1f);
    [SerializeField] private Vector3 whipAttackRotation =
        new Vector3(0f, 0f, 90f);    

    [SerializeField] private float whipRotateDuration = 0.05f;

    private Quaternion originalRotation;
    private Vector3 originalPosition;
    private Coroutine attackCoroutine;

    private void Awake()
    {
        currentDurability = maxDurability;

        if (weaponModel != null)
        {
            originalRotation = weaponModel.localRotation;
            originalPosition = weaponModel.localPosition;
        }
    }

    public void Attack(Transform cameraTransform)
    {
        if (cameraTransform == null || IsBroken)
            return;

        if (attackCoroutine != null)
            StopCoroutine(attackCoroutine);

        switch (attackType)
        {
            case AttackType.Bat:
                attackCoroutine = StartCoroutine(BatAttack(cameraTransform));
                break;

            case AttackType.Spear:
                attackCoroutine = StartCoroutine(SpearAttack(cameraTransform));
                break;

            case AttackType.Whip:
                attackCoroutine = StartCoroutine(WhipAttack(cameraTransform));
                break;
        }

        currentDurability--;

        Debug.Log("武器の耐久値：" + currentDurability);

        if (currentDurability <= 0)
            BreakWeapon();
    }

    // -------------------------
    // バット：振り下ろし
    // -------------------------
    private IEnumerator BatAttack(Transform cameraTransform)
    {
        AttackBat(cameraTransform);

        if (weaponModel != null)
        {
            // ① 振り下ろす
            Quaternion swingRotation =
                originalRotation * Quaternion.Euler(batSwingRotation);

            yield return AnimateRotation(
                originalRotation,
                swingRotation,
                batSwingDuration
            );

            // ② 元の構えに戻す
            yield return AnimateRotation(
                swingRotation,
                originalRotation,
                batSwingDuration
            );

            // 誤差をなくす
            weaponModel.localRotation = originalRotation;
        }

        attackCoroutine = null;
    }

    private void AttackBat(Transform cameraTransform)
    {
        if (Physics.SphereCast(
            cameraTransform.position,
            0.5f,
            cameraTransform.forward,
            out RaycastHit hit,
            attackRange,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore))
        {
            EnemyHealth enemy =
                hit.collider.GetComponentInParent<EnemyHealth>();

            if (enemy != null)
            {
                enemy.TakeDamage(damage);
                Debug.Log("バットで攻撃！ " + damage + " ダメージ！");
            }
        }
    }

    // -------------------------
    // 槍：前方への突き
    // -------------------------
    private IEnumerator SpearAttack(Transform cameraTransform)
    {
        // 攻撃判定は1回だけ
        AttackSpear(cameraTransform);

        if (weaponModel != null)
        {
            // 攻撃時だけ横向きにする
            Quaternion attackRotation =
                originalRotation * Quaternion.Euler(spearAttackRotation);

            yield return AnimateRotation(
                originalRotation,
                attackRotation,
                spearRotateDuration
            );

            // 横向きの状態で前方へ突く
            Vector3 thrustPosition =
                originalPosition + Vector3.forward * spearThrustDistance;

            // この処理の中で元の位置に戻る
            yield return AnimatePosition(
                originalPosition,
                thrustPosition,
                spearThrustDuration
            );

            // 元の持ち方に戻す
            yield return AnimateRotation(
                attackRotation,
                originalRotation,
                spearRotateDuration
            );
        }

        attackCoroutine = null;
    }

    private void AttackSpear(Transform cameraTransform)
    {
        if (Physics.SphereCast(
            cameraTransform.position,
            spearRadius,
            cameraTransform.forward,
            out RaycastHit hit,
            spearRange,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore))
        {
            EnemyHealth enemy =
                hit.collider.GetComponentInParent<EnemyHealth>();

            if (enemy != null)
            {
                enemy.TakeDamage(damage);
                Debug.Log("槍で突いた！ " + damage + " ダメージ！");
            }
        }
    }

    // -------------------------
    // 鞭：右から左への薙ぎ払い
    // -------------------------
    private IEnumerator WhipAttack(Transform cameraTransform)
    {
        if (weaponModel == null)
        {
            attackCoroutine = null;
            yield break;
        }

        Transform parent = weaponModel.parent;

        Vector3 startPosition = originalPosition;
        Quaternion startRotation = originalRotation;

        // 現在の待機時のワールド回転
        Quaternion baseWorldRotation =
            parent.rotation * startRotation;

        // 攻撃時だけ横向きにする
        Quaternion horizontalRotation =
            Quaternion.AngleAxis(90f, cameraTransform.forward)
            * baseWorldRotation;

        // カメラの上方向を軸に左右へ振る
        Quaternion rightRotation =
            Quaternion.AngleAxis(0f, cameraTransform.up)
            * horizontalRotation;

        Quaternion leftRotation =
            Quaternion.AngleAxis(150f, cameraTransform.up)
            * horizontalRotation;
        HashSet<EnemyHealth> damagedEnemies =
            new HashSet<EnemyHealth>();

        // ① 横向きに構える
        yield return AnimateWhipWorldRotation(
            parent,
            startRotation,
            rightRotation,
            cameraTransform,
            0.1f
        );

        // ② 右から左へ薙ぎ払う
        float timer = 0f;

        while (timer < whipSwingDuration)
        {
            timer += Time.deltaTime;

            float t = Mathf.SmoothStep(
                0f, 1f,
                Mathf.Clamp01(timer / whipSwingDuration)
            );

            Quaternion worldRotation =
                Quaternion.Slerp(rightRotation, leftRotation, t);

            weaponModel.localRotation =
                Quaternion.Inverse(parent.rotation) * worldRotation;

            CheckWhipHit(cameraTransform, damagedEnemies);

            yield return null;
        }

        // ③ 元の持ち方に戻す
        yield return AnimateWhipWorldRotation(
            parent,
            leftRotation,
            parent.rotation * startRotation,
            cameraTransform,
            0.12f
        );

        weaponModel.localPosition = startPosition;
        weaponModel.localRotation = startRotation;

        attackCoroutine = null;
    }

    // 鞭の回転を滑らかに補間
    private IEnumerator AnimateWhipWorldRotation(
        Transform parent,
        Quaternion start,
        Quaternion end,
        Transform cameraTransform,
        float duration)
    {
        float timer = 0f;

        while (timer < duration)
        {
            timer += Time.deltaTime;

            float t = Mathf.SmoothStep(
                0f, 1f,
                Mathf.Clamp01(timer / duration)
            );

            Quaternion worldRotation =
                Quaternion.Slerp(start, end, t);

            weaponModel.localRotation =
                Quaternion.Inverse(parent.rotation) * worldRotation;

            yield return null;
        }

        weaponModel.localRotation =
            Quaternion.Inverse(parent.rotation) * end;
    }



    private void CheckWhipHit(
        Transform cameraTransform,
        HashSet<EnemyHealth> damagedEnemies)
    {
        Quaternion rotation = Quaternion.Euler(
            0f,
            cameraTransform.eulerAngles.y,
            0f
        );

        Vector3 center =
            cameraTransform.position +
            rotation * new Vector3(0f, -0.2f, 1.2f);

        Collider[] hits = Physics.OverlapBox(
            center,
            whipHalfExtents,
            rotation,
            Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore
        );

        foreach (Collider hit in hits)
        {
            EnemyHealth enemy =
                hit.GetComponentInParent<EnemyHealth>();

            if (enemy != null && damagedEnemies.Add(enemy))
            {
                enemy.TakeDamage(damage);
                Debug.Log("鞭で薙ぎ払った！ " + damage + " ダメージ！");
            }
        }
    }

    // -------------------------
    // アニメーション共通処理
    // -------------------------
    private IEnumerator AnimateRotation(
        Quaternion start,
        Quaternion end,
        float duration)
    {
        float timer = 0f;

        while (timer < duration)
        {
            timer += Time.deltaTime;

            float t = Mathf.Clamp01(timer / duration);

            weaponModel.localRotation =
                Quaternion.Slerp(start, end, t);

            yield return null;
        }

        weaponModel.localRotation = end;
    }

    private IEnumerator AnimatePosition(
        Vector3 start,
        Vector3 end,
        float duration)
    {
        float timer = 0f;

        while (timer < duration)
        {
            timer += Time.deltaTime;

            float t = Mathf.Clamp01(timer / duration);

            weaponModel.localPosition =
                Vector3.Lerp(start, end, t);

            yield return null;
        }

        weaponModel.localPosition = end;

        yield return AnimatePositionReturn(end, start, duration);
    }

    private IEnumerator AnimatePositionReturn(
        Vector3 start,
        Vector3 end,
        float duration)
    {
        float timer = 0f;

        while (timer < duration)
        {
            timer += Time.deltaTime;

            float t = Mathf.Clamp01(timer / duration);

            weaponModel.localPosition =
                Vector3.Lerp(start, end, t);

            yield return null;
        }

        weaponModel.localPosition = originalPosition;
    }

    // -------------------------
    // 武器破壊
    // -------------------------
    private void BreakWeapon()
    {
        Debug.Log("武器が壊れました！");

        PlayerInventory inventory =
            GetComponentInParent<PlayerInventory>();

        if (inventory != null)
        {
            inventory.RemoveBrokenWeapon(this);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    // 攻撃範囲をSceneビューで表示
    private void OnDrawGizmosSelected()
    {
        if (attackType != AttackType.Whip)
            return;

        Gizmos.color = Color.yellow;

        Vector3 center = transform.position +
            transform.forward * 1.2f;

        Gizmos.DrawWireCube(
            center,
            whipHalfExtents * 2f
        );
    }
}
