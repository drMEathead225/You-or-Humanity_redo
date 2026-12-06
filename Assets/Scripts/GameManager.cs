// Basic .NET types: Action events.
using System;
// IEnumerator, needed for coroutines (death slow motion, victory delay).
using System.Collections;
// Core Unity types.
using UnityEngine;
// Scene loading (used by Restart).
using UnityEngine.SceneManagement;

// The states the game can be in. Victory appears after the final wave is cleared.
public enum GameState { Playing, Paused, GameOver, Victory }

/// <summary>
/// Owns game flow: pause, player death, game over, restart, score, cursor and optional audio.
/// Everything else (HUD, spawner, weapon) only talks to it through events and read-only properties.
/// Controls: Esc = pause/resume, R = restart (only while paused or dead; in play R reloads).
/// </summary>
// Controls the flow of the whole game: pause, death, victory, restart, score and sound.
public class GameManager : MonoBehaviour
{
    // Singleton: other scripts reach the one GameManager through GameManager.Instance.
    public static GameManager Instance { get; private set; }

    [Header("References (auto-found if left empty)")]
    // The player's health (found automatically if empty).
    [SerializeField] private Health playerHealth;
    // A single weapon, for setups without a WeaponSwitcher.
    [SerializeField] private Weapon weapon;
    // The weapon switcher on the player's camera.
    [SerializeField] private WeaponSwitcher switcher;
    // The zombie wave spawner.
    [SerializeField] private WaveSpawner spawner;

    [Header("Score")]
    // Score awarded for each zombie killed.
    [SerializeField] private int pointsPerKill = 10;
    [Tooltip("Bonus for clearing a wave = this x the wave number.")]
    // Bonus points for clearing a wave (this number times the wave number).
    [SerializeField] private int waveClearBonus = 50;

    [Header("Death")]
    [Tooltip("Real seconds of slow motion before the game over screen appears.")]
    // How long the slow-motion death lasts before the game over screen.
    [SerializeField] private float deathSlowMoTime = 1.2f;

    [Header("Victory")]
    [Tooltip("Clearing this wave wins the game. 0 = endless (no win).")]
    // The wave that must be cleared to win the game (0 = endless).
    [SerializeField] private int winWave = 6;
    [Tooltip("Real seconds between clearing the final wave and the victory screen.")]
    // Pause between clearing the last wave and the win screen.
    [SerializeField] private float victoryDelay = 2.5f;

    [Header("Audio (all optional)")]
    // Looping background sound (optional).
    [SerializeField] private AudioClip ambientLoop;
    // Sound when a wave starts (optional).
    [SerializeField] private AudioClip waveStartClip;
    // Sound when a wave is cleared (optional).
    [SerializeField] private AudioClip waveClearClip;
    // Sound when the player dies (optional).
    [SerializeField] private AudioClip gameOverClip;
    // Volume of the background loop.
    [SerializeField, Range(0f, 1f)] private float musicVolume = 0.4f;
    // Volume of one-shot sounds.
    [SerializeField, Range(0f, 1f)] private float sfxVolume = 0.8f;

    // Read-only access to the player's health for other scripts (HUD, flashlight).
    public Health PlayerHealth => playerHealth;
    // Read-only access to the weapon switcher.
    public WeaponSwitcher Switcher => switcher;
    /// <summary>The weapon currently in hand (or the single weapon in a one-gun setup).</summary>
    // The weapon currently in hand.
    public Weapon Weapon => switcher != null && switcher.Current != null ? switcher.Current : weapon;
    // Read-only access to the wave spawner.
    public WaveSpawner Spawner => spawner;

    // The current game state.
    public GameState State { get; private set; } = GameState.Playing;
    // The player's score.
    public int Score { get; private set; }
    /// <summary>True once the final wave has been cleared and the victory screen is showing.</summary>
    // True once the game has been won.
    public bool IsVictory => State == GameState.Victory;

    // Raised whenever the score changes.
    public event Action<int> OnScoreChanged;
    // Raised whenever the game state changes (HUDs listen to this).
    public event Action<GameState> OnStateChanged;

    // Speaker used for one-shot sounds.
    private AudioSource sfxSource;
    // True during the slow-motion death.
    private bool isDying;

    // Awake runs once at startup.
    private void Awake()
    {
        // Register as the singleton.
        Instance = this;

        // A restart reloads the scene, so make sure nothing stays frozen or paused.
        Time.timeScale = 1f;
        AudioListener.pause = false;

        // Fill in any references left empty in the Inspector.
        FindReferences();
        // Create the audio sources.
        SetupAudio();
    }

    // Start runs after every Awake: connect to the other systems.
    private void Start()
    {
        // Listen to the spawner for kills and waves.
        if (spawner != null)
        {
            spawner.OnZombieKilled += HandleZombieKilled;
            spawner.OnWaveStarted += HandleWaveStarted;
            spawner.OnWaveCleared += HandleWaveCleared;
        }

        // Listen for the player's death.
        if (playerHealth != null)
            playerHealth.OnDeath += HandlePlayerDeath;
        else
            Debug.LogWarning("GameManager: no player Health found. Tag your player 'Player' and add a Health component.", this);

        // The game begins in the Playing state.
        SetState(GameState.Playing);
    }

    // Disconnect from events and un-freeze time when this object is removed.
    private void OnDestroy()
    {
        if (spawner != null)
        {
            spawner.OnZombieKilled -= HandleZombieKilled;
            spawner.OnWaveStarted -= HandleWaveStarted;
            spawner.OnWaveCleared -= HandleWaveCleared;
        }

        if (playerHealth != null)
            playerHealth.OnDeath -= HandlePlayerDeath;

        if (Instance == this) Instance = null;

        Time.timeScale = 1f;
        AudioListener.pause = false;
    }

    // Runs every frame: handles the pause and restart keys.
    private void Update()
    {
        // Ignore input during the death slow motion.
        if (isDying) return;

        // Esc pauses or resumes the game.
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (State == GameState.Playing) SetState(GameState.Paused);
            else if (State == GameState.Paused) SetState(GameState.Playing);
        }

        // R restarts when paused, dead or after winning.
        if (State != GameState.Playing && Input.GetKeyDown(KeyCode.R))
            Restart();
    }

    // Reloads the current scene to start a new run.
    public void Restart()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
        // Load the scene again (by its Build Settings index).
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // Changes the state and applies its effects (freeze time, show the cursor, pause sound).
    private void SetState(GameState newState)
    {
        State = newState;

        bool playing = newState == GameState.Playing;
        // Time runs only while playing; every other state freezes the game.
        Time.timeScale = playing ? 1f : 0f;
        // Sound is paused only for the pause menu.
        AudioListener.pause = newState == GameState.Paused;

        // Lock the mouse while playing; show it on every other screen.
        Cursor.lockState = playing ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !playing;

        // Tell the HUDs so they can show the right screen.
        OnStateChanged?.Invoke(newState);
    }

    // ---------------------------------------------------------------- events

    // Called for every kill: awards points.
    private void HandleZombieKilled(ZombieAI zombie)
    {
        // Add the kill points.
        AddScore(pointsPerKill);
    }

    // Called when a wave begins: plays the wave sound.
    private void HandleWaveStarted(int wave)
    {
        // Play the wave-start sound.
        PlaySfx(waveStartClip);
    }

    // Called when a wave is cleared: awards a bonus and checks for victory.
    private void HandleWaveCleared(int wave)
    {
        // The bonus grows with the wave number.
        AddScore(waveClearBonus * wave);
        PlaySfx(waveClearClip);

        // Clearing the final wave wins the game.
        if (winWave > 0 && wave >= winWave && !isDying)
            StartCoroutine(VictoryRoutine());
    }

    // A coroutine (a function that can wait between steps) for the win sequence.
    private IEnumerator VictoryRoutine()
    {
        // Let the wave-clear message and bonus show for a moment (real time, so pausing does not skip it).
        yield return new WaitForSecondsRealtime(victoryDelay);

        // If the player died during the delay, the game over screen wins.
        if (isDying || State == GameState.GameOver) yield break;

        SetState(GameState.Victory);
    }

    // Called when the player's health reaches 0.
    private void HandlePlayerDeath()
    {
        if (isDying) return;
        // Begin the slow-motion death sequence.
        StartCoroutine(GameOverRoutine());
    }

    // Death sequence: disable controls, slow motion, then the game over screen.
    private IEnumerator GameOverRoutine()
    {
        // Block pause and restart input during the sequence.
        isDying = true;

        // Stop the player from moving or shooting while dead.
        // Stop the player from switching or firing weapons.
        if (switcher != null)
        {
            switcher.enabled = false;
            if (switcher.Current != null) switcher.Current.enabled = false;
        }
        else if (weapon != null)
        {
            weapon.enabled = false;
        }
        if (playerHealth != null)
        {
            // Stop movement and mouse look.
            foreach (FirstPersonController fpc in playerHealth.GetComponentsInChildren<FirstPersonController>())
                fpc.enabled = false;
        }

        // Play the game over sound.
        PlaySfx(gameOverClip);

        // Slow motion makes the death feel dramatic.
        Time.timeScale = 0.25f; // brief slow motion sells the moment
        // Wait in real time (game time is slowed down).
        yield return new WaitForSecondsRealtime(deathSlowMoTime);

        isDying = false;
        // Show the game over screen.
        SetState(GameState.GameOver);
    }

    // Adds to the score and tells listeners.
    private void AddScore(int amount)
    {
        Score += amount;
        OnScoreChanged?.Invoke(Score);
    }

    // ---------------------------------------------------------------- setup

    // Finds anything that was not assigned in the Inspector.
    private void FindReferences()
    {
        // Find the player by its "Player" tag.
        if (playerHealth == null)
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null) playerHealth = player.GetComponentInParent<Health>();
        }

        // Find the weapon switcher, weapon and spawner in the scene.
        if (switcher == null) switcher = FindFirst<WeaponSwitcher>();
        if (weapon == null) weapon = FindFirst<Weapon>();
        if (spawner == null) spawner = FindFirst<WaveSpawner>();
    }

    // Helper that finds the first object of a type (the method name differs between Unity versions).
    private static T FindFirst<T>() where T : UnityEngine.Object
    {
#if UNITY_2023_1_OR_NEWER
        return FindFirstObjectByType<T>();
#else
        return FindObjectOfType<T>();
#endif
    }

    // Creates the audio sources for effects and background music.
    private void SetupAudio()
    {
        // Speaker for one-shot sounds (2D, so it sounds the same everywhere).
        sfxSource = gameObject.AddComponent<AudioSource>();
        sfxSource.playOnAwake = false;
        sfxSource.spatialBlend = 0f; // 2D

        // Start the looping background sound if one was assigned.
        if (ambientLoop != null)
        {
            AudioSource music = gameObject.AddComponent<AudioSource>();
            music.clip = ambientLoop;
            music.loop = true;
            music.volume = musicVolume;
            music.spatialBlend = 0f;
            music.Play();
        }
    }

    // Plays a one-shot sound if the clip exists.
    private void PlaySfx(AudioClip clip)
    {
        if (clip != null && sfxSource != null)
            sfxSource.PlayOneShot(clip, sfxVolume);
    }
}