// Basic .NET types, used for the Action events.
using System;
// Needed for coroutines (the reload timer).
using System.Collections;
// Core Unity types.
using UnityEngine;

/// <summary>
/// Hitscan weapon. Attach to the camera (or a weapon object under it).
/// Behaviour comes from a WeaponData asset, so new guns need no new code.
/// Uses the classic Input Manager: Fire1 (left mouse) to shoot, R to reload.
/// </summary>
// One gun. It shoots an invisible ray (hitscan), so hits are instant. All numbers come from a WeaponData asset.
public class Weapon : MonoBehaviour
{
    // ---- Setup ----
    [Header("Setup")]
    // The data file with this gun's damage, ammo and recoil.
    [SerializeField] private WeaponData data;
    [Tooltip("Where shots originate and aim from. Usually the player camera.")]
    // Where shots start and aim from (the camera).
    [SerializeField] private Transform aimOrigin;
    [Tooltip("Layers a shot can hit. EXCLUDE the Player layer so you can't shoot yourself.")]
    // Which layers a shot can hit. The Player layer is excluded so you cannot shoot yourself.
    [SerializeField] private LayerMask hitMask = ~0;
    [Tooltip("Optional - used to add recoil to the camera.")]
    // Optional: the player, so shots can kick the camera (recoil).
    [SerializeField] private FirstPersonController player;

    // ---- Visual and sound effects ----
    [Header("Effects (all optional)")]
    // Flash at the gun barrel.
    [SerializeField] private ParticleSystem muzzleFlash;
    // Effect for hitting walls and objects.
    [SerializeField] private GameObject hitEffectPrefab;
    [Tooltip("Used instead of the hit effect when a shot hits a zombie (blood).")]
    // Effect used instead when a zombie is hit.
    [SerializeField] private GameObject bloodEffectPrefab;
    [Tooltip("A point light at the muzzle that blinks on each shot.")]
    // A light that blinks on each shot.
    [SerializeField] private Light muzzleLight;
    // How long the muzzle light stays on.
    [SerializeField] private float muzzleLightTime = 0.05f;
    // The speaker for gun sounds.
    [SerializeField] private AudioSource audioSource;
    // Sound of firing.
    [SerializeField] private AudioClip fireClip;
    // Click when the magazine is empty.
    [SerializeField] private AudioClip emptyClip;
    // Sound of reloading.
    [SerializeField] private AudioClip reloadClip;

    // Bullets left in the magazine.
    public int MagazineAmmo { get; private set; }
    // Spare bullets left.
    public int ReserveAmmo { get; private set; }
    // True while reloading.
    public bool IsReloading { get; private set; }
    // Lets other scripts read this gun's settings.
    public WeaponData Data => data;

    /// <summary>(magazine, reserve) - hook your ammo UI here.</summary>
    // Raised when ammo changes, with (magazine, reserve). The HUD ammo counter listens to this.
    public event Action<int, int> OnAmmoChanged;
    /// <summary>Fired every shot - for screen shake, weapon animation, etc.</summary>
    // Raised on every shot (camera shake, sounds).
    public event Action OnFired;
    /// <summary>True if the hit killed the target - for hit markers.</summary>
    // Raised when a shot hits a zombie. True means it killed it (hit marker).
    public event Action<bool> OnHit;
    /// <summary>Fires just before OnHit when the shot landed on a headshot zone.</summary>
    // Raised just before OnHit when the shot hit the head.
    public event Action OnHeadshot;
    // Raised when a reload starts (true) or ends (false).
    public event Action<bool> OnReloadStateChanged;

    // The earliest time the next shot is allowed (controls fire rate).
    private float nextFireTime;
    // When the muzzle light should switch off.
    private float muzzleLightOffTime;

    // Runs once; checks the setup and fills the ammo.
    private void Awake()
    {
        // No aim point assigned: use the main camera.
        if (aimOrigin == null && Camera.main != null)
            // Use the camera as the aim point.
            aimOrigin = Camera.main.transform;

        // No player assigned.
        if (player == null)
            // Look for the player on a parent object.
            player = GetComponentInParent<FirstPersonController>();

        // No weapon data assigned.
        if (data == null)
        {
            // Show a clear error in the Console.
            Debug.LogError("Weapon: no WeaponData assigned.", this);
            // Turn this gun off so it cannot cause more errors.
            enabled = false;
            // Stop here.
            return;
        }

        // Still no aim point.
        if (aimOrigin == null)
        {
            // Show a clear error.
            Debug.LogError("Weapon: no Aim Origin assigned and no MainCamera found.", this);
            enabled = false;
            return;
        }

        // Start with a full magazine.
        MagazineAmmo = data.magazineSize;
        // Start with the starting spare ammo.
        ReserveAmmo = data.startingReserve;
    }

    // Runs after every Awake.
    private void Start()
    {
        // Start (not Awake) so UI subscribed in Awake gets the first update.
        // Tell the HUD the starting ammo (done in Start so the HUD is already listening).
        OnAmmoChanged?.Invoke(MagazineAmmo, ReserveAmmo);
    }

    // Runs when the gun is switched off (for example when swapping weapons).
    private void OnDisable()
    {
        // Prevents getting stuck in "reloading" if the weapon is swapped out mid-reload.
        // Cancel any reload in progress.
        StopAllCoroutines();
        // If it was reloading.
        if (IsReloading)
        {
            // Clear the reloading state so the gun is not stuck.
            IsReloading = false;
            // Tell listeners the reload ended.
            OnReloadStateChanged?.Invoke(false);
        }
    }

    // Runs every frame.
    private void Update()
    {
        // WeaponSwitcher can re-enable a weapon whose Awake failed (e.g. no WeaponData). Do nothing rather than crash.
        // Do nothing if setup failed, rather than crash.
        if (data == null || aimOrigin == null) return;

        // Turn the muzzle light back off (this also switches it off at start if it was left on).
        // Switch the muzzle light off once its time is up.
        if (muzzleLight != null && muzzleLight.enabled && Time.time >= muzzleLightOffTime)
            // Light off.
            muzzleLight.enabled = false;

        // Don't shoot while the cursor is free (pause menu, or the click that recaptures the mouse).
        // Do not shoot while the cursor is free (pause menu).
        if (Cursor.lockState != CursorLockMode.Locked) return;

        // Automatic guns fire while the button is held. Others fire once per click.
        bool wantsFire = data.automatic ? Input.GetButton("Fire1") : Input.GetButtonDown("Fire1");

        // Try to shoot.
        if (wantsFire) TryFire();
        // R key reloads.
        if (Input.GetKeyDown(KeyCode.R)) TryReload();
    }

    // Fires if the gun is ready.
    private void TryFire()
    {
        // Cannot fire while reloading or before the next allowed time.
        if (IsReloading || Time.time < nextFireTime) return;

        // Magazine is empty.
        if (MagazineAmmo <= 0)
        {
            // Stops the empty click from repeating every frame.
            nextFireTime = Time.time + 0.25f; // stops the empty click from spamming
            // Play the empty click.
            Play(emptyClip);
            // Reload automatically.
            TryReload(); // auto-reload when empty
            // No shot.
            return;
        }

        // Work out the next allowed shot time from the fire rate.
        nextFireTime = Time.time + 1f / data.fireRate;
        // Use one bullet.
        MagazineAmmo--;

        // Do the shot.
        Shoot();
        // Update the HUD.
        OnAmmoChanged?.Invoke(MagazineAmmo, ReserveAmmo);
    }

    // Performs the shot: effects, rays and recoil.
    private void Shoot()
    {
        // Play the muzzle flash.
        if (muzzleFlash != null) muzzleFlash.Play();

        // If there is a muzzle light.
        if (muzzleLight != null)
        {
            // Switch it on.
            muzzleLight.enabled = true;
            // Schedule it to switch off.
            muzzleLightOffTime = Time.time + muzzleLightTime;
        }
        // Play the firing sound.
        Play(fireClip);

        // Fire each pellet (shotguns fire several).
        for (int i = 0; i < data.pellets; i++)
        {
            // Get this pellet's direction, with random spread.
            Vector3 dir = GetSpreadDirection();

            // Shoot an invisible ray and see what it hits.
            if (Physics.Raycast(aimOrigin.position, dir, out RaycastHit hit, data.range,
                                hitMask, QueryTriggerInteraction.Ignore))
            {
                // Deal with what was hit.
                HandleHit(hit);
            }
        }

        // If we know the player.
        if (player != null)
        {
            // Random sideways kick.
            float yaw = UnityEngine.Random.Range(-data.recoilYaw, data.recoilYaw);
            // Kick the camera.
            player.AddRecoil(data.recoilPitch, yaw);
        }

        // Tell listeners a shot was fired.
        OnFired?.Invoke();
    }

    // Returns the shot direction with random inaccuracy added.
    private Vector3 GetSpreadDirection()
    {
        // No spread: shoot straight ahead.
        if (data.spread <= 0f) return aimOrigin.forward;

        // A small random angle up/down and left/right.
        Quaternion offset = Quaternion.Euler(
            // Random vertical angle.
            UnityEngine.Random.Range(-data.spread, data.spread),
            // Random horizontal angle.
            UnityEngine.Random.Range(-data.spread, data.spread),
            0f);

        // Apply the offset relative to where the player is looking.
        return aimOrigin.rotation * (offset * Vector3.forward);
    }

    // Called for each ray that hits something.
    private void HandleHit(RaycastHit hit)
    {
        // Zombies may have colliders on child bones, so search upward for Health.
        // Look for a Health component on the thing hit or its parents (zombies can have colliders on child parts).
        Health health = hit.collider.GetComponentInParent<Health>();

        // A living target was hit.
        if (health != null && !health.IsDead)
        {
            // A HitZone on the collider we hit (e.g. the head) scales the damage.
            // Check whether the hit part is special, like the head.
            HitZone zone = hit.collider.GetComponent<HitZone>();
            // Headshots do extra damage. Everything else does normal damage.
            float multiplier = zone != null ? zone.DamageMultiplier : 1f;

            // Apply the damage.
            health.TakeDamage(data.damage * multiplier);

            // Announce a headshot (gold hit marker).
            if (zone != null && zone.IsHeadshot) OnHeadshot?.Invoke();
            // Announce the hit, and whether it killed (hit marker).
            OnHit?.Invoke(health.IsDead);
        }

        // Flesh gets blood, everything else gets the generic impact effect (both pooled).
        // Choose blood for flesh, or the normal impact effect for other surfaces.
        GameObject effect = (health != null && bloodEffectPrefab != null) ? bloodEffectPrefab : hitEffectPrefab;
        // Show the effect at the hit point, facing away from the surface, from the pool.
        EffectPool.Spawn(effect, hit.point, Quaternion.LookRotation(hit.normal), 2f);
    }

    // Starts a reload if one makes sense.
    public void TryReload()
    {
        // Already reloading.
        if (IsReloading) return;
        // Magazine already full.
        if (MagazineAmmo >= data.magazineSize) return;
        // No spare ammo.
        if (ReserveAmmo <= 0) return;

        // Start the reload.
        StartCoroutine(ReloadRoutine());
    }

    // The reload, run over time.
    private IEnumerator ReloadRoutine()
    {
        // Mark as reloading.
        IsReloading = true;
        // Tell listeners (the HUD shows RELOADING).
        OnReloadStateChanged?.Invoke(true);
        // Play the reload sound.
        Play(reloadClip);

        // Wait for the reload time.
        yield return new WaitForSeconds(data.reloadTime);

        // How many bullets are needed to fill the magazine.
        int needed = data.magazineSize - MagazineAmmo;
        // Take that many, or whatever is left.
        int taken = Mathf.Min(needed, ReserveAmmo);
        // Add them to the magazine.
        MagazineAmmo += taken;
        // Remove them from the spare ammo.
        ReserveAmmo -= taken;

        // Reload finished.
        IsReloading = false;
        // Tell listeners.
        OnReloadStateChanged?.Invoke(false);
        // Update the HUD.
        OnAmmoChanged?.Invoke(MagazineAmmo, ReserveAmmo);
    }

    /// <summary>For ammo pickups. Returns how much was actually added.</summary>
    // Adds spare ammo (used by pickups). Returns how much was really added.
    public int AddReserveAmmo(int amount)
    {
        // Remember the old amount.
        int before = ReserveAmmo;
        // Add ammo but never above the maximum.
        ReserveAmmo = Mathf.Min(data.maxReserve, ReserveAmmo + Mathf.Max(0, amount));
        // Update the HUD.
        OnAmmoChanged?.Invoke(MagazineAmmo, ReserveAmmo);
        // Report how much was added.
        return ReserveAmmo - before;
    }

    /// <summary>Reserve ammo as a fraction of the maximum, from 0 to 1.</summary>
    // Spare ammo as a fraction of the maximum (0 to 1). Used for the ammo drop chance.
    public float ReserveFraction => data != null && data.maxReserve > 0 ? (float)ReserveAmmo / data.maxReserve : 1f;

    /// <summary>Adds ammo as a percentage of this weapon's max reserve, so one pickup suits every gun.</summary>
    // Adds ammo as a percentage of this gun's maximum, so one pickup suits every gun.
    public int AddReserveAmmoPercent(float percent)
    {
        // No data, nothing to add.
        if (data == null) return 0;

        // Convert the percentage to bullets (at least 1).
        int amount = Mathf.Max(1, Mathf.RoundToInt(data.maxReserve * percent / 100f));
        // Add them.
        return AddReserveAmmo(amount);
    }

    /// <summary>Blocks firing for a moment, used by the weapon switcher when equipping.</summary>
    // Blocks firing briefly. The weapon switcher uses this when you swap guns.
    public void SetEquipDelay(float seconds)
    {
        // Push back the next allowed shot time.
        nextFireTime = Mathf.Max(nextFireTime, Time.time + seconds);
    }

    // Plays a sound.
    private void Play(AudioClip clip)
    {
        // Skip if there is no speaker or sound.
        if (audioSource == null || clip == null) return;
        // Slightly vary the pitch so repeated sounds are less repetitive.
        audioSource.pitch = UnityEngine.Random.Range(0.95f, 1.05f); // tiny variation sounds far less repetitive
        // Play the sound once.
        audioSource.PlayOneShot(clip);
    }
}