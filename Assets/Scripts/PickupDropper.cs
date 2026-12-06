// Core Unity types.
using UnityEngine;
// Navigation types, used to find walkable ground for drops.
using UnityEngine.AI;

/// <summary>
/// Decides what zombies drop. Drop chances adapt to the player's situation:
/// low health makes health drops likelier, low ammo makes ammo drops likelier, and an empty gun
/// always drops ammo so the player can never get stuck. Clearing a wave also drops a small supply
/// crate near the player. Add to any empty GameObject; it finds everything else itself.
/// </summary>
// Decides what dead zombies drop. Chances adapt to what the player needs, so the game stays fair.
public class PickupDropper : MonoBehaviour
{
    // ---- Pickup prefabs ----
    [Header("Pickup Prefabs (pickups with a Pickup component)")]
    // The health pickup that can drop.
    [SerializeField] private GameObject healthPickupPrefab;
    // The ammo pickup that can drop.
    [SerializeField] private GameObject ammoPickupPrefab;

    // ---- Drops from killed zombies ----
    [Header("Zombie Drops")]
    [Tooltip("Chance per kill when the player is at full health.")]
    // Base chance of a health drop per kill (10%) when the player is at full health.
    [SerializeField, Range(0f, 1f)] private float baseHealthChance = 0.10f;
    [Tooltip("Chance per kill when the player has plenty of ammo.")]
    // Base chance of an ammo drop per kill (20%) when the player has plenty of ammo.
    [SerializeField, Range(0f, 1f)] private float baseAmmoChance = 0.20f;
    [Tooltip("How much a drop's chance multiplies when the player badly needs it. 1 = no adapting.")]
    // The most a chance can be multiplied when the player badly needs that item.
    [SerializeField, Range(1f, 5f)] private float maxNeedBoost = 2.5f;
    // How far above the ground the pickup floats.
    [SerializeField] private float dropHeight = 0.6f;

    // ---- Supplies dropped when a wave is cleared ----
    [Header("Wave Clear Supply Drop")]
    // Turns the end-of-wave supply drop on or off.
    [SerializeField] private bool dropOnWaveClear = true;
    // Closest distance from the player for the supplies.
    [SerializeField] private float supplyMinDistance = 3f;
    // Farthest distance from the player for the supplies.
    [SerializeField] private float supplyMaxDistance = 6f;

    // The wave spawner (tells us when zombies die and waves end).
    private WaveSpawner spawner;
    // The player's health (to judge whether health is needed).
    private Health playerHealth;
    // The single weapon (used when there is no switcher).
    private Weapon weapon;
    // The weapon switcher (to judge ammo across all guns).
    private WeaponSwitcher switcher;

    // Runs once; connects to the other systems.
    private void Start()
    {
        // Get the game manager.
        GameManager game = GameManager.Instance;
        // No manager in the scene.
        if (game == null)
        {
            // Show a clear error in the Console.
            Debug.LogError("PickupDropper: add a GameManager to the scene first.", this);
            // Turn this script off so it cannot cause more errors.
            enabled = false;
            // Stop here.
            return;
        }

        // Get the wave spawner.
        spawner = game.Spawner;
        // Get the player's health.
        playerHealth = game.PlayerHealth;
        // Get the weapon.
        weapon = game.Weapon;
        // Get the switcher.
        switcher = game.Switcher;

        // No spawner found.
        if (spawner == null)
        {
            // Show a clear error.
            Debug.LogError("PickupDropper: no WaveSpawner found.", this);
            enabled = false;
            return;
        }

        // Roll for a drop whenever a zombie dies.
        spawner.OnZombieKilled += HandleZombieKilled;
        // Drop supplies when a wave is cleared.
        spawner.OnWaveCleared += HandleWaveCleared;
    }

    // Runs when destroyed: stop listening.
    private void OnDestroy()
    {
        // Only if we were listening.
        if (spawner != null)
        {
            // Stop listening for kills.
            spawner.OnZombieKilled -= HandleZombieKilled;
            // Stop listening for cleared waves.
            spawner.OnWaveCleared -= HandleWaveCleared;
        }
    }

    // Called when a zombie dies.
    private void HandleZombieKilled(ZombieAI zombie)
    {
        // Decide what (if anything) drops.
        GameObject prefab = RollDrop();
        // Nothing dropped this time.
        if (prefab == null) return;

        // Snap to the NavMesh so drops always land on walkable ground, even if the corpse tipped over.
        // Where the drop will appear.
        Vector3 position;
        // Snap to the NavMesh so drops land on walkable ground, even if the corpse tipped over.
        if (!TryGroundPoint(zombie.transform.position, out position))
            // No ground found: use the corpse position instead.
            position = zombie.transform.position + Vector3.up * dropHeight;

        // Create the pickup.
        Spawn(prefab, position);
    }

    // Called when a wave is cleared.
    private void HandleWaveCleared(int wave)
    {
        // Do nothing if the feature is off or there is no player.
        if (!dropOnWaveClear || playerHealth == null) return;

        // Drop a health pack near the player.
        SpawnSupply(healthPickupPrefab);
        // Drop an ammo pack near the player.
        SpawnSupply(ammoPickupPrefab);
    }

    // Places one supply pickup at a random walkable spot near the player.
    private void SpawnSupply(GameObject prefab)
    {
        // No prefab assigned.
        if (prefab == null) return;

        // A few attempts to find a walkable spot at a comfortable distance from the player.
        // Try a few times to find a walkable spot.
        for (int attempt = 0; attempt < 5; attempt++)
        {
            // Pick a random direction and a distance within the allowed range.
            Vector2 dir = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(supplyMinDistance, supplyMaxDistance);
            // Turn that into a world position around the player.
            Vector3 candidate = playerHealth.transform.position + new Vector3(dir.x, 0f, dir.y);

            // Check the spot is on walkable ground.
            if (TryGroundPoint(candidate, out Vector3 position))
            {
                // Create the pickup.
                Spawn(prefab, position);
                // Done, one is enough.
                return;
            }
        }
    }

    // Rolls the dice for a kill. Returns the prefab to drop, or nothing.
    private GameObject RollDrop()
    {
        // Start from the base ammo chance.
        float ammoChance = baseAmmoChance;
        // Start from the base health chance.
        float healthChance = baseHealthChance;

        // The weapon in the player's hands.
        Weapon current = switcher != null ? switcher.Current : weapon;
        // Only if a weapon exists.
        if (current != null && current.Data != null)
        {
            // Every weapon completely dry: always drop some, so the player can never be stuck.
            // Check whether every gun is completely out of ammo.
            bool allEmpty = switcher != null
                ? switcher.AllWeaponsEmpty
                : current.MagazineAmmo + current.ReserveAmmo == 0;
            // Guaranteed ammo drop so the player can never get stuck.
            if (allEmpty) return ammoPickupPrefab;

            // Judge need by the weapon lowest on ammo, not only the one in hand.
            // How full the spare ammo is, judged by the gun lowest on ammo.
            float reserveFraction = switcher != null
                ? switcher.LowestReserveFraction
                : current.ReserveAmmo / Mathf.Max(1f, current.Data.maxReserve);
            // Ammo need: 0 when half full or more, up to 1 when empty.
            float ammoNeed = 1f - Mathf.Clamp01(reserveFraction / 0.5f);
            // The more ammo is needed, the likelier an ammo drop.
            ammoChance *= Mathf.Lerp(1f, maxNeedBoost, ammoNeed);
        }

        // Only if the player has health.
        if (playerHealth != null && playerHealth.Max > 0f)
        {
            // Health need: 0 at full health, 1 near death.
            float healthNeed = 1f - Mathf.Clamp01(playerHealth.Current / playerHealth.Max);
            // The more hurt the player, the likelier a health drop.
            healthChance *= Mathf.Lerp(1f, maxNeedBoost, healthNeed);
        }

        // One roll, at most one drop per kill.
        // One random number from 0 to 1, so at most one drop per kill.
        float roll = UnityEngine.Random.value;
        // Low roll: drop ammo.
        if (roll < ammoChance) return ammoPickupPrefab;
        // Next band of rolls: drop health.
        if (roll < ammoChance + healthChance) return healthPickupPrefab;
        // Otherwise nothing drops.
        return null;
    }

    // Finds walkable ground near a position. Returns true if found.
    private bool TryGroundPoint(Vector3 around, out Vector3 point)
    {
        // Ask the NavMesh for the nearest walkable point within 3 metres.
        if (NavMesh.SamplePosition(around, out NavMeshHit hit, 3f, NavMesh.AllAreas))
        {
            // Float the pickup slightly above that point.
            point = hit.position + Vector3.up * dropHeight;
            // Found it.
            return true;
        }

        // No ground found: return the original position.
        point = around;
        // Report failure.
        return false;
    }

    // Creates a pickup from the pool.
    private static void Spawn(GameObject prefab, Vector3 position)
    {
        // Lifetime 0: the pickup manages its own expiry (and blinking).
        // Lifetime 0 because the pickup removes itself (and blinks) when it expires.
        EffectPool.Spawn(prefab, position, Quaternion.identity, 0f);
    }
}