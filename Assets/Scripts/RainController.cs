using UnityEngine;

/// <summary>
/// Rain that follows the player. Builds its own particle system, so there is nothing to set up:
/// add it to an empty GameObject (the scene builder does this for you).
/// The optional Rain Material should use a transparent unlit shader such as Sprites/Default.
/// </summary>
// Makes rain fall around the player. It builds its own particle system, so no manual setup is needed.
public class RainController : MonoBehaviour
{
    // Material used for the raindrops (Sprites/Default works in every render pipeline).
    [SerializeField] private Material rainMaterial;
    // How heavy the rain is: 0 = none, 1 = heaviest.
    [SerializeField, Range(0f, 1f)] private float intensity = 0.7f;
    // How far above the player the rain starts (metres).
    [SerializeField] private float height = 16f;
    // Width and length of the rain area around the player.
    [SerializeField] private float areaSize = 36f;
    // How fast the drops fall.
    [SerializeField] private float fallSpeed = 24f;
    // Number of drops created per second at full intensity.
    [SerializeField] private float maxParticlesPerSecond = 1400f;
    // Colour and transparency of the drops.
    [SerializeField] private Color rainColor = new Color(0.75f, 0.82f, 0.95f, 0.45f);
    [Tooltip("Tag of the object the rain follows.")]
    // The rain follows whichever object has this tag.
    [SerializeField] private string followTag = "Player";

    // The particle system that makes the drops.
    private ParticleSystem rain;
    // The object the rain follows (the player).
    private Transform target;

    // Lets other scripts change how heavy the rain is while the game runs.
    public float Intensity
    {
        get { return intensity; }
        set { intensity = Mathf.Clamp01(value); ApplyIntensity(); }
    }

    // Awake runs once at startup: builds and configures the rain particle system.
    private void Awake()
    {
        // Create a child object to hold the particles.
        GameObject go = new GameObject("RainParticles");
        go.transform.SetParent(transform, false);
        // Add the particle system to it.
        rain = go.AddComponent<ParticleSystem>();
        // Stop the default behaviour while settings are applied.
        rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        // Main module: lifetime, speed, size, colour.
        var main = rain.main;
        main.loop = true;
        main.playOnAwake = false;
        // World space: drops stay where they are when the player moves.
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        // A drop lives just long enough to fall from the top to the ground.
        main.startLifetime = (height + 4f) / fallSpeed;
        // Start speed is zero; the falling speed comes from the velocity module below.
        main.startSpeed = 0f;
        // Drops are thin, with a little size variety.
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.05f);
        main.startColor = rainColor;
        // Gravity is off because the velocity module sets the fall speed.
        main.gravityModifier = 0f;
        // Upper limit on drops alive at once, for performance.
        main.maxParticles = 4000;

        // Shape module: where the drops appear.
        var shape = rain.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(areaSize, 0.1f, areaSize);

        // Velocity module: constant downward speed plus a slight sideways wind.
        var velocity = rain.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(1.2f);   // slight wind
        velocity.y = new ParticleSystem.MinMaxCurve(-fallSpeed);
        velocity.z = new ParticleSystem.MinMaxCurve(0f);

        // The renderer controls how the particles are drawn.
        ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
        // Stretch each drop along its direction of travel so it looks like a streak.
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.lengthScale = 6f;
        renderer.velocityScale = 0f;
        // Rain does not cast or receive shadows (saves performance).
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        // Use the assigned material, otherwise fall back to Sprites/Default.
        if (rainMaterial != null)
        {
            renderer.sharedMaterial = rainMaterial;
        }
        else
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null) renderer.sharedMaterial = new Material(shader);
            else Debug.LogWarning("RainController: no Rain Material assigned and Sprites/Default was not found.", this);
        }

        // Apply the starting intensity.
        ApplyIntensity();
        // Start the rain.
        rain.Play();
    }

    // LateUpdate runs after movement each frame so the rain follows the player smoothly.
    private void LateUpdate()
    {
        // Find the player once (by tag).
        if (target == null)
        {
            GameObject found = GameObject.FindGameObjectWithTag(followTag);
            if (found != null) target = found.transform;
        }

        if (target != null)
        {
            // Keep the rain above the player.
            transform.position = target.position + Vector3.up * height;
            transform.rotation = Quaternion.identity;
        }
    }

    // Sets how many drops are emitted per second.
    private void ApplyIntensity()
    {
        if (rain == null) return;

        var emission = rain.emission;
        // More intensity means more drops per second.
        emission.rateOverTime = maxParticlesPerSecond * intensity;
    }

    // Unity calls this in the editor when a value changes in the Inspector, so the slider updates the rain live.
    private void OnValidate()
    {
        ApplyIntensity();
    }
}