using System.Collections;
using System.Reflection;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;

public class NetworkCombatSync : NetworkBehaviour
{
    private PlayerInventory _inventory;
    private PlayerHealth _playerHealth;

    private FieldInfo _attackTypeField;
    private FieldInfo _weaponModelField;
    private MethodInfo _batAttackMethod;
    private MethodInfo _spearAttackMethod;
    private MethodInfo _whipAttackMethod;

    private float _nextSwingSyncTime = 0f;
    private bool _isSpawned = false;

    private void Awake()
    {
        _inventory = GetComponentInChildren<PlayerInventory>(true);
        _playerHealth = GetComponentInChildren<PlayerHealth>(true);

        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        _attackTypeField = typeof(WeaponItem).GetField("attackType", flags);
        _weaponModelField = typeof(WeaponItem).GetField("weaponModel", flags);
        _batAttackMethod = typeof(WeaponItem).GetMethod("BatAttack", flags);
        _spearAttackMethod = typeof(WeaponItem).GetMethod("SpearAttack", flags);
        _whipAttackMethod = typeof(WeaponItem).GetMethod("WhipAttack", flags);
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
                }
            }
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