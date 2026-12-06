// Basic .NET types: the Action events used below.
using System;
// Core Unity types.
using UnityEngine;

/// <summary>
/// Shared health for the player and every zombie.
/// Other systems (UI, AI, effects) subscribe to the events instead of polling.
/// </summary>
// One reusable health component. The player and every zombie use it, so damage and death work the same everywhere.
public class Health : MonoBehaviour
{
    // Maximum health. Set per object in the Inspector.
    [SerializeField] private float maxHealth = 100f;

    // Health right now. Only this script changes it (through the methods below).
    public float Current { get; private set; }
    // Maximum health (read-only for other scripts).
    public float Max => maxHealth;
    // True once health has reached 0.
    public bool IsDead => Current <= 0f;

    /// <summary>(current, max) - fires on any change, including heal and reset.</summary>
    // Raised on any change, with (current, max). The HUD health bar listens to this.
    public event Action<float, float> OnHealthChanged;
    /// <summary>Amount of damage taken - good for hit flashes and sounds.</summary>
    // Raised when damage is taken, with the amount (hit flash, screen shake, red flash).
    public event Action<float> OnDamaged;
    // Raised once when health reaches 0.
    public event Action OnDeath;

    // Awake runs once when the object is created.
    private void Awake()
    {
        // Start at full health.
        Current = maxHealth;
    }

    // Reduces health. Weapons call this on zombies, and zombies call it on the player.
    public void TakeDamage(float amount)
    {
        // Ignore damage to something already dead, and invalid amounts.
        if (IsDead || amount <= 0f) return;

        // Subtract the damage but never go below 0.
        Current = Mathf.Max(0f, Current - amount);
        // Tell listeners how much damage was taken.
        OnDamaged?.Invoke(amount);
        // Tell listeners the new health (updates the health bar).
        OnHealthChanged?.Invoke(Current, maxHealth);

        // Health ran out.
        if (Current <= 0f)
            // Announce the death (game over for the player, corpse for a zombie).
            OnDeath?.Invoke();
    }

    // Restores health up to the maximum (used by health pickups).
    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;

        // Add health but never go above the maximum.
        Current = Mathf.Min(maxHealth, Current + amount);
        // Update listeners.
        OnHealthChanged?.Invoke(Current, maxHealth);
    }

    /// <summary>Call when reusing a pooled object.</summary>
    // Restores full health. Used when a pooled zombie is reused.
    public void ResetHealth()
    {
        // Back to full.
        Current = maxHealth;
        // Update listeners.
        OnHealthChanged?.Invoke(Current, maxHealth);
    }

    // Changes the maximum (the wave spawner makes later zombies tougher with this).
    public void SetMaxHealth(float value, bool refill = true)
    {
        // Never less than 1.
        maxHealth = Mathf.Max(1f, value);
        // Optionally refill to the new maximum.
        if (refill) Current = maxHealth;
        // Update listeners.
        OnHealthChanged?.Invoke(Current, maxHealth);
    }
}