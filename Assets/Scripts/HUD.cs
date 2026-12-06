// Core Unity types: MonoBehaviour, Color, Vector2, Mathf, Time, etc.
using UnityEngine;
// Unity's UI types: Canvas, CanvasScaler, Image, Text.
using UnityEngine.UI;

/// <summary>
/// Survival-horror HUD built entirely in code (no Canvas or UI setup needed). Add to any empty GameObject.
///
/// Layout:
///   top-left      zone name + red tally marks for the wave
///   left          kills and headshot kills
///   bottom-left   portrait, points, segmented health
///   bottom-centre weapon slots (current highlighted, locked ones dimmed)
///   bottom-right  weapon name, fire mode, reload bar, magazine / reserve circle
///   right         flashlight battery ring
///   top-right     zombies remaining / next-wave countdown
///   centre        crosshair that opens on each shot, hit marker, wave + unlock announcements
///
/// The HUD always builds itself first, even if something else is missing, so you can always see it.
/// Anything it cannot find is reported in the Console (and on screen if there is no GameManager).
/// </summary>
// The restyled heads-up display. It builds all its UI in code and updates it from game events.
public class HUD : MonoBehaviour
{
    // ---------------- Settings editable in the Inspector ----------------
    [Header("Style")]
    // Name shown at the top left.
    [SerializeField] private string zoneName = "Arena";
    // Gold accent used for rings, panel lines and highlights.
    [SerializeField] private Color accentColor = new Color(0.88f, 0.63f, 0.27f);
    // Dark see-through background for the panels.
    [SerializeField] private Color panelColor = new Color(0.04f, 0.035f, 0.03f, 0.74f);
    // Red used for the wave tally marks.
    [SerializeField] private Color tallyColor = new Color(0.80f, 0.09f, 0.07f);

    // ---- game references
    // Game state, score and pause / win / lose events.
    private GameManager game;
    // The player's health.
    private Health playerHealth;
    // The weapon switcher (current weapon, slots, unlocks).
    private WeaponSwitcher switcher;
    // Used instead of the switcher in one-weapon setups.
    private Weapon singleWeapon;
    // The weapon currently equipped.
    private Weapon currentWeapon;
    // Wave number, zombies left and countdown.
    private WaveSpawner spawner;
    // The flashlight, for the battery ring.
    private Flashlight flashlight;

    // ---- generated art
    // The font used for all text.
    private Font font;
    // A generated solid circle image.
    private Sprite spriteFill;
    // A generated ring image.
    private Sprite spriteRing;

    // ---- ui elements
    // The root canvas rectangle everything is placed in.
    private RectTransform canvasRect;
    // Full-screen red image for hit flashes and the low-health pulse.
    private Image damageOverlay;
    // Zone name label.
    private Text zoneText;
    // Holder for the red tally marks.
    private RectTransform tallyRoot;
    // Big number used instead of tally marks after wave 30.
    private Text tallyNumber;
    // Kill counter text.
    private Text killsValue;
    // Headshot counter text.
    private Text headsValue;
    // Points text.
    private Text scoreText;
    // Health number text.
    private Text healthNumber;
    // The five health bar segments.
    private Image[] healthSegments;
    // Ring around the player portrait (pulses red at low health).
    private Image portraitRing;
    // The floating "+10" text.
    private Text scorePopup;
    // Position of the floating text.
    private RectTransform popupRect;
    // Where the floating text starts before it rises.
    private Vector2 popupBase;
    // Weapon name text.
    private Text weaponNameText;
    // Fire mode / "RELOADING" text.
    private Text modeText;
    // Background of the reload bar (hidden when not reloading).
    private GameObject reloadBarBack;
    // The part of the reload bar that grows.
    private RectTransform reloadBarFill;
    // Bullets in the magazine.
    private Text magText;
    // Reserve bullets.
    private Text reserveText;
    // Radial fill showing the flashlight battery.
    private Image flashFill;
    // The "F" inside the flashlight ring.
    private Text flashLetter;
    // "ZOMBIES n" / "NEXT WAVE IN n" text.
    private Text remainingText;
    // "WAVE n" label.
    private Text waveLabel;
    // The four crosshair bars.
    private RectTransform crossTop, crossBottom, crossLeft, crossRight;
    // Container of the X-shaped hit marker.
    private RectTransform hitMarker;
    // The two bars of the hit marker.
    private Image[] hitLines;
    // Big centre message ("WAVE 3", "WAVE CLEARED").
    private Text announceText;
    // "NEW WEAPON" message.
    private Text unlockText;
    // Red on-screen warning shown if setup is missing.
    private Text warningText;
    // Pause / game over / victory panel.
    private GameObject panel;
    // Panel title.
    private Text panelTitle;
    // Panel body text.
    private Text panelBody;
    // Backgrounds of the weapon slot boxes.
    private Image[] slotBacks;
    // Labels of the weapon slot boxes.
    private Text[] slotTexts;

    // ---- state
    // True once the UI has been built.
    private bool built;
    // Health as a 0-1 fraction.
    private float healthPct = 1f;
    // Strength of the red damage flash (fades to 0).
    private float flashAlpha;
    // Visibility of the hit marker (fades to 0).
    private float hitAlpha;
    // Last hit killed the zombie (red marker).
    private bool lastHitWasKill;
    // Last hit was a headshot kill (gold marker).
    private bool lastHitWasHeadshot;
    // Set by the headshot event so the next hit event knows.
    private bool headshotPending;
    // Seconds left on the centre announcement.
    private float announceTimer;
    // Seconds left on the weapon unlock message.
    private float unlockTimer;
    // Seconds left on the floating points text.
    private float popupTimer;
    // Extra crosshair gap after firing.
    private float crossKick;
    // True while reloading.
    private bool reloading;
    // Time the reload began.
    private float reloadStart;
    // Fire mode label ("SEMI-AUTO" etc.).
    private string modeString = "";
    // Kills counted by this HUD.
    private int kills;
    // Headshot kills counted by this HUD.
    private int headshotKills;
    // Previous score, to work out the "+N" amount.
    private int lastScore;
    // Last zombie count shown (avoids rewriting text every frame).
    private int lastRemaining = -1;
    // Last countdown second shown.
    private int lastCountdown = -1;
    // Wave whose tally marks are currently drawn.
    private int shownWave = -1;

    // ================================================================ lifecycle

    // Start runs once: builds the UI first (so it always appears), then connects to the game.
    private void Start()
    {
        // Load a font.
        font = LoadFont();
        // Generate the circle images in code (no image files needed).
        spriteFill = MakeCircleSprite(128, 0f);
        spriteRing = MakeCircleSprite(128, 7f);

        // Create every piece of the HUD.
        BuildUI();
        built = true;

        // Find the GameManager.
        game = GameManager.Instance;
        // No GameManager: show a warning on screen and stop (the HUD still draws).
        if (game == null)
        {
            Debug.LogError("HUD: add a GameManager to the scene first (the HUD still draws, but shows no data).", this);
            ShowWarning("HUD: no GameManager found in the scene");
            return;
        }

        // Fetch the other systems through the GameManager.
        playerHealth = game.PlayerHealth;
        switcher = game.Switcher;
        singleWeapon = game.Weapon;
        spawner = game.Spawner;
        flashlight = FindOne<Flashlight>();

        // Listen to health changes and show the starting health.
        if (playerHealth != null)
        {
            playerHealth.OnHealthChanged += HandleHealthChanged;
            playerHealth.OnDamaged += HandleDamaged;
            HandleHealthChanged(playerHealth.Current, playerHealth.Max);
        }
        else Debug.LogWarning("HUD: no player Health found (tag your player 'Player').", this);

        // Listen to the weapon switcher and build the weapon slot row.
        if (switcher != null)
        {
            switcher.OnAmmoChanged += HandleAmmoChanged;
            switcher.OnReloadStateChanged += HandleReloadChanged;
            switcher.OnHit += HandleHit;
            switcher.OnHeadshot += HandleHeadshot;
            switcher.OnFired += HandleFired;
            switcher.OnWeaponChanged += HandleWeaponChanged;
            switcher.OnWeaponUnlocked += HandleWeaponUnlocked;
            BuildSlots();
            HandleWeaponChanged(switcher.Current); // may still be null; the event covers that case
        }
        // No switcher: listen to the single weapon instead.
        else if (singleWeapon != null)
        {
            singleWeapon.OnAmmoChanged += HandleAmmoChanged;
            singleWeapon.OnReloadStateChanged += HandleReloadChanged;
            singleWeapon.OnHit += HandleHit;
            singleWeapon.OnHeadshot += HandleHeadshot;
            singleWeapon.OnFired += HandleFired;
            HandleWeaponChanged(singleWeapon);
        }
        else Debug.LogWarning("HUD: no Weapon or WeaponSwitcher found.", this);

        // Listen for wave events.
        if (spawner != null)
        {
            spawner.OnWaveStarted += HandleWaveStarted;
            spawner.OnWaveCleared += HandleWaveCleared;
            spawner.OnZombieKilled += HandleZombieKilled;
        }
        else Debug.LogWarning("HUD: no WaveSpawner found.", this);

        // Listen for score and game state changes.
        game.OnScoreChanged += HandleScoreChanged;
        game.OnStateChanged += HandleStateChanged;
        lastScore = game.Score;
        scoreText.text = game.Score.ToString();
    }

    // Stop listening to every event and free the generated textures.
    private void OnDestroy()
    {
        if (playerHealth != null)
        {
            playerHealth.OnHealthChanged -= HandleHealthChanged;
            playerHealth.OnDamaged -= HandleDamaged;
        }

        if (switcher != null)
        {
            switcher.OnAmmoChanged -= HandleAmmoChanged;
            switcher.OnReloadStateChanged -= HandleReloadChanged;
            switcher.OnHit -= HandleHit;
            switcher.OnHeadshot -= HandleHeadshot;
            switcher.OnFired -= HandleFired;
            switcher.OnWeaponChanged -= HandleWeaponChanged;
            switcher.OnWeaponUnlocked -= HandleWeaponUnlocked;
        }

        if (singleWeapon != null)
        {
            singleWeapon.OnAmmoChanged -= HandleAmmoChanged;
            singleWeapon.OnReloadStateChanged -= HandleReloadChanged;
            singleWeapon.OnHit -= HandleHit;
            singleWeapon.OnHeadshot -= HandleHeadshot;
            singleWeapon.OnFired -= HandleFired;
        }

        if (spawner != null)
        {
            spawner.OnWaveStarted -= HandleWaveStarted;
            spawner.OnWaveCleared -= HandleWaveCleared;
            spawner.OnZombieKilled -= HandleZombieKilled;
        }

        if (game != null)
        {
            game.OnScoreChanged -= HandleScoreChanged;
            game.OnStateChanged -= HandleStateChanged;
        }

        if (spriteFill != null) Destroy(spriteFill.texture);
        if (spriteRing != null) Destroy(spriteRing.texture);
    }

    // Runs every frame: smooth animations only. Numbers are updated by events.
    private void Update()
    {
        if (!built) return;

        // Unscaled time keeps the HUD animating during slow motion and pause.
        float dt = Time.unscaledDeltaTime; // keeps the UI animating during slow motion and pause

        // Damage flash plus a pulsing red edge when health is low.
        // Fade the damage flash out.
        flashAlpha = Mathf.MoveTowards(flashAlpha, 0f, dt * 1.8f);
        // Pulsing red screen edge when health is below 35%.
        float lowAlpha = 0f;
        if (healthPct < 0.35f)
            lowAlpha = (0.35f - healthPct) / 0.35f * (0.18f + 0.07f * Mathf.Sin(Time.unscaledTime * 4f));
        // Show whichever is stronger: the flash or the low-health pulse.
        damageOverlay.color = new Color(0.6f, 0f, 0f, Mathf.Max(flashAlpha, lowAlpha));

        // Portrait ring warns when health is low.
        // The portrait ring pulses between gold and red at low health.
        Color ringColor = healthPct < 0.35f
            ? Color.Lerp(accentColor, tallyColor, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f))
            : accentColor;
        portraitRing.color = ringColor;

        // Hit marker.
        // Fade the hit marker out.
        hitAlpha = Mathf.MoveTowards(hitAlpha, 0f, dt * 5f);
        // Marker colour: white = hit, red = kill, gold = headshot kill.
        Color hitColor;
        if (lastHitWasHeadshot) hitColor = new Color(1f, 0.8f, 0.1f, hitAlpha);       // gold = headshot kill
        else if (lastHitWasKill) hitColor = new Color(1f, 0.2f, 0.2f, hitAlpha);      // red = kill
        else hitColor = new Color(1f, 1f, 1f, hitAlpha);
        foreach (Image line in hitLines) line.color = hitColor;

        // Crosshair opens on each shot and closes again.
        // The crosshair gap closes back after each shot.
        crossKick = Mathf.MoveTowards(crossKick, 0f, dt * 70f);
        // Gap between the crosshair bars and the centre.
        float gap = 9f + crossKick;
        crossTop.anchoredPosition = new Vector2(0f, gap + 7f);
        crossBottom.anchoredPosition = new Vector2(0f, -(gap + 7f));
        crossLeft.anchoredPosition = new Vector2(-(gap + 7f), 0f);
        crossRight.anchoredPosition = new Vector2(gap + 7f, 0f);

        // Announcements fade over their last second.
        // Centre messages fade out during their last second.
        if (announceTimer > 0f)
        {
            announceTimer -= dt;
            announceText.color = new Color(1f, 1f, 1f, Mathf.Clamp01(announceTimer));
        }
        if (unlockTimer > 0f)
        {
            unlockTimer -= dt;
            unlockText.color = new Color(1f, 0.8f, 0.1f, Mathf.Clamp01(unlockTimer));
        }

        // Floating "+10" above the points.
        // The "+N" text rises and fades.
        if (popupTimer > 0f)
        {
            popupTimer -= dt;
            float t = 1f - Mathf.Clamp01(popupTimer / 1.1f);
            popupRect.anchoredPosition = popupBase + new Vector2(0f, t * 34f);
            scorePopup.color = new Color(1f, 0.82f, 0.3f, Mathf.Clamp01(popupTimer * 2f));
        }

        // Reload progress bar.
        // Grow the reload bar from empty to full over the reload time.
        if (reloading && currentWeapon != null && currentWeapon.Data != null)
        {
            float frac = Mathf.Clamp01((Time.time - reloadStart) / Mathf.Max(0.05f, currentWeapon.Data.reloadTime));
            reloadBarFill.anchorMax = new Vector2(frac, 1f);
        }

        // Flashlight battery ring.
        // Update the flashlight battery ring.
        if (flashlight != null)
        {
            flashFill.fillAmount = flashlight.Charge;
            bool low = flashlight.Charge < 0.25f;
            flashFill.color = !flashlight.IsOn ? new Color(0.45f, 0.43f, 0.40f) : low ? tallyColor : accentColor;
            flashLetter.color = flashlight.IsOn ? Color.white : new Color(0.55f, 0.53f, 0.5f);
        }

        // Refresh the wave tally and zombie counter.
        UpdateWaveInfo();
    }

    // ================================================================ updates

    // Updates the tally marks and the zombie / countdown text. Only changes text when the value changed.
    private void UpdateWaveInfo()
    {
        if (spawner == null) return;

        // A new wave: redraw the tally marks.
        if (spawner.Wave != shownWave)
        {
            shownWave = spawner.Wave;
            BuildTally(shownWave);
            waveLabel.text = shownWave > 0 ? "WAVE " + shownWave : "";
        }

        // Before the first wave.
        if (spawner.Wave == 0)
        {
            remainingText.text = "GET READY...";
            return;
        }

        // Between waves: show a countdown.
        if (spawner.TimeUntilNextWave > 0f)
        {
            int secs = Mathf.CeilToInt(spawner.TimeUntilNextWave);
            if (secs != lastCountdown)
            {
                lastCountdown = secs;
                lastRemaining = -1;
                remainingText.text = "NEXT WAVE IN " + secs;
            }
            return;
        }

        lastCountdown = -1;
        // During a wave: show zombies left.
        int remaining = spawner.ZombiesRemaining;
        if (remaining != lastRemaining)
        {
            lastRemaining = remaining;
            remainingText.text = "ZOMBIES  " + remaining;
        }
    }

    // Draws the wave as tally marks: four bars and a diagonal strike for each group of five.
    private void BuildTally(int wave)
    {
        // Remove the old marks first.
        for (int i = tallyRoot.childCount - 1; i >= 0; i--)
            Destroy(tallyRoot.GetChild(i).gameObject);

        // After wave 30 the marks would not fit, so a number is shown.
        bool useNumber = wave > 30;
        tallyNumber.gameObject.SetActive(useNumber);
        if (useNumber) tallyNumber.text = wave.ToString();
        if (wave <= 0 || useNumber) return;

        float x = 6f;
        // Complete groups of five.
        int groups = wave / 5;
        // Leftover single marks.
        int remainder = wave % 5;

        // Draw each group of five.
        for (int g = 0; g < groups; g++)
        {
            for (int k = 0; k < 4; k++) TallyBar(x + k * 18f, 7f, 64f, 0f);
            // The diagonal strike through the four bars.
            TallyBar(x + 27f, 6f, 94f, 72f); // the diagonal strike through four bars
            x += 92f;
        }
        for (int k = 0; k < remainder; k++) TallyBar(x + k * 18f, 7f, 64f, 0f);
    }

    // Draws one red tally bar (optionally rotated).
    private void TallyBar(float x, float w, float h, float rotation)
    {
        Image bar = MakeImage("Bar", tallyRoot, tallyColor, null,
            V(0f, 0.5f), V(0f, 0.5f), V(x - w * 0.5f, -h * 0.5f), V(x + w * 0.5f, h * 0.5f));
        if (rotation != 0f) bar.rectTransform.localRotation = Quaternion.Euler(0f, 0f, rotation);
        bar.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2f, -2f);
    }

    // Lights the five health segments according to the health fraction.
    private void UpdateHealthSegments()
    {
        // 5 segments; the last lit segment dims according to the remaining fraction.
        // Health measured in segments (for example 3.4 of 5).
        float scaled = healthPct * healthSegments.Length;
        // Segments turn red at low health.
        Color full = healthPct < 0.35f ? new Color(1f, 0.25f, 0.2f) : Color.white;

        for (int i = 0; i < healthSegments.Length; i++)
        {
            // How full this segment is (0 to 1).
            float fill = Mathf.Clamp01(scaled - i);
            Color c = full;
            c.a = Mathf.Lerp(0.14f, 1f, fill);
            healthSegments[i].color = c;
        }
    }

    // Updates the weapon slot row: current weapon highlighted, locked ones dimmed.
    private void RefreshSlots()
    {
        if (switcher == null || slotBacks == null) return;

        for (int i = 0; i < slotBacks.Length; i++)
        {
            // Weapon in this slot.
            Weapon w = switcher.GetSlotWeapon(i);
            bool unlocked = switcher.IsSlotUnlocked(i);
            bool current = switcher.CurrentIndex == i;

            string weaponName = w != null && w.Data != null ? w.Data.weaponName.ToUpper() : "EMPTY";

            // Locked slot: dark with "LOCKED".
            if (!unlocked)
            {
                slotBacks[i].color = new Color(0.03f, 0.03f, 0.03f, 0.55f);
                slotTexts[i].text = (i + 1) + "   LOCKED";
                slotTexts[i].color = new Color(0.5f, 0.48f, 0.45f);
            }
            // Equipped slot: gold background.
            else if (current)
            {
                slotBacks[i].color = new Color(accentColor.r, accentColor.g, accentColor.b, 0.92f);
                slotTexts[i].text = (i + 1) + "   " + weaponName;
                slotTexts[i].color = new Color(0.07f, 0.05f, 0.03f);
            }
            else
            {
                slotBacks[i].color = panelColor;
                slotTexts[i].text = (i + 1) + "   " + weaponName;
                slotTexts[i].color = new Color(0.9f, 0.86f, 0.78f);
            }
        }
    }

    // Shows the ammo numbers and colours the magazine count when low or empty.
    private void ApplyAmmo(int magazine, int reserve)
    {
        magText.text = magazine.ToString();
        reserveText.text = reserve.ToString();

        int size = currentWeapon != null && currentWeapon.Data != null ? currentWeapon.Data.magazineSize : 12;
        // Low ammo = a quarter of the magazine or less.
        bool low = magazine <= Mathf.Max(1, size / 4);
        magText.color = magazine == 0 ? new Color(1f, 0.28f, 0.25f) : low ? new Color(1f, 0.75f, 0.3f) : Color.white;
    }

    // Shows or hides the reload bar and the "RELOADING" text.
    private void SetReloading(bool value)
    {
        if (value && !reloading) reloadStart = Time.time;
        reloading = value;

        reloadBarBack.SetActive(value);
        if (value) reloadBarFill.anchorMax = new Vector2(0f, 1f);

        modeText.text = value ? "RELOADING" : modeString;
        modeText.color = value ? new Color(1f, 0.82f, 0.25f) : new Color(0.75f, 0.72f, 0.66f);
    }

    // ================================================================ event handlers

    // Event: player health changed. Updates the number and the segments.
    private void HandleHealthChanged(float current, float max)
    {
        healthPct = max > 0f ? Mathf.Clamp01(current / max) : 0f;
        healthNumber.text = Mathf.CeilToInt(current).ToString();
        UpdateHealthSegments();
    }

    // Event: player took damage. Starts the red flash (harder hits flash stronger).
    private void HandleDamaged(float amount)
    {
        flashAlpha = Mathf.Clamp(0.25f + amount * 0.01f, 0.25f, 0.6f);
    }

    // Event: ammo changed.
    private void HandleAmmoChanged(int magazine, int reserve)
    {
        ApplyAmmo(magazine, reserve);
    }

    // Event: a reload started or finished.
    private void HandleReloadChanged(bool value)
    {
        SetReloading(value);
    }

    // Event: the weapon fired. Opens the crosshair a little.
    private void HandleFired()
    {
        crossKick = Mathf.Min(crossKick + 7f, 22f);
    }

    // Event: a shot hit the head (arrives just before the hit event).
    private void HandleHeadshot()
    {
        // Weapon raises this just before OnHit, so HandleHit picks the flag up.
        headshotPending = true;
    }

    // Event: a shot hit a zombie. Shows the hit marker and counts headshot kills.
    private void HandleHit(bool killed)
    {
        bool headshot = headshotPending;
        headshotPending = false;

        hitAlpha = 1f;
        lastHitWasKill = killed;
        lastHitWasHeadshot = headshot && killed;
        hitMarker.localScale = Vector3.one * (killed ? 1.5f : 1f);

        if (headshot && killed)
        {
            headshotKills++;
            headsValue.text = headshotKills.ToString();
        }
    }

    // Event: a zombie died. Counts kills.
    private void HandleZombieKilled(ZombieAI zombie)
    {
        kills++;
        killsValue.text = kills.ToString();
    }

    // Event: the player switched weapon. Updates name, fire mode, ammo and slot highlight.
    private void HandleWeaponChanged(Weapon equipped)
    {
        currentWeapon = equipped;
        if (equipped == null) return;

        WeaponData data = equipped.Data;
        weaponNameText.text = data != null ? data.weaponName.ToUpper() : "WEAPON";
        modeString = data == null ? "" : data.pellets > 1 ? "SPREAD" : data.automatic ? "FULL AUTO" : "SEMI-AUTO";

        ApplyAmmo(equipped.MagazineAmmo, equipped.ReserveAmmo);
        SetReloading(equipped.IsReloading);
        RefreshSlots();
    }

    // Event: a new weapon unlocked. Shows the "NEW WEAPON" message.
    private void HandleWeaponUnlocked(Weapon unlocked)
    {
        string weaponName = unlocked != null && unlocked.Data != null ? unlocked.Data.weaponName.ToUpper() : "?";
        unlockText.text = "NEW WEAPON: " + weaponName;
        unlockTimer = 3f;
        RefreshSlots();
    }

    // Event: a wave began. Shows the wave announcement.
    private void HandleWaveStarted(int wave)
    {
        Announce("WAVE " + wave);
    }

    // Event: a wave was cleared.
    private void HandleWaveCleared(int wave)
    {
        Announce("WAVE CLEARED");
    }

    // Event: score changed. Updates the points and shows a floating "+N".
    private void HandleScoreChanged(int score)
    {
        int delta = score - lastScore;
        lastScore = score;
        scoreText.text = score.ToString();

        if (delta > 0)
        {
            scorePopup.text = "+" + delta;
            popupTimer = 1.1f;
        }
    }

    // Event: game state changed. Shows the pause or game over panel.
    private void HandleStateChanged(GameState state)
    {
        panel.SetActive(state != GameState.Playing);

        if (state == GameState.Paused)
        {
            panelTitle.text = "PAUSED";
            panelTitle.color = Color.white;
            panelBody.text = "Esc  -  Resume\nR  -  Restart";
        }
        else if (state == GameState.GameOver)
        {
            int wave = spawner != null ? spawner.Wave : 0;
            panelTitle.text = "YOU DIED";
            panelTitle.color = new Color(0.85f, 0.1f, 0.1f);
            panelBody.text = "Wave " + wave + "     Kills " + kills + "     Headshots " + headshotKills +
                             "     Points " + game.Score + "\n\nPress R to restart";
        }
    }

    // Shows a big message in the centre for 2.5 seconds.
    private void Announce(string message)
    {
        announceText.text = message;
        announceText.color = Color.white;
        announceTimer = 2.5f;
    }

    // Shows a red warning message on screen.
    private void ShowWarning(string message)
    {
        warningText.text = message;
        warningText.gameObject.SetActive(true);
    }

    // ================================================================ UI construction

    // Creates the canvas and all the HUD pieces from code.
    private void BuildUI()
    {
        // A Canvas is the surface UI is drawn on; CanvasScaler makes it scale with the screen.
        GameObject canvasObject = new GameObject("HUD Canvas", typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        // Draw on top of the whole screen.
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        // Layout is designed for 1920x1080 and scaled to the real screen.
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasRect = canvasObject.GetComponent<RectTransform>();

        // Full-screen red flash goes first so everything else draws on top of it.
        // Full-screen red flash, created first so everything else draws above it.
        damageOverlay = MakeImage("DamageOverlay", canvasRect, new Color(0.6f, 0f, 0f, 0f), null,
            V(0f, 0f), V(1f, 1f), Vector2.zero, Vector2.zero);

        // Zone name and wave tally.
        BuildTopLeft();
        // Kills and headshots.
        BuildStats();
        // Portrait, points and health.
        BuildPlayerPanel();
        // Weapon name, reload bar and ammo circle.
        BuildAmmoPanel();
        // Flashlight battery ring.
        BuildFlashlight();
        // Zombie counter and wave label.
        BuildTopRight();
        // Crosshair and hit marker.
        BuildCrosshair();
        // Centre announcement texts.
        BuildCenterText();
        // Pause / game over / victory panel.
        BuildPausePanel();
    }

    // Builds the zone name and the tally area (top left).
    private void BuildTopLeft()
    {
        zoneText = MakeText("Zone", canvasRect, 30, TextAnchor.UpperLeft,
            V(0f, 1f), V(0f, 1f), V(60f, -92f), V(560f, -44f));
        zoneText.text = zoneName;
        zoneText.color = new Color(0.93f, 0.87f, 0.75f);

        tallyRoot = MakeRect("Tally", canvasRect, V(0f, 1f), V(0f, 1f), V(60f, -190f), V(720f, -100f));

        tallyNumber = MakeText("TallyNumber", canvasRect, 70, TextAnchor.MiddleLeft,
            V(0f, 1f), V(0f, 1f), V(60f, -190f), V(500f, -100f));
        tallyNumber.color = tallyColor;
        tallyNumber.gameObject.SetActive(false);
    }

    // Builds the kills and headshots counters.
    private void BuildStats()
    {
        killsValue = BuildStatRow("KILLS", "K", 40f, new Color(1f, 0.82f, 0.3f));
        headsValue = BuildStatRow("HEADSHOTS", "H", -44f, new Color(1f, 0.52f, 0.26f));
    }

    // Builds one counter row: a round icon, the number and a caption.
    private Text BuildStatRow(string label, string letter, float yCenter, Color valueColor)
    {
        Image icon = MakeImage(label + "Icon", canvasRect, panelColor, spriteFill,
            V(0f, 0.5f), V(0f, 0.5f), V(40f, yCenter - 28f), V(96f, yCenter + 28f));
        MakeImage(label + "Ring", icon.rectTransform, accentColor, spriteRing, V(0f, 0f), V(1f, 1f), Vector2.zero, Vector2.zero);
        Text letterText = MakeText(label + "Letter", icon.rectTransform, 26, TextAnchor.MiddleCenter,
            V(0f, 0f), V(1f, 1f), Vector2.zero, Vector2.zero);
        letterText.text = letter;

        Text value = MakeText(label + "Value", canvasRect, 38, TextAnchor.MiddleLeft,
            V(0f, 0.5f), V(0f, 0.5f), V(112f, yCenter - 6f), V(400f, yCenter + 30f));
        value.color = valueColor;
        value.text = "0";

        Text caption = MakeText(label + "Label", canvasRect, 18, TextAnchor.MiddleLeft,
            V(0f, 0.5f), V(0f, 0.5f), V(112f, yCenter - 30f), V(400f, yCenter - 6f));
        caption.color = new Color(0.75f, 0.72f, 0.66f);
        caption.text = label;

        return value;
    }

    // Builds the bottom-left panel: points, health number, health segments and portrait.
    private void BuildPlayerPanel()
    {
        Image back = MakeImage("PlayerPanel", canvasRect, panelColor, null,
            V(0f, 0f), V(0f, 0f), V(96f, 46f), V(540f, 136f));
        MakeImage("PanelAccent", back.rectTransform, accentColor, null, V(0f, 1f), V(1f, 1f), V(0f, -2f), V(0f, 0f));

        scoreText = MakeText("Points", back.rectTransform, 52, TextAnchor.MiddleCenter,
            V(0f, 0f), V(1f, 1f), V(60f, 28f), V(-10f, -4f));
        scoreText.text = "0";

        healthNumber = MakeText("HealthNumber", back.rectTransform, 20, TextAnchor.MiddleLeft,
            V(0f, 0f), V(0f, 0f), V(66f, 4f), V(132f, 26f));
        healthNumber.text = "100";

        healthSegments = new Image[5];
        for (int i = 0; i < healthSegments.Length; i++)
        {
            float x = 138f + i * 60f;
            healthSegments[i] = MakeImage("HealthSeg" + i, back.rectTransform, Color.white, null,
                V(0f, 0f), V(0f, 0f), V(x, 10f), V(x + 54f, 18f));
        }

        // Portrait circle overlaps the left edge of the panel, so it is created after it.
        // The portrait circle is created after the panel so it overlaps its left edge.
        Image portrait = MakeImage("Portrait", canvasRect, new Color(0.07f, 0.06f, 0.05f, 0.93f), spriteFill,
            V(0f, 0f), V(0f, 0f), V(36f, 34f), V(148f, 146f));
        portraitRing = MakeImage("PortraitRing", portrait.rectTransform, accentColor, spriteRing,
            V(0f, 0f), V(1f, 1f), Vector2.zero, Vector2.zero);
        Text tag = MakeText("PortraitTag", portrait.rectTransform, 34, TextAnchor.MiddleCenter,
            V(0f, 0f), V(1f, 1f), Vector2.zero, Vector2.zero);
        tag.text = "P1";

        scorePopup = MakeText("PointsPopup", canvasRect, 34, TextAnchor.MiddleCenter,
            V(0f, 0f), V(0f, 0f), V(240f, 150f), V(440f, 192f));
        scorePopup.color = new Color(1f, 0.82f, 0.3f, 0f);
        popupRect = scorePopup.rectTransform;
        popupBase = popupRect.anchoredPosition;
    }

    // Builds the bottom-right weapon panel and ammo circle.
    private void BuildAmmoPanel()
    {
        Image back = MakeImage("AmmoPanel", canvasRect, panelColor, null,
            V(1f, 0f), V(1f, 0f), V(-540f, 52f), V(-110f, 132f));
        MakeImage("AmmoAccent", back.rectTransform, accentColor, null, V(0f, 1f), V(1f, 1f), V(0f, -2f), V(0f, 0f));

        weaponNameText = MakeText("WeaponName", back.rectTransform, 30, TextAnchor.MiddleRight,
            V(0f, 0.5f), V(1f, 1f), V(14f, 0f), V(-76f, -4f));
        weaponNameText.text = "";

        modeText = MakeText("FireMode", back.rectTransform, 20, TextAnchor.MiddleRight,
            V(0f, 0f), V(1f, 0.5f), V(14f, 10f), V(-76f, 0f));
        modeText.color = new Color(0.75f, 0.72f, 0.66f);

        Image barBack = MakeImage("ReloadBack", back.rectTransform, new Color(0f, 0f, 0f, 0.6f), null,
            V(0f, 0f), V(1f, 0f), V(14f, 4f), V(-76f, 9f));
        reloadBarBack = barBack.gameObject;
        Image barFill = MakeImage("ReloadFill", barBack.rectTransform, new Color(1f, 0.82f, 0.25f), null,
            V(0f, 0f), V(0f, 1f), Vector2.zero, Vector2.zero);
        reloadBarFill = barFill.rectTransform;
        reloadBarBack.SetActive(false);

        Image circle = MakeImage("AmmoCircle", canvasRect, new Color(0.05f, 0.045f, 0.04f, 0.92f), spriteFill,
            V(1f, 0f), V(1f, 0f), V(-170f, 36f), V(-50f, 156f));
        MakeImage("AmmoRing", circle.rectTransform, accentColor, spriteRing, V(0f, 0f), V(1f, 1f), Vector2.zero, Vector2.zero);

        magText = MakeText("Magazine", circle.rectTransform, 54, TextAnchor.MiddleCenter,
            V(0f, 0.3f), V(1f, 1f), Vector2.zero, Vector2.zero);
        magText.text = "0";
        reserveText = MakeText("Reserve", circle.rectTransform, 24, TextAnchor.MiddleCenter,
            V(0f, 0f), V(1f, 0.36f), Vector2.zero, Vector2.zero);
        reserveText.color = new Color(0.78f, 0.75f, 0.68f);
        reserveText.text = "0";
    }

    // Builds the flashlight battery ring on the right side.
    private void BuildFlashlight()
    {
        Image back = MakeImage("FlashBack", canvasRect, panelColor, spriteFill,
            V(1f, 0.5f), V(1f, 0.5f), V(-146f, -96f), V(-50f, 0f));

        Image ring = MakeImage("FlashFill", back.rectTransform, accentColor, spriteRing,
            V(0f, 0f), V(1f, 1f), Vector2.zero, Vector2.zero);
        // A filled image can show part of a ring, used as a battery gauge.
        ring.type = Image.Type.Filled;
        ring.fillMethod = Image.FillMethod.Radial360;
        ring.fillOrigin = (int)Image.Origin360.Top;
        ring.fillClockwise = false;
        ring.fillAmount = 1f;
        flashFill = ring;

        flashLetter = MakeText("FlashLetter", back.rectTransform, 34, TextAnchor.MiddleCenter,
            V(0f, 0f), V(1f, 1f), Vector2.zero, Vector2.zero);
        flashLetter.text = "F";

        Text hint = MakeText("FlashHint", canvasRect, 18, TextAnchor.MiddleCenter,
            V(1f, 0.5f), V(1f, 0.5f), V(-166f, -124f), V(-30f, -98f));
        hint.text = "FLASHLIGHT";
        hint.color = new Color(0.75f, 0.72f, 0.66f);
    }

    // Builds the zombie counter and wave label (top right).
    private void BuildTopRight()
    {
        remainingText = MakeText("Remaining", canvasRect, 36, TextAnchor.UpperRight,
            V(1f, 1f), V(1f, 1f), V(-560f, -92f), V(-60f, -44f));
        waveLabel = MakeText("WaveLabel", canvasRect, 22, TextAnchor.UpperRight,
            V(1f, 1f), V(1f, 1f), V(-560f, -126f), V(-60f, -94f));
        waveLabel.color = new Color(0.75f, 0.72f, 0.66f);
    }

    // Builds the four-bar crosshair, the centre dot and the hit marker.
    private void BuildCrosshair()
    {
        crossTop = MakeCrossBar("CrossTop", 3f, 14f);
        crossBottom = MakeCrossBar("CrossBottom", 3f, 14f);
        crossLeft = MakeCrossBar("CrossLeft", 14f, 3f);
        crossRight = MakeCrossBar("CrossRight", 14f, 3f);

        Image crossDot = MakeImage("CrossDot", canvasRect, new Color(1f, 1f, 1f, 0.9f), null,
            V(0.5f, 0.5f), V(0.5f, 0.5f), V(-1.5f, -1.5f), V(1.5f, 1.5f));

        // Hit marker: two thin bars rotated into an X.
        // Hit marker: two thin bars rotated into an X.
        hitMarker = MakeRect("HitMarker", canvasRect, V(0.5f, 0.5f), V(0.5f, 0.5f), V(-18f, -18f), V(18f, 18f));
        hitLines = new Image[2];
        for (int i = 0; i < 2; i++)
        {
            hitLines[i] = MakeImage("Line" + i, hitMarker, new Color(1f, 1f, 1f, 0f), null,
                V(0.5f, 0.5f), V(0.5f, 0.5f), V(-16f, -1.5f), V(16f, 1.5f));
            hitLines[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? 45f : -45f);
        }

        // The big crosshair and hit marker are drawn by ZombiesHUD (it spreads with movement and
        // closes when aiming down sights), so this smaller white copy is switched off to avoid a double crosshair.
        // The objects are only hidden, not deleted, so the rest of this script keeps working unchanged.
        crossTop.gameObject.SetActive(false);
        crossBottom.gameObject.SetActive(false);
        crossLeft.gameObject.SetActive(false);
        crossRight.gameObject.SetActive(false);
        crossDot.gameObject.SetActive(false);
        hitMarker.gameObject.SetActive(false);
    }

    // Creates one crosshair bar with a dark outline.
    private RectTransform MakeCrossBar(string barName, float width, float height)
    {
        Image bar = MakeImage(barName, canvasRect, new Color(1f, 1f, 1f, 0.92f), null,
            V(0.5f, 0.5f), V(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        RectTransform rt = bar.rectTransform;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(width, height);
        rt.anchoredPosition = Vector2.zero;
        Outline outline = bar.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.7f);
        outline.effectDistance = new Vector2(1f, -1f);
        return rt;
    }

    // Builds the announcement, unlock and warning texts in the centre.
    private void BuildCenterText()
    {
        announceText = MakeText("Announce", canvasRect, 76, TextAnchor.MiddleCenter,
            V(0.5f, 0.5f), V(0.5f, 0.5f), V(-600f, 160f), V(600f, 270f));
        announceText.color = new Color(1f, 1f, 1f, 0f);

        unlockText = MakeText("Unlock", canvasRect, 38, TextAnchor.MiddleCenter,
            V(0.5f, 0.5f), V(0.5f, 0.5f), V(-600f, 96f), V(600f, 150f));
        unlockText.color = new Color(1f, 0.8f, 0.1f, 0f);

        warningText = MakeText("Warning", canvasRect, 30, TextAnchor.MiddleCenter,
            V(0.5f, 0.5f), V(0.5f, 0.5f), V(-700f, -200f), V(700f, -150f));
        warningText.color = new Color(1f, 0.3f, 0.25f);
        warningText.gameObject.SetActive(false);
    }

    // Builds the dark panel used for pause, game over and victory.
    private void BuildPausePanel()
    {
        Image dim = MakeImage("Panel", canvasRect, new Color(0f, 0f, 0f, 0.68f), null,
            V(0f, 0f), V(1f, 1f), Vector2.zero, Vector2.zero);
        panel = dim.gameObject;
        panelTitle = MakeText("PanelTitle", dim.rectTransform, 110, TextAnchor.MiddleCenter,
            V(0.5f, 0.5f), V(0.5f, 0.5f), V(-700f, 20f), V(700f, 160f));
        panelBody = MakeText("PanelBody", dim.rectTransform, 38, TextAnchor.UpperCenter,
            V(0.5f, 0.5f), V(0.5f, 0.5f), V(-760f, -200f), V(760f, 10f));
        panel.SetActive(false);
    }

    // Builds the weapon slot row at the bottom centre.
    private void BuildSlots()
    {
        int count = switcher.SlotCount;
        if (count <= 0) return;

        const float slotWidth = 190f;
        const float gap = 10f;
        float total = count * slotWidth + (count - 1) * gap;

        slotBacks = new Image[count];
        slotTexts = new Text[count];

        for (int i = 0; i < count; i++)
        {
            float x = -total * 0.5f + i * (slotWidth + gap);
            slotBacks[i] = MakeImage("Slot" + (i + 1), canvasRect, panelColor, null,
                V(0.5f, 0f), V(0.5f, 0f), V(x, 40f), V(x + slotWidth, 84f));
            slotTexts[i] = MakeText("SlotText", slotBacks[i].rectTransform, 22, TextAnchor.MiddleCenter,
                V(0f, 0f), V(1f, 1f), Vector2.zero, Vector2.zero);
        }
        RefreshSlots();
    }

    // ================================================================ helpers

    // Short helper for creating a Vector2 (keeps the layout code compact).
    private static Vector2 V(float x, float y)
    {
        return new Vector2(x, y);
    }

    // Creates an empty UI rectangle. Anchors say which part of the parent it sticks to; offsets are pixel distances.
    private RectTransform MakeRect(string objectName, Transform parent, Vector2 anchorMin, Vector2 anchorMax,
                                   Vector2 offsetMin, Vector2 offsetMax)
    {
        GameObject go = new GameObject(objectName, typeof(RectTransform));
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        return rt;
    }

    // Creates a solid-colour (or sprite) image.
    private Image MakeImage(string objectName, Transform parent, Color color, Sprite sprite, Vector2 anchorMin,
                            Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform rt = MakeRect(objectName, parent, anchorMin, anchorMax, offsetMin, offsetMax);
        Image image = rt.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    // Creates a text label with the HUD's look: bold, white, with a drop shadow.
    private Text MakeText(string objectName, Transform parent, int size, TextAnchor alignment, Vector2 anchorMin,
                          Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        RectTransform rt = MakeRect(objectName, parent, anchorMin, anchorMax, offsetMin, offsetMax);
        Text text = rt.gameObject.AddComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.fontStyle = FontStyle.Bold;
        text.alignment = alignment;
        text.color = Color.white;
        text.raycastTarget = false;
        text.supportRichText = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        rt.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2f, -2f);
        return text;
    }

    /// <summary>A soft-edged circle (ring when thickness > 0) drawn into a tiny texture at runtime.</summary>
    // Draws a soft-edged circle (or ring) into a small texture at runtime.
    private static Sprite MakeCircleSprite(int size, float ringThickness)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;

        float centre = (size - 1) * 0.5f;
        float radius = size * 0.5f - 1f;
        Color32[] pixels = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - centre) * (x - centre) + (y - centre) * (y - centre));
                float alpha = Mathf.Clamp01(radius - d + 0.5f);
                if (ringThickness > 0f)
                    alpha = Mathf.Min(alpha, Mathf.Clamp01(d - (radius - ringThickness) + 0.5f));

                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    // Loads Unity's built-in font (its file name differs between Unity versions).
    private static Font LoadFont()
    {
        Font f = null;

        try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
        catch (System.Exception) { }

        if (f == null)
        {
            try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
            catch (System.Exception) { }
        }

        if (f == null) f = Font.CreateDynamicFontFromOSFont("Arial", 16);
        return f;
    }

    // Finds the first object of a type (the method name differs between Unity versions).
    private static T FindOne<T>() where T : Object
    {
#if UNITY_2023_1_OR_NEWER
        return FindFirstObjectByType<T>();
#else
        return FindObjectOfType<T>();
#endif
    }
}