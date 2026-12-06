// Basic .NET types (Action events).
using System;
// Core Unity types.
using UnityEngine;
// Navigation types: the NavMeshAgent that walks zombies around obstacles.
using UnityEngine.AI;

/// <summary>
/// Zombie brain: Idle -> Chase -> Attack -> Dead, driven by a NavMeshAgent and the shared Health component.
/// Variety (fast, tanky, hard-hitting zombies) comes from changing the inspector numbers, not new code.
/// Pool-friendly: all reset logic runs in OnEnable, and despawning goes through the OnDespawn event.
/// </summary>
// Every zombie needs a NavMeshAgent (to walk) and a Health component.
[RequireComponent(typeof(NavMeshAgent), typeof(Health))]
// The zombie's brain. A simple state machine: Idle, Chase, Attack, Dead.
public class ZombieAI : MonoBehaviour
{
    // The four things a zombie can be doing.
    public enum State { Idle, Chase, Attack, Dead }

    // ---- Who to chase ----
    [Header("Target")]
    [Tooltip("Leave empty to auto-find the object with the tag below.")]
    // The thing to chase (the player). Found automatically if empty.
    [SerializeField] private Transform target;
    // The tag used to find the player.
    [SerializeField] private string playerTag = "Player";

    // ---- Senses ----
    [Header("Perception")]
    // How close the player must be before an idle zombie notices them.
    [SerializeField] private float detectionRange = 20f;
    [Tooltip("ON: hunts the player from the moment it spawns (best for wave spawners). OFF: waits until the player gets close or shoots it.")]
    // If on, the zombie hunts the player the moment it spawns.
    [SerializeField] private bool startAggro = true;

    // ---- Movement settings ----
    [Header("Movement")]
    [Tooltip("Each zombie picks a random speed in this range. Free variety.")]
    // Slowest possible walking speed.
    [SerializeField] private float minSpeed = 1.6f;
    // Fastest possible walking speed. Each zombie picks a random speed between the two.
    [SerializeField] private float maxSpeed = 3.4f;
    [Tooltip("How often the path to the player is recalculated. Not every frame - that's costly.")]
    // How often the route to the player is recalculated (not every frame, which would be slow).
    [SerializeField] private float repathInterval = 0.25f;
    // How fast it turns to face the player.
    [SerializeField] private float turnSpeed = 8f;

    // ---- Attack settings ----
    [Header("Attack")]
    // How close it must be to attack.
    [SerializeField] private float attackRange = 1.7f;
    // Damage per hit to the player.
    [SerializeField] private float attackDamage = 10f;
    // Seconds between attacks.
    [SerializeField] private float attackCooldown = 1.3f;
    [Tooltip("Delay between starting the swing and the damage landing. Match it to your attack animation.")]
    // Time between starting the swing and the damage landing. Match it to the attack animation.
    [SerializeField] private float hitDelay = 0.45f;

    // ---- Death settings ----
    [Header("Death")]
    // How long the body stays before it is removed.
    [SerializeField] private float despawnDelay = 5f;

    // ---- Animation and sound (optional) ----
    [Header("Optional: animation and audio")]
    [Tooltip("Needs: float 'Speed', trigger 'Attack', trigger 'Die'. Leave empty to run without animation.")]
    // The animator. It needs a float "Speed", a trigger "Attack" and a trigger "Die".
    [SerializeField] private Animator animator;
    // Speaker for groans.
    [SerializeField] private AudioSource audioSource;
    // Groan sounds to choose from.
    [SerializeField] private AudioClip[] groanClips;
    // Shortest time between groans.
    [SerializeField] private float groanIntervalMin = 4f;
    // Longest time between groans.
    [SerializeField] private float groanIntervalMax = 9f;

    // Lets other scripts read the current state.
    public State CurrentState => state;

    /// <summary>
    /// Raised when the corpse should disappear. A pool can subscribe and recycle the object;
    /// with no subscriber the zombie is simply destroyed.
    /// </summary>
    // Raised when the body should disappear. The wave spawner returns it to the pool. Without a listener the zombie is destroyed.
    public event Action<ZombieAI> OnDespawn;

    /// <summary>Raised the moment this zombie dies (before the corpse despawns).</summary>
    // Raised the moment this zombie dies.
    public event Action<ZombieAI> OnDied;

    // Animator parameter names turned into fast numbers (hashes) once, instead of text lookups every frame.
    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    // Hash for the "Attack" trigger.
    private static readonly int AttackHash = Animator.StringToHash("Attack");
    // Hash for the "Die" trigger.
    private static readonly int DieHash = Animator.StringToHash("Die");

    // The component that moves the zombie along the NavMesh.
    private NavMeshAgent agent;
    // This zombie's health.
    private Health health;
    // The target's health (to damage it and to know when it is dead).
    private Health targetHealth;
    // All colliders on the zombie (switched off when it dies).
    private Collider[] colliders;
    // The prefab's original max health, so difficulty scaling never stacks up.
    private float baseMaxHealth;

    // The current state.
    private State state;
    // When the route may next be recalculated.
    private float nextRepathTime;
    // When the next attack may start.
    private float nextAttackTime;
    // When the current swing's damage lands.
    private float hitTime;
    // When the next groan plays.
    private float nextGroanTime;
    // When the next search for the player is allowed.
    private float nextFindTime;
    // True while a swing is in progress and the damage has not landed yet.
    private bool pendingHit;

    // Used only by the placeholder "tip over" death when there is no Animator.
    // True if the placeholder tip-over death was used (only when there is no Animator).
    private bool tippedOver;
    // Remembers the standing rotation so a reused zombie can stand up again.
    private Quaternion uprightRotation;

    // Runs once when the zombie is created.
    private void Awake()
    {
        // Get the movement component.
        agent = GetComponent<NavMeshAgent>();
        // Get the health component.
        health = GetComponent<Health>();
        // Collect every collider.
        colliders = GetComponentsInChildren<Collider>();

        // Look for an animator on the zombie or its model.
        if (animator == null) animator = GetComponentInChildren<Animator>();
        // Look for a speaker.
        if (audioSource == null) audioSource = GetComponent<AudioSource>();

        // Stop a little before attack range, so it can actually reach it.
        agent.stoppingDistance = attackRange * 0.8f; // must be smaller than attackRange so it can reach it
        // Remember the starting health for difficulty scaling.
        baseMaxHealth = health.Max; // remembered so difficulty scaling never compounds
    }

    // Runs every time the zombie is switched on, including when reused from the pool.
    private void OnEnable()
    {
        // Listen for damage (to wake up when shot).
        health.OnDamaged += HandleDamaged;
        // Listen for death.
        health.OnDeath += HandleDeath;
        // Reset everything for a fresh life.
        ResetState();
    }

    // Runs when switched off.
    private void OnDisable()
    {
        // Stop listening for damage.
        health.OnDamaged -= HandleDamaged;
        // Stop listening for death.
        health.OnDeath -= HandleDeath;
        // Cancel the pending despawn timer.
        CancelInvoke();
    }

    // Puts the zombie back to a fresh, living state. This is what makes pooling work.
    private void ResetState()
    {
        // Cancel old timers.
        CancelInvoke();

        // It fell over last time it died.
        if (tippedOver)
        {
            // Stand it back up.
            transform.rotation = uprightRotation;
            // Lift it back to standing height.
            transform.position += Vector3.up * 0.5f;
            // Clear the flag.
            tippedOver = false;
        }

        // Restore full health.
        if (health.IsDead) health.ResetHealth();

        // Turn every collider back on.
        foreach (Collider col in colliders)
            // Enable it.
            if (col != null) col.enabled = true;

        // Turn the movement component back on.
        agent.enabled = true;
        // Pick a random speed for variety.
        agent.speed = UnityEngine.Random.Range(minSpeed, maxSpeed);
        // A random priority stops zombies jamming each other in corridors.
        agent.avoidancePriority = UnityEngine.Random.Range(30, 70); // stops zombies jamming each other

        // No swing in progress.
        pendingHit = false;
        // Allowed to attack straight away.
        nextAttackTime = 0f;
        // Schedule the first groan.
        nextGroanTime = Time.time + UnityEngine.Random.Range(groanIntervalMin, groanIntervalMax);

        // If there is an animator.
        if (animator != null)
        {
            // Reset the animation to its start.
            animator.Rebind();
            // Apply it immediately.
            animator.Update(0f);
        }

        // A target exists but its health is not known yet.
        if (target != null && targetHealth == null)
            // Find its health.
            targetHealth = target.GetComponentInParent<Health>();

        // Start idle.
        state = State.Idle;
        // Do not move yet.
        SetAgentStopped(true);

        // If zombies should hunt immediately.
        if (startAggro)
        {
            // Find the player if needed.
            if (!HasTarget()) TryFindTarget();
            // Start chasing.
            if (HasTarget()) EnterChase();
        }
    }

    // ---------------------------------------------------------------- public API

    // Tells the zombie whom to chase (the wave spawner calls this).
    public void SetTarget(Transform newTarget)
    {
        // Store the target.
        target = newTarget;
        // Also find the target's health.
        targetHealth = newTarget != null ? newTarget.GetComponentInParent<Health>() : null;
    }

    /// <summary>Teleport onto the NavMesh. Use this when spawning.</summary>
    // Teleports the zombie onto the NavMesh. Used when spawning.
    public void Warp(Vector3 position)
    {
        // Use the agent's warp so it stays on the NavMesh.
        if (agent.enabled) agent.Warp(position);
        // Otherwise just move it.
        else transform.position = position;
    }

    /// <summary>Scales this zombie from its prefab's base stats. Called by the wave spawner.</summary>
    // Makes this zombie tougher or faster for the current wave.
    public void ApplyDifficulty(float healthMultiplier, float speedMultiplier)
    {
        // Scale health from the original value.
        health.SetMaxHealth(baseMaxHealth * Mathf.Max(0.1f, healthMultiplier));

        // Only if the agent is active.
        if (agent.enabled)
            // Scale the random speed.
            agent.speed = UnityEngine.Random.Range(minSpeed, maxSpeed) * Mathf.Max(0.1f, speedMultiplier);
    }

    /// <summary>Wakes an idle zombie and sends it after its target.</summary>
    // Wakes up an idle zombie and sends it after the target.
    public void Aggro()
    {
        // Only if it is idle and has a target.
        if (state == State.Idle && HasTarget())
            // Start chasing.
            EnterChase();
    }

    // ---------------------------------------------------------------- update loop

    // Runs every frame.
    private void Update()
    {
        // Dead zombies do nothing.
        if (state == State.Dead) return;

        // Run the code for the current state.
        switch (state)
        {
            // Idle behaviour.
            case State.Idle: UpdateIdle(); break;
            // Chase behaviour.
            case State.Chase: UpdateChase(); break;
            // Attack behaviour.
            case State.Attack: UpdateAttack(); break;
        }

        // Play groans now and then.
        UpdateGroan();
        // Keep the animation in sync with movement.
        UpdateAnimator();
    }

    // Idle: wait until the player is close enough.
    private void UpdateIdle()
    {
        // No target yet.
        if (!HasTarget())
        {
            // Search only once per second.
            if (Time.time >= nextFindTime)
            {
                // Searching is cheap but pointless every frame.
                nextFindTime = Time.time + 1f; // searching is cheap but pointless every frame
                // Look for the player.
                TryFindTarget();
            }
            // Nothing else to do.
            return;
        }

        // The player is within detection range.
        if (FlatSqrDistance() <= detectionRange * detectionRange)
            // Start chasing.
            EnterChase();
    }

    // Chase: walk toward the player.
    private void UpdateChase()
    {
        // Target gone or dead: stop and go idle.
        if (!HasTarget()) { EnterIdle(); return; }

        // Close enough to attack.
        if (FlatSqrDistance() <= attackRange * attackRange)
        {
            // Switch to attacking.
            EnterAttack();
            // Done for this frame.
            return;
        }

        // Time to update the route (and the agent is on the NavMesh).
        if (Time.time >= nextRepathTime && agent.isOnNavMesh)
        {
            // Walk toward the player's current position.
            agent.SetDestination(target.position);
            // Schedule the next route update.
            nextRepathTime = Time.time + repathInterval;
        }
    }

    // Attack: face the player and hit them on a cooldown.
    private void UpdateAttack()
    {
        // Target gone or dead: go idle.
        if (!HasTarget()) { EnterIdle(); return; }

        // Turn toward the player.
        FaceTarget();
        // Squared distance to the player (cheaper than a real distance).
        float sqr = FlatSqrDistance();

        // Slightly larger exit range than entry range so it doesn't flicker between states.
        // Leaving range is a bit larger than entering range, so it does not flicker between states.
        float exitRange = attackRange * 1.25f;
        // The player moved away.
        if (sqr > exitRange * exitRange)
        {
            // Chase again.
            EnterChase();
            // Done for this frame.
            return;
        }

        // A swing is in progress.
        if (pendingHit)
        {
            // The damage moment has arrived.
            if (Time.time >= hitTime)
            {
                // Swing finished.
                pendingHit = false;
                // The player gets a little leeway to dodge.
                float landRange = attackRange * 1.5f;
                // The player is still in reach.
                if (sqr <= landRange * landRange)
                    // Hurt the player.
                    targetHealth.TakeDamage(attackDamage);
            }
        }
        // Not swinging, and the cooldown is over.
        else if (Time.time >= nextAttackTime)
        {
            // Schedule the next allowed attack.
            nextAttackTime = Time.time + attackCooldown;
            // Start a swing.
            pendingHit = true;
            // The damage lands after the delay, so it matches the animation.
            hitTime = Time.time + hitDelay;
            // Play the attack animation.
            if (animator != null) animator.SetTrigger(AttackHash);
        }
    }

    // ---------------------------------------------------------------- state changes

    // Switch to the idle state.
    private void EnterIdle()
    {
        // Set the state.
        state = State.Idle;
        // Cancel any swing.
        pendingHit = false;
        // Stand still.
        SetAgentStopped(true);
    }

    // Switch to the chase state.
    private void EnterChase()
    {
        // Set the state.
        state = State.Chase;
        // Cancel any swing.
        pendingHit = false;
        // Calculate a route immediately.
        nextRepathTime = 0f;
        // Allow walking.
        SetAgentStopped(false);
    }

    // Switch to the attack state.
    private void EnterAttack()
    {
        // Set the state.
        state = State.Attack;
        // Stop walking.
        SetAgentStopped(true);
        // Stop sliding.
        if (agent.isOnNavMesh) agent.velocity = Vector3.zero;
    }

    // Called when this zombie is hurt.
    private void HandleDamaged(float amount)
    {
        // Getting shot wakes up an idle zombie.
        // Only idle zombies need waking up.
        if (state != State.Idle) return;

        // Find the player.
        if (!HasTarget()) TryFindTarget();
        // Chase whoever shot it.
        if (HasTarget()) EnterChase();
    }

    // Called when this zombie dies.
    private void HandleDeath()
    {
        // Set the state.
        state = State.Dead;
        // Cancel any swing.
        pendingHit = false;

        // Stop walking.
        SetAgentStopped(true);
        // Turn the movement component off.
        agent.enabled = false;

        // Corpses shouldn't block bullets or other zombies.
        // Corpses should not block bullets or other zombies.
        foreach (Collider col in colliders)
            // Disable the collider.
            if (col != null) col.enabled = false;

        // If it has an animator.
        if (animator != null)
        {
            // Play the death animation.
            animator.SetTrigger(DieHash);
        }
        // No animator.
        else
        {
            // Placeholder death for an un-animated capsule: tip over onto its side.
            // Remember the standing rotation.
            uprightRotation = transform.rotation;
            // Placeholder death: tip over onto its side.
            transform.rotation = Quaternion.Euler(90f, transform.eulerAngles.y, 0f);
            // Lower it to the ground.
            transform.position += Vector3.down * 0.5f;
            // Remember to stand it up when reused.
            tippedOver = true;
        }

        // Announce the death (score, drops, wave count).
        OnDied?.Invoke(this);
        // Remove the body after the delay.
        Invoke(nameof(Despawn), despawnDelay);
    }

    // Removes the body.
    private void Despawn()
    {
        // Ask the pool to take it back.
        if (OnDespawn != null) OnDespawn.Invoke(this);
        // No pool: destroy it.
        else Destroy(gameObject);
    }

    // ---------------------------------------------------------------- helpers

    // True if there is a living target.
    private bool HasTarget()
    {
        // Target exists and is alive.
        return target != null && targetHealth != null && !targetHealth.IsDead;
    }

    // Searches the scene for the player by tag.
    private void TryFindTarget()
    {
        // Find the tagged object.
        GameObject player = GameObject.FindGameObjectWithTag(playerTag);
        // Use it as the target.
        if (player != null) SetTarget(player.transform);
    }

    // Squared distance to the target, ignoring height.
    private float FlatSqrDistance()
    {
        // Offset to the target.
        Vector3 d = target.position - transform.position;
        // Ignore height.
        d.y = 0f;
        // Squared length.
        return d.sqrMagnitude;
    }

    // Smoothly turns to look at the target.
    private void FaceTarget()
    {
        // Direction to the target.
        Vector3 dir = target.position - transform.position;
        // Stay upright.
        dir.y = 0f;
        // Already on top of it.
        if (dir.sqrMagnitude < 0.001f) return;

        // Turn gradually, not instantly.
        transform.rotation = Quaternion.Slerp(
            transform.rotation, Quaternion.LookRotation(dir), turnSpeed * Time.deltaTime);
    }

    // Stops or resumes the agent safely.
    private void SetAgentStopped(bool stopped)
    {
        // Calling isStopped on an agent that isn't on the NavMesh throws errors, so guard it.
        // Only touch it when it is valid (otherwise Unity throws errors).
        if (agent.enabled && agent.isOnNavMesh)
            // Stop or resume walking.
            agent.isStopped = stopped;
    }

    // Plays a random groan every few seconds.
    private void UpdateGroan()
    {
        // Skip if there is nothing to play.
        if (audioSource == null || groanClips == null || groanClips.Length == 0) return;
        // Not time yet.
        if (Time.time < nextGroanTime) return;

        // Schedule the next groan.
        nextGroanTime = Time.time + UnityEngine.Random.Range(groanIntervalMin, groanIntervalMax);
        // Random pitch so each zombie sounds different.
        audioSource.pitch = UnityEngine.Random.Range(0.85f, 1.1f);
        // Play a random groan.
        audioSource.PlayOneShot(groanClips[UnityEngine.Random.Range(0, groanClips.Length)]);
    }

    // Feeds the zombie's speed to the animator so it walks or idles.
    private void UpdateAnimator()
    {
        // No animator.
        if (animator == null) return;
        // Set the Speed value smoothly.
        animator.SetFloat(SpeedHash, agent.velocity.magnitude, 0.1f, Time.deltaTime);
    }

    // Editor only: shows ranges when selected.
    private void OnDrawGizmosSelected()
    {
        // Yellow for detection.
        Gizmos.color = Color.yellow;
        // Detection range circle.
        Gizmos.DrawWireSphere(transform.position, detectionRange);
        // Red for attack.
        Gizmos.color = Color.red;
        // Attack range circle.
        Gizmos.DrawWireSphere(transform.position, attackRange);
    }
}