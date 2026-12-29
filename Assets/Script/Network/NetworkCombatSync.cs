using System.Collections;
using System.Reflection;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;

public class NetworkCombatSync : NetworkBehaviour
{
    private PlayerInventory _inventory;
    private PlayerHealth _playerHealth;
    private WeaponAttack _weaponAttack;
    private Animator _animator;

    private FieldInfo _attackTypeField;
    private FieldInfo _weaponModelField;
    private FieldInfo _armBladeField;
    private FieldInfo _batSwingRotField;
    private FieldInfo _batSwingDurField;
    private FieldInfo _spearAttackRotField;
    private FieldInfo _spearRotDurField;
    private FieldInfo _spearThrustDistField;
    private FieldInfo _spearThrustDurField;
    private FieldInfo _whipSwingDurField;

    private float _nextSwingSyncTime = 0f;
    private bool _isSpawned = false;

    private void Awake()
    {
        _inventory = GetComponentInChildren<PlayerInventory>(true);
        _playerHealth = GetComponentInChildren<PlayerHealth>(true);
        _weaponAttack = GetComponentInChildren<WeaponAttack>(true);
        _animator = GetComponentInChildren<Animator>(true);

        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        _attackTypeField = typeof(WeaponItem).GetField("attackType", flags);
        _weaponModelField = typeof(WeaponItem).GetField("weaponModel", flags);
        _armBladeField = typeof(WeaponAttack).GetField("armBlade", flags);

        _batSwingRotField = typeof(WeaponItem).GetField("batSwingRotation", flags);
        _batSwingDurField = typeof(WeaponItem).GetField("batSwingDuration", flags);
        _spearAttackRotField = typeof(WeaponItem).GetField("spearAttackRotation", flags);
        _spearRotDurField = typeof(WeaponItem).GetField("spearRotateDuration", flags);
        _spearThrustDistField = typeof(WeaponItem).GetField("spearThrustDistance", flags);
        _spearThrustDurField = typeof(WeaponItem).GetField("spearThrustDuration", flags);
        _whipSwingDurField = typeof(WeaponItem).GetField("whipSwingDuration", flags);
    }

    public override void Spawned()
    {
        _isSpawned = true;
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
    }

    private void Update()
    {
        if (!_isSpawned || Object == null || !Object.IsValid) return;

        if (HasInputAuthority && _inventory != null && Mouse.current != null)
        {
            if (_playerHealth == null || (!_playerHealth.IsDowned && !_playerHealth.IsDead))
            {
                if (Mouse.current.leftButton.wasPressedThisFrame && Time.time >= _nextSwingSyncTime)
                {
                    WeaponItem weapon = _inventory.GetSelectedWeapon();
                    if (weapon != null && !weapon.IsBroken)
                    {
                        _nextSwingSyncTime = Time.time + weapon.attackCooldown;
                        RPC_PlayWeaponSwing();
                    }
                    else if (!_inventory.HasSelectedItem() && _weaponAttack != null && _armBladeField != null)
                    {
                        WeaponItem blade = _armBladeField.GetValue(_weaponAttack) as WeaponItem;
                        if (blade != null && !blade.IsBroken)
                        {
                            _nextSwingSyncTime = Time.time + blade.attackCooldown;
                            RPC_PlayArmBladeSwing();
                        }
                    }
                }
            }
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.All)]
    private void RPC_PlayArmBladeSwing()
    {
        if (HasInputAuthority) return;
        if (_animator == null) _animator = GetComponentInChildren<Animator>(true);
        if (_animator != null)
        {
            _animator.SetTrigger("ArmBladeAttack");
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.All)]
    private void RPC_PlayWeaponSwing()
    {
        if (HasInputAuthority) return;

        if (_inventory == null) _inventory = GetComponentInChildren<PlayerInventory>(true);
        if (_inventory == null) return;

        WeaponItem weapon = _inventory.GetSelectedWeapon();
        if (weapon == null || _weaponModelField == null) return;

        Transform model = _weaponModelField.GetValue(weapon) as Transform;
        if (model == null) return;

        WeaponItem.AttackType type = (_attackTypeField != null)
            ? (WeaponItem.AttackType)_attackTypeField.GetValue(weapon)
            : WeaponItem.AttackType.Bat;

        StartCoroutine(VisualOnlyWeaponSwingRoutine(weapon, model, type));
    }

    private IEnumerator VisualOnlyWeaponSwingRoutine(WeaponItem weapon, Transform model, WeaponItem.AttackType type)
    {
        Quaternion origRot = model.localRotation;
        Vector3 origPos = model.localPosition;

        if (type == WeaponItem.AttackType.Spear)
        {
            Vector3 rotEuler = (_spearAttackRotField != null) ? (Vector3)_spearAttackRotField.GetValue(weapon) : new Vector3(0f, 0f, 90f);
            float rotDur = (_spearRotDurField != null) ? (float)_spearRotDurField.GetValue(weapon) : 0.05f;
            float thrustDist = (_spearThrustDistField != null) ? (float)_spearThrustDistField.GetValue(weapon) : 0.5f;
            float thrustDur = (_spearThrustDurField != null) ? (float)_spearThrustDurField.GetValue(weapon) : 0.2f;

            Quaternion attackRot = origRot * Quaternion.Euler(rotEuler);
            yield return LerpLocalRot(model, origRot, attackRot, rotDur);

            Vector3 thrustPos = origPos + Vector3.forward * thrustDist;
            yield return LerpLocalPos(model, origPos, thrustPos, thrustDur);
            yield return LerpLocalPos(model, thrustPos, origPos, thrustDur);
            yield return LerpLocalRot(model, attackRot, origRot, rotDur);
        }
        else if (type == WeaponItem.AttackType.Whip)
        {
            float swingDur = (_whipSwingDurField != null) ? (float)_whipSwingDurField.GetValue(weapon) : 0.3f;
            Quaternion rightRot = origRot * Quaternion.Euler(0f, -60f, 90f);
            Quaternion leftRot = origRot * Quaternion.Euler(0f, 90f, 90f);

            yield return LerpLocalRot(model, origRot, rightRot, 0.1f);
            yield return LerpLocalRot(model, rightRot, leftRot, swingDur);
            yield return LerpLocalRot(model, leftRot, origRot, 0.12f);
        }
        else
        {
            Vector3 swingEuler = (_batSwingRotField != null) ? (Vector3)_batSwingRotField.GetValue(weapon) : new Vector3(-90f, 0f, 0f);
            float swingDur = (_batSwingDurField != null) ? (float)_batSwingDurField.GetValue(weapon) : 0.2f;

            Quaternion swingRot = origRot * Quaternion.Euler(swingEuler);
            yield return LerpLocalRot(model, origRot, swingRot, swingDur);
            yield return LerpLocalRot(model, swingRot, origRot, swingDur);
        }

        if (model != null)
        {
            model.localPosition = origPos;
            model.localRotation = origRot;
        }
    }

    private IEnumerator LerpLocalRot(Transform target, Quaternion start, Quaternion end, float duration)
    {
        float t = 0f;
        while (t < duration && target != null)
        {
            t += Time.deltaTime;
            target.localRotation = Quaternion.Slerp(start, end, Mathf.Clamp01(t / Mathf.Max(0.01f, duration)));
            yield return null;
        }
    }

    private IEnumerator LerpLocalPos(Transform target, Vector3 start, Vector3 end, float duration)
    {
        float t = 0f;
        while (t < duration && target != null)
        {
            t += Time.deltaTime;
            target.localPosition = Vector3.Lerp(start, end, Mathf.Clamp01(t / Mathf.Max(0.01f, duration)));
            yield return null;
        }
    }
}