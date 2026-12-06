// List and Dictionary collections.
using System.Collections.Generic;
// Path helpers, used when creating folders.
using System.IO;
// Editor-only tools: EditorWindow, AssetDatabase, PrefabUtility, menus and dialogs.
using UnityEditor;
// Editor classes for building an Animator Controller in code.
using UnityEditor.Animations;
// Core Unity types: GameObject, Transform, Material, Renderer, etc.
using UnityEngine;
// NavMeshAgent / NavMeshObstacle (removed from imported models).
using UnityEngine.AI;
// GraphicsSettings, used to detect whether the project uses URP.
using UnityEngine.Rendering;

/// <summary>
/// Put this file in Assets/Editor/. Menu:  Zombie FPS > Zombie Model Setup.
///
/// Swaps the grey capsule on your zombie prefabs for a real 3D model (Asset Store or your own):
///   - fits the model to the zombie's height and puts its feet on the ground
///   - removes anything from the model that would fight the game (scripts, colliders, rigidbodies, cameras)
///   - fixes pink / invisible materials for your render pipeline (makes converted COPIES, your originals are untouched)
///   - optionally builds the Animator Controller the game needs from four animation clips
/// The zombie prefabs keep their ZombieAI, Health, NavMeshAgent and hit colliders, so shooting and headshots still work.
/// </summary>
// An EditorWindow is a custom panel inside the Unity editor. This one is the "Zombie Models" tool.
public class ZombieModelSetup : EditorWindow
{
    // Base folder where the game's generated assets live.
    private const string Root = "Assets/ZombieFPS";
    // Name of the child object that holds the 3D model, so it can be found and replaced later.
    private const string VisualName = "ModelVisual";
    // The three zombie types the game has (they match the prefab file names).
    private static readonly string[] Types = { "Walker", "Runner", "Tank" };

    // The zombie prefabs to change (Walker, Runner, Tank).
    private readonly GameObject[] targets = new GameObject[3];
    // The 3D model chosen for each type.
    private readonly GameObject[] models = new GameObject[3];
    // If a type has no model, reuse the first model that was chosen.
    private bool useFirstForEmpty = true;
    // Height the model is scaled to, in metres (the hit boxes are built for 2 m).
    private float height = 2f;
    // Extra turn applied to the model so it faces the right way.
    private float yaw;
    // Extra height added to the model, in metres. Use it if the zombies still sink into (or float above) the floor.
    private float raise;
    // Whether to repair pink / missing materials.
    private bool fixMaterials = true;
    // The animation clips the user picks (idle, walk/run, attack, death).
    private AnimationClip idleClip, walkClip, attackClip, deathClip;
    // Scroll position of the window.
    private Vector2 scroll;

    // Adds "Zombie Model Setup" to the Zombie FPS menu at the top of the editor.
    [MenuItem("Zombie FPS/Zombie Model Setup", false, 3)]
    // Opens (or focuses) the window when the menu item is clicked.
    public static void Open()
    {
        // Create the window with the title "Zombie Models".
        ZombieModelSetup window = GetWindow<ZombieModelSetup>("Zombie Models");
        // Make sure the window is big enough to show everything.
        window.minSize = new Vector2(440f, 560f);
    }

    // OnEnable runs each time the window opens.
    private void OnEnable()
    {
        // Pick up the prefabs made by the scene builder.
        for (int i = 0; i < Types.Length; i++)
        {
            // Fill each slot with the zombie prefab made by the scene builder, if it exists.
            if (targets[i] == null)
                targets[i] = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Prefabs/Zombie_{Types[i]}.prefab");
        }
    }

    // ------------------------------------------------------------------ window

    // OnGUI draws the window. It runs many times a second; every line below is one piece of the layout.
    private void OnGUI()
    {
        // Start a scrollable area so everything fits in a small window.
        scroll = EditorGUILayout.BeginScrollView(scroll);

        // Instruction box shown at the top of the window.
        EditorGUILayout.HelpBox(
            "1. Import the zombie package (Window > Package Manager > My Assets > Import).\n" +
            "2. Drag the zombie model (a prefab, or the .fbx) into a Model slot below.\n" +
            "3. Click Apply. Then press Play.\n\n" +
            "Leave a slot empty to skip it. You can run this as many times as you like.",
            MessageType.Info);

        EditorGUILayout.Space();
        // Section title.
        EditorGUILayout.LabelField("Zombie types", EditorStyles.boldLabel);
        // One block per zombie type: a prefab slot and a model slot.
        for (int i = 0; i < Types.Length; i++)
        {
            EditorGUILayout.LabelField(Types[i], EditorStyles.miniBoldLabel);
            EditorGUI.indentLevel++;
            // Slot for the zombie prefab to change.
            targets[i] = (GameObject)EditorGUILayout.ObjectField("Zombie prefab", targets[i], typeof(GameObject), false);
            // Slot where the user drags the Asset Store model (a prefab or an .fbx).
            models[i] = (GameObject)EditorGUILayout.ObjectField("3D model", models[i], typeof(GameObject), false);
            EditorGUI.indentLevel--;
        }
        // Checkbox: reuse the first model for empty slots.
        useFirstForEmpty = EditorGUILayout.ToggleLeft("Use the first model for any type left empty", useFirstForEmpty);

        EditorGUILayout.Space();
        // Section title for the size / direction settings.
        EditorGUILayout.LabelField("Fit", EditorStyles.boldLabel);
        // Slider for the zombie height.
        height = EditorGUILayout.Slider(new GUIContent("Height (m)", "The hit boxes are made for a 2 m zombie. Keep 2 unless the model looks wrong."), height, 1.2f, 3f);
        // Slider for turning the model (180 if zombies walk backwards).
        yaw = EditorGUILayout.Slider(new GUIContent("Turn model (degrees)", "Use 180 if zombies walk backwards."), yaw, -180f, 180f);
        // Slider to lift or lower the model if its feet are not on the floor.
        raise = EditorGUILayout.Slider(new GUIContent("Raise / lower model (m)", "Zombies sunk into the floor? Raise this (try 0.5). Floating? Lower it."), raise, -2f, 2f);
        // Checkbox for the material repair.
        fixMaterials = EditorGUILayout.ToggleLeft("Fix pink / missing materials (makes copies in Assets/ZombieFPS/Materials/Converted)", fixMaterials);

        EditorGUILayout.Space();
        // Section title for animations.
        EditorGUILayout.LabelField("Animation clips (optional)", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "The game drives animations with a float 'Speed' and triggers 'Attack' and 'Die'. " +
            "Pick the clips from the zombie's .fbx and a controller with those names is built for you. " +
            "With no clips the zombies slide along without animating and tip over when they die.",
            MessageType.None);
        // Slots for the four animation clips.
        idleClip = (AnimationClip)EditorGUILayout.ObjectField("Idle", idleClip, typeof(AnimationClip), false);
        walkClip = (AnimationClip)EditorGUILayout.ObjectField("Walk / Run", walkClip, typeof(AnimationClip), false);
        attackClip = (AnimationClip)EditorGUILayout.ObjectField("Attack", attackClip, typeof(AnimationClip), false);
        deathClip = (AnimationClip)EditorGUILayout.ObjectField("Death", deathClip, typeof(AnimationClip), false);

        EditorGUILayout.Space();
        // Grey out the buttons while the game is running (prefabs should not be edited then).
        using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
        {
            // Main button: puts the models onto the prefabs.
            if (GUILayout.Button("Apply to zombie prefabs", GUILayout.Height(34f))) Apply();
            // Undo button: brings the grey capsules back.
            if (GUILayout.Button("Restore the capsule zombies")) Restore();
        }

        // End of the scrollable area.
        EditorGUILayout.EndScrollView();
    }

    // ------------------------------------------------------------------ apply / restore

    // Called by the Apply button. Loops over the three zombie types and updates each prefab.
    private void Apply()
    {
        // Find the first model that was chosen (used for empty slots).
        GameObject fallback = null;
        foreach (GameObject m in models)
            if (m != null) { fallback = m; break; }

        // No model chosen at all: tell the user and stop.
        if (fallback == null)
        {
            EditorUtility.DisplayDialog("Zombie Models", "Drag a 3D model into at least one Model slot first.", "OK");
            return;
        }

        // Idle and walk clips must loop, otherwise they play once and freeze (zombies "stand still").
        idleClip = MakeLooping(idleClip);
        walkClip = MakeLooping(walkClip);

        // Counts how many prefabs were updated.
        int done = 0;
        for (int i = 0; i < Types.Length; i++)
        {
            if (targets[i] == null) continue;

            // Pick this type's model, or the fallback when the slot is empty.
            GameObject model = models[i] != null ? models[i] : (useFirstForEmpty ? fallback : null);
            if (model == null) continue;

            try
            {
                // Do the real work for one zombie type.
                ApplyToPrefab(targets[i], model, Types[i]);
                done++;
            }
            // If one type fails, log the error and carry on with the others.
            catch (System.Exception e)
            {
                Debug.LogError($"[ZombieModelSetup] {Types[i]} failed: {e}");
            }
        }

        // Write all changed assets to disk.
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // Warn that without a death clip zombies will not play a death animation.
        if (deathClip == null)
            Debug.LogWarning("[ZombieModelSetup] No death clip: with a controller, zombies stay standing when killed until they despawn. Assign a Death clip and apply again.");

        // Show a summary message box.
        EditorUtility.DisplayDialog("Zombie Models", done > 0
            ? $"Updated {done} zombie prefab(s). Press Play to see them.\n\nThe Console lists anything that was removed or fixed."
            : "Nothing was changed. Check that each type has a zombie prefab and a model.", "OK");
    }

    // Called by the Restore button: removes the model and shows the capsule again.
    private void Restore()
    {
        int done = 0;
        for (int i = 0; i < Types.Length; i++)
        {
            if (targets[i] == null) continue;

            string path = AssetDatabase.GetAssetPath(targets[i]);
            // Open the prefab file for editing (without placing it in a scene).
            GameObject contents = PrefabUtility.LoadPrefabContents(path);
            try
            {
                // Delete the model child.
                RemoveVisual(contents);
                // Show the grey capsule and face block again.
                SetPlaceholderVisible(contents, true);
                // Save the edited prefab back to the same file, so the spawner keeps pointing at it.
                PrefabUtility.SaveAsPrefabAsset(contents, path);
                done++;
            }
            finally
            {
                // Close the prefab editing session (always runs, even after an error).
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        AssetDatabase.SaveAssets();
        EditorUtility.DisplayDialog("Zombie Models", $"Restored {done} capsule zombie prefab(s).", "OK");
    }

    // Applies one 3D model to one zombie prefab. This is the core of the tool.
    private void ApplyToPrefab(GameObject targetAsset, GameObject modelAsset, string typeName)
    {
        // File path of the prefab.
        string path = AssetDatabase.GetAssetPath(targetAsset);
        // Open the prefab for editing.
        GameObject contents = PrefabUtility.LoadPrefabContents(path);

        try
        {
            // Remove any model from a previous run so applying twice never doubles up.
            RemoveVisual(contents);

            // Measure with the prefab root at the origin so bounds are in the root's own space.
            // Place the prefab root at the origin so measurements are simple.
            contents.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            // Make a copy of the 3D model.
            GameObject visual = Instantiate(modelAsset);
            // Break the copy's link to its original prefab so its parts can be edited freely.
            if (PrefabUtility.IsOutermostPrefabInstanceRoot(visual))
                PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

            // Name it so it can be found later.
            visual.name = VisualName;
            // Make the model a child of the zombie prefab.
            visual.transform.SetParent(contents.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            visual.transform.localScale = Vector3.one;
            // Make sure the model is switched on (some assets ship disabled, which looks like an invisible zombie).
            visual.SetActive(true);

            // Step 1: remove scripts, colliders and rigidbodies that came with the model.
            StripGameplayComponents(visual, typeName);
            // Step 2: repair pink or missing materials.
            if (fixMaterials) FixMaterials(visual, typeName);
            // Step 3: connect animations first, so the fit below can measure the model in its real animated pose.
            SetupAnimator(visual, typeName, modelAsset);
            // Step 4: scale the model and put its feet on the ground.
            FitToCapsule(contents.transform, visual.transform, typeName);

            // Skinned meshes whose bounds are off-screen are skipped by the camera: make sure they never vanish.
            // Stop the camera from hiding the zombie when its mesh bounds are off-screen.
            foreach (SkinnedMeshRenderer smr in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;

            // Hide the grey capsule now that the real model is in place.
            SetPlaceholderVisible(contents, false);
            // Save the finished prefab.
            PrefabUtility.SaveAsPrefabAsset(contents, path);
            Debug.Log($"[ZombieModelSetup] {typeName}: applied '{modelAsset.name}' to {path}");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }
    }

    // ------------------------------------------------------------------ steps

    // Deletes the model child from a prefab, if there is one.
    private static void RemoveVisual(GameObject contents)
    {
        // Look for the model child by name.
        Transform old = contents.transform.Find(VisualName);
        if (old != null) DestroyImmediate(old.gameObject);
    }

    // Hides (or shows) the grey capsule and the dark "face" block that the scene builder makes.
    // Shows or hides the builder's grey capsule and dark "face" block.
    private static void SetPlaceholderVisible(GameObject contents, bool visible)
    {
        // The capsule mesh on the prefab root.
        MeshRenderer capsule = contents.GetComponent<MeshRenderer>();
        if (capsule != null) capsule.enabled = visible;

        // The dark block that shows which way a capsule zombie is facing.
        Transform face = contents.transform.Find("Face");
        if (face != null) face.gameObject.SetActive(visible);
    }

    // Asset Store zombies often come with their own AI, colliders and rigidbodies. They would fight ZombieAI.
    // Removes parts of the Asset Store model that would fight the game's own zombie scripts.
    private static void StripGameplayComponents(GameObject visual, string typeName)
    {
        // Count what is about to be removed, for the Console message.
        int scripts = visual.GetComponentsInChildren<MonoBehaviour>(true).Length;
        int colliders = visual.GetComponentsInChildren<Collider>(true).Length;

        // Order matters: scripts first (they can require other components), then joints, colliders, rigidbodies.
        // Remove the model's own scripts (its AI would fight ZombieAI).
        DestroyAll<MonoBehaviour>(visual);
        // Remove ragdoll joints (they depend on rigidbodies).
        DestroyAll<Joint>(visual);
        // Remove colliders: the zombie prefab already has Body and Head colliders for shooting.
        DestroyAll<Collider>(visual);
        // Remove physics bodies (the NavMeshAgent moves the zombie instead).
        DestroyAll<Rigidbody>(visual);
        // Remove any second navigation agent.
        DestroyAll<NavMeshAgent>(visual);
        DestroyAll<NavMeshObstacle>(visual);
        // Remove extra audio listeners (the game needs exactly one).
        DestroyAll<AudioListener>(visual);
        // Remove any camera that came with the model.
        DestroyAll<Camera>(visual);

        // Tell the user what was removed.
        if (scripts + colliders > 0)
            Debug.Log($"[ZombieModelSetup] {typeName}: removed {scripts} script(s) and {colliders} collider(s) from the model (the zombie prefab already has its own).");
    }

    // Helper: deletes every component of type T on the object and its children.
    private static void DestroyAll<T>(GameObject root) where T : Component
    {
        foreach (T c in root.GetComponentsInChildren<T>(true))
            if (c != null) DestroyImmediate(c);
    }

    // Scales the model to the zombie's height and stands its feet at the bottom of the capsule.
    // (The capsule's pivot is its centre, 1 m above the ground, so the feet go at local y = -1.)
    // Scales the model to the zombie's height and positions it so its feet touch the ground.
    private void FitToCapsule(Transform root, Transform visual, string typeName)
    {
        // Put the model in the first frame of its idle (or walk) animation, so the height is measured
        // in the pose the player will actually see. A T-pose or a lying pose would give the wrong height.
        AnimationClip poseClip = idleClip != null ? idleClip : walkClip;
        if (poseClip != null)
            poseClip.SampleAnimation(visual.gameObject, 0f);

        // Whether any visible mesh was found.
        bool has = false;
        // The box that surrounds the whole model.
        Bounds bounds = new Bounds();

        // Grow the box to include every mesh in the model.
        foreach (Renderer r in visual.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) continue;

            // The box of this one mesh.
            Bounds b = r.bounds;

            // A skinned (animated) mesh keeps an old box, so bake its current pose to measure it properly.
            SkinnedMeshRenderer smr = r as SkinnedMeshRenderer;
            if (smr != null)
            {
                // Temporary mesh holding the current pose.
                Mesh baked = new Mesh();
                smr.BakeMesh(baked, true);
                // Corners of the baked mesh's box, moved into world space (position and rotation only; the scale is already baked in).
                Matrix4x4 toWorld = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                Bounds local = baked.bounds;
                b = new Bounds(toWorld.MultiplyPoint3x4(local.center), Vector3.zero);
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = local.center + Vector3.Scale(local.extents,
                        new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f));
                    b.Encapsulate(toWorld.MultiplyPoint3x4(corner));
                }
                // Free the temporary mesh.
                DestroyImmediate(baked);
            }

            if (!has) { bounds = b; has = true; }
            else bounds.Encapsulate(b);
        }

        // No meshes found: warn (this is a common cause of an "invisible zombie").
        if (!has || bounds.size.y < 0.01f)
        {
            Debug.LogWarning($"[ZombieModelSetup] {typeName}: the model has no visible meshes. Is it the right asset (a prefab or .fbx)?");
            return;
        }

        // Scale needed to reach the target height.
        float scale = height / bounds.size.y;
        // Apply the scale evenly in all directions.
        visual.localScale = Vector3.one * scale;
        // Centre the model sideways and move it down so its feet sit at the capsule's bottom (1 m below the pivot).
        // The "raise" slider adds a manual lift on top, for models that still sit too low or too high.
        visual.localPosition = new Vector3(-bounds.center.x * scale, -1f - bounds.min.y * scale + raise, -bounds.center.z * scale);
    }

    // Turns on "Loop Time" for an imported clip so it repeats instead of playing once and freezing.
    // Returns the clip again (re-imported), or the original if nothing needed changing.
    private static AnimationClip MakeLooping(AnimationClip clip)
    {
        // Nothing chosen, or it already loops.
        if (clip == null || clip.isLooping) return clip;

        // The .fbx file the clip lives in and its import settings.
        string path = AssetDatabase.GetAssetPath(clip);
        ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null) return clip;

        // The clip list from the import settings (or the defaults if none were customised).
        ModelImporterClipAnimation[] anims = importer.clipAnimations;
        if (anims == null || anims.Length == 0) anims = importer.defaultClipAnimations;

        // Switch on looping for the matching clip.
        bool changed = false;
        for (int i = 0; i < anims.Length; i++)
        {
            if (anims[i].name == clip.name && !anims[i].loopTime)
            {
                anims[i].loopTime = true;
                changed = true;
            }
        }
        if (!changed) return clip;

        // Save the new settings and re-import the file.
        importer.clipAnimations = anims;
        importer.SaveAndReimport();
        Debug.Log($"[ZombieModelSetup] Turned on Loop Time for clip '{clip.name}'.");

        // Re-import creates new clip objects, so fetch the fresh one.
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            if (o is AnimationClip c && c.name == clip.name && !c.name.StartsWith("__preview__")) return c;
        return clip;
    }

    // Connects the model's animations to the game.
    private void SetupAnimator(GameObject visual, string typeName, GameObject modelAsset)
    {
        // The model's Animator, if it has one.
        Animator animator = visual.GetComponentInChildren<Animator>(true);
        // Were any animation clips chosen?
        bool haveClips = idleClip != null || walkClip != null;

        // No clips: remove the model's own Animator, whose controller would not match the game's parameters.
        if (!haveClips)
        {
            // An Animator with the model's own controller would complain about missing 'Speed' / 'Attack' / 'Die'.
            if (animator != null) DestroyImmediate(animator);
            return;
        }

        // Add an Animator if the model had none.
        if (animator == null) animator = visual.AddComponent<Animator>();

        // Humanoid clips need the model's Avatar (its skeleton map). Without one the clips do nothing and the zombie stands still.
        if (animator.avatar == null)
        {
            // Look inside the model's own file for an Avatar.
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(modelAsset)))
                if (o is Avatar foundAvatar) { animator.avatar = foundAvatar; break; }
        }

        // Explain the most common reason clips do not play: a rig type mismatch between the model and the clips.
        bool modelHumanoid = animator.avatar != null && animator.avatar.isHuman;
        foreach (AnimationClip clip in new[] { idleClip, walkClip, attackClip, deathClip })
        {
            if (clip == null) continue;
            if (clip.isHumanMotion && !modelHumanoid)
                Debug.LogWarning($"[ZombieModelSetup] {typeName}: clip '{clip.name}' is Humanoid but the model is not. Select the model's .fbx > Rig tab > Animation Type: Humanoid > Apply, then run this tool again.");
            else if (!clip.isHumanMotion && modelHumanoid)
                Debug.LogWarning($"[ZombieModelSetup] {typeName}: clip '{clip.name}' is Generic but the model is Humanoid. Select the clip's .fbx > Rig tab > Animation Type: Humanoid > Apply, then run this tool again.");
        }
        // The NavMeshAgent moves the zombie; animations must not move it too.
        animator.applyRootMotion = false; // the NavMeshAgent moves the zombie, not the animation
        // Keep animating even when off-screen so zombies never freeze or vanish.
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        // Give it the controller made from the chosen clips.
        animator.runtimeAnimatorController = BuildController(typeName);
    }

    // ------------------------------------------------------------------ materials

    // Repairs materials that would show pink (wrong shader for the render pipeline) or not at all.
    private static void FixMaterials(GameObject visual, string typeName)
    {
        // True when the project uses URP (or another scriptable pipeline).
        bool srp = GraphicsSettings.currentRenderPipeline != null;
        // Remembers converted materials so each original is only converted once.
        var converted = new Dictionary<Material, Material>();
        // A plain grey material used when a slot has no material at all.
        Material fallback = null;
        // Counts repaired slots for the Console message.
        int fixedCount = 0;

        // Check every mesh in the model.
        foreach (Renderer r in visual.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) continue;

            Material[] mats = r.sharedMaterials;
            bool changed = false;

            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];

                // Missing material: use the grey fallback.
                if (m == null)
                {
                    // A missing material renders pink or not at all.
                    if (fallback == null) fallback = MakeFallbackMaterial(srp);
                    mats[i] = fallback;
                    changed = true;
                    fixedCount++;
                    continue;
                }

                // Material is fine: leave it alone.
                if (!NeedsConversion(m, srp)) continue;

                if (!converted.TryGetValue(m, out Material copy))
                {
                    // Make a converted copy (the original asset is never changed).
                    copy = ConvertMaterial(m, srp);
                    converted[m] = copy;
                }
                mats[i] = copy;
                changed = true;
                fixedCount++;
            }

            // Assign the repaired list back to the mesh.
            if (changed) r.sharedMaterials = mats;
        }

        if (fixedCount > 0)
            Debug.Log($"[ZombieModelSetup] {typeName}: fixed {fixedCount} material slot(s) for {(srp ? "URP" : "the Built-in pipeline")}.");
    }

    // Decides whether a material's shader is wrong for the current render pipeline.
    private static bool NeedsConversion(Material m, bool srp)
    {
        if (m.shader == null) return true;
        string n = m.shader.name;

        // The pink "error" shader means the material is broken.
        if (n == "Hidden/InternalErrorShader") return true;
        // URP cannot draw the old Built-in shaders; the Built-in pipeline cannot draw URP shaders.
        if (srp) return n == "Standard" || n.StartsWith("Standard ") || n.StartsWith("Legacy Shaders/") || n.StartsWith("Mobile/");
        return n.StartsWith("Universal Render Pipeline/");
    }

    // Builds a copy of a material using the right shader, keeping its colour and textures.
    private static Material ConvertMaterial(Material source, bool srp)
    {
        // URP/Lit for URP projects, Standard for Built-in.
        Shader shader = Shader.Find(srp ? "Universal Render Pipeline/Lit" : "Standard");
        if (shader == null) return source;

        // The new material.
        var copy = new Material(shader) { name = source.name + (srp ? "_URP" : "_Std") };

        // The colour texture of the original.
        Texture main = FirstTexture(source, "_MainTex", "_BaseMap", "_BaseColorMap");
        // The normal (bump) map of the original.
        Texture bump = FirstTexture(source, "_BumpMap", "_NormalMap");
        // The tint colour of the original.
        Color color = Color.white;
        if (source.HasProperty("_Color")) color = source.GetColor("_Color");
        else if (source.HasProperty("_BaseColor")) color = source.GetColor("_BaseColor");

        // URP and Built-in name the same settings differently (_BaseMap vs _MainTex), so copy them across accordingly.
        if (srp)
        {
            if (main != null) copy.SetTexture("_BaseMap", main);
            copy.SetColor("_BaseColor", color);
            if (bump != null)
            {
                copy.SetTexture("_BumpMap", bump);
                copy.EnableKeyword("_NORMALMAP");
            }
            copy.SetFloat("_Smoothness", source.HasProperty("_Glossiness") ? source.GetFloat("_Glossiness") : 0.2f);
            copy.SetFloat("_Metallic", source.HasProperty("_Metallic") ? source.GetFloat("_Metallic") : 0f);
        }
        else
        {
            if (main != null) copy.SetTexture("_MainTex", main);
            copy.SetColor("_Color", color);
            if (bump != null)
            {
                copy.SetTexture("_BumpMap", bump);
                copy.EnableKeyword("_NORMALMAP");
            }
            copy.SetFloat("_Glossiness", source.HasProperty("_Smoothness") ? source.GetFloat("_Smoothness") : 0.2f);
        }

        // Save the copy as an asset so the prefab can keep using it.
        return SaveMaterial(copy);
    }

    // Returns the first texture found under any of the given property names.
    private static Texture FirstTexture(Material m, params string[] names)
    {
        foreach (string n in names)
        {
            if (!m.HasProperty(n)) continue;
            Texture t = m.GetTexture(n);
            if (t != null) return t;
        }
        return null;
    }

    // Creates the plain grey material for missing slots.
    private static Material MakeFallbackMaterial(bool srp)
    {
        Shader shader = Shader.Find(srp ? "Universal Render Pipeline/Lit" : "Standard");
        var mat = new Material(shader) { name = "Zombie_Fallback" };
        Color grey = new Color(0.4f, 0.5f, 0.38f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", grey);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", grey);
        return SaveMaterial(mat);
    }

    // Saves a material in Assets/ZombieFPS/Materials/Converted with a unique name.
    private static Material SaveMaterial(Material mat)
    {
        string dir = Root + "/Materials/Converted";
        EnsureFolder(dir);
        string path = AssetDatabase.GenerateUniqueAssetPath($"{dir}/{mat.name}.mat");
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    // ------------------------------------------------------------------ animator controller

    // Builds a controller with exactly what ZombieAI expects: float "Speed", triggers "Attack" and "Die".
    // Builds the Animator Controller the game expects: float "Speed", triggers "Attack" and "Die".
    private AnimatorController BuildController(string typeName)
    {
        // Make sure the output folder exists.
        EnsureFolder(Root + "/Animation");
        string path = $"{Root}/Animation/Zombie_{typeName}.controller";
        // Replace an old controller from a previous run.
        if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) AssetDatabase.DeleteAsset(path);

        // Create the controller asset.
        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(path);
        // The parameters ZombieAI sets: Speed (how fast it moves) and the Attack / Die triggers.
        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
        controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);

        // The state machine is the diagram of animation states.
        AnimatorStateMachine machine = controller.layers[0].stateMachine;

        // Idle -> walk blend driven by the zombie's speed.
        // If only one of idle / walk was chosen, use it for both.
        AnimationClip idle = idleClip != null ? idleClip : walkClip;
        AnimationClip walk = walkClip != null ? walkClip : idleClip;

        // The default state: blends from idle to walking as the zombie speeds up.
        AnimatorState locomotion = machine.AddState("Locomotion");
        // A blend tree mixes clips based on a number (here the zombie's Speed).
        var tree = new BlendTree
        {
            name = "Locomotion",
            blendType = BlendTreeType.Simple1D,
            blendParameter = "Speed",
            useAutomaticThresholds = false,
        };
        // Idle plays at speed 0.
        tree.AddChild(idle, 0f);
        // Walking is fully blended in from a speed of 1.5.
        if (walk != idle) tree.AddChild(walk, 1.5f);
        // Store the blend tree inside the controller asset.
        AssetDatabase.AddObjectToAsset(tree, controller);
        // Make the state play the blend tree.
        locomotion.motion = tree;
        machine.defaultState = locomotion;

        // Attack state: plays when ZombieAI sets the "Attack" trigger, then returns to walking.
        if (attackClip != null)
        {
            AnimatorState attack = machine.AddState("Attack");
            attack.motion = attackClip;

            // From any state, jump to Attack when the trigger fires.
            AnimatorStateTransition into = machine.AddAnyStateTransition(attack);
            into.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            into.hasExitTime = false;
            into.duration = 0.1f;
            into.canTransitionToSelf = false;

            // When the attack clip is nearly finished, go back to walking.
            AnimatorStateTransition back = attack.AddTransition(locomotion);
            back.hasExitTime = true;
            back.exitTime = 0.9f;
            back.duration = 0.15f;
        }

        // Death state: plays when the "Die" trigger fires and never returns.
        if (deathClip != null)
        {
            AnimatorState die = machine.AddState("Die");
            die.motion = deathClip;

            AnimatorStateTransition into = machine.AddAnyStateTransition(die);
            into.AddCondition(AnimatorConditionMode.If, 0f, "Die");
            into.hasExitTime = false;
            into.duration = 0.1f;
            into.canTransitionToSelf = false;
        }

        // Mark the controller as changed so it gets saved.
        EditorUtility.SetDirty(controller);
        return controller;
    }

    // ------------------------------------------------------------------ helpers

    // Creates a folder (and its parents) if it does not exist yet.
    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}