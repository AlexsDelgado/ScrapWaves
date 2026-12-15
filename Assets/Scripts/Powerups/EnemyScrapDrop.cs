using UnityEngine;

/// <summary>Drop de Scrap mid-run y recompensa inmediata de boss.</summary>
[RequireComponent(typeof(EnemyHealth))]
public class EnemyScrapDrop : MonoBehaviour
{
    private EnemyHealth _health;
    private PlayerStats _playerStats;

    private void Awake()
    {
        _health = GetComponent<EnemyHealth>();
        _playerStats = FindAnyObjectByType<PlayerStats>();
    }

    private void OnEnable() => _health.OnDied += OnEnemyDied;
    private void OnDisable() => _health.OnDied -= OnEnemyDied;

    private void OnEnemyDied()
    {
        var save = SaveManager.Instance;
        var balance = save != null ? save.ScrapBalance : ScrapBalanceProfile.Default;
        if (WeaponEnemyClassifier.GetKind(transform) == WeaponEnemyKind.Boss)
        {
            int amount = balance.RollBossReward();
            if (save != null && amount > 0)
            {
                save.AwardScrap(amount);
                save.SaveNow();
            }

            return;
        }

        float scavenging = _playerStats != null && _playerStats.GetDefinition(StatType.Scavenging) != null
            ? _playerStats.GetStat(StatType.Scavenging)
            : balance.ScavengingReference;
        float chance = balance.DropChance(scavenging);
        if (balance.PickupValue <= 0 || chance <= 0f || Random.value > chance)
            return;

        ScrapPickupPool.GetInstance()?.TrySpawn(transform.position);
    }
}
