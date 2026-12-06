// Core Unity types.
using UnityEngine;

/// <summary>
/// Flashes an object a solid colour for a split second when it takes damage.
/// Add to the zombie root (next to Health). Works with Built-in and URP materials
/// and does not create or change any materials.
/// </summary>
// Needs a Health component to listen to.
[RequireComponent(typeof(Health))]
// Makes a zombie flash a solid colour for a moment when it takes damage.
public class HitFlash : MonoBehaviour
{
    // The colour of the flash (red).
    [SerializeField] private Color flashColor = new Color(1f, 0.15f, 0.15f);
    // How long the flash lasts in seconds.
    [SerializeField] private float flashTime = 0.08f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"); // URP
    private static readonly int ColorId = Shader.PropertyToID("_Color");         // Built-in

    // The zombie's health (to know when it is damaged).
    private Health health;
    // Every mesh on the zombie.
    private Renderer[] renderers;
    // A property block changes a colour without creating new materials.
    private MaterialPropertyBlock block;
    // When the current flash should stop.
    private float flashEndTime;
    // True while a flash is showing.
    private bool flashing;

    // Awake runs once: caches the references.
    private void Awake()
    {
        health = GetComponent<Health>();
        // Collect every mesh so the whole zombie flashes (including a 3D model).
        renderers = GetComponentsInChildren<Renderer>();
        // Create the reusable property block.
        block = new MaterialPropertyBlock();
    }

    // Runs each time the zombie is switched on (including when reused from the pool).
    private void OnEnable()
    {
        // Flash whenever the zombie takes damage.
        health.OnDamaged += HandleDamaged;
        ClearFlash(); // pooled zombies must never come back still flashing
    }

    // Runs when switched off: stop listening.
    private void OnDisable()
    {
        health.OnDamaged -= HandleDamaged;
    }

    // Runs every frame.
    private void Update()
    {
        // End the flash when its time is up.
        if (flashing && Time.time >= flashEndTime)
            ClearFlash();
    }

    // Called when the zombie takes damage: starts the flash.
    private void HandleDamaged(float amount)
    {
        // Set the colour for both URP and Built-in materials.
        block.SetColor(BaseColorId, flashColor);
        block.SetColor(ColorId, flashColor);

        // Apply the flash colour to every mesh.
        foreach (Renderer r in renderers)
            if (r != null) r.SetPropertyBlock(block);

        // Start timing the flash.
        flashing = true;
        flashEndTime = Time.time + flashTime;
    }

    // Removes the flash and restores normal colours.
    private void ClearFlash()
    {
        // No longer flashing.
        flashing = false;

        // Clear the override on every mesh (null restores the original look).
        foreach (Renderer r in renderers)
            if (r != null) r.SetPropertyBlock(null);
    }
}