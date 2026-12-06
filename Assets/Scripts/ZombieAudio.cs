// Reflection lets this script read the zombie's health without changing Health.cs.
using System.Reflection;
// Core Unity types.
using UnityEngine;

/// <summary>
/// Zombie sounds. Put this on the ROOT of each zombie prefab (next to ZombieAI and Health).
///   - Groans: random moans every few seconds while alive
///   - Attack: a snarl/swipe when the zombie is close enough to hit the player
///   - Hurt:   a grunt when its health goes down
///   - Death:  a death cry when its health reaches 0 (still plays if the zombie is destroyed)
/// Sounds are 3D, so they get louder as zombies get closer and you can hear which side they are on.
/// Pitch is randomised a little so a horde doesn't sound like copies of one zombie.
/// </summary>
// Unity allows only one ZombieAudio per zombie, so sounds cannot double up.
[DisallowMultipleComponent]
public class ZombieAudio : MonoBehaviour
{
    [Header("Clips (drag audio files in, several per slot = random pick)")]
    [SerializeField] private AudioClip[] groanClips;   // idle / chasing moans
    [SerializeField] private AudioClip[] attackClips;  // played when close enough to hit you
    [SerializeField] private AudioClip[] hurtClips;    // played when shot
    [SerializeField] private AudioClip[] deathClips;   // played when killed

    // How loud each sound is (0 = silent, 1 = full).
    [Header("Volume")]
    // Volume of idle and chasing moans.
    [SerializeField, Range(0f, 1f)] private float groanVolume = 0.7f;
    // Volume of the attack snarl.
    [SerializeField, Range(0f, 1f)] private float attackVolume = 0.9f;
    // Volume of the grunt when shot.
    [SerializeField, Range(0f, 1f)] private float hurtVolume = 0.8f;
    // Volume of the death cry.
    [SerializeField, Range(0f, 1f)] private float deathVolume = 1f;

    [Header("Timing")]
    // Seconds between groans (random value between X and Y).
    [SerializeField] private Vector2 groanInterval = new Vector2(3f, 8f);
    // How close (metres) the player must be for the attack sound.
    [SerializeField] private float attackRange = 2.2f;
    // Minimum seconds between attack sounds.
    [SerializeField] private float attackSoundCooldown = 1.2f;
    // Minimum seconds between hurt sounds (stops a shotgun blast playing 8 grunts at once).
    [SerializeField] private float hurtSoundCooldown = 0.25f;

    [Header("3D sound")]
    // Full volume inside this distance.
    [SerializeField] private float minDistance = 2f;
    // Silent beyond this distance.
    [SerializeField] private float maxDistance = 30f;
    // Random pitch range, e.g. 0.85-1.15. Bigger zombies (Tank) sound better with lower pitch.
    [SerializeField] private Vector2 pitchRange = new Vector2(0.85f, 1.15f);

    // The speaker on this zombie.
    private AudioSource source;
    // The zombie's Health component (found automatically).
    private Component health;
    // The health field/property we read on it.
    private MemberInfo hpMember;
    // Health last frame, to spot hits.
    private float lastHp;
    // Stops the death sound playing twice.
    private bool dead;
    // The player (camera) position we measure distance to.
    private Transform player;
    // When the next groan / attack / hurt sound is allowed.
    private float nextGroan, nextAttack, nextHurt;

    // Awake runs once when the zombie is created: set up the speaker and find the Health component.
    private void Awake()
    {
        // Use an AudioSource on the zombie, or add one.
        source = GetComponent<AudioSource>();
        if (source == null) source = gameObject.AddComponent<AudioSource>();
        // Sounds are triggered by code, never automatically.
        source.playOnAwake = false;
        // Each sound plays once.
        source.loop = false;
        source.spatialBlend = 1f;                       // 1 = fully 3D
        source.rolloffMode = AudioRolloffMode.Linear;   // fades out evenly up to maxDistance
        source.minDistance = minDistance;
        source.maxDistance = maxDistance;
        source.dopplerLevel = 0f;                       // no weird pitch bending while running

        // Find the Health component and its current-health value.
        foreach (Component c in GetComponents<Component>())
            if (c != null && c.GetType().Name == "Health") { health = c; break; }
        // Work out which field or property holds the current health.
        if (health != null) hpMember = FindHp(health);
        // Remember the starting health so the first frame does not look like damage.
        lastHp = ReadHp();
    }

    private void OnEnable()
    {
        // Zombies may be reused by a spawner, so reset each time they appear.
        dead = false;
        // Re-read health for the freshly (re)spawned zombie.
        lastHp = ReadHp();
        // First groan comes at a random time so a new wave doesn't all groan together.
        nextGroan = Time.time + Random.Range(0.5f, groanInterval.y);
    }

    private void Update()
    {
        // Silent while the title screen is open or the game is paused.
        if (MainMenu.IsOpen || Time.timeScale <= 0f || dead) return;

        // Find the player's camera once (distances are measured to it).
        if (player == null && Camera.main != null) player = Camera.main.transform;

        // ---- Hurt / death: compare health with last frame.
        // The zombie's current health this frame.
        float hp = ReadHp();
        // Health went down since last frame: the zombie was hit.
        if (hp < lastHp)
        {
            // Health reached zero: play the death cry.
            if (hp <= 0f) PlayDeath();
            // Otherwise play a grunt, unless one played very recently.
            else if (Time.time >= nextHurt)
            {
                Play(hurtClips, hurtVolume);
                // Block more hurt sounds until the cooldown ends.
                nextHurt = Time.time + hurtSoundCooldown;
            }
        }
        // Save for next frame's comparison.
        lastHp = hp;
        // Stop here if the zombie just died.
        if (dead) return;

        // ---- Attack: close enough to hit the player.
        if (player != null && Time.time >= nextAttack &&
            Vector3.Distance(transform.position, player.position) <= attackRange)
        {
            // Snarl, then wait before the next one.
            Play(attackClips, attackVolume);
            nextAttack = Time.time + attackSoundCooldown;
            nextGroan = Time.time + Random.Range(groanInterval.x, groanInterval.y); // don't groan right after
        }

        // ---- Groan every few seconds (skipped if another sound is still playing).
        if (Time.time >= nextGroan)
        {
            // Only groan if no other sound is still playing.
            if (!source.isPlaying) Play(groanClips, groanVolume);
            // Schedule the next groan at a random time.
            nextGroan = Time.time + Random.Range(groanInterval.x, groanInterval.y);
        }
    }

    // If Health destroys/disables the zombie the same frame it dies, Update never sees it - so check here too.
    private void OnDisable()
    {
        // Died this frame but Update never noticed: play the death sound now.
        if (!dead && health != null && ReadHp() <= 0f) PlayDeath();
    }

    // Death sound is played from a temporary object, so it keeps playing after the zombie is removed.
    private void PlayDeath()
    {
        // Mark as dead so the death sound never plays twice.
        dead = true;
        // Choose a random death clip.
        AudioClip clip = Pick(deathClips);
        // No clips assigned: stay silent.
        if (clip == null) return;
        // A temporary object carries the sound, so it survives the zombie being removed.
        var go = new GameObject("ZombieDeathSound");
        // Place it where the zombie died so the sound comes from there.
        go.transform.position = transform.position;
        // Give it its own speaker.
        var a = go.AddComponent<AudioSource>();
        // Set the clip and its volume.
        a.clip = clip;
        a.volume = deathVolume;
        // Random pitch so zombies do not all sound the same.
        a.pitch = Random.Range(pitchRange.x, pitchRange.y);
        // Fully 3D, with the same fade-out as a living zombie.
        a.spatialBlend = 1f;
        a.rolloffMode = AudioRolloffMode.Linear;
        a.minDistance = minDistance;
        a.maxDistance = maxDistance;
        // Start playing.
        a.Play();
        Destroy(go, clip.length / Mathf.Max(0.1f, a.pitch) + 0.1f); // clean up when finished
    }

    // Plays a random clip from the list with a random pitch.
    private void Play(AudioClip[] clips, float volume)
    {
        // Choose a random clip from the list.
        AudioClip clip = Pick(clips);
        // Nothing assigned for this sound: stay silent.
        if (clip == null) return;
        // Random pitch for variety.
        source.pitch = Random.Range(pitchRange.x, pitchRange.y);
        // PlayOneShot lets sounds overlap without cutting each other off.
        source.PlayOneShot(clip, volume);
    }

    private static AudioClip Pick(AudioClip[] clips)
    {
        // No clips assigned: return nothing.
        if (clips == null || clips.Length == 0) return null;
        // Pick one at random.
        return clips[Random.Range(0, clips.Length)];
    }

    // ---- Health reading (works with a field or a property, public or private).

    // Names that might hold the zombie's current health, tried in order.
    private static readonly string[] HpNames = { "CurrentHealth", "currentHealth", "Current", "CurrentHP", "HP", "hp", "health", "Health", "Value" };

    private static MemberInfo FindHp(Component c)
    {
        // Look at public and private members of the object.
        const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        // Try each candidate name.
        foreach (string n in HpNames)
        {
            // A readable numeric property wins first.
            PropertyInfo p = c.GetType().GetProperty(n, f);
            if (p != null && p.CanRead && IsNumber(p.PropertyType)) return p;
            // Otherwise a numeric field.
            FieldInfo fi = c.GetType().GetField(n, f);
            if (fi != null && IsNumber(fi.FieldType)) return fi;
        }
        // Nothing matched: warn once; hurt and death sounds will be disabled.
        Debug.LogWarning($"[ZombieAudio] Could not find current health on {c.GetType().Name}; hurt/death sounds disabled.");
        return null;
    }

    // Only float and int values count as health.
    private static bool IsNumber(System.Type t) { return t == typeof(float) || t == typeof(int); }

    private float ReadHp()
    {
        if (health == null || hpMember == null) return 1f; // unknown = treat as alive
        // Read the value through reflection (property or field).
        object v = hpMember is PropertyInfo p ? p.GetValue(health) : ((FieldInfo)hpMember).GetValue(health);
        // Convert an int or float to a float.
        return System.Convert.ToSingle(v);
    }
}