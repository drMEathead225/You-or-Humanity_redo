// Core Unity types: MonoBehaviour, Transform, Vector3, Physics, etc.
using UnityEngine;

/// <summary>
/// Visual shooting effects for one weapon: a glowing bullet streak (tracer) that flies out of the barrel,
/// a short muzzle flash, and a recoil kick that makes the gun model jerk back and settle again.
/// (The camera kick already exists: Weapon sends it to FirstPersonController.)
/// You do not have to add this by hand. AutoAttach() below adds it to every Weapon when the game starts.
/// It only listens to the weapon's OnFired event, so it never changes how shooting or damage work.
/// </summary>
public class GunVisuals : MonoBehaviour
{
    // Starts automatically after the scene loads (no setup in the editor needed).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoAttach()
    {
        // Find every weapon in the scene, including switched-off ones (the weapon switcher hides the others).
        foreach (Weapon w in FindObjectsByType<Weapon>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (w.GetComponent<GunVisuals>() == null) w.gameObject.AddComponent<GunVisuals>();
    }

    [Header("Recoil (gun model)")]
    // How far the gun jerks backwards on each shot, in metres (scaled by the weapon's own recoil value).
    [SerializeField] private float kickBack = 0.05f;
    // How far the muzzle tips upward on each shot, in degrees.
    [SerializeField] private float kickUp = 6f;
    // How quickly the gun settles back (higher = snappier).
    [SerializeField] private float recovery = 16f;

    [Header("Bullet streaks")]
    // How fast a streak flies, in metres per second.
    [SerializeField] private float tracerSpeed = 140f;
    // Length of a streak in metres.
    [SerializeField] private float tracerLength = 0.6f;
    // Thickness of a streak in metres.
    [SerializeField] private float tracerWidth = 0.012f;
    // Colour of the streak (warm yellow).
    [SerializeField] private Color tracerColor = new Color(1f, 0.85f, 0.35f, 1f);
    // The farthest a streak flies if it hits nothing.
    [SerializeField] private float maxTracerDistance = 80f;

    [Header("Muzzle flash")]
    // Size of the flash in metres.
    [SerializeField] private float flashSize = 0.14f;
    // How long the flash stays visible, in seconds.
    [SerializeField] private float flashTime = 0.05f;

    // How many streaks can be in the air at once (they are reused, never created during play).
    private const int PoolSize = 16;

    // One flying streak.
    private struct Tracer
    {
        public Transform Body;       // the streak object
        public Vector3 Direction;    // which way it flies
        public float Remaining;      // metres left to fly before it disappears
        public bool Active;          // true while it is flying
    }

    // The reusable streaks.
    private readonly Tracer[] tracers = new Tracer[PoolSize];
    // The weapon this component belongs to.
    private Weapon weapon;
    // The camera the player looks through.
    private Transform cam;
    // The gun model (the child that holds the meshes).
    private Transform model;
    // The model's resting position and rotation (relative to its parent).
    private Vector3 basePosition;
    private Quaternion baseRotation;
    // The barrel tip, stored in the model's own space so it follows the recoil movement.
    private Vector3 muzzleLocal;
    // True if a barrel tip was found from the model.
    private bool hasMuzzle;
    // Current recoil amount (1 = just fired, falls back to 0).
    private float kick;
    // The muzzle flash object and when it should switch off.
    private Transform flash;
    private float flashOffTime;
    // The shared material for streaks and the flash (a plain glowing colour that works in every render pipeline).
    private Material glowMaterial;

    // Runs once: gets references and builds the streak objects.
    private void Awake()
    {
        weapon = GetComponent<Weapon>();
        // A simple material that ignores lighting, so streaks always glow.
        glowMaterial = new Material(Shader.Find("Sprites/Default")) { color = tracerColor };

        // Streak pool: thin stretched cubes with no colliders, so they never block shots.
        for (int i = 0; i < PoolSize; i++)
        {
            Transform t = MakeGlowCube("Tracer");
            t.localScale = new Vector3(tracerWidth, tracerWidth, tracerLength);
            t.gameObject.SetActive(false);
            tracers[i].Body = t;
        }

        // Muzzle flash: one small glowing cube that is switched on for a moment each shot.
        flash = MakeGlowCube("MuzzleFlashVisual");
        flash.localScale = Vector3.one * flashSize;
        flash.gameObject.SetActive(false);
    }

    // Runs every time the weapon is switched on (when you equip it): finds the model and resets recoil.
    private void OnEnable()
    {
        if (weapon == null) weapon = GetComponent<Weapon>();
        if (weapon != null) weapon.OnFired += HandleFired;

        if (Camera.main != null) cam = Camera.main.transform;
        FindModel();
        kick = 0f;
    }

    // Runs when the weapon is switched off: stop listening and hide anything still flying.
    private void OnDisable()
    {
        if (weapon != null) weapon.OnFired -= HandleFired;
        if (flash != null) flash.gameObject.SetActive(false);
        for (int i = 0; i < PoolSize; i++)
        {
            tracers[i].Active = false;
            if (tracers[i].Body != null) tracers[i].Body.gameObject.SetActive(false);
        }
        // Put the gun back exactly where it rests.
        if (model != null)
        {
            model.localPosition = basePosition;
            model.localRotation = baseRotation;
        }
    }

    // Removes the objects made in code when this component goes away.
    private void OnDestroy()
    {
        foreach (Tracer t in tracers)
            if (t.Body != null) Destroy(t.Body.gameObject);
        if (flash != null) Destroy(flash.gameObject);
        if (glowMaterial != null) Destroy(glowMaterial);
    }

    // Finds the child that holds the gun's meshes and works out where the barrel tip is.
    private void FindModel()
    {
        model = null;
        hasMuzzle = false;

        // Prefer a child named GunModel, otherwise the first child that has a mesh.
        foreach (Transform child in transform)
        {
            bool named = child.name == "GunModel";
            bool hasMesh = child.GetComponentInChildren<Renderer>(true) != null;
            if (named || (model == null && hasMesh && child.GetComponentInChildren<Light>(true) == null))
            {
                model = child;
                if (named) break;
            }
        }
        if (model == null) return;

        // Remember the resting pose.
        basePosition = model.localPosition;
        baseRotation = model.localRotation;

        // Find the front of the gun: look at every mesh corner in camera space and take the farthest forward.
        if (cam == null) return;
        float maxZ = float.MinValue;
        Vector3 sum = Vector3.zero;
        int count = 0;
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);

        // Pass 1: farthest forward distance.
        foreach (Renderer r in renderers)
            foreach (Vector3 corner in Corners(r.bounds))
                maxZ = Mathf.Max(maxZ, cam.InverseTransformPoint(corner).z);

        // Pass 2: average the corners that are within 3 cm of the front, which is roughly the barrel tip.
        foreach (Renderer r in renderers)
            foreach (Vector3 corner in Corners(r.bounds))
            {
                Vector3 local = cam.InverseTransformPoint(corner);
                if (local.z > maxZ - 0.03f) { sum += local; count++; }
            }
        if (count == 0) return;

        // Barrel tip in camera space, then converted to the model's space so it moves with the model.
        Vector3 tipCamera = sum / count;
        muzzleLocal = model.InverseTransformPoint(cam.TransformPoint(tipCamera));
        hasMuzzle = true;
    }

    // The 8 corners of a box.
    private static Vector3[] Corners(Bounds b)
    {
        Vector3 c = b.center, e = b.extents;
        return new[]
        {
            c + new Vector3( e.x,  e.y,  e.z), c + new Vector3( e.x,  e.y, -e.z),
            c + new Vector3( e.x, -e.y,  e.z), c + new Vector3( e.x, -e.y, -e.z),
            c + new Vector3(-e.x,  e.y,  e.z), c + new Vector3(-e.x,  e.y, -e.z),
            c + new Vector3(-e.x, -e.y,  e.z), c + new Vector3(-e.x, -e.y, -e.z),
        };
    }

    // Called by the Weapon every time a shot is fired.
    private void HandleFired()
    {
        if (cam == null && Camera.main != null) cam = Camera.main.transform;
        if (cam == null) return;

        // Gun recoil: bigger weapons kick harder (uses the weapon's own recoil number).
        WeaponData data = weapon.Data;
        float strength = data != null ? Mathf.Clamp(data.recoilPitch / 1.5f, 0.6f, 2f) : 1f;
        kick = Mathf.Clamp01(kick + 0.6f * strength);

        // Where the bullets leave the gun.
        Vector3 muzzle = GetMuzzlePosition();

        // Muzzle flash: show it at the barrel with a random size and spin.
        if (flash != null)
        {
            flash.position = muzzle;
            flash.rotation = Random.rotation;
            flash.localScale = Vector3.one * flashSize * Random.Range(0.7f, 1.3f);
            flash.gameObject.SetActive(true);
            flashOffTime = Time.time + flashTime;
        }

        // One streak per pellet (a shotgun fires several), but no more than 5 so the screen stays clear.
        int pellets = data != null ? Mathf.Min(Mathf.Max(1, data.pellets), 5) : 1;
        float spread = data != null ? data.spread : 0f;
        float range = data != null ? Mathf.Min(data.range, maxTracerDistance) : maxTracerDistance;

        for (int i = 0; i < pellets; i++)
        {
            // Aim straight ahead with a small random spread, matching the weapon's accuracy.
            Quaternion offset = Quaternion.Euler(Random.Range(-spread, spread), Random.Range(-spread, spread), 0f);
            Vector3 aimDirection = cam.rotation * (offset * Vector3.forward);

            // Find where the shot ends: the first thing it hits, or the end of its range.
            // The weapon's own layer (Player) is ignored so the gun and player never block it.
            int mask = ~(1 << gameObject.layer);
            Vector3 end = cam.position + aimDirection * range;
            if (Physics.Raycast(cam.position, aimDirection, out RaycastHit hit, range, mask, QueryTriggerInteraction.Ignore))
                end = hit.point;

            // The streak flies from the barrel to that end point.
            Vector3 toEnd = end - muzzle;
            float distance = toEnd.magnitude;
            if (distance < 0.5f) continue;
            SpawnTracer(muzzle, toEnd / distance, distance);
        }
    }

    // Where the bullets come out: the barrel tip, or a spot in front of the camera if no model was found.
    private Vector3 GetMuzzlePosition()
    {
        if (model != null && hasMuzzle) return model.TransformPoint(muzzleLocal);
        return cam.TransformPoint(new Vector3(0.15f, -0.12f, 0.6f));
    }

    // Takes a streak from the pool and sends it flying.
    private void SpawnTracer(Vector3 start, Vector3 direction, float distance)
    {
        for (int i = 0; i < PoolSize; i++)
        {
            if (tracers[i].Active) continue;
            tracers[i].Active = true;
            tracers[i].Direction = direction;
            tracers[i].Remaining = distance;
            tracers[i].Body.position = start;
            tracers[i].Body.rotation = Quaternion.LookRotation(direction);
            tracers[i].Body.gameObject.SetActive(true);
            return;
        }
        // All streaks are busy: skip this one (the player will not notice).
    }

    // Runs every frame after everything else: moves the streaks and animates the recoil.
    private void LateUpdate()
    {
        // Switch the flash off when its time is up.
        if (flash != null && flash.gameObject.activeSelf && Time.time >= flashOffTime)
            flash.gameObject.SetActive(false);

        // Move each flying streak forward.
        float step = tracerSpeed * Time.deltaTime;
        for (int i = 0; i < PoolSize; i++)
        {
            if (!tracers[i].Active) continue;

            float move = Mathf.Min(step, tracers[i].Remaining);
            tracers[i].Body.position += tracers[i].Direction * move;
            tracers[i].Remaining -= move;

            // Reached the end: hide it so it can be reused.
            if (tracers[i].Remaining <= 0.001f)
            {
                tracers[i].Active = false;
                tracers[i].Body.gameObject.SetActive(false);
            }
        }

        // Gun recoil: the gun jerks back and tips up, then eases to rest (same speed at any frame rate).
        if (model == null) return;
        kick = Mathf.Lerp(kick, 0f, 1f - Mathf.Exp(-recovery * Time.deltaTime));
        if (kick < 0.0005f) kick = 0f;
        model.localPosition = basePosition + new Vector3(0f, 0f, -kickBack * kick);
        model.localRotation = baseRotation * Quaternion.Euler(-kickUp * kick, 0f, 0f);
    }

    // Makes a glowing cube with no collider (used for streaks and the flash).
    private Transform MakeGlowCube(string cubeName)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = cubeName;
        // No collider: it must never block bullets or the player.
        Destroy(go.GetComponent<BoxCollider>());
        go.GetComponent<MeshRenderer>().sharedMaterial = glowMaterial;
        // No shadows from a glowing streak.
        go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }
}
