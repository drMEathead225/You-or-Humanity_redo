// Core Unity types: MonoBehaviour, GameObject, Mathf, etc.
using UnityEngine;
// Lets us read the private settings of PickupDropper (reflection).
using System.Reflection;

/// <summary>
/// Gives the player more ammo so wave 6 is reachable. Three changes, all in this one script:
///   1. Every gun starts with more spare ammo and can carry more.
///   2. Zombies drop ammo more often.
///   3. Clearing a wave refills a chunk of spare ammo for every gun.
/// You do not have to add this by hand: AutoAttach() below creates it when the game starts.
/// It only uses things the other scripts already offer (WeaponData numbers, Weapon.AddReserveAmmoPercent,
/// WaveSpawner.OnWaveCleared), so no other script has to change.
/// </summary>
public class AmmoBoost : MonoBehaviour
{
    // Starts automatically after the scene loads (nothing to set up in the editor).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoAttach()
    {
        // Only one copy, and only in scenes that contain a GameManager (the game scene, not menus).
        if (FindFirstObjectByType<AmmoBoost>() != null) return;
        if (FindFirstObjectByType<GameManager>() == null) return;
        new GameObject("AmmoBoost").AddComponent<AmmoBoost>();
    }

    [Header("Spare ammo")]
    // Each gun starts with at least this many full magazines of spare ammo.
    [SerializeField] private int startingMagazines = 8;
    // Each gun can carry at least this many full magazines of spare ammo.
    [SerializeField] private int maxMagazines = 20;

    [Header("Zombie drops")]
    // Chance that a killed zombie drops ammo (the old value was 0.20, which is 20%).
    [SerializeField, Range(0f, 1f)] private float ammoDropChance = 0.40f;

    [Header("Wave clear refill")]
    // Percent of each gun's maximum spare ammo given back when a wave is cleared.
    [SerializeField, Range(0f, 100f)] private float refillPercentOnWaveClear = 35f;

    // The wave spawner (tells us when a wave is cleared).
    private WaveSpawner spawner;

    // Runs once after all Awake calls, so the GameManager and every Weapon already exist.
    private void Start()
    {
        // Find every weapon, including ones that are switched off (the guns you are not holding).
        Weapon[] weapons = FindObjectsByType<Weapon>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (Weapon weapon in weapons)
        {
            // Skip a weapon with no data file.
            WeaponData data = weapon.Data;
            if (data == null) continue;

            // Work out the wanted numbers from the magazine size, so every gun gets a fair amount.
            int wantedStart = data.magazineSize * startingMagazines;
            int wantedMax = data.magazineSize * maxMagazines;

            // Only ever raise the numbers (Mathf.Max), so running this twice cannot keep growing them.
            data.maxReserve = Mathf.Max(data.maxReserve, wantedMax);
            data.startingReserve = Mathf.Max(data.startingReserve, wantedStart);

            // A gun that already started the game has its old, smaller reserve. Top it up to the new start amount.
            // (A gun that has not woken up yet will read the new numbers by itself when it does.)
            if (weapon.ReserveAmmo > 0 && weapon.ReserveAmmo < data.startingReserve)
                weapon.AddReserveAmmo(data.startingReserve - weapon.ReserveAmmo);
        }

        // Make zombies drop ammo more often.
        BoostDropChance();

        // Refill ammo whenever a wave is cleared.
        GameManager game = GameManager.Instance;
        if (game != null) spawner = game.Spawner;
        if (spawner != null) spawner.OnWaveCleared += HandleWaveCleared;
    }

    // Stop listening when this object is removed.
    private void OnDestroy()
    {
        if (spawner != null) spawner.OnWaveCleared -= HandleWaveCleared;
    }

    // Raises the ammo drop chance inside PickupDropper without editing that script.
    private void BoostDropChance()
    {
        PickupDropper dropper = FindFirstObjectByType<PickupDropper>();
        if (dropper == null) return;

        // The chance is a private field, so we look it up by name (reflection).
        FieldInfo field = typeof(PickupDropper).GetField("baseAmmoChance",
            BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null) return;

        // Only raise it, never lower it.
        float current = (float)field.GetValue(dropper);
        if (current < ammoDropChance) field.SetValue(dropper, ammoDropChance);
    }

    // Called when a wave is cleared: give every gun a share of its maximum spare ammo.
    private void HandleWaveCleared(int wave)
    {
        Weapon[] weapons = FindObjectsByType<Weapon>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (Weapon weapon in weapons)
            weapon.AddReserveAmmoPercent(refillPercentOnWaveClear);
    }
}
