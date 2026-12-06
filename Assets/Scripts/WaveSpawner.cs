// Basic .NET types (Action events, Serializable).
using System;
// Needed for coroutines (the wave timing).
using System.Collections;
// Lists and dictionaries.
using System.Collections.Generic;
// Core Unity types.
using UnityEngine;
// Navigation types, used to place zombies on walkable ground.
using UnityEngine.AI;

/// <summary>
/// Spawns zombies in waves from pooled prefabs. Each wave has more zombies that are tougher and faster.
/// Add zombie variants (runner, tank) as extra entries with their own weight and first wave.
/// </summary>
// Runs the waves: spawns zombies from the pool, makes each wave bigger and tougher, and reports kills and cleared waves.
public class WaveSpawner : MonoBehaviour
{
    // Lets Unity show this class in the Inspector.
    [Serializable]
    // One kind of zombie (walker, runner, tank). Add more entries to add more kinds.
    public class ZombieType
    {
        // Name of this kind.
        public string name = "Walker";
        [Tooltip("Prefab asset with ZombieAI, NavMeshAgent and Health.")]
        // The zombie prefab (must have ZombieAI, a NavMeshAgent and Health).
        public GameObject prefab;
        [Tooltip("Higher = more common.")]
        // How common this kind is. Higher means more often.
        [Min(0f)] public float weight = 1f;
        [Tooltip("This type only appears from this wave onward.")]
        // The first wave this kind can appear in.
        [Min(1)] public int firstWave = 1;
    }

    // ---- Zombie kinds ----
    [Header("Zombie Types")]
    // The list of kinds that can spawn.
    [SerializeField] private ZombieType[] zombieTypes;

    // ---- Spawn location settings ----
    [Header("Spawning")]
    [Tooltip("Empty GameObjects placed on or near the NavMesh, around the edges of the map.")]
    // Empty objects around the map edge where zombies appear.
    [SerializeField] private Transform[] spawnPoints;
    [Tooltip("Spawn points closer to the player than this are skipped, so zombies never pop in next to you.")]
    // Spawn points closer to the player than this are skipped, so zombies never appear next to you.
    [SerializeField] private float minSpawnDistance = 12f;
    // Random offset so zombies do not all appear on exactly the same spot.
    [SerializeField] private float spawnJitter = 2f;
    [Tooltip("Leave empty to auto-find the object tagged Player.")]
    // The player. Found automatically by the Player tag if empty.
    [SerializeField] private Transform player;

    // ---- Wave settings ----
    [Header("Waves")]
    // Seconds to wait before wave 1.
    [SerializeField] private float startDelay = 3f;
    // Number of zombies in wave 1.
    [SerializeField] private int baseCount = 6;
    // Extra zombies added each wave.
    [SerializeField] private int extraPerWave = 3;
    [Tooltip("Never more than this many zombies alive at once (keeps performance steady).")]
    // Most zombies alive at once, which keeps the game running smoothly.
    [SerializeField] private int maxAlive = 20;
    // Seconds between each spawn.
    [SerializeField] private float spawnInterval = 0.7f;
    // Rest time after a wave is cleared.
    [SerializeField] private float timeBetweenWaves = 8f;

    // ---- How much harder each wave gets ----
    [Header("Difficulty Scaling (per wave after the first)")]
    // Extra health per wave (0.1 = +10%).
    [SerializeField] private float healthPerWave = 0.1f;
    // Extra speed per wave.
    [SerializeField] private float speedPerWave = 0.04f;
    // Speed limit so late zombies never become unfair.
    [SerializeField] private float maxSpeedMultiplier = 1.5f;

    // ---- Performance and debug ----
    [Header("Pooling and Debug")]
    // How many zombies of each kind to create in advance.
    [SerializeField] private int prewarmPerType = 6;
    [Tooltip("Shows wave info in the top-left corner. Turn off once the real UI exists.")]
    // Shows wave info in the corner for testing.
    [SerializeField] private bool showDebugOverlay = true;

    // The current wave number.
    public int Wave { get; private set; }
    // Zombies alive right now.
    public int Alive { get; private set; }
    // Total zombies killed.
    public int Kills { get; private set; }
    // Countdown to the next wave.
    public float TimeUntilNextWave { get; private set; }
    /// <summary>Zombies still to spawn plus zombies still alive in the current wave.</summary>
    // Zombies still to spawn plus zombies still alive (shown on the HUD).
    public int ZombiesRemaining => toSpawn + Alive;

    // Raised when a wave starts (fog, HUD banner).
    public event Action<int> OnWaveStarted;
    // Raised when every zombie of a wave is dead (supply drop, win check).
    public event Action<int> OnWaveCleared;
    /// <summary>Fires on every kill - hook score and kill counters here.</summary>
    // Raised on every kill (drops, score).
    public event Action<ZombieAI> OnZombieKilled;

    // One pool for each zombie kind.
    private readonly Dictionary<ZombieType, GameObjectPool> pools = new Dictionary<ZombieType, GameObjectPool>();
    // Remembers which pool each zombie came from.
    private readonly Dictionary<ZombieAI, GameObjectPool> owners = new Dictionary<ZombieAI, GameObjectPool>();
    // Reusable list of spawn points that are far enough away.
    private readonly List<Transform> validPoints = new List<Transform>();
    // Reusable list of kinds allowed in the current wave.
    private readonly List<ZombieType> eligible = new List<ZombieType>();

    // The player's health (to know when the player is dead).
    private Health playerHealth;
    // Parent object that keeps zombies tidy in the Hierarchy.
    private Transform zombieRoot;
    // Zombies still waiting to be spawned in this wave.
    private int toSpawn;

    // True once the player has died.
    private bool PlayerDead => playerHealth != null && playerHealth.IsDead;

    // Runs once; checks the setup and builds the pools.
    private void Awake()
    {
        // No player assigned.
        if (player == null)
        {
            // Search for an object tagged Player.
            GameObject found = GameObject.FindGameObjectWithTag("Player");
            // Use it.
            if (found != null) player = found.transform;
        }

        if (player == null)
            // Warn that zombies will not know whom to chase.
            Debug.LogWarning("WaveSpawner: no player assigned or tagged 'Player'. Zombies won't know whom to chase.", this);
        else
            // Get the player's health.
            playerHealth = player.GetComponentInParent<Health>();

        // No spawn points assigned.
        if (spawnPoints == null || spawnPoints.Length == 0)
        {
            // Show a clear error.
            Debug.LogError("WaveSpawner: assign at least one spawn point.", this);
            // Turn the spawner off.
            enabled = false;
            // Stop here.
            return;
        }

        // Create the parent object for zombies.
        zombieRoot = new GameObject("Zombies").transform;

        // Check each zombie kind.
        foreach (ZombieType type in zombieTypes)
        {
            // ||Skip kinds without a valid prefab.
            if (type.prefab == null || type.prefab.GetComponent<ZombieAI>() == null)
            {
                // Say which kind is broken.
                Debug.LogError($"WaveSpawner: zombie type '{type.name}' needs a prefab with a ZombieAI component. Skipping it.", this);
                // Move on to the next kind.
                continue;
            }

            // Create a pool for this kind.
            pools[type] = new GameObjectPool(type.prefab, zombieRoot, prewarmPerType);
        }

        // No valid kinds at all.
        if (pools.Count == 0)
        {
            // Show a clear error.
            Debug.LogError("WaveSpawner: no valid zombie types.", this);
            // Turn the spawner off.
            enabled = false;
        }
    }

    // Runs after Awake.
    private void Start()
    {
        // Begin the waves.
        StartCoroutine(WaveLoop());
    }

    // The main loop: spawn, wait for clear, rest, repeat until the player dies.
    private IEnumerator WaveLoop()
    {
        // Initial delay before the first wave.
        yield return new WaitForSeconds(startDelay);

        // Keep going while the player lives.
        while (!PlayerDead)
        {
            // Next wave number.
            Wave++;
            // Work out how many zombies this wave has.
            toSpawn = baseCount + (Wave - 1) * extraPerWave;
            // Announce the new wave.
            OnWaveStarted?.Invoke(Wave);

            // Prepare the pause between spawns.
            WaitForSeconds wait = new WaitForSeconds(spawnInterval);
            // Spawn until none are left to spawn.
            while (toSpawn > 0 && !PlayerDead)
            {
                // Spawn only when below the alive limit.
                if (Alive < maxAlive && TrySpawn())
                    // One fewer to spawn.
                    toSpawn--;

                // Wait before the next spawn.
                yield return wait;
            }

            // Wait until every zombie is dead.
            while (Alive > 0 && !PlayerDead)
                // Check again next frame.
                yield return null;

            // Player died: stop the waves.
            if (PlayerDead) break;

            // Announce the cleared wave.
            OnWaveCleared?.Invoke(Wave);

            // Start the rest countdown.
            TimeUntilNextWave = timeBetweenWaves;
            // Count down.
            while (TimeUntilNextWave > 0f && !PlayerDead)
            {
                // Reduce the timer.
                TimeUntilNextWave -= Time.deltaTime;
                // Wait a frame.
                yield return null;
            }
            // Reset the timer.
            TimeUntilNextWave = 0f;
        }
    }

    // Tries to spawn one zombie. Returns true if it worked.
    private bool TrySpawn()
    {
        // Choose a kind.
        ZombieType type = PickType();
        // None available.
        if (type == null) return false;

        // Choose a spawn point.
        Transform point = PickSpawnPoint();
        // None available.
        if (point == null) return false;

        // Random small offset.
        Vector2 jitter = UnityEngine.Random.insideUnitCircle * spawnJitter;
        // The offset spawn position.
        Vector3 candidate = point.position + new Vector3(jitter.x, 0f, jitter.y);

        // Snap to the NavMesh. If there's none nearby, skip and try again next tick.
        // Snap to the NavMesh. If none is nearby, skip and try again next time.
        if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 4f, NavMesh.AllAreas))
            // Spawn failed this time.
            return false;

        // Default facing.
        Quaternion rotation = Quaternion.identity;
        // If we know the player.
        if (player != null)
        {
            // Direction toward the player.
            Vector3 toPlayer = player.position - hit.position;
            // Ignore height differences.
            toPlayer.y = 0f;
            // Face the player.
            if (toPlayer.sqrMagnitude > 0.01f) rotation = Quaternion.LookRotation(toPlayer);
        }

        // Get this kind's pool.
        GameObjectPool pool = pools[type];
        // Take a zombie from the pool and place it.
        GameObject go = pool.Get(hit.position, rotation);
        // Get its AI script.
        ZombieAI zombie = go.GetComponent<ZombieAI>();

        // Remember which pool it belongs to.
        owners[zombie] = pool;

        // Unsubscribe first so a recycled zombie is never subscribed twice.
        // Unsubscribe first so a reused zombie is never subscribed twice.
        zombie.OnDied -= HandleZombieDied;
        // Listen for this zombie's death.
        zombie.OnDied += HandleZombieDied;
        // Same safety step.
        zombie.OnDespawn -= HandleZombieDespawn;
        // Listen for when it should return to the pool.
        zombie.OnDespawn += HandleZombieDespawn;

        // How many waves past the first.
        float wavesPast = Wave - 1;
        // Health multiplier for this wave.
        float healthMult = 1f + wavesPast * healthPerWave;
        // Speed multiplier, capped at the maximum.
        float speedMult = Mathf.Min(1f + wavesPast * speedPerWave, maxSpeedMultiplier);

        // Tell the zombie whom to chase.
        zombie.SetTarget(player);
        // Apply this wave's health and speed.
        zombie.ApplyDifficulty(healthMult, speedMult);
        // Place it exactly on the NavMesh.
        zombie.Warp(hit.position);
        // Make it chase the player right away.
        zombie.Aggro();

        // One more zombie alive.
        Alive++;
        // Spawn succeeded.
        return true;
    }

    // Chooses a zombie kind at random, using the weights.
    private ZombieType PickType()
    {
        // Start with an empty list.
        eligible.Clear();
        // Sum of all weights.
        float totalWeight = 0f;

        // Look at each kind.
        foreach (var kv in pools)
        {
            // The kind.
            ZombieType type = kv.Key;
            // Skip kinds that are not unlocked yet or have no weight.
            if (type.firstWave > Wave || type.weight <= 0f) continue;
            // This kind is allowed.
            eligible.Add(type);
            // Add its weight to the total.
            totalWeight += type.weight;
        }

        // Nothing allowed.
        if (eligible.Count == 0) return null;

        // Random number scaled to the total weight.
        float roll = UnityEngine.Random.value * totalWeight;
        // Walk through the allowed kinds.
        foreach (ZombieType type in eligible)
        {
            // Subtract this kind's share.
            roll -= type.weight;
            // When the roll runs out, this kind wins. Bigger weights win more often.
            if (roll <= 0f) return type;
        }
        // Safety fallback.
        return eligible[eligible.Count - 1];
    }

    // Chooses a spawn point that is far enough from the player.
    private Transform PickSpawnPoint()
    {
        // Start with an empty list.
        validPoints.Clear();

        // Look at each point.
        foreach (Transform point in spawnPoints)
        {
            // Skip empty slots.
            if (point == null) continue;

            // If we know the player.
            if (player != null)
            {
                // Offset from the player.
                Vector3 d = point.position - player.position;
                // Ignore height.
                d.y = 0f;
                // Skip points that are too close.
                if (d.sqrMagnitude < minSpawnDistance * minSpawnDistance) continue;
            }
            // Keep this point.
            validPoints.Add(point);
        }

        // If the player is near every point, fall back to any point rather than stalling the wave.
        // The player is near every point.
        if (validPoints.Count == 0)
        {
            // Use any point rather than stalling the wave.
            foreach (Transform point in spawnPoints)
                // Add it.
                if (point != null) validPoints.Add(point);
        }

        // No points at all.
        if (validPoints.Count == 0) return null;
        // Pick one at random.
        return validPoints[UnityEngine.Random.Range(0, validPoints.Count)];
    }

    // Called when a zombie dies.
    private void HandleZombieDied(ZombieAI zombie)
    {
        // One fewer alive.
        Alive = Mathf.Max(0, Alive - 1);
        // Add to the kill count.
        Kills++;
        // Tell listeners (the item dropper).
        OnZombieKilled?.Invoke(zombie);
    }

    // Called when a dead zombie's body should be removed.
    private void HandleZombieDespawn(ZombieAI zombie)
    {
        // Find the pool it came from.
        if (owners.TryGetValue(zombie, out GameObjectPool pool))
            // Return it to the pool for reuse.
            pool.Release(zombie.gameObject);
        // No pool known.
        else
            // Destroy it instead.
            Destroy(zombie.gameObject);
    }

    // Draws the debug text on screen.
    private void OnGUI()
    {
        // Skip when turned off.
        if (!showDebugOverlay) return;

        // Show wave, alive, remaining and kills.
        GUI.Label(new Rect(10, 10, 400, 24), $"Wave {Wave}   Alive {Alive}   Remaining {ZombiesRemaining}   Kills {Kills}");
        // During the rest period.
        if (TimeUntilNextWave > 0f)
            // Show the countdown.
            GUI.Label(new Rect(10, 30, 400, 24), $"Next wave in {TimeUntilNextWave:0.0}s");
    }

    // Editor only: draws helper shapes when the object is selected.
    private void OnDrawGizmosSelected()
    {
        // Nothing to draw.
        if (spawnPoints == null) return;

        // Use red.
        Gizmos.color = Color.red;
        // For each spawn point.
        foreach (Transform point in spawnPoints)
            // Draw a red circle showing the spawn area.
            if (point != null) Gizmos.DrawWireSphere(point.position, spawnJitter);
    }
}