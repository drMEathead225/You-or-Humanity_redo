// Core Unity types.
using UnityEngine;

/// <summary>
/// All the numbers that define a weapon. Create assets via
/// Right-click in Project > Create > Zombie FPS > Weapon Data.
/// Pistol, rifle and shotgun are the same Weapon script with different data.
/// </summary>
// Adds "Create > Zombie FPS > Weapon Data" to the right-click menu so weapons can be made as asset files.
[CreateAssetMenu(fileName = "NewWeapon", menuName = "Zombie FPS/Weapon Data")]
// A ScriptableObject is a data file. All of a weapon's numbers live here, so new guns need no new code.
public class WeaponData : ScriptableObject
{
    // ---- Damage settings ----
    [Header("Damage")]
    // Name shown on the HUD.
    public string weaponName = "Pistol";
    // Damage dealt by each pellet.
    public float damage = 25f;
    // Maximum shooting distance in metres.
    public float range = 100f;
    // Number of pellets per shot (a shotgun fires several, the other guns fire one).
    [Tooltip("Projectiles per shot. 1 for pistol/rifle, 6-10 for a shotgun.")]
    [Min(1)] public int pellets = 1;
    // Accuracy: the bigger the angle, the more the shots scatter.
    [Tooltip("Random cone angle in degrees. 0 = perfectly accurate.")]
    public float spread = 0.5f;

    // ---- Fire rate settings ----
    [Header("Fire Rate")]
    // How fast the weapon fires.
    [Tooltip("Shots per second.")]
    public float fireRate = 4f;
    // Automatic weapons keep firing while the button is held.
    [Tooltip("Hold to keep firing.")]
    public bool automatic = false;

    // ---- Ammo settings ----
    [Header("Ammo")]
    // Bullets that fit in one magazine.
    [Min(1)] public int magazineSize = 12;
    // Spare bullets at the start of the game.
    public int startingReserve = 48;
    // Most spare bullets that can be carried.
    public int maxReserve = 120;
    // Seconds a reload takes.
    public float reloadTime = 1.4f;

    // ---- Recoil settings ----
    [Header("Recoil (degrees)")]
    // How far the view kicks upward on every shot.
    public float recoilPitch = 1.5f;
    // Random sideways kick on every shot.
    public float recoilYaw = 0.4f;
}