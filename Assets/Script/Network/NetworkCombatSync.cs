using System.Collections;
using System.Reflection;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;

public class NetworkCombatSync : NetworkBehaviour
{
    private PlayerInventory _inventory;
    private PlayerHealth _playerHealth;

    private MethodInfo _swingMethod;
    private FieldInfo _weaponModelField;

    private float _nextSwingSyncTime = 0f;
    private bool _isSpawned = false;

    private void Awake()
    {
        _inventory = GetComponentInChildren<PlayerInventory>(true);
        _playerHealth = GetComponentInChildren<PlayerHealth>(true);

        BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        _swingMethod = typeof(WeaponItem).GetMethod("Swing", flags);
        _weaponModelField = typeof(WeaponItem).GetField("weaponModel", flags);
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

        // 自分のキャラでバット攻撃ボタンを押したとき、他プレイヤーへ振り下ろしモーションを同期
        if (HasInputAuthority && _inventory != null && Mouse.current != null)
        {
            if (_playerHealth == null || (!_playerHealth.IsDowned && !_playerHealth.IsDead))
            {
                if (Mouse.current.leftButton.wasPressedThisFrame && Time.time >= _nextSwingSyncTime)
                {
                    WeaponItem weapon = _inventory.GetSelectedWeapon();
                    if (weapon != null)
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
        // 自分の画面では WeaponAttack が既に振っているのでスキップ
        if (HasInputAuthority) return;

        if (_inventory == null) _inventory = GetComponentInChildren<PlayerInventory>(true);
        if (_inventory == null) return;

        WeaponItem weapon = _inventory.GetSelectedWeapon();
        if (weapon != null && _swingMethod != null && _weaponModelField != null)
        {
            Transform model = _weaponModelField.GetValue(weapon) as Transform;
            if (model != null)
            {
                IEnumerator routine = _swingMethod.Invoke(weapon, null) as IEnumerator;
                if (routine != null)
                {
                    weapon.StartCoroutine(routine);
                }
            }
        }
    }
}