// Basic .NET types: Serializable and Action events.
using System;
// Core Unity types.
using UnityEngine;

// Lets Unity show a WeaponSlot in the Inspector.
[Serializable]
// One entry in the weapon list: a weapon, its visible model, and the wave it unlocks on.
public class WeaponSlot
{
    // The Weapon script for this slot.
    public Weapon weapon;
    [Tooltip("Optional: the visible weapon model. It is only shown while this weapon is equipped.")]
    // The visible 3D gun (optional); only shown while this weapon is equipped.
    public GameObject viewModel;
    [Tooltip("The weapon becomes available when this wave starts. 1 = from the beginning.")]
    // The wave at which the weapon becomes available (1 = from the start).
    [Min(1)] public int unlockWave = 1;
}

/// <summary>
/// Manages several Weapon components: number keys and scroll wheel switch between them,
/// new weapons unlock as waves progress, and ammo pickups feed the weapon that needs it most.
/// Add to the Main Camera. Each Weapon sits on its own child object; this script enables one at a time.
/// Other systems (HUD, camera shake) listen to this instead of to individual weapons.
/// </summary>
// Switches between weapons with number keys and the scroll wheel, unlocks them as waves progress, and forwards weapon events to the HUD.
public class WeaponSwitcher : MonoBehaviour
{
    [Tooltip("Slot order = number keys: slot 1 is key 1, slot 2 is key 2, and so on.")]
    // The list of weapon slots. Slot 1 is key 1, slot 2 is key 2, and so on.
    [SerializeField] private WeaponSlot[] slots;
    [Tooltip("Seconds after equipping before the weapon can fire.")]
    // Seconds after switching before the new weapon can fire.
    [SerializeField] private float equipDelay = 0.3f;
    // Whether the mouse wheel changes weapons.
    [SerializeField] private bool scrollToSwitch = true;

    // The weapon currently in the player's hands.
    public Weapon Current { get; private set; }
    // Which slot is equipped (-1 = none yet).
    public int CurrentIndex { get; private set; } = -1;

    // Events forwarded from whichever weapon is currently equipped.
    // Raised when the equipped weapon fires a shot.
    public event Action OnFired;
    // Raised when a shot hits a zombie (true if it killed it).
    public event Action<bool> OnHit;
    // Raised when a shot hits the head.
    public event Action OnHeadshot;
    // Raised when ammo changes: (bullets in the magazine, reserve bullets).
    public event Action<int, int> OnAmmoChanged;
    // Raised when a reload starts (true) or ends (false).
    public event Action<bool> OnReloadStateChanged;

    // Raised when the player switches weapon.
    public event Action<Weapon> OnWeaponChanged;
    // Raised when a new weapon unlocks at the start of a wave.
    public event Action<Weapon> OnWeaponUnlocked;

    // Which slots are currently unlocked.
    private bool[] unlocked;
    // The wave spawner, used to learn when a new wave starts.
    private WaveSpawner spawner;

    /// <summary>True when every unlocked weapon has no ammo at all (magazine and reserve).</summary>
    // True when no unlocked weapon has any ammo left.
    public bool AllWeaponsEmpty
    {
        get
        {
            bool any = false;
            for (int i = 0; i < slots.Length; i++)
            {
                if (!unlocked[i] || slots[i].weapon == null) continue;
                any = true;
                if (slots[i].weapon.MagazineAmmo + slots[i].weapon.ReserveAmmo > 0) return false;
            }
            return any;
        }
    }

    /// <summary>Reserve ammo of the emptiest unlocked weapon, from 0 to 1.</summary>
    // Reserve ammo of the emptiest unlocked weapon (0 to 1); used by the pickup dropper.
    public float LowestReserveFraction
    {
        get
        {
            float lowest = 1f;
            for (int i = 0; i < slots.Length; i++)
            {
                if (!unlocked[i] || slots[i].weapon == null) continue;
                lowest = Mathf.Min(lowest, slots[i].weapon.ReserveFraction);
            }
            return lowest;
        }
    }

    // How many weapon slots there are (the HUD uses this to draw its weapon row).
    public int SlotCount => slots != null ? slots.Length : 0;

    // The weapon in a given slot, or null if the slot does not exist.
    public Weapon GetSlotWeapon(int index)
    {
        return slots != null && index >= 0 && index < slots.Length ? slots[index].weapon : null;
    }

    // Whether a given slot is unlocked yet.
    public bool IsSlotUnlocked(int index)
    {
        return unlocked != null && index >= 0 && index < unlocked.Length && unlocked[index];
    }

    // Awake runs once at startup: checks the slots and wires up the event forwarding.
    private void Awake()
    {
        // Slot 1 must have a weapon, otherwise the script switches itself off.
        if (slots == null || slots.Length == 0 || slots[0].weapon == null)
        {
            Debug.LogError("WeaponSwitcher: assign at least one weapon in Slots (slot 1 must not be empty).", this);
            enabled = false;
            return;
        }

        // Start with every slot locked.
        unlocked = new bool[slots.Length];

        for (int i = 0; i < slots.Length; i++)
        {
            Weapon w = slots[i].weapon; // declared per loop pass so each handler below keeps its own weapon
            if (w == null) continue;

            // Weapons that unlock on wave 1 are available straight away.
            unlocked[i] = slots[i].unlockWave <= 1;

            // Forward events, but only from the equipped weapon.
            // Forward each weapon's events, but only while that weapon is the equipped one.
            w.OnFired += () => { if (w == Current) OnFired?.Invoke(); };
            w.OnHit += killed => { if (w == Current) OnHit?.Invoke(killed); };
            w.OnHeadshot += () => { if (w == Current) OnHeadshot?.Invoke(); };
            w.OnAmmoChanged += (mag, reserve) => { if (w == Current) OnAmmoChanged?.Invoke(mag, reserve); };
            w.OnReloadStateChanged += reloading => { if (w == Current) OnReloadStateChanged?.Invoke(reloading); };
        }
    }

    // Start runs after every Awake: set up the starting weapon and listen for waves.
    private void Start()
    {
        // Wait until Start so every Weapon has finished its own Awake before we switch it off.
        // Switch every weapon off first.
        foreach (WeaponSlot slot in slots)
            SetEquipped(slot, false);

        for (int i = 0; i < slots.Length; i++)
        {
            if (unlocked[i])
            {
                // Equip the first unlocked weapon.
                Equip(i);
                break;
            }
        }

        // Listen for new waves so weapons can unlock.
        if (GameManager.Instance != null)
        {
            spawner = GameManager.Instance.Spawner;
            if (spawner != null) spawner.OnWaveStarted += HandleWaveStarted;
        }
    }

    // Stop listening to the spawner when this object is destroyed.
    private void OnDestroy()
    {
        if (spawner != null) spawner.OnWaveStarted -= HandleWaveStarted;
    }

    // Runs every frame: reads the number keys and the mouse wheel.
    private void Update()
    {
        // Ignore input while paused or while a menu has the mouse.
        if (Time.timeScale <= 0f || Cursor.lockState != CursorLockMode.Locked) return;

        for (int i = 0; i < slots.Length && i < 9; i++)
        {
            // Keys 1, 2, 3... equip slots 1, 2, 3...
            if (Input.GetKeyDown(KeyCode.Alpha1 + i))
                Equip(i);
        }

        if (!scrollToSwitch) return;

        // How far the mouse wheel moved this frame.
        float scroll = Input.mouseScrollDelta.y;
        // Wheel up goes to the previous weapon, wheel down to the next.
        if (scroll > 0f) Cycle(-1);
        else if (scroll < 0f) Cycle(1);
    }

    /// <summary>
    /// Adds ammo as a percentage of a weapon's maximum reserve, to the unlocked weapon that is lowest on ammo.
    /// Returns the number of rounds added (0 if every weapon is full).
    /// </summary>
    // Gives ammo to the unlocked weapon that is lowest on ammo. Returns how many bullets were added.
    public int AddAmmoPercent(float percent)
    {
        // The weapon that will receive the ammo.
        Weapon target = null;
        // The lowest ammo fraction found so far.
        float lowest = float.MaxValue;

        for (int i = 0; i < slots.Length; i++)
        {
            // Skip locked weapons.
            if (!unlocked[i]) continue;

            Weapon w = slots[i].weapon;
            if (w == null || w.Data == null) continue;
            // Skip weapons whose reserve is already full.
            if (w.ReserveAmmo >= w.Data.maxReserve) continue; // full

            float fraction = w.ReserveFraction;
            // Remember the emptiest weapon.
            if (fraction < lowest)
            {
                lowest = fraction;
                target = w;
            }
        }

        // Give it the ammo (or return 0 if every weapon is full).
        return target != null ? target.AddReserveAmmoPercent(percent) : 0;
    }

    // Puts the weapon in the given slot into the player's hands.
    private void Equip(int index)
    {
        // Ignore slot numbers that do not exist.
        if (index < 0 || index >= slots.Length) return;
        // ||Ignore locked, empty or already equipped slots.
        if (!unlocked[index] || slots[index].weapon == null || index == CurrentIndex) return;

        // Put the previous weapon away first.
        if (CurrentIndex >= 0)
            SetEquipped(slots[CurrentIndex], false); // switching mid-reload cancels the reload

        // Remember the new slot and weapon.
        CurrentIndex = index;
        Current = slots[index].weapon;

        // Switch the new weapon on.
        SetEquipped(slots[index], true);
        // Stop it firing for a moment after switching.
        Current.SetEquipDelay(equipDelay);

        // Tell the HUD and other listeners.
        OnWeaponChanged?.Invoke(Current);
    }

    // Moves to the next (1) or previous (-1) unlocked weapon.
    private void Cycle(int direction)
    {
        // Number of slots to look through.
        int count = slots.Length;

        // Try each slot in turn until an unlocked one is found.
        for (int step = 1; step <= count; step++)
        {
            // Wrap around the ends of the list.
            int index = ((CurrentIndex + direction * step) % count + count) % count;
            if (unlocked[index] && slots[index].weapon != null)
            {
                Equip(index);
                return;
            }
        }
    }

    // Called at the start of each wave: unlocks any weapon whose wave has arrived.
    private void HandleWaveStarted(int wave)
    {
        for (int i = 0; i < slots.Length; i++)
        {
            // Skip weapons that are already unlocked or not yet due.
            if (unlocked[i] || slots[i].weapon == null || slots[i].unlockWave > wave) continue;

            // Unlock it.
            unlocked[i] = true;
            // Announce the unlock (the HUD shows "NEW WEAPON").
            OnWeaponUnlocked?.Invoke(slots[i].weapon);
            // Put the new weapon straight into the player's hands as a reward.
            Equip(i); // a new weapon is a reward, so put it straight into the player's hands
        }
    }

    // Switches a weapon (and its visible model) on or off.
    private static void SetEquipped(WeaponSlot slot, bool on)
    {
        // Enable or disable the Weapon script.
        if (slot.weapon != null) slot.weapon.enabled = on;
        // Show or hide the 3D gun model.
        if (slot.viewModel != null) slot.viewModel.SetActive(on);
    }
}