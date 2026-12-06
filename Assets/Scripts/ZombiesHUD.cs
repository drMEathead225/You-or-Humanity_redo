// Core .NET types used here: Type, Convert, Enum, IConvertible.
using System;
// Non-generic collections: IList and ICollection (used to read the weapon slot list).
using System.Collections;
// Generic collections: List and Dictionary.
using System.Collections.Generic;
using System.Reflection;                 // used by Rx to read fields by name
using System.Runtime.CompilerServices;   // RuntimeHelpers.GetHashCode
// Unity types: MonoBehaviour, Color, Rect, GUI, Mathf, Time, Texture2D, etc.
using UnityEngine;

/// Black Ops style Zombies HUD drawn with IMGUI (OnGUI): no Canvas/fonts/sprites needed.
[DefaultExecutionOrder(1000)] // run Update late, after gameplay scripts have changed their values this frame
public class ZombiesHUD : MonoBehaviour
{
    // ---------------- Inspector settings (editable in the Unity Inspector) ----------------
    [Header("Labels")]
    [SerializeField] private string zoneName = "Test Arena: Holding Pen"; // top-left text
    [SerializeField] private string playerInitial = "S";                  // letter in the portrait circle

    [Header("Points (Black Ops style)")]
    [SerializeField] private bool useOwnPoints = false;  // true = ignore GameManager score, use HUD's own
    // Points the player begins with (only used when the HUD keeps its own score).
    [SerializeField] private int startingPoints = 500;
    // Points awarded for every bullet that hurts a zombie (own scoring only).
    [SerializeField] private int pointsPerHit = 10;
    [SerializeField] private int pointsPerKill = 60;     // bonus added on top of the hit points

    [Header("Layout")]
    [SerializeField, Range(0.5f, 2f)] private float uiScale = 1f; // global size multiplier
    [SerializeField] private bool hideLegacyHud = true;           // disable old HUD to avoid overlap
    // Untick to hide the "ZOMBIES n" counter at the top right.
    [SerializeField] private bool showZombieCounter = true;

    // ---------------- colours ----------------
    private static readonly Color ChalkRed = new Color(0.78f, 0.05f, 0.04f, 1f);   // round tally / low health
    private static readonly Color PanelDark = new Color(0.06f, 0.06f, 0.07f, 0.85f); // panel fill
    private static readonly Color PanelEdge = new Color(0.60f, 0.60f, 0.63f, 0.55f); // panel border
    // Gold used for point popups, the reload bar and medium health.
    private static readonly Color PointsYellow = new Color(1f, 0.85f, 0.25f, 1f);
    // Main text colour (slightly warm white).
    private static readonly Color TextWhite = new Color(0.96f, 0.96f, 0.93f, 1f);
    // Secondary text colour (labels, hints).
    private static readonly Color TextGrey = new Color(0.72f, 0.72f, 0.72f, 1f);
    // Health colour while above 50%.
    private static readonly Color HealthGreen = new Color(0.35f, 0.95f, 0.45f, 1f);

    // One colour per weapon slot diamond (wraps with modulo if you have more slots)
    private static readonly Color[] SlotColors =
    {
        new Color(0.20f, 0.45f, 0.85f, 0.95f), // pistol - blue
        new Color(0.80f, 0.18f, 0.15f, 0.95f), // rifle - red
        new Color(0.90f, 0.60f, 0.15f, 0.95f), // shotgun - orange
        new Color(0.45f, 0.75f, 0.30f, 0.95f),
        new Color(0.60f, 0.35f, 0.80f, 0.95f),
    };

    // ---------------- candidate member names ----------------
    // The HUD tries each name in order on your scripts; the first one that exists and has a value wins.
    // If a value shows "--", add your real field name to the matching array.
    // Names that might hold the current health value (Health.Current in this project).
    private static readonly string[] HealthNames = { "CurrentHealth", "Current", "CurrentHP", "HP", "Health", "HealthValue", "Value" };
    // Names that might hold the maximum health.
    private static readonly string[] MaxHealthNames = { "MaxHealth", "Max", "MaxHP" };
    // Names that might be a true/false "is dead" flag.
    private static readonly string[] DeadNames = { "IsDead", "Dead" };
    // Names that might hold the player's score / points.
    private static readonly string[] ScoreNames = { "Score", "Points", "CurrentScore", "PlayerScore", "PlayerPoints" };
    // Names that might hold the total kill count.
    private static readonly string[] KillNames = { "Kills", "KillCount", "TotalKills", "ZombiesKilled" };
    // Names that might hold the current wave / round number.
    private static readonly string[] WaveNames = { "CurrentWave", "Wave", "WaveNumber", "Round", "CurrentRound", "RoundNumber" };
    // Names that might hold how many zombies are alive or left.
    private static readonly string[] AliveNames = { "AliveCount", "ZombiesAlive", "Alive", "AliveZombies", "ZombiesRemaining", "Remaining", "RemainingCount", "EnemiesRemaining" };
    // Names that might be a true/false "game is over" flag.
    private static readonly string[] GameOverNames = { "IsGameOver", "GameOver", "GameIsOver", "IsOver" };
    // Names that might hold bullets in the current magazine.
    private static readonly string[] MagNames = { "AmmoInMagazine", "AmmoInMag", "CurrentAmmo", "MagazineAmmo", "MagAmmo", "AmmoInClip", "ClipAmmo", "CurrentMagazine", "Ammo", "Magazine" };
    // Names that might hold spare bullets outside the magazine.
    private static readonly string[] ReserveNames = { "ReserveAmmo", "Reserve", "AmmoReserve", "TotalAmmo", "ReserveCount", "SpareAmmo" };
    // Names that might be a true/false "is reloading" flag.
    private static readonly string[] ReloadNames = { "IsReloading", "Reloading" };
    private static readonly string[] DataNames = { "Data", "WeaponData" };               // Weapon -> WeaponData asset
    // Names the WeaponSwitcher might use for the equipped weapon.
    private static readonly string[] CurrentWeaponNames = { "CurrentWeapon", "ActiveWeapon", "Current", "Equipped" };
    private static readonly string[] SlotsNames = { "slots" };        // list inside WeaponSwitcher
    private static readonly string[] SlotWeaponNames = { "weapon" };  // slot.weapon
    private static readonly string[] SlotUnlockNames = { "unlockWave" }; // slot.unlockWave

    // ---------------- state ----------------
    private float s, refW, refH;   // s = pixels per reference unit; refW/refH = screen size in reference units
    private GUIStyle style;        // one shared text style, created lazily in OnGUI
    private Texture2D texCircle, texPanelRight, texPanelLeft, texChalk, texVignette; // generated textures

    // Cached references to your scene objects
    // Game state: score, pause, game over.
    private GameManager gm;
    // Wave number, kills and zombies left.
    private WaveSpawner spawner;
    // Which weapon is equipped and the list of weapon slots.
    private WeaponSwitcher switcher;
    // The player object (found by its "Player" tag).
    private GameObject player;
    // The player's Health component.
    private Health playerHealth;
    private CharacterController playerCC; // used for speed -> crosshair spread
    // Every weapon under the player, including ones that are switched off.
    private Weapon[] weapons = new Weapon[0];
    private float nextRefresh;     // next time Refresh() may run

    // Per-zombie bookkeeping used to detect hits and kills
    private struct ZombieState { public float start, last; public bool dead; } // start/last health, dead flag
    // Compares zombies by reference so a destroyed (null-ish) Unity object can still be a dictionary key
    private sealed class RefEq : IEqualityComparer<ZombieAI>
    {
        public bool Equals(ZombieAI a, ZombieAI b) { return ReferenceEquals(a, b); }
        public int GetHashCode(ZombieAI o) { return RuntimeHelpers.GetHashCode(o); }
    }
    // Remembers each zombie's last known health so drops in health can be detected.
    private readonly Dictionary<ZombieAI, ZombieState> zombies = new Dictionary<ZombieAI, ZombieState>(new RefEq());
    private readonly List<ZombieAI> tmpKeys = new List<ZombieAI>(); // scratch list (can't modify a dictionary while looping)

    private struct Popup { public int amount; public float time; public float x; } // floating "+10"
    // Floating "+points" texts currently on screen.
    private readonly List<Popup> popups = new List<Popup>();

    private int ownPoints, ownKills;               // HUD's own scoring (fallback)
    private int displayedPoints = int.MinValue;    // last points value shown; MinValue = "not set yet"
    private float hitMarkerTime = -10f;            // when the last hit happened (-10 = long ago)
    private bool hitMarkerKill;                    // last hit was a kill -> red marker
    private int wave = -1;                         // current round; -1 = unknown yet
    private float roundFlashTime = -10f;           // when the round last changed
    // Player health now, max health, health last frame, and the time the player was last hurt.
    private float playerHp = -1f, playerMaxHp = 100f, lastPlayerHp = -1f, hurtTime = -10f;
    private bool hasPlayerHp;                      // true if health could be read
    // The weapon currently in the player's hands.
    private Weapon activeWeapon;
    private int lastMag = -1;                      // previous magazine count, to detect shots
    private float recoilKick;                      // extra crosshair gap after firing
    // True while the active weapon is reloading.
    private bool reloading;
    // Time the current reload began (drives the reload progress bar).
    private float reloadStart;
    private bool loggedDiagnostics;                // log missing fields only once

    // ---------------- lifecycle ----------------
    // Awake runs once when the object is created: set up starting points and build the generated textures.
    private void Awake()
    {
        // Start the HUD's own score at the starting value.
        ownPoints = startingPoints;
        // Create every texture in code, so no image files are needed.
        texCircle = MakeCircle(128);
        texPanelRight = MakePanel(256, 64, 34, true);   // tip on the right (points panel)
        texPanelLeft = MakePanel(256, 64, 34, false);   // tip on the left (weapon panel)
        texChalk = MakeChalk(128, 16);
        texVignette = MakeVignette(256);
    }

    // Start runs once before the first frame: do the first scene lookup and hide the old HUD.
    private void Start()
    {
        // Find the scene objects right away instead of waiting for the next 0.25s refresh.
        Refresh();
        if (hideLegacyHud)
        {
            // Look for the old HUD on this object first, then anywhere in the scene.
            HUD legacy = GetComponent<HUD>();
            if (legacy == null) legacy = FindFirstObjectByType<HUD>();
            if (legacy != null) legacy.enabled = false; // stop the old HUD drawing
        }
    }

    // OnDestroy runs when this object is removed (scene unload, leaving Play mode).
    private void OnDestroy()
    {
        // Textures made in code are not garbage collected automatically, so free them
        foreach (Texture2D t in new[] { texCircle, texPanelRight, texPanelLeft, texChalk, texVignette })
            if (t != null) Destroy(t);
    }

    // Update runs every frame: track what changed in the game; OnGUI then draws it.
    private void Update()
    {
        if (Time.unscaledTime >= nextRefresh) Refresh(); // throttled scene lookups

        // Detect hits and kills by watching zombie health.
        TrackZombies();
        // Read the player's health.
        TrackPlayer();
        // Work out which weapon is equipped and whether it just fired or started reloading.
        TrackWeapon();
        // Read points and the wave number, spawning "+N" popups when points go up.
        TrackScoreAndWave();

        // Recoil decays back to 0 at 60 units/second
        recoilKick = Mathf.MoveTowards(recoilKick, 0f, Time.deltaTime * 60f);

        // Remove popups older than 1.1s (loop backwards so removal is safe)
        for (int i = popups.Count - 1; i >= 0; i--)
            if (Time.unscaledTime - popups[i].time > 1.1f) popups.RemoveAt(i);

        // After 2s of play, report anything the HUD couldn't read (once)
        if (!loggedDiagnostics && Time.timeSinceLevelLoad > 2f) LogDiagnostics();
    }

    /// Runs 4x per second: finds scene objects and registers/unregisters zombies.
    private void Refresh()
    {
        // Schedule the next refresh a quarter of a second from now.
        nextRefresh = Time.unscaledTime + 0.25f;

        // Only search for things we don't have yet (Find* is slow)
        if (gm == null) gm = FindFirstObjectByType<GameManager>();
        if (spawner == null) spawner = FindFirstObjectByType<WaveSpawner>();
        if (switcher == null) switcher = FindFirstObjectByType<WeaponSwitcher>();
        // Find the player once, then grab the components we need from it.
        if (player == null)
        {
            player = GameObject.FindGameObjectWithTag("Player");
            if (player != null)
            {
                playerHealth = player.GetComponent<Health>();
                playerCC = player.GetComponent<CharacterController>();
                weapons = player.GetComponentsInChildren<Weapon>(true); // true = include inactive weapons
            }
        }

        // Register zombies we haven't seen, remembering their starting health
        foreach (ZombieAI z in FindObjectsByType<ZombieAI>())
        {
            // Already registered: skip it.
            if (zombies.ContainsKey(z)) continue;
            // Read the zombie's starting health so later drops can be detected.
            Health h = z.GetComponent<Health>();
            // Only register the zombie if its health could be read.
            if (h != null && Rx.TryFloat(h, out float hp, HealthNames))
                zombies[z] = new ZombieState { start = hp, last = hp, dead = hp <= 0f };
        }

        // Zombies that were destroyed: collect their keys first
        // Look for zombies that no longer exist (destroyed or recycled).
        tmpKeys.Clear();
        foreach (var kv in zombies)
            if (kv.Key == null) tmpKeys.Add(kv.Key);
        // Clean up each destroyed zombie's entry.
        foreach (ZombieAI k in tmpKeys)
        {
            ZombieState st = zombies[k];
            // Destroyed after taking damage but never flagged dead -> count it as a kill
            if (!st.dead && st.last < st.start - 0.01f) RegisterHit(true);
            // Forget it so the dictionary does not grow forever.
            zombies.Remove(k);
        }
    }

    // ---------------- tracking ----------------

    /// Every frame: compare each zombie's health to last frame to detect hits/kills.
    private void TrackZombies()
    {
        // Work from a copy of the zombie list.
        tmpKeys.Clear();
        tmpKeys.AddRange(zombies.Keys); // copy, because we write to the dictionary in the loop
        // Check every tracked zombie once per frame.
        foreach (ZombieAI z in tmpKeys)
        {
            // Skip zombies that were destroyed.
            if (z == null) continue;
            // Fetch the saved health info (a struct, so this is a copy).
            ZombieState st = zombies[z];
            // Already counted as dead: nothing more to detect.
            if (st.dead) continue;

            // Read the zombie's current health this frame.
            Health h = z.GetComponent<Health>();
            if (h == null || !Rx.TryFloat(h, out float hp, HealthNames)) continue;

            // Also check an explicit "is dead" flag, in case health never lands exactly on 0.
            bool deadFlag = Rx.TryBool(h, out bool d, DeadNames) && d;
            if (hp < st.last - 0.01f || deadFlag) // health fell (0.01 = float tolerance)
            {
                // A hit that brings health to 0 (or sets the dead flag) is a kill.
                bool killed = hp <= 0f || deadFlag;
                // Trigger the hit marker and award points.
                RegisterHit(killed);
                // Remember it is dead so it is not counted twice.
                st.dead = killed;
            }
            // Remember this frame's health for the next comparison.
            st.last = hp;
            zombies[z] = st; // structs are copies, so write it back
        }
    }

    /// Awards own points and triggers the hit marker.
    private void RegisterHit(bool killed)
    {
        // Points for the hit, plus the kill bonus if it killed the zombie.
        ownPoints += pointsPerHit + (killed ? pointsPerKill : 0);
        // Count the kill.
        if (killed) ownKills++;
        // Start the hit-marker flash.
        hitMarkerTime = Time.unscaledTime;
        // Kills show a red marker, normal hits a white one.
        hitMarkerKill = killed;
    }

    /// Reads player health and notes when damage was taken (drives the red vignette).
    private void TrackPlayer()
    {
        // Try to read the player's current health and remember whether that worked.
        hasPlayerHp = playerHealth != null && Rx.TryFloat(playerHealth, out playerHp, HealthNames);
        // Read max health (needed to turn health into a fraction).
        if (playerHealth != null && Rx.TryFloat(playerHealth, out float max, MaxHealthNames) && max > 0f) playerMaxHp = max;

        if (hasPlayerHp)
        {
            // Health dropped since last frame: record the time so the red hurt flash can play.
            if (lastPlayerHp >= 0f && playerHp < lastPlayerHp - 0.01f) hurtTime = Time.unscaledTime;
            // Save for next frame's comparison.
            lastPlayerHp = playerHp;
        }
    }

    /// Finds the equipped weapon, detects shots (mag decreased) and reload start.
    private void TrackWeapon()
    {
        // Which weapon is the player holding right now?
        Weapon w = FindActiveWeapon();
        if (w != activeWeapon) // switched weapon: reset per-weapon state
        {
            // Remember the newly equipped weapon.
            activeWeapon = w;
            // Forget the old magazine count so switching does not look like a shot.
            lastMag = -1;
            // Cancel any reload state left over from the previous weapon.
            reloading = false;
        }
        // No weapon equipped: nothing more to track.
        if (w == null) return;

        // Read the magazine count to detect shots.
        if (Rx.TryInt(w, out int mag, MagNames))
        {
            // Magazine went down = a shot was fired -> kick the crosshair outward (max 28)
            if (lastMag >= 0 && mag < lastMag) recoilKick = Mathf.Min(recoilKick + 10f, 28f);
            lastMag = mag;
        }

        // Read whether the weapon is reloading.
        bool nowReloading = Rx.TryBool(w, out bool r, ReloadNames) && r;
        if (nowReloading && !reloading) reloadStart = Time.time; // reload just began
        // Store the state for drawing the reload bar.
        reloading = nowReloading;
    }

    /// Ask the WeaponSwitcher first; otherwise use the first enabled weapon.
    private Weapon FindActiveWeapon()
    {
        // Ask the weapon switcher which weapon is equipped.
        if (switcher != null && Rx.TryGet(switcher, out object cur, CurrentWeaponNames) && cur is Weapon cw && cw != null)
            return cw;
        // Fallback: the first weapon that is switched on.
        foreach (Weapon w in weapons)
            if (w != null && w.isActiveAndEnabled) return w;
        // No weapon found.
        return null;
    }

    /// Creates "+N" popups when points rise, and detects round changes.
    private void TrackScoreAndWave()
    {
        // Current points from the game (or the HUD's own count).
        int points = CurrentPoints();
        if (displayedPoints != int.MinValue && points > displayedPoints) // skip the very first frame
        {
            // Points went up: show a floating "+N" with a small random sideways offset.
            popups.Add(new Popup { amount = points - displayedPoints, time = Time.unscaledTime, x = UnityEngine.Random.Range(0f, 40f) });
            if (popups.Count > 8) popups.RemoveAt(0); // cap on screen
        }
        // Remember what is currently shown.
        displayedPoints = points;

        // Read the wave number.
        int w = 0;
        if (!Rx.TryInt(spawner, out w, WaveNames)) Rx.TryInt(gm, out w, WaveNames); // spawner first, then GameManager
        // The wave number changed.
        if (w != wave)
        {
            if (wave >= 0 && w > wave) roundFlashTime = Time.unscaledTime; // new round -> flash tally
            // Store the new wave number.
            wave = w;
        }
    }

    // Each getter prefers your game's value and falls back to the HUD's own.
    private int CurrentPoints()
    {
        // Prefer the game's own score unless "Use Own Points" is ticked.
        if (!useOwnPoints)
        {
            if (Rx.TryInt(gm, out int score, ScoreNames)) return score;
            if (Rx.TryInt(spawner, out score, ScoreNames)) return score;
        }
        // Fallback: the HUD's own Black Ops style points.
        return ownPoints;
    }

    private int CurrentKills()
    {
        // Try GameManager, then WaveSpawner, then fall back to the HUD's own count.
        if (Rx.TryInt(gm, out int k, KillNames)) return k;
        if (Rx.TryInt(spawner, out k, KillNames)) return k;
        return ownKills;
    }

    private int ZombiesAlive()
    {
        // Try WaveSpawner first, then GameManager.
        if (Rx.TryInt(spawner, out int a, AliveNames)) return a;
        if (Rx.TryInt(gm, out a, AliveNames)) return a;
        int n = 0; // fallback: count tracked zombies that aren't dead
        foreach (var kv in zombies) if (kv.Key != null && !kv.Value.dead) n++;
        return n;
    }

    private bool IsGameOver()
    {
        // 1) GameManager says the game is over.
        if (Rx.TryBool(gm, out bool over, GameOverNames) && over) return true;
        // 2) The player's Health says dead.
        if (playerHealth != null && Rx.TryBool(playerHealth, out bool dead, DeadNames) && dead) return true;
        // 3) Health has reached zero.
        return hasPlayerHp && playerHp <= 0f;
    }

    private static WeaponData GetData(Weapon w)
    {
        // Get the weapon's WeaponData asset (damage, magazine size, name...).
        return Rx.TryGet(w, out object v, DataNames) ? v as WeaponData : null;
    }

    /// One-time console report listing what couldn't be found and what fields exist instead.
    private void LogDiagnostics()
    {
        // Only report once.
        loggedDiagnostics = true;
        // Collects a message for everything that could not be read.
        var missing = new List<string>();

        // Check each value the HUD depends on.
        if (playerHealth != null && !Rx.TryFloat(playerHealth, out _, HealthNames))
            missing.Add("current health on Health (HealthNames). Fields on Health: " + Rx.Describe(playerHealth));
        if (spawner != null && !Rx.TryInt(spawner, out _, WaveNames) && !Rx.TryInt(gm, out _, WaveNames))
            missing.Add("wave number (WaveNames). Fields on WaveSpawner: " + Rx.Describe(spawner));
        if (activeWeapon != null && !Rx.TryInt(activeWeapon, out _, MagNames))
            missing.Add("magazine ammo on Weapon (MagNames). Fields on Weapon: " + Rx.Describe(activeWeapon));
        if (activeWeapon != null && !Rx.TryInt(activeWeapon, out _, ReserveNames))
            missing.Add("reserve ammo on Weapon (ReserveNames).");

        // Print one combined warning in the Console.
        if (missing.Count > 0)
            Debug.LogWarning("[ZombiesHUD] Could not find:\n- " + string.Join("\n- ", missing) +
                             "\nAdd the matching field/property name to the arrays at the top of ZombiesHUD.cs.");

        // Tell the developer when the HUD is using its own points system.
        if (!useOwnPoints && !Rx.TryInt(gm, out _, ScoreNames) && !Rx.TryInt(spawner, out _, ScoreNames))
            Debug.Log("[ZombiesHUD] No score found on GameManager - using Black Ops style points (" +
                      pointsPerHit + " per hit, +" + pointsPerKill + " per kill).");
    }

    // ---------------- drawing ----------------

    // OnGUI is Unity's immediate-mode UI callback: everything is redrawn from scratch each frame.
    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return; // OnGUI runs many times per frame; draw only on Repaint
        if (MainMenu.IsOpen) return;                         // title screen covers everything

        if (style == null) // created here because GUI.skin only exists inside OnGUI
        {
            style = new GUIStyle(GUI.skin.label)
            {
                fontStyle = FontStyle.Bold,
                wordWrap = false,
                clipping = TextClipping.Overflow,
                richText = false,
            };
        }

        GUI.depth = -100; // negative = drawn on top of other GUI
        s = Screen.height / 1080f * uiScale; // scale factor: design for 1080p, scale to any resolution
        refW = Screen.width / s;             // screen size expressed in 1080p-style units
        refH = Screen.height / s;

        // Decide which screen to show.
        bool gameOver = IsGameOver();

        DrawVignette(); // always drawn (low/hurt health glow)

        // The normal gameplay HUD pieces.
        if (!gameOver)
        {
            DrawZoneAndRound();
            DrawPoints();
            DrawSlots();
            DrawWeapon();
            DrawCrosshair();
            DrawHitMarker();
            DrawPrompts();
            DrawZombieCounter();
        }

        // Game over screen, or the pause screen while time is frozen.
        if (gameOver) DrawGameOver();
        else if (Time.timeScale == 0f) DrawPaused(); // timeScale 0 = game paused

        GUI.color = Color.white; // reset tint so other GUI isn't affected
    }

    /// Top-left: zone name, then tally marks (rounds 1-5) or a big number (6+).
    private void DrawZoneAndRound()
    {
        // Zone name in the top-left corner.
        Text(40, 22, 800, 40, zoneName, 26, TextGrey, TextAnchor.UpperLeft);
        // No round yet (before the first wave): skip the tally.
        if (wave <= 0) return;

        // Flash fades over 3s; sine wave makes it pulse between red and white
        float flash = 1f - Mathf.Clamp01((Time.unscaledTime - roundFlashTime) / 3f);
        float pulse = flash > 0f ? (Mathf.Sin(Time.unscaledTime * 10f) * 0.5f + 0.5f) * flash : 0f;
        Color c = Color.Lerp(ChalkRed, Color.white, pulse);

        // Rounds 1-5 are drawn as chalk tally marks; round 6 and up as a big number.
        if (wave <= 5) DrawTally(wave, new Vector2(56f, 74f), c);
        else Text(40, 56, 400, 120, wave.ToString(), 104, c, TextAnchor.UpperLeft);
    }

    /// Draws n tally marks: up to 4 vertical strokes, and the 5th is a diagonal slash across them.
    private void DrawTally(int n, Vector2 start, Color c)
    {
        // h = stroke height, gap = space between strokes, width = stroke thickness.
        const float h = 86f, gap = 26f, width = 10f;
        // Up to four vertical strokes.
        for (int i = 0; i < Mathf.Min(n, 4); i++)
        {
            float x = start.x + i * gap;
            float j = Jitter(i); // small deterministic wobble so strokes look hand-drawn
            // Each stroke leans a little differently thanks to the jitter.
            Line(new Vector2(x + j * 4f, start.y), new Vector2(x - j * 3f, start.y + h), width, c, texChalk);
        }
        // The fifth mark is a slash across the four strokes.
        if (n >= 5)
            Line(new Vector2(start.x - 16f, start.y + h * 0.22f), new Vector2(start.x + 3f * gap + 16f, start.y + h * 0.72f), width, c, texChalk);
    }

    /// Bottom-left: points panel, health number + 5 segments, portrait, floating popups.
    private void DrawPoints()
    {
        // Y position of the panel's top edge (142 units above the bottom of the screen).
        float top = refH - 142f;

        // Border (slightly larger, grey) then fill (dark) gives an outline
        Tex(R(146, top - 2, 314, 84), texPanelRight, PanelEdge);
        Tex(R(148, top, 310, 80), texPanelRight, PanelDark);
        // The points number (never shown below 0).
        Text(170, top - 4, 250, 56, Mathf.Max(0, displayedPoints).ToString(), 46, TextWhite, TextAnchor.MiddleCenter);

        // Health: colour changes green > yellow (<=50%) > red (<=25%)
        // Health as a 0-1 fraction (shows full if health could not be read).
        float frac = hasPlayerHp ? Mathf.Clamp01(playerHp / Mathf.Max(1f, playerMaxHp)) : 1f;
        Color hc = frac > 0.5f ? HealthGreen : frac > 0.25f ? PointsYellow : ChalkRed;
        // The health number (or "--" if health could not be read).
        Text(174, top + 46, 60, 26, hasPlayerHp ? Mathf.CeilToInt(Mathf.Max(0f, playerHp)).ToString() : "--", 18, TextWhite, TextAnchor.MiddleLeft);
        for (int i = 0; i < 5; i++) // 5 segments, each covers 20% of health
        {
            // Left edge of this health segment.
            float x = 222f + i * 38f;
            float fill = Mathf.Clamp01(frac * 5f - i); // how full this segment is (0..1)
            Box(x, top + 56, 32, 7, new Color(1f, 1f, 1f, 0.15f)); // empty background
            if (fill > 0f) Box(x, top + 56, 32f * fill, 7, hc);    // filled part
        }

        // Round portrait with the player's initial (drawn after the panel so it overlaps it)
        Vector2 pc = new Vector2(100f, refH - 100f);
        // Grey ring, then a dark disc inside it, then the player's letter on top.
        Tex(R(pc.x - 60, pc.y - 60, 120, 120), texCircle, PanelEdge);
        Tex(R(pc.x - 55, pc.y - 55, 110, 110), texCircle, new Color(0.11f, 0.11f, 0.13f, 0.97f));
        Text(pc.x - 55, pc.y - 55, 110, 110, playerInitial, 56, TextWhite, TextAnchor.MiddleCenter);

        // Popups rise 70 units/second and fade out over 1.1s
        foreach (Popup p in popups)
        {
            // How long this popup has existed.
            float age = Time.unscaledTime - p.time;
            // Fades from fully visible to invisible.
            float a = 1f - Mathf.Clamp01(age / 1.1f);
            // Gold text with the fading alpha.
            Color c = PointsYellow; c.a = a;
            Text(470 + p.x, top + 10 - age * 70f, 140, 30, "+" + p.amount, 26, c, TextAnchor.MiddleLeft);
        }
    }

    /// Bottom-centre: one diamond per weapon slot (read from WeaponSwitcher.slots by reflection).
    private void DrawSlots()
    {
        // Read the switcher's slot list; stop if it is missing or empty.
        if (!Rx.TryGet(switcher, out object v, SlotsNames) || !(v is IList slots) || slots.Count == 0) return;

        // n = number of weapon slots.
        int n = slots.Count;
        // Distance between diamonds.
        float spacing = 78f;
        // Vertical centre of the row.
        float cy = refH - 88f;
        float startX = refW / 2f - spacing * (n - 1) / 2f; // centre the row
        // Each slot unlocks at a round; compare with the current round (at least 1).
        int currentRound = Mathf.Max(1, wave);

        Box(startX - 60f, cy + 40f, spacing * (n - 1) + 120f, 2f, PanelEdge); // thin line under the row

        // Draw one diamond per slot.
        for (int i = 0; i < n; i++)
        {
            // The slot object (its fields are read by reflection).
            object slot = slots[i];
            // The weapon assigned to this slot.
            Weapon w = Rx.TryGet(slot, out object wo, SlotWeaponNames) ? wo as Weapon : null;
            int unlock = Rx.TryInt(slot, out int u, SlotUnlockNames) ? u : 1; // round at which it unlocks
            // Locked until its unlock round arrives.
            bool locked = currentRound < unlock;
            // Active = the weapon currently in hand.
            bool active = w != null && w == activeWeapon;

            // Centre of this diamond.
            Vector2 c = new Vector2(startX + i * spacing, cy);
            float size = active ? 50f : 42f; // active slot is bigger
            // Grey if locked, otherwise this slot's colour.
            Color col = locked ? new Color(0.25f, 0.25f, 0.27f, 0.9f) : SlotColors[i % SlotColors.Length];
            if (!active && !locked) col *= new Color(0.75f, 0.75f, 0.75f, 1f); // dim inactive

            Diamond(c, size + 7f, new Color(1f, 1f, 1f, active ? 0.9f : 0.35f)); // outline
            Diamond(c, size, col);                                               // fill

            // Weapon name shown above the diamond.
            WeaponData d = GetData(w);
            string label = d != null && !string.IsNullOrEmpty(d.weaponName) ? d.weaponName : (w != null ? w.name : "");
            Text(c.x - 60, c.y - 62, 120, 20, label.ToUpperInvariant(), 13, locked ? TextGrey * 0.8f : TextGrey, TextAnchor.MiddleCenter);
            // Locked: show "R<round>"; unlocked: show the key number (1, 2, 3...)
            Text(c.x - 30, c.y - 15, 60, 30, locked ? "R" + unlock : (i + 1).ToString(), locked ? 15 : 20, TextWhite, TextAnchor.MiddleCenter);
        }
    }

    /// Bottom-right: weapon name panel, fire mode, reload bar, ammo circle (mag over reserve).
    private void DrawWeapon()
    {
        Weapon w = activeWeapon;
        // Nothing to draw if no weapon is equipped.
        if (w == null) return;

        // Weapon stats: name, magazine size, reload time, fire mode.
        WeaponData d = GetData(w);
        string weaponName = d != null && !string.IsNullOrEmpty(d.weaponName) ? d.weaponName : w.name;
        Vector2 cc = new Vector2(refW - 100f, refH - 100f); // ammo circle centre
        float top = refH - 142f;
        // pw = width of the weapon name panel.
        float pw = 330f;
        // Left edge of the panel, placed to the left of the ammo circle.
        float px = cc.x - 40f - pw;

        // Grey border, then the dark panel on top.
        Tex(R(px - 2, top - 2, pw + 4, 84), texPanelLeft, PanelEdge);
        Tex(R(px, top, pw, 80), texPanelLeft, PanelDark);
        // Weapon name.
        Text(px + 40, top + 6, pw - 100, 34, weaponName.ToUpperInvariant(), 26, TextWhite, TextAnchor.MiddleRight);

        // Fire mode text derived from weapon data
        string mode = d == null ? "" : d.pellets > 1 ? "PUMP ACTION" : d.automatic ? "FULL AUTO" : "SEMI AUTO";
        // Fire mode text.
        Text(px + 40, top + 38, pw - 100, 22, mode, 14, TextGrey, TextAnchor.MiddleRight);

        // Reload progress bar = elapsed time / reloadTime
        if (reloading && d != null && d.reloadTime > 0f)
        {
            float t = Mathf.Clamp01((Time.time - reloadStart) / d.reloadTime);
            Box(px + 70, top + 64, pw - 130, 5, new Color(1f, 1f, 1f, 0.15f));
            Box(px + 70, top + 64, (pw - 130) * t, 5, PointsYellow);
        }

        // Ammo circle: grey ring, then a dark disc.
        Tex(R(cc.x - 62, cc.y - 62, 124, 124), texCircle, PanelEdge);
        Tex(R(cc.x - 57, cc.y - 57, 114, 114), texCircle, new Color(0.08f, 0.08f, 0.09f, 0.97f));

        // Read magazine and reserve ammo (shown as "--" if unreadable).
        bool hasMag = Rx.TryInt(w, out int mag, MagNames);
        bool hasRes = Rx.TryInt(w, out int reserve, ReserveNames);
        // Magazine capacity, used for the low-ammo warning.
        int magSize = d != null ? Mathf.Max(1, d.magazineSize) : 1;
        bool low = hasMag && mag <= Mathf.CeilToInt(magSize * 0.25f); // red when <= 25% of the magazine

        // Bullets in the magazine (the big number).
        Text(cc.x - 57, cc.y - 52, 114, 66, hasMag ? mag.ToString() : "--", 52, low ? ChalkRed : TextWhite, TextAnchor.MiddleCenter);
        Box(cc.x - 26, cc.y + 14, 52, 2, new Color(1f, 1f, 1f, 0.3f)); // divider line
        // Reserve ammo (the small number under the line).
        Text(cc.x - 57, cc.y + 16, 114, 30, hasRes ? reserve.ToString() : "--", 20, TextGrey, TextAnchor.MiddleCenter);
    }

    /// Four-bar crosshair whose gap grows with movement speed, recoil and weapon spread.
    private void DrawCrosshair()
    {
        // No crosshair without a weapon or while paused.
        if (activeWeapon == null || Time.timeScale == 0f) return;

        // Weapon spread makes the crosshair wider.
        WeaponData d = GetData(activeWeapon);
        // Horizontal speed only (ignore falling/jumping)
        float speed = playerCC != null ? new Vector2(playerCC.velocity.x, playerCC.velocity.z).magnitude : 0f;
        float aim = WeaponZoom.AimAmount; // 0 = hip, 1 = fully aiming down sights
        // Gap from the centre: base + movement + recoil + weapon spread, tightened when aiming.
        float gap = (9f + speed * 2.2f + recoilKick + (d != null ? d.spread * 3f * WeaponZoom.SpreadMultiplier : 0f)) * Mathf.Lerp(1f, 0.35f, aim);
        // Screen centre.
        Vector2 c = new Vector2(refW / 2f, refH / 2f);
        // Dimmer while reloading; fades out completely when aiming
        Color col = new Color(1f, 1f, 1f, (reloading ? 0.35f : 0.85f) * (1f - aim));
        // len = length of each crosshair bar, th = thickness.
        const float len = 12f, th = 2.5f;

        if (aim > 0.05f) Box(c.x - 1.5f, c.y - 1.5f, 3f, 3f, new Color(1f, 1f, 1f, 0.9f * aim)); // centre dot when aiming
        if (col.a <= 0.01f) return;

        Box(c.x - th / 2f, c.y - gap - len, th, len, col); // top
        Box(c.x - th / 2f, c.y + gap, th, len, col);       // bottom
        Box(c.x - gap - len, c.y - th / 2f, len, th, col); // left
        Box(c.x + gap, c.y - th / 2f, len, th, col);       // right
    }

    /// Four diagonal ticks around the centre for 0.22s after a hit (red on kill).
    private void DrawHitMarker()
    {
        // Seconds since the last hit.
        float age = Time.unscaledTime - hitMarkerTime;
        // The marker only shows for 0.22 seconds.
        if (age > 0.22f) return;

        Color col = hitMarkerKill ? ChalkRed : Color.white;
        col.a = 1f - age / 0.22f; // fade out
        Vector2 c = new Vector2(refW / 2f, refH / 2f);
        // Four diagonal ticks pointing out from the centre.
        foreach (Vector2 dir in new[] { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(-1, -1) })
            Line(c + dir * 7f, c + dir * 17f, 3f, col, Texture2D.whiteTexture);
    }

    /// "Press R to Reload" / "No Ammo" when the magazine is empty.
    private void DrawPrompts()
    {
        if (activeWeapon == null || Time.timeScale == 0f) return;
        // Only show a prompt when the magazine is empty and the weapon is not already reloading.
        if (!Rx.TryInt(activeWeapon, out int mag, MagNames) || mag > 0 || reloading) return;

        bool hasRes = Rx.TryInt(activeWeapon, out int reserve, ReserveNames);
        // With reserve ammo left, prompt a reload; with none, say "No Ammo".
        string msg = !hasRes || reserve > 0 ? "Press R to Reload" : "No Ammo";
        Text(0, refH / 2f + 60f, refW, 36, msg, 24, msg == "No Ammo" ? ChalkRed : TextWhite, TextAnchor.MiddleCenter);
    }

    private void DrawZombieCounter()
    {
        // Hidden if turned off or before the first wave.
        if (!showZombieCounter || wave <= 0) return;
        // Top-right counter.
        Text(refW - 360, 22, 320, 30, "ZOMBIES  " + ZombiesAlive(), 20, TextGrey, TextAnchor.UpperRight);
    }

    /// Red screen-edge glow: steady pulse under 50% health, short flash when hurt.
    private void DrawVignette()
    {
        // Cannot judge health without a reading.
        if (!hasPlayerHp) return;
        // Health as a 0-1 fraction.
        float frac = Mathf.Clamp01(playerHp / Mathf.Max(1f, playerMaxHp));
        float low = Mathf.Clamp01((0.5f - frac) / 0.5f) * (0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 4f)); // 0 at 50% hp, 1 at 0%
        float hurt = 1f - Mathf.Clamp01((Time.unscaledTime - hurtTime) / 0.6f); // fades over 0.6s
        // Use whichever effect is stronger.
        float a = Mathf.Max(low * 0.8f, hurt * 0.6f);
        // Invisible: skip drawing.
        if (a <= 0.01f) return;
        // Draw the red vignette over the whole screen.
        Tex(new Rect(0, 0, Screen.width, Screen.height), texVignette, new Color(0.55f, 0f, 0f, a));
    }

    private void DrawPaused()
    {
        Box(0, 0, refW, refH, new Color(0f, 0f, 0f, 0.5f)); // dark overlay
        // Big "PAUSED" title and a hint underneath.
        Text(0, refH * 0.38f, refW, 90, "PAUSED", 72, TextWhite, TextAnchor.MiddleCenter);
        Text(0, refH * 0.38f + 90f, refW, 40, "Press Esc to resume", 22, TextGrey, TextAnchor.MiddleCenter);
    }

    private void DrawGameOver()
    {
        Box(0, 0, refW, refH, new Color(0f, 0f, 0f, 0.65f));
        // Top of the text block.
        float y = refH * 0.30f;
        // Rounds survived (at least 1).
        int rounds = Mathf.Max(1, wave);
        // Title, then rounds survived, points and kills, and the restart hint.
        Text(0, y, refW, 130, "GAME OVER", 104, ChalkRed, TextAnchor.MiddleCenter);
        Text(0, y + 125f, refW, 50, "You Survived " + rounds + (rounds == 1 ? " Round" : " Rounds"), 34, TextWhite, TextAnchor.MiddleCenter);
        Text(0, y + 180f, refW, 40, "Points " + Mathf.Max(0, displayedPoints) + "     Kills " + CurrentKills(), 24, TextGrey, TextAnchor.MiddleCenter);
        Text(0, y + 240f, refW, 40, "Press R to restart", 22, TextGrey, TextAnchor.MiddleCenter);
    }

    // ---------------- draw helpers (inputs are in 1080p reference units) ----------------

    /// Converts a reference-unit rectangle to real pixels.
    private Rect R(float x, float y, float w, float h)
    {
        // Multiply by the scale factor to get real pixels.
        return new Rect(x * s, y * s, w * s, h * s);
    }

    /// Draws a texture tinted by colour c (GUI.color multiplies the texture).
    private static void Tex(Rect r, Texture t, Color c)
    {
        // GUI.color tints whatever texture is drawn next.
        GUI.color = c;
        GUI.DrawTexture(r, t, ScaleMode.StretchToFill, true); // true = alpha blend
    }

    /// Solid rectangle: a tinted 1x1 white texture.
    private void Box(float x, float y, float w, float h, Color c)
    {
        // A stretched white pixel tinted to the colour makes a solid rectangle.
        Tex(R(x, y, w, h), Texture2D.whiteTexture, c);
    }

    /// Text with a 2px black drop shadow for readability. Font size scales with s.
    private void Text(float x, float y, float w, float h, string t, int size, Color c, TextAnchor anchor)
    {
        GUI.color = Color.white; // colour comes from style, not GUI.color
        // Scale the font with the screen (never below 1).
        style.fontSize = Mathf.Max(1, Mathf.RoundToInt(size * s));
        // Left / centre / right text alignment.
        style.alignment = anchor;
        // Convert the rectangle to real pixels.
        Rect r = R(x, y, w, h);

        style.normal.textColor = new Color(0f, 0f, 0f, 0.8f * c.a); // shadow first (offset)
        GUI.Label(new Rect(r.x + 2f * s, r.y + 2f * s, r.width, r.height), t, style);
        style.normal.textColor = c;                                 // real text on top
        GUI.Label(r, t, style);
    }

    /// Draws a line as a rotated rectangle from a to b.
    private void Line(Vector2 a, Vector2 b, float width, Color c, Texture tex)
    {
        // Convert both ends of the line to pixels.
        Vector2 pa = a * s, pb = b * s;
        // Direction and length of the line.
        Vector2 d = pb - pa;
        float len = d.magnitude;
        // Too short to see: skip it.
        if (len < 0.01f) return;

        Matrix4x4 old = GUI.matrix; // save, rotate around the start point, draw, restore
        // Rotate the drawing matrix so a flat rectangle lines up with the line's direction.
        GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, pa);
        // Draw the stroke as a thin rectangle.
        Tex(new Rect(pa.x, pa.y - width * s * 0.5f, len, width * s), tex, c);
        // Put the matrix back so later drawing is not rotated.
        GUI.matrix = old;
    }

    /// A square rotated 45 degrees around its centre.
    private void Diamond(Vector2 c, float size, Color col)
    {
        Matrix4x4 old = GUI.matrix;
        // Rotate 45 degrees about the centre so a square becomes a diamond.
        GUIUtility.RotateAroundPivot(45f, c * s);
        // Draw the square (it appears rotated into a diamond).
        Tex(R(c.x - size / 2f, c.y - size / 2f, size, size), Texture2D.whiteTexture, col);
        // Undo the rotation.
        GUI.matrix = old;
    }

    /// Pseudo-random value in [-1,1] that is the same for the same i (stable hand-drawn wobble).
    private static float Jitter(int i)
    {
        // Sine of a number based on i: looks random but never changes.
        return Mathf.Sin(i * 12.9898f + 1.3f);
    }

    // ---------------- procedural textures ----------------

    private static Texture2D NewTex(int w, int h)
    {
        return new Texture2D(w, h, TextureFormat.RGBA32, false) // false = no mipmaps
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave, // don't leak into scene saves
        };
    }

    /// White disc with soft anti-aliased edge (alpha = distance from the radius).
    private static Texture2D MakeCircle(int size)
    {
        // Create an empty texture.
        Texture2D t = NewTex(size, size);
        // Circle radius (1 pixel smaller than half the size so the edge fits).
        float r = size / 2f - 1f;
        // Centre pixel of the texture.
        Vector2 c = new Vector2((size - 1) / 2f, (size - 1) / 2f);
        // One colour per pixel.
        var px = new Color[size * size];
        // Loop over every pixel.
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(r - Vector2.Distance(new Vector2(x, y), c) + 0.5f));
        // Copy the colours into the texture.
        t.SetPixels(px);
        t.Apply(); // upload to GPU
        // Hand back the finished texture.
        return t;
    }

    /// Rectangle with one pointed end. The edge moves in toward the tip near the top/bottom,
    /// giving an arrow shape. A vertical gradient (shade) adds subtle depth.
    private static Texture2D MakePanel(int w, int h, int tip, bool pointRight)
    {
        // Create an empty texture.
        Texture2D t = NewTex(w, h);
        var px = new Color[w * h];
        // Vertical centre row.
        float cy = (h - 1) / 2f;
        for (int y = 0; y < h; y++)
        {
            float mid = 1f - Mathf.Abs(y - cy) / cy;       // 1 at middle row, 0 at top/bottom
            float edge = (w - tip) + tip * mid;            // x where the shape ends on this row
            // Brightness gradient from 0.75 to 1 across the rows, for subtle depth.
            float shade = Mathf.Lerp(0.75f, 1f, y / (float)(h - 1));
            for (int x = 0; x < w; x++)
            {
                float xx = pointRight ? x : (w - 1 - x);   // mirror for the left-pointing version
                float a = Mathf.Clamp01(edge - xx + 0.5f); // soft edge
                // White with brightness "shade"; the alpha cuts out the arrow shape.
                px[y * w + x] = new Color(shade, shade, shade, a);
            }
        }
        // Copy the colours into the texture.
        t.SetPixels(px);
        t.Apply();
        return t;
    }

    /// Rough chalk stroke: thick in the middle, tapered ends, Perlin noise for patchiness.
    private static Texture2D MakeChalk(int w, int h)
    {
        // Create an empty texture.
        Texture2D t = NewTex(w, h);
        var px = new Color[w * h];
        // Vertical centre row.
        float cy = (h - 1) / 2f;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float across = 1f - Mathf.Abs(y - cy) / cy;                // fade toward stroke edges
                float ends = Mathf.Clamp01(Mathf.Min(x, w - 1 - x) / 8f);  // fade at both ends
                // Perlin noise gives patchy, chalk-like variation.
                float noise = Mathf.PerlinNoise(x * 0.35f, y * 0.9f);
                // Combine stroke width, end fade and noise into the final transparency.
                float a = Mathf.Clamp01(across * 2.4f) * ends * Mathf.Lerp(0.55f, 1f, noise);
                px[y * w + x] = new Color(1f, 1f, 1f, a);
            }
        // Copy the colours into the texture.
        t.SetPixels(px);
        t.Apply();
        return t;
    }

    /// Transparent centre, opaque edges (smoothstep from 55% to 120% of the radius).
    private static Texture2D MakeVignette(int size)
    {
        // Create an empty texture.
        Texture2D t = NewTex(size, size);
        var px = new Color[size * size];
        Vector2 c = new Vector2((size - 1) / 2f, (size - 1) / 2f);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Distance from the centre: 0 in the middle, 1 at the edge of the circle.
                float d = Vector2.Distance(new Vector2(x, y), c) / (size / 2f);
                // Alpha rises smoothly from 0 (centre) to 1 (edges).
                px[y * size + x] = new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1.2f, d)));
            }
        // Copy the colours into the texture.
        t.SetPixels(px);
        t.Apply();
        return t;
    }

    // ---------------- reflection helper ----------------

    /// Reads fields/properties by name so the HUD works with scripts it has never seen.
    private static class Rx
    {
        // Instance members, public or private, any capitalisation, declared on that exact class
        // (the loop in Find walks up the base classes manually)
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic |
                                           BindingFlags.IgnoreCase | BindingFlags.DeclaredOnly;

        // Cache: type -> (name -> member). Avoids slow reflection lookups every frame.
        // A null entry is cached too, meaning "this name doesn't exist on this type".
        private static readonly Dictionary<Type, Dictionary<string, MemberInfo>> Cache = new Dictionary<Type, Dictionary<string, MemberInfo>>();

        /// True for real null AND for destroyed Unity objects (which are not C# null).
        private static bool IsNull(object target)
        {
            // A plain C# null.
            if (target == null) return true;
            // Unity's overloaded == reports destroyed objects as null.
            return target is UnityEngine.Object uo && uo == null;
        }

        /// Finds a property or field by name, walking from the type up through its base classes.
        private static MemberInfo Find(Type type, string name)
        {
            // Start at the object's class and walk up through its parent classes.
            for (Type t = type; t != null && t != typeof(MonoBehaviour) && t != typeof(ScriptableObject) && t != typeof(object); t = t.BaseType)
            {
                try
                {
                    // Try a property first.
                    PropertyInfo p = t.GetProperty(name, Flags);
                    if (p != null && p.CanRead && p.GetIndexParameters().Length == 0) return p; // skip indexers
                }
                catch (AmbiguousMatchException) { } // two members differ only by case

                try
                {
                    // Then try a field.
                    FieldInfo f = t.GetField(name, Flags);
                    if (f != null) return f;
                }
                catch (AmbiguousMatchException) { }
            }
            // Nothing with that name anywhere in the class chain.
            return null;
        }

        /// Yields the value of every candidate name that exists on the target, in order.
        private static IEnumerable<object> Values(object target, string[] names)
        {
            // No object: yield nothing.
            if (IsNull(target)) yield break;

            // Look up the object's class.
            Type type = target.GetType();
            // Get (or create) this class's name cache.
            if (!Cache.TryGetValue(type, out Dictionary<string, MemberInfo> map))
                Cache[type] = map = new Dictionary<string, MemberInfo>();

            // Try each candidate name in order.
            foreach (string n in names)
            {
                // Search once, then remember the result (even "not found").
                if (!map.TryGetValue(n, out MemberInfo m)) map[n] = m = Find(type, n);
                // The name does not exist on this class: try the next one.
                if (m == null) continue;

                // Read the value; some property getters throw, so guard it.
                object v = null;
                bool ok = true;
                try { v = m is PropertyInfo p ? p.GetValue(target) : ((FieldInfo)m).GetValue(target); }
                catch { ok = false; } // a property getter may throw; skip it
                // Hand back each value that could be read.
                if (ok) yield return v;
            }
        }

        /// First non-null value among the names.
        public static bool TryGet(object target, out object value, string[] names)
        {
            // Return the first value that is not null.
            foreach (object v in Values(target, names))
            {
                if (!IsNull(v)) { value = v; return true; }
            }
            value = null;
            return false;
        }

        /// First numeric value, converted to float. Skips bool/enum/string.
        public static bool TryFloat(object target, out float value, string[] names)
        {
            foreach (object v in Values(target, names))
            {
                // Skip anything that is not a plain number (bool, enum, string).
                if (v == null || v is bool || v is Enum || v is string || !(v is IConvertible c)) continue;
                // Convert the number to a float.
                try { value = Convert.ToSingle(c); return true; } catch { }
            }
            value = 0f;
            return false;
        }

        /// First numeric value as int (rounded). A list/array counts as its length,
        /// e.g. "Alive" can be a List<Zombie>.
        public static bool TryInt(object target, out int value, string[] names)
        {
            foreach (object v in Values(target, names))
            {
                // Skip anything that is not a plain number (bool, enum, string).
                if (v == null || v is bool || v is Enum || v is string) continue;
                // A list or array counts as its length.
                if (v is ICollection col) { value = col.Count; return true; }
                if (!(v is IConvertible c)) continue;
                // Round to the nearest whole number.
                try { value = Mathf.RoundToInt(Convert.ToSingle(c)); return true; } catch { }
            }
            value = 0;
            return false;
        }

        public static bool TryBool(object target, out bool value, string[] names)
        {
            foreach (object v in Values(target, names))
            {
                // Only real true/false values count.
                if (v is bool b) { value = b; return true; }
            }
            value = false;
            return false;
        }

        /// Lists primitive-typed members of an object (for the console hint).
        public static string Describe(object target)
        {
            // Nothing to describe.
            if (IsNull(target)) return "(none)";
            // Collected member names.
            var names = new List<string>();
            // Walk up the class chain.
            for (Type t = target.GetType(); t != null && t != typeof(MonoBehaviour) && t != typeof(object); t = t.BaseType)
            {
                // List the number and bool fields.
                foreach (FieldInfo f in t.GetFields(Flags & ~BindingFlags.IgnoreCase))
                    if (f.FieldType.IsPrimitive) names.Add(f.Name);
                // And the number and bool properties (skipping indexers).
                foreach (PropertyInfo p in t.GetProperties(Flags & ~BindingFlags.IgnoreCase))
                    if (p.PropertyType.IsPrimitive && p.GetIndexParameters().Length == 0) names.Add(p.Name);
            }
            // Join them into one readable list.
            return names.Count > 0 ? string.Join(", ", names) : "(no number/bool fields)";
        }
    }
}