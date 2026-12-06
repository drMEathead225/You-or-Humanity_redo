// Core Unity types: MonoBehaviour, Collider, Renderer, Time, Mathf, AudioSource, etc.
using UnityEngine;

// The two kinds of pickup. Add new kinds here and handle them in TryApply.
public enum PickupType { Health, Ammo }

/// <summary>
/// A collectible. Walk into it to use it. Requires a trigger Collider.
/// Works two ways: dropped by PickupDropper (pooled, expires after a while)
/// or hand-placed in the level (set Lifetime to 0 and it stays forever).
/// A pickup that would be wasted (full health, full ammo) is left on the ground for later.
/// </summary>
// Unity adds a Collider automatically if this object has none (needed to detect the player walking in).
[RequireComponent(typeof(Collider))]
public class Pickup : MonoBehaviour
{
    // ---------------- Inspector settings ----------------
    [Header("What it does")]
    // Health or Ammo.
    [SerializeField] private PickupType type = PickupType.Health;
    [Tooltip("Health restored, or for ammo: percent of a weapon's max reserve (25 = a quarter of the max).")]
    // How strong the pickup is (health points, or percent of max reserve ammo).
    [SerializeField] private float amount = 25f;
    [Tooltip("Seconds before it disappears. 0 = never (use for hand-placed pickups).")]
    // How long it stays before vanishing (0 = forever).
    [SerializeField] private float lifetime = 25f;
    [Tooltip("It blinks during its last few seconds so players can see it is about to vanish.")]
    // How many seconds before vanishing it starts blinking.
    [SerializeField] private float blinkTime = 5f;

    [Header("Look")]
    [Tooltip("Child object to spin and bob. Leave empty to animate this object itself.")]
    // The object that spins and bobs.
    [SerializeField] private Transform visual;
    // Spin speed in degrees per second.
    [SerializeField] private float spinSpeed = 90f;
    // How far it moves up and down (metres).
    [SerializeField] private float bobHeight = 0.12f;
    // How fast it bobs.
    [SerializeField] private float bobSpeed = 2.5f;

    [Header("Feedback (optional)")]
    // Sound played when picked up (optional).
    [SerializeField] private AudioClip collectClip;
    // Volume of the pickup sound.
    [SerializeField, Range(0f, 1f)] private float collectVolume = 0.8f;
    // Particle effect spawned when picked up (optional).
    [SerializeField] private GameObject collectEffectPrefab;

    // Lets other scripts read what kind of pickup this is.
    public PickupType Type => type;

    // Every renderer on this object, used to show or hide it when blinking.
    private Renderer[] renderers;
    // The resting position the bobbing is measured from.
    private Vector3 baseLocalPosition;
    // The visual child's original position (when a child is used).
    private Vector3 childBasePosition;
    // The time at which the pickup disappears.
    private float despawnTime;
    // Random offset so pickups do not bob in sync.
    private float phase;
    // True once picked up, so it cannot be collected twice.
    private bool collected;
    // Whether it is currently shown (used for blinking).
    private bool visible = true;

    // Reset runs in the editor when the component is first added or Reset is chosen.
    private void Reset()
    {
        // Picking up needs a trigger; set it up automatically when the component is added.
        // Make sure the collider is a trigger so the player walks through it.
        Collider col = GetComponent<Collider>();
        if (col != null) col.isTrigger = true;
    }

    // Awake runs once when the object is created.
    private void Awake()
    {
        // Find the collider that detects the player.
        Collider col = GetComponent<Collider>();
        col.isTrigger = true;

        // With no visual child, animate this object itself; otherwise remember the child's start position.
        if (visual == null) visual = transform;
        else childBasePosition = visual.localPosition;

        // Collect every renderer so the whole pickup can blink.
        renderers = GetComponentsInChildren<Renderer>();
    }

    // OnEnable runs each time the object is switched on, including when it is reused from the pool.
    private void OnEnable()
    {
        // A reused pickup can be collected again.
        collected = false;
        // Start the countdown to disappearing.
        despawnTime = Time.time + lifetime;
        phase = Random.value * Mathf.PI * 2f; // so a group of pickups doesn't bob in sync

        // A visual child always bobs around its original spot. If we bob the root itself, the
        // spot it was placed at this time is the base (pooled objects get re-placed on every use).
        baseLocalPosition = visual == transform ? transform.localPosition : childBasePosition;

        // Always start visible (it may have been hidden mid-blink last time).
        SetVisible(true);
    }

    // Update runs every frame: animate the pickup and handle expiry.
    private void Update()
    {
        // Bob up and down using a sine wave.
        visual.localPosition = baseLocalPosition + Vector3.up * (Mathf.Sin((Time.time + phase) * bobSpeed) * bobHeight);
        // Spin around the vertical axis.
        visual.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.Self);

        // Lifetime 0 means it never expires.
        if (lifetime <= 0f) return;

        // Seconds left before it vanishes.
        float remaining = despawnTime - Time.time;
        // Time is up: remove it.
        if (remaining <= 0f)
        {
            Despawn();
            return;
        }

        // In the last few seconds, flash on and off as a warning.
        if (remaining < blinkTime)
            SetVisible(Mathf.Repeat(Time.time * 10f, 1f) > 0.9f);
    }

    // Unity calls this when something enters the trigger collider.
    private void OnTriggerEnter(Collider other)
    {
        // Ignore anything after it has been collected.
        if (collected) return;

        // Does the thing that touched it have a Health component?
        Health health = other.GetComponentInParent<Health>();
        if (health == null || health.IsDead) return;

        // Zombies have Health too, so make sure it is the player.
        if (!health.gameObject.CompareTag("Player")) return;

        // Try to use the pickup; if it would be wasted (full health or ammo) leave it on the ground.
        if (!TryApply(health)) return;

        // Mark it as used.
        collected = true;

        // Play the pickup sound where it was (works even after the object is removed).
        if (collectClip != null)
            AudioSource.PlayClipAtPoint(collectClip, transform.position, collectVolume);

        // Spawn the pickup effect (it cleans itself up after 1.5 seconds).
        EffectPool.Spawn(collectEffectPrefab, transform.position, Quaternion.identity, 1.5f);

        // Remove the pickup.
        Despawn();
    }

    // Applies the pickup's effect. Returns false if it would be wasted.
    private bool TryApply(Health player)
    {
        // Choose what to do based on the pickup type.
        switch (type)
        {
            // Health pickup.
            case PickupType.Health:
                if (player.Current >= player.Max) return false; // already full: don't waste it
                // Restore the health.
                player.Heal(amount);
                return true;

            // Ammo pickup.
            case PickupType.Ammo:
                // With a weapon switcher, the ammo goes to whichever weapon is lowest.
                WeaponSwitcher switcher = player.GetComponentInChildren<WeaponSwitcher>();
                if (switcher != null)
                    return switcher.AddAmmoPercent(amount) > 0;

                // No switcher: fall back to a single weapon.
                Weapon weapon = player.GetComponentInChildren<Weapon>();
                if (weapon == null) return false;
                return weapon.AddReserveAmmoPercent(amount) > 0; // 0 added = already full
        }

        // Unknown pickup type: do nothing.
        return false;
    }

    // Removes the pickup, returning it to the pool if it came from one.
    private void Despawn()
    {
        // Pooled pickups (made by PickupDropper) have a PooledEffect component.
        PooledEffect pooled = GetComponent<PooledEffect>();
        if (pooled != null) pooled.ReturnNow();
        else Destroy(gameObject); // hand-placed pickup
    }

    // Shows or hides every renderer (used for blinking).
    private void SetVisible(bool show)
    {
        // Nothing to change.
        if (visible == show) return;
        // Remember the new state.
        visible = show;

        // Switch each renderer on or off.
        foreach (Renderer r in renderers)
            if (r != null) r.enabled = show;
    }
}