// Needed for coroutines (the lightning timing).
using System.Collections;
// Core Unity types.
using UnityEngine;
// Gives access to the ambient light mode setting.
using UnityEngine.Rendering;

/// <summary>
/// One component that sets the whole mood: dark fog, night ambient light, moonlight, and optional lightning.
/// The fog gets thicker every wave, so the horde emerges from the dark and distant pop-in stays hidden.
/// Add to any empty GameObject. Everything is applied from code, so there is nothing else to configure.
/// </summary>
// Creates the spooky night mood: dark fog, dim moonlight and lightning. The fog thickens every wave.
public class AtmosphereController : MonoBehaviour
{
    // ---- Fog settings ----
    [Header("Fog")]
    // Colour of the fog (nearly black).
    [SerializeField] private Color fogColor = new Color(0.05f, 0.07f, 0.08f);
    [Tooltip("Fog thickness at wave 1. Higher = shorter view distance.")]
    // How thick the fog is on wave 1. Higher means a shorter view distance.
    [SerializeField] private float startDensity = 0.03f;
    [Tooltip("Fog thickness once the final fog wave is reached.")]
    // How thick the fog gets at the end.
    [SerializeField] private float maxDensity = 0.07f;
    [Tooltip("Number of waves it takes to go from start to max density.")]
    // How many waves it takes to reach the thickest fog.
    [SerializeField] private int wavesToMaxFog = 10;

    // ---- Lighting settings ----
    [Header("Lighting")]
    // Colour of the general background light at night.
    [SerializeField] private Color ambientColor = new Color(0.035f, 0.045f, 0.065f);
    [Tooltip("The directional light (sun/moon). Auto-found if left empty.")]
    // The directional light, used as the moon. Found automatically if empty.
    [SerializeField] private Light sun;
    // How bright the moon is (very dim).
    [SerializeField] private float nightSunIntensity = 0.08f;
    // Colour of the moonlight (cold blue).
    [SerializeField] private Color moonColor = new Color(0.5f, 0.6f, 0.9f);
    [Tooltip("Replaces the daytime skybox with a flat night colour that matches the fog.")]
    // Replace the daytime sky with a flat night colour.
    [SerializeField] private bool replaceSkybox = true;

    // ---- Lightning settings ----
    [Header("Lightning (optional)")]
    // Turn lightning on or off.
    [SerializeField] private bool enableLightning = true;
    // Shortest wait between lightning strikes (seconds).
    [SerializeField] private float minInterval = 18f;
    // Longest wait between strikes (seconds).
    [SerializeField] private float maxInterval = 45f;
    // How bright a flash is.
    [SerializeField] private float flashIntensity = 1.2f;
    // Thunder sounds to choose from.
    [SerializeField] private AudioClip[] thunderClips;
    // How loud the thunder is.
    [SerializeField, Range(0f, 1f)] private float thunderVolume = 0.7f;

    // The wave spawner (tells us when a new wave starts).
    private WaveSpawner spawner;
    // The speaker used for thunder.
    private AudioSource audioSource;
    // The fog thickness we are slowly moving toward.
    private float targetDensity;

    // Runs once at the start.
    private void Awake()
    {
        // No light assigned: use the scene's sun, or search for a directional light.
        if (sun == null) sun = RenderSettings.sun != null ? RenderSettings.sun : FindDirectionalLight();

        // Apply the night fog and lighting.
        ApplyMood();

        // Create a speaker for thunder.
        audioSource = gameObject.AddComponent<AudioSource>();
        // It should not play anything by itself.
        audioSource.playOnAwake = false;
        // Make the sound 2D, so thunder is heard evenly everywhere.
        audioSource.spatialBlend = 0f;
    }

    // Runs after every Awake, so the game manager exists.
    private void Start()
    {
        // Only if the game manager exists.
        if (GameManager.Instance != null)
        {
            // Get the wave spawner.
            spawner = GameManager.Instance.Spawner;
            // Thicken the fog whenever a new wave begins.
            if (spawner != null) spawner.OnWaveStarted += HandleWaveStarted;
        }

        // Only run lightning if it is enabled and a light exists.
        if (enableLightning && sun != null)
            // Start the lightning loop.
            StartCoroutine(LightningRoutine());
    }

    // Runs when destroyed: stop listening for waves.
    private void OnDestroy()
    {
        // Stop listening.
        if (spawner != null) spawner.OnWaveStarted -= HandleWaveStarted;
    }

    // Runs when switched off.
    private void OnDisable()
    {
        // Put the lights back to normal night values.
        RestoreLighting();
    }

    // Runs every frame.
    private void Update()
    {
        // Ease toward the target so the fog creeps in rather than snapping between waves.
        // Ease the fog toward its target so it creeps in instead of snapping between waves.
        RenderSettings.fogDensity = Mathf.Lerp(
            RenderSettings.fogDensity, targetDensity, 1f - Mathf.Exp(-0.4f * Time.deltaTime));
    }

    // Sets up the whole night look.
    private void ApplyMood()
    {
        // Turn fog on.
        RenderSettings.fog = true;
        // Fog style: stays clear nearby and thickens quickly with distance.
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        // Set the fog colour.
        RenderSettings.fogColor = fogColor;
        // Start with the wave 1 thickness.
        RenderSettings.fogDensity = startDensity;
        // The target begins at the same value.
        targetDensity = startDensity;

        // Use one flat colour for ambient light.
        RenderSettings.ambientMode = AmbientMode.Flat;
        // Set that colour (dark blue).
        RenderSettings.ambientLight = ambientColor;

        // Replace the day sky if enabled.
        if (replaceSkybox)
        {
            // Remove the skybox.
            RenderSettings.skybox = null;

            // Find the main camera.
            Camera cam = Camera.main;
            // Only if there is one.
            if (cam != null)
            {
                // Fill the background with one colour.
                cam.clearFlags = CameraClearFlags.SolidColor;
                // Use the fog colour so the horizon blends in.
                cam.backgroundColor = fogColor;
            }
        }

        // If we have a moon light.
        if (sun != null)
        {
            // Make it dim.
            sun.intensity = nightSunIntensity;
            // Make it blue.
            sun.color = moonColor;
        }
    }

    // Returns the lights to normal night values (used after lightning flashes).
    private void RestoreLighting()
    {
        // Reset the ambient light.
        RenderSettings.ambientLight = ambientColor;
        // Reset the moon brightness.
        if (sun != null) sun.intensity = nightSunIntensity;
    }

    // Called when a new wave begins.
    private void HandleWaveStarted(int wave)
    {
        // How far through the fog progression we are (0 to 1).
        float t = Mathf.Clamp01((wave - 1f) / Mathf.Max(1, wavesToMaxFog));
        // Choose the new fog thickness for this wave.
        targetDensity = Mathf.Lerp(startDensity, maxDensity, t);
    }

    // Endless loop that makes lightning strike at random times.
    private IEnumerator LightningRoutine()
    {
        // Repeat forever.
        while (true)
        {
            // Wait a random time between strikes.
            yield return new WaitForSeconds(Random.Range(minInterval, maxInterval));

            // A few quick pulses look far more like real lightning than one steady flash.
            // A few quick pulses look more like real lightning than one steady flash.
            int pulses = Random.Range(2, 4);
            // Do each pulse.
            for (int i = 0; i < pulses; i++)
            {
                // Random brightness for this pulse.
                float strength = Random.Range(0.6f, 1f);
                // Flash the moon bright.
                sun.intensity = flashIntensity * strength;
                // Brighten the ambient light too.
                RenderSettings.ambientLight = Color.Lerp(ambientColor, moonColor * 0.5f, strength);
                // Keep the flash for a split second.
                yield return new WaitForSeconds(Random.Range(0.04f, 0.1f));

                // Return to darkness.
                RestoreLighting();
                // Short dark gap before the next pulse.
                yield return new WaitForSeconds(Random.Range(0.05f, 0.12f));
            }

            // Sound arrives after the light, like the real thing.
            // Only if thunder sounds were assigned.
            if (thunderClips != null && thunderClips.Length > 0)
            {
                // Thunder arrives after the light, like the real thing.
                yield return new WaitForSeconds(Random.Range(0.4f, 2.5f));
                // Play a random thunder clip.
                audioSource.PlayOneShot(thunderClips[Random.Range(0, thunderClips.Length)], thunderVolume);
            }
        }
    }

    // Searches the scene for a directional light (the sun or moon).
    private static Light FindDirectionalLight()
    {
        // Compile the next line only on newer Unity versions (Unity 6).
#if UNITY_2023_1_OR_NEWER
        // New Unity method to collect every light in the scene.
        Light[] lights = FindObjectsByType<Light>();
        // Otherwise use the older version below.
#else
        // Old Unity method for the same job.
        Light[] lights = FindObjectsOfType<Light>();
// End of the version check.
#endif
        // Look at each light.
        foreach (Light l in lights)
            // Return the first directional one.
            if (l.type == LightType.Directional) return l;

        // None found.
        return null;
    }
}