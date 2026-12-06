// Core Unity types: MonoBehaviour, Time, Mathf, etc.
using UnityEngine;

/// <summary>
/// Keeps the player alive across waves so health does not drain a little more every wave.
/// Two things happen:
///   1. Clearing a wave heals the player by a chunk of their maximum health.
///   2. After a few seconds without being hit, health slowly regenerates (like Call of Duty).
/// You do not have to add this by hand: AutoAttach() below creates it when the game starts.
/// It only uses the existing Health.Heal() and the spawner's OnWaveCleared event, so no other script changes.
/// </summary>
public class PlayerRegen : MonoBehaviour
{
    // Starts automatically after the scene loads (nothing to set up in the editor).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoAttach()
    {
        // Only one copy, and only in scenes that contain a GameManager (the game scene, not menus).
        if (FindFirstObjectByType<PlayerRegen>() != null) return;
        if (FindFirstObjectByType<GameManager>() == null) return;
        new GameObject("PlayerRegen").AddComponent<PlayerRegen>();
    }

    [Header("Wave clear heal")]
    // Fraction of the player's maximum health restored when a wave is cleared (0.6 = 60%).
    [SerializeField, Range(0f, 1f)] private float healOnWaveClear = 0.6f;

    [Header("Regeneration")]
    // Seconds without taking damage before health starts coming back.
    [SerializeField] private float regenDelay = 5f;
    // Health points restored per second while regenerating.
    [SerializeField] private float regenPerSecond = 6f;

    // The player's health component.
    private Health playerHealth;
    // The wave spawner (tells us when a wave is cleared).
    private WaveSpawner spawner;
    // The time of the most recent hit on the player.
    private float lastDamageTime = -999f;
    // Leftover fraction of a health point, so slow regeneration is not lost to rounding.
    private float carry;

    // Runs once after all Awake calls, so the GameManager already exists.
    private void Start()
    {
        GameManager game = GameManager.Instance;
        if (game == null) { enabled = false; return; }

        playerHealth = game.PlayerHealth;
        spawner = game.Spawner;

        // Remember when the player is hit, so regeneration waits.
        if (playerHealth != null) playerHealth.OnDamaged += HandleDamaged;
        // Heal the player when a wave is cleared.
        if (spawner != null) spawner.OnWaveCleared += HandleWaveCleared;
    }

    // Stop listening when this object is removed.
    private void OnDestroy()
    {
        if (playerHealth != null) playerHealth.OnDamaged -= HandleDamaged;
        if (spawner != null) spawner.OnWaveCleared -= HandleWaveCleared;
    }

    // Called whenever the player takes damage.
    private void HandleDamaged(float amount)
    {
        lastDamageTime = Time.time;
    }

    // Called when every zombie of a wave is dead.
    private void HandleWaveCleared(int wave)
    {
        if (playerHealth == null || playerHealth.IsDead) return;
        // Heal a fraction of the maximum (Heal never goes above the maximum).
        playerHealth.Heal(playerHealth.Max * healOnWaveClear);
    }

    // Runs every frame: slow regeneration while the player is not being hit.
    private void Update()
    {
        // Do nothing while paused, dead, already full, or if there is no player.
        if (playerHealth == null || playerHealth.IsDead || Time.timeScale <= 0f) return;
        if (playerHealth.Current >= playerHealth.Max) return;
        // Wait until the player has been safe for a few seconds.
        if (Time.time - lastDamageTime < regenDelay) return;

        // Add health gradually. Heal() takes whole or decimal amounts, but we batch small amounts to avoid tiny updates.
        carry += regenPerSecond * Time.deltaTime;
        if (carry >= 1f)
        {
            playerHealth.Heal(carry);
            carry = 0f;
        }
    }
}
