using System.Reflection;
using EasyPeasyFirstPersonController;
using Fusion;
using UnityEngine;
using UnityEngine.UI;

public class NetworkPlayerUpgrades : NetworkBehaviour
{
    [Header("1レベルごとの上昇量設定")]
    [SerializeField] private int healthBonusPerLevel = 25;
    [SerializeField] private float speedMultiplierPerLevel = 0.15f; // +15%ずつ
    [SerializeField] private int damageBonusPerLevel = 10;

    private PlayerHealth _playerHealth;
    private FirstPersonController _fpsController;
    private PlayerInventory _inventory;

    private int _baseMaxHealth = 100;
    private float _baseWalkSpeed = 3f;
    private float _baseSprintSpeed = 7f;
    private float _baseCrouchSpeed = 1.5f;

    private FieldInfo _maxHealthField;
    private FieldInfo _currentHealthField;
    private FieldInfo _hpSliderField;
    private FieldInfo _walkSpeedField;
    private FieldInfo _sprintSpeedField;
    private FieldInfo _crouchSpeedField;

    private int _appliedHealthLv = -1;
    private int _appliedSpeedLv = -1;
    private int _appliedDamageLv = -1;
    private bool _isSpawned = false;

    private void Awake()
    {
        _playerHealth = GetComponentInChildren<PlayerHealth>(true);
        _fpsController = GetComponentInChildren<FirstPersonController>(true);
        _inventory = GetComponentInChildren<PlayerInventory>(true);

        BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        if (_playerHealth != null)
        {
            _maxHealthField = typeof(PlayerHealth).GetField("maxHealth", flags);
            _currentHealthField = typeof(PlayerHealth).GetField("currentHealth", flags);
            _hpSliderField = typeof(PlayerHealth).GetField("hpSlider", flags);
            if (_maxHealthField != null) _baseMaxHealth = (int)_maxHealthField.GetValue(_playerHealth);
        }

        if (_fpsController != null)
        {
            _walkSpeedField = typeof(FirstPersonController).GetField("walkSpeed", flags);
            _sprintSpeedField = typeof(FirstPersonController).GetField("sprintSpeed", flags);
            _crouchSpeedField = typeof(FirstPersonController).GetField("crouchSpeed", flags);

            if (_walkSpeedField != null) _baseWalkSpeed = (float)_walkSpeedField.GetValue(_fpsController);
            if (_sprintSpeedField != null) _baseSprintSpeed = (float)_sprintSpeedField.GetValue(_fpsController);
            if (_crouchSpeedField != null) _baseCrouchSpeed = (float)_crouchSpeedField.GetValue(_fpsController);
        }
    }

    public override void Spawned()
    {
        _isSpawned = true;
        ApplyUpgradesIfChanged(true);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        _isSpawned = false;
    }

    private void LateUpdate()
    {
        if (!_isSpawned || Object == null || !Object.IsValid) return;

        ApplyUpgradesIfChanged(false);

        // 手に持っている武器にも攻撃力ボーナスを常時反映
        if (_inventory != null && _appliedDamageLv > 0)
        {
            WeaponItem weapon = _inventory.GetSelectedWeapon();
            if (weapon != null)
            {
                int expectedDamage = 25 + (_appliedDamageLv * damageBonusPerLevel);
                if (weapon.damage != expectedDamage)
                {
                    weapon.damage = expectedDamage;
                }
            }
        }
    }

    private void ApplyUpgradesIfChanged(bool isInitial)
    {
        int playerId = Object.InputAuthority.PlayerId;
        var state = GameProgressData.GetPlayerUpgrades(playerId);

        if (state.healthLevel != _appliedHealthLv)
        {
            int prevLv = Mathf.Max(0, _appliedHealthLv);
            _appliedHealthLv = state.healthLevel;

            if (_playerHealth != null && _maxHealthField != null)
            {
                int newMaxHp = _baseMaxHealth + (_appliedHealthLv * healthBonusPerLevel);
                _maxHealthField.SetValue(_playerHealth, newMaxHp);

                if (isInitial)
                {
                    if (_currentHealthField != null) _currentHealthField.SetValue(_playerHealth, newMaxHp);
                }
                else if (_appliedHealthLv > prevLv && _currentHealthField != null)
                {
                    int cur = (int)_currentHealthField.GetValue(_playerHealth);
                    _currentHealthField.SetValue(_playerHealth, Mathf.Min(newMaxHp, cur + healthBonusPerLevel));
                }

                if (_hpSliderField != null)
                {
                    Slider slider = _hpSliderField.GetValue(_playerHealth) as Slider;
                    if (slider != null)
                    {
                        slider.maxValue = newMaxHp;
                        slider.value = _playerHealth.CurrentHealth;
                    }
                }
            }
        }

        if (state.speedLevel != _appliedSpeedLv)
        {
            _appliedSpeedLv = state.speedLevel;
            if (_fpsController != null)
            {
                float mult = 1f + (_appliedSpeedLv * speedMultiplierPerLevel);
                if (_walkSpeedField != null) _walkSpeedField.SetValue(_fpsController, _baseWalkSpeed * mult);
                if (_sprintSpeedField != null) _sprintSpeedField.SetValue(_fpsController, _baseSprintSpeed * mult);
                if (_crouchSpeedField != null) _crouchSpeedField.SetValue(_fpsController, _baseCrouchSpeed * mult);
            }
        }

        _appliedDamageLv = state.damageLevel;
    }
}