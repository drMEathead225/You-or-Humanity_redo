// Core Unity types.
using UnityEngine;

/// <summary>
/// Put on a child collider of a zombie (for example a small sphere at the head) to give that
/// body part a damage multiplier. Shots that hit it do more damage and show a gold hit marker.
/// The Health component stays on the zombie's root, and Weapon finds it automatically.
/// </summary>
// Needs a collider: this component marks that collider as a special body part.
[RequireComponent(typeof(Collider))]
// Marks a part of a zombie (like the head) as worth extra damage.
public class HitZone : MonoBehaviour
{
    // Damage multiplier for shots that hit this part (2.5 means 250% damage).
    [SerializeField] private float damageMultiplier = 2.5f;
    // Whether hits here count as headshots (gold hit marker).
    [Tooltip("Headshots trigger the gold hit marker. Untick for other zones such as legs (use a multiplier below 1).")]
    [SerializeField] private bool isHeadshot = true;

    // Read by the Weapon script when a shot lands.
    public float DamageMultiplier => damageMultiplier;
    // Read by the Weapon script to raise the headshot event.
    public bool IsHeadshot => isHeadshot;
}