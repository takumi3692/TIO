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

    private FieldInfo _attackTypeField;
    private FieldInfo _weaponModelField;
    private FieldInfo _armBladeField;
    private FieldInfo _weaponAttackAnimatorField;
    private MethodInfo _batAttackMethod;
    private MethodInfo _spearAttackMethod;
    private MethodInfo _whipAttackMethod;

    private float _nextSwingSyncTime = 0f;
    private bool _isSpawned = false;

    private void Awake()
    {
        _inventory = GetComponentInChildren<PlayerInventory>(true);
        _playerHealth = GetComponentInChildren<PlayerHealth>(true);
        _weaponAttack = GetComponentInChildren<WeaponAttack>(true);

        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        _attackTypeField = typeof(WeaponItem).GetField("attackType", flags);
        _weaponModelField = typeof(WeaponItem).GetField("weaponModel", flags);
        _batAttackMethod = typeof(WeaponItem).GetMethod("BatAttack", flags);
        _spearAttackMethod = typeof(WeaponItem).GetMethod("SpearAttack", flags);
        _whipAttackMethod = typeof(WeaponItem).GetMethod("WhipAttack", flags);

        _armBladeField = typeof(WeaponAttack).GetField("armBlade", flags);
        _weaponAttackAnimatorField = typeof(WeaponAttack).GetField("playerAnimator", flags);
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
                        NetworkObject weaponNetObj = weapon.GetComponent<NetworkObject>();
                        NetworkId weaponId = (weaponNetObj != null && weaponNetObj.IsValid) ? weaponNetObj.Id : default;

                        RPC_PlayAttackMotion(false);

                        if (weaponId.IsValid)
                        {
                            StartCoroutine(CheckWeaponBrokenNextFrame(weapon, weaponId));
                        }
                        return;
                    }

                    if (!_inventory.HasSelectedItem() && _weaponAttack != null && _armBladeField != null)
                    {
                        WeaponItem armBlade = _armBladeField.GetValue(_weaponAttack) as WeaponItem;
                        if (armBlade != null && !armBlade.IsBroken)
                        {
                            _nextSwingSyncTime = Time.time + armBlade.attackCooldown;
                            RPC_PlayAttackMotion(true);
                        }
                    }
                }
            }
        }
    }

    private IEnumerator CheckWeaponBrokenNextFrame(WeaponItem weapon, NetworkId weaponId)
    {
        yield return null;
        if (weapon == null || weapon.IsBroken)
        {
            RPC_NotifyWeaponBroken(weaponId);
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    private void RPC_NotifyWeaponBroken(NetworkId weaponId)
    {
        if (Runner != null && Runner.TryFindObject(weaponId, out NetworkObject weaponNetObj))
        {
            Runner.Despawn(weaponNetObj);
        }
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.All)]
    private void RPC_PlayAttackMotion(NetworkBool isArmBlade)
    {
        if (HasInputAuthority) return;

        if (isArmBlade)
        {
            Animator anim = null;
            if (_weaponAttack != null && _weaponAttackAnimatorField != null)
            {
                anim = _weaponAttackAnimatorField.GetValue(_weaponAttack) as Animator;
            }
            if (anim == null) anim = GetComponentInChildren<Animator>(true);
            if (anim != null)
            {
                anim.SetTrigger("ArmBladeAttack");
            }

            if (_weaponAttack != null && _armBladeField != null)
            {
                WeaponItem armBlade = _armBladeField.GetValue(_weaponAttack) as WeaponItem;
                PlayWeaponModelRoutine(armBlade);
            }
            return;
        }

        if (_inventory == null) _inventory = GetComponentInChildren<PlayerInventory>(true);
        if (_inventory == null) return;

        WeaponItem weapon = _inventory.GetSelectedWeapon();
        PlayWeaponModelRoutine(weapon);
    }

    private void PlayWeaponModelRoutine(WeaponItem weapon)
    {
        if (weapon == null || _weaponModelField == null) return;

        Transform model = _weaponModelField.GetValue(weapon) as Transform;
        if (model == null) return;

        WeaponItem.AttackType type = (_attackTypeField != null)
            ? (WeaponItem.AttackType)_attackTypeField.GetValue(weapon)
            : WeaponItem.AttackType.Bat;

        MethodInfo targetMethod = type switch
        {
            WeaponItem.AttackType.Spear => _spearAttackMethod,
            WeaponItem.AttackType.Whip => _whipAttackMethod,
            _ => _batAttackMethod
        };

        if (targetMethod != null)
        {
            IEnumerator routine = targetMethod.Invoke(weapon, new object[] { transform }) as IEnumerator;
            if (routine != null)
            {
                weapon.StartCoroutine(routine);
            }
        }
    }
}