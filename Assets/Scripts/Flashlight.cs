// Core Unity types.
using UnityEngine;

/// <summary>
/// Toggleable flashlight with a battery. Add to the Main Camera.
/// It creates its own spot light if you don't assign one. The battery drains while on and recharges
/// while off. As it dies the beam dims and flickers, and at zero it cuts out until it has recovered a little.
/// </summary>
// The player's flashlight: press F to toggle, with a battery that drains and recharges.
public class Flashlight : MonoBehaviour
{
    // ---- Beam settings ----
    [Header("Light (applied to the spot light)")]
    [Tooltip("Leave empty and a spot light is created for you.")]
    // The spot light that makes the beam. Created automatically if left empty.
    [SerializeField] private Light spotLight;
    // How bright the beam is.
    [SerializeField] private float intensity = 3f;
    // How far the beam reaches in metres.
    [SerializeField] private float range = 28f;
    // Width of the cone of light in degrees.
    [SerializeField, Range(10f, 120f)] private float spotAngle = 60f;
    // Beam colour (a warm white).
    [SerializeField] private Color lightColor = new Color(1f, 0.96f, 0.85f);
    [Tooltip("Shadows look great but cost performance. Try them on a good PC.")]
    // Shadows look better but cost performance, so they start off.
    [SerializeField] private bool castShadows = false;

    // ---- Controls ----
    [Header("Controls")]
    // The key that switches the flashlight on and off (F).
    [SerializeField] private KeyCode toggleKey = KeyCode.F;
    // Whether the flashlight is on when the game starts.
    [SerializeField] private bool startOn = true;

    // ---- Battery settings ----
    [Header("Battery")]
    // Turn the battery system on or off.
    [SerializeField] private bool useBattery = true;
    [Tooltip("Seconds of light from a full battery.")]
    // Seconds of light from a full battery.
    [SerializeField] private float batteryDuration = 90f;
    [Tooltip("Seconds to recharge from empty to full while switched off.")]
    // Seconds to refill an empty battery while the light is off.
    [SerializeField] private float rechargeDuration = 45f;
    [Tooltip("Below this charge (0-1) the beam dims and flickers.")]
    // Below this charge the beam dims and flickers as a warning.
    [SerializeField, Range(0.05f, 0.5f)] private float lowChargeThreshold = 0.25f;
    [Tooltip("After running dry, charge must recover to this before it can be switched on again.")]
    // After the battery dies it must recover to this level before the light can turn on again.
    [SerializeField, Range(0f, 0.5f)] private float relightThreshold = 0.2f;

    // ---- Sound (optional) ----
    [Header("Audio (optional)")]
    // Speaker used for the click sound.
    [SerializeField] private AudioSource audioSource;
    // The click sound played when toggling.
    [SerializeField] private AudioClip toggleClip;

    // True while the light is on. Other scripts can read it but not change it.
    public bool IsOn { get; private set; }
    /// <summary>Battery charge from 0 to 1.</summary>
    // Battery level from 0 (empty) to 1 (full). The HUD battery bar reads this.
    public float Charge => charge;

    // Current battery level. Starts full.
    private float charge = 1f;
    // The player's health, so the light can switch off when the player dies.
    private Health playerHealth;

    // Awake runs once at start: builds and configures the light.
    private void Awake()
    {
        // No light was assigned, so create one.
        if (spotLight == null)
        {
            // Make a new empty object for the light.
            GameObject go = new GameObject("Flashlight");
            // Attach it to the camera so it points where the player looks.
            go.transform.SetParent(transform, false);
            // Add the Light component.
            spotLight = go.AddComponent<Light>();
        }

        // Make it a spot light (a cone like a real torch).
        spotLight.type = LightType.Spot;
        // Apply the range.
        spotLight.range = range;
        // Apply the cone width.
        spotLight.spotAngle = spotAngle;
        // The bright inner core is half the cone width.
        spotLight.innerSpotAngle = spotAngle * 0.5f;
        // Apply the colour.
        spotLight.color = lightColor;
        // Apply the brightness.
        spotLight.intensity = intensity;
        // Turn soft shadows on or off.
        spotLight.shadows = castShadows ? LightShadows.Soft : LightShadows.None;

        // Switch to the starting state.
        SetOn(startOn);
    }

    // Start runs after every Awake, so the GameManager exists now.
    private void Start()
    {
        // Only continue if the game manager is present.
        if (GameManager.Instance != null)
        {
            // Get the player's health.
            playerHealth = GameManager.Instance.PlayerHealth;
            // Listen for the player's death.
            if (playerHealth != null) playerHealth.OnDeath += HandlePlayerDeath;
        }
    }

    // Runs when this object is destroyed.
    private void OnDestroy()
    {
        // Stop listening so there are no leftover references.
        if (playerHealth != null) playerHealth.OnDeath -= HandlePlayerDeath;
    }

    // Runs every frame.
    private void Update()
    {
        // Do nothing while the game is paused.
        if (Time.timeScale <= 0f) return; // paused

        // Toggle when the key is pressed.
        if (Input.GetKeyDown(toggleKey)) Toggle();

        // Drain or recharge the battery.
        if (useBattery) UpdateBattery(Time.deltaTime);
        // While on, update the dimming and flicker.
        if (IsOn) UpdateBeam();
    }

    // Handles a press of the flashlight key.
    private void Toggle()
    {
        // Play the click, even if the light does not come on.
        PlayToggleSound();

        // If it is on, turn it off.
        if (IsOn)
        {
            // Switch off.
            SetOn(false);
            // Done.
            return;
        }

        // A dead battery just clicks until it has recovered a little.
        // A dead battery only clicks until it has recovered a little.
        if (useBattery && charge < relightThreshold) return;

        // Otherwise switch on.
        SetOn(true);
    }

    // Changes the battery each frame (dt = time since last frame).
    private void UpdateBattery(float dt)
    {
        // Light is on: drain the battery.
        if (IsOn)
        {
            // Lower the charge, never below 0.
            charge = Mathf.Max(0f, charge - dt / Mathf.Max(1f, batteryDuration));
            // Battery is empty: the light cuts out.
            if (charge <= 0f) SetOn(false);
        }
        // Light is off: recharge.
        else
        {
            // Raise the charge, never above 1.
            charge = Mathf.Min(1f, charge + dt / Mathf.Max(1f, rechargeDuration));
        }
    }

    // Adjusts the brightness each frame, dimming and flickering when the battery is low.
    private void UpdateBeam()
    {
        // Brightness multiplier (1 = normal).
        float dim = 1f;
        // Flicker multiplier (1 = steady).
        float flicker = 1f;

        // The battery is running low.
        if (useBattery && charge < lowChargeThreshold)
        {
            // How low it is: 1 just started dying, 0 empty.
            float low = charge / lowChargeThreshold; // 1 = just started dying, 0 = empty
            // The emptier the battery, the dimmer the light (down to 40%).
            dim = Mathf.Lerp(0.4f, 1f, low);

            // Noise-driven dropouts that get more frequent as the battery empties.
            // A smooth random value that changes quickly over time.
            float noise = Mathf.PerlinNoise(Time.time * 22f, 0.5f);
            // When the noise dips low, the light almost cuts out. This happens more often as the battery empties.
            if (noise < (1f - low) * 0.6f) flicker = 0.1f;
        }

        // Apply the final brightness.
        spotLight.intensity = intensity * dim * flicker;
    }

    // Switches the light on or off.
    private void SetOn(bool on)
    {
        // Remember the state.
        IsOn = on;
        // Enable or disable the light itself.
        spotLight.enabled = on;
        // Reset to full brightness when turning on.
        if (on) spotLight.intensity = intensity;
    }

    // Called when the player dies.
    private void HandlePlayerDeath()
    {
        // Turn the light off.
        SetOn(false);
        // Disable this script so the light cannot be turned back on.
        enabled = false;
    }

    // Plays the click sound if a speaker and clip are assigned.
    private void PlayToggleSound()
    {
        if (audioSource != null && toggleClip != null)
            // Play the click once.
            audioSource.PlayOneShot(toggleClip);
    }
}