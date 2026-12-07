// Lists and dictionaries.
using System.Collections.Generic;
// File and folder path helpers.
using System.IO;
// Shortcuts for searching lists (FirstOrDefault, Any, ToList).
using System.Linq;
// Editor-only tools: menus, dialogs, asset creation. This is why the script lives in an Editor folder.
using UnityEditor;
// Creating, saving and marking scenes.
using UnityEditor.SceneManagement;
// Core Unity types.
using UnityEngine;
// Navigation types (NavMesh, NavMeshAgent).
using UnityEngine.AI;

/// <summary>
/// One-click builder for the Zombie FPS test scene (Unity 6, Built-in render pipeline).
/// Put this file in Assets/Editor/ and use the menu:  Zombie FPS > Build Test Scene.
///
/// It creates (or overwrites) everything under Assets/ZombieFPS/ and a new scene:
/// materials, 3 WeaponData assets, effect + pickup + 3 zombie prefabs, a walled arena with cover,
/// the player with camera and weapons, all managers (including the Black Ops style ZombiesHUD),
/// a baked NavMesh, and it adds the scene to Build Settings.
/// Finishes by running the same checks as  Zombie FPS > Validate Current Scene.
/// </summary>
// An editor tool that builds the whole game scene with one menu click. It runs in the editor only, never in the finished game.
public static class ZombieFpsSceneBuilder
{
    // Folder where all generated assets are saved.
    private const string Root = "Assets/ZombieFPS";
    // Where the generated scene is saved.
    private const string ScenePath = Root + "/Scenes/ZombieFPS_Test.unity";
    // Where the baked walkable-area data is saved.
    private const string NavMeshAssetPath = Root + "/Scenes/ZombieFPS_Test_NavMesh.asset";
    // Prefix for Console messages so they are easy to spot.
    private const string LogTag = "[ZombieFPS Builder] ";

    // Full name of the NavMeshSurface class. It is looked up by name so this script still compiles if the AI Navigation package is missing.
    private const string NavSurfaceType = "Unity.AI.Navigation.NavMeshSurface, Unity.AI.Navigation";

    // ------------------------------------------------------------------ menu

    // Adds the menu item Zombie FPS > Build Test Scene.
    [MenuItem("Zombie FPS/Build Test Scene", false, 0)]
    // Runs when the menu item is clicked.
    public static void BuildTestScene()
    {
        // Refuse to build during Play mode or while scripts are compiling.
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
        {
            // Tell the user why.
            EditorUtility.DisplayDialog("Zombie FPS", "Stop Play mode and wait for compiling to finish, then try again.", "OK");
            // Cancel the build.
            return;
        }

        // The AI Navigation package is needed for zombie pathfinding. Stop if it is missing.
        if (!EnsureNavigationPackage()) return;

        // Ask for confirmation, because the build overwrites assets.
        if (!EditorUtility.DisplayDialog("Zombie FPS - Build Test Scene",
                "This creates a new scene and (re)creates assets in Assets/ZombieFPS/.\n\n" +
                "Existing materials, weapon data and prefabs in that folder will be overwritten with default values.\n\n" +
                "Continue?", "Build", "Cancel"))
            // The user clicked Cancel.
            return;

        // Offer to save the current scene first, so no work is lost.
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        // Run the build, catching any error.
        try
        {
            // Do the real work.
            BuildInternal();
        }
        // Something went wrong.
        catch (System.Exception e)
        {
            // Print the full error in the Console.
            Debug.LogError(LogTag + "Build failed: " + e);
            // Show a short error message.
            EditorUtility.DisplayDialog("Zombie FPS", "Build failed. See the Console for details.\n\n" + e.Message, "OK");
        }
        // Always runs, success or failure.
        finally
        {
            // Remove the progress bar.
            EditorUtility.ClearProgressBar();
        }
    }

    // Adds the menu item that adds rain to an existing scene.
    [MenuItem("Zombie FPS/Add Rain To Current Scene", false, 2)]
    // Runs when that menu item is clicked.
    public static void AddRainMenu()
    {
        // Not allowed during Play mode.
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            // Tell the user.
            EditorUtility.DisplayDialog("Zombie FPS", "Stop Play mode first.", "OK");
            return;
        }

        // Make sure the materials folder exists.
        EnsureFolder(Root + "/Materials");

        // The scene already has rain.
        if (Object.FindFirstObjectByType<RainController>() != null)
        {
            // Tell the user.
            EditorUtility.DisplayDialog("Zombie FPS", "This scene already has rain.", "OK");
            return;
        }

        // Create the rain object and its material.
        CreateRain(MakeRainMaterial());
        // Mark the scene as changed so Unity asks to save it.
        EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        // Save the new material to disk.
        AssetDatabase.SaveAssets();
        // Tell the user to save the scene.
        Debug.Log(LogTag + "Rain added. Save the scene (Ctrl+S).");
    }

    // Adds the menu item that checks the scene for setup mistakes.
    [MenuItem("Zombie FPS/Validate Current Scene", false, 1)]
    // Runs when that menu item is clicked.
    public static void ValidateMenu()
    {
        // Run all checks and show a result dialog.
        Validate(true);
    }

    // ------------------------------------------------------------------ main build

    // The main build. Creates materials, data, prefabs, the arena, the player and all managers, in order.
    private static void BuildInternal()
    {
        // Update the progress bar.
        Progress("Preparing folders and layer", 0.02f);
        // Create each output folder.
        foreach (string folder in new[] { "Scenes", "Materials", "Data", "Prefabs" })
            // Create it if missing.
            EnsureFolder(Root + "/" + folder);

        // Log which render pipeline (URP or Built-in) was found, which decides the shaders used.
        Debug.Log(LogTag + "Render pipeline detected: " +
                  (UsingScriptableRenderPipeline() ? "Scriptable (URP) - using Universal Render Pipeline/Lit" : "Built-in - using Standard"));

        // Create a "Player" layer, so weapons can ignore the player when shooting.
        int playerLayer = EnsureLayer("Player");
        // No free layer slot was found.
        if (playerLayer < 0)
            // Warn that shots might hit the player.
            Debug.LogWarning(LogTag + "Could not create a 'Player' layer (all 24 user layers are used). Shots may hit the player.");

        // Update the progress bar.
        Progress("Creating materials", 0.08f);
        // Floor colour.
        Material matFloor = MakeMat("Floor", new Color(0.18f, 0.19f, 0.18f), 0f, 0.05f);
        // Wall colour.
        Material matWall = MakeMat("Wall", new Color(0.12f, 0.12f, 0.13f), 0f, 0.05f);
        // Cover (crates and barriers) colour.
        Material matCover = MakeMat("Cover", new Color(0.30f, 0.26f, 0.20f), 0f, 0.1f);
        // Walker zombie colour (green).
        Material matWalker = MakeMat("Zombie_Walker", new Color(0.30f, 0.50f, 0.28f), 0f, 0.1f);
        // Runner zombie colour (yellow).
        Material matRunner = MakeMat("Zombie_Runner", new Color(0.62f, 0.60f, 0.20f), 0f, 0.1f);
        // Tank zombie colour (red).
        Material matTank = MakeMat("Zombie_Tank", new Color(0.45f, 0.18f, 0.18f), 0f, 0.1f);
        // Dark face patch so you can see which way a zombie looks.
        Material matFace = MakeMat("Zombie_Face", new Color(0.35f, 0.04f, 0.04f), 0f, 0.1f);
        // Health pickup: bright green and glowing.
        Material matHealth = MakeMat("Pickup_Health", new Color(0.15f, 0.95f, 0.30f), 1.6f, 0.4f);
        // Ammo pickup: bright yellow and glowing.
        Material matAmmo = MakeMat("Pickup_Ammo", new Color(1.00f, 0.80f, 0.15f), 1.6f, 0.4f);
        // Rain material.
        Material matRain = MakeRainMaterial();

        // Update the progress bar.
        Progress("Creating weapon data", 0.14f);
        // Pistol: accurate, slow, strong shots.
        WeaponData pistol = MakeWeaponData("Pistol", "Pistol", 25f, 100f, 1, 0.5f, 4f, false, 12, 48, 120, 1.4f, 1.5f, 0.4f);
        // Rifle: automatic and fast.
        WeaponData rifle = MakeWeaponData("Rifle", "Rifle", 18f, 150f, 1, 1.2f, 11f, true, 30, 90, 240, 2.0f, 0.9f, 0.5f);
        // Shotgun: 8 pellets, short range, big spread.
        WeaponData shotgun = MakeWeaponData("Shotgun", "Shotgun", 14f, 40f, 8, 5f, 1.1f, false, 6, 18, 40, 2.6f, 5f, 1.0f);

        // Update the progress bar.
        Progress("Creating prefabs", 0.22f);
        // Blood splash effect for zombie hits.
        GameObject bloodFx = MakeBurstEffect("FX_Blood", new Color(0.45f, 0.02f, 0.02f, 0.95f), 18, 2f, 5f, 0.06f, 0.14f, 0.8f, 1.2f);
        // Spark effect for hits on walls.
        GameObject sparkFx = MakeBurstEffect("FX_HitSpark", new Color(1f, 0.85f, 0.4f, 1f), 8, 2f, 6f, 0.03f, 0.07f, 0.35f, 1f);

        // Health pickup prefab (restores 25).
        GameObject healthPickup = MakePickupPrefab("Pickup_Health", PickupType.Health, 25f, matHealth);
        // Ammo pickup prefab (adds 25%).
        GameObject ammoPickup = MakePickupPrefab("Pickup_Ammo", PickupType.Ammo, 25f, matAmmo);

        // Walker: average health, slow.
        GameObject walker = MakeZombiePrefab("Zombie_Walker", matWalker, matFace, 100f, 1.6f, 3.4f, 7f, 1.3f);
        // Runner: low health, fast.
        GameObject runner = MakeZombiePrefab("Zombie_Runner", matRunner, matFace, 50f, 3.8f, 5.2f, 5.5f, 1.0f);
        // Tank: very high health, slow, hits hard.
        GameObject tank = MakeZombiePrefab("Zombie_Tank", matTank, matFace, 400f, 1.0f, 1.5f, 17f, 2.0f);

        // Write everything created so far to disk.
        AssetDatabase.SaveAssets();

        // Update the progress bar.
        Progress("Creating the scene", 0.36f);
        // Create a fresh empty scene.
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        // Replace the default camera with our player camera; keep the directional light as the moon.
        // Remove the default camera, because the player gets its own.
        foreach (Camera defaultCamera in Object.FindObjectsByType<Camera>())
            // Delete it.
            Object.DestroyImmediate(defaultCamera.gameObject);
        // Find the default directional light and use it as the moon.
        Light moon = Object.FindObjectsByType<Light>().FirstOrDefault(l => l.type == LightType.Directional);
        // If it exists.
        if (moon != null)
        {
            // Rename it.
            moon.name = "Moon";
            // Angle the moonlight.
            moon.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            // Give it soft shadows.
            moon.shadows = LightShadows.Soft;
        }

        // Update the progress bar.
        Progress("Building the arena", 0.46f);
        // Parent object that holds the arena pieces.
        Transform level = new GameObject("Level").transform;
        // The floor (62 x 62 metres).
        MakeBox("Floor", new Vector3(0f, -0.5f, 0f), new Vector3(62f, 1f, 62f), matFloor, level);
        // North wall.
        MakeBox("Wall_N", new Vector3(0f, 2.5f, 30.5f), new Vector3(62f, 5f, 1f), matWall, level);
        // South wall.
        MakeBox("Wall_S", new Vector3(0f, 2.5f, -30.5f), new Vector3(62f, 5f, 1f), matWall, level);
        // East wall.
        MakeBox("Wall_E", new Vector3(30.5f, 2.5f, 0f), new Vector3(1f, 5f, 62f), matWall, level);
        // West wall.
        MakeBox("Wall_W", new Vector3(-30.5f, 2.5f, 0f), new Vector3(1f, 5f, 62f), matWall, level);

        // List of crates and barriers (position and size) for the player and zombies to move around.
        var cover = new (Vector3 pos, Vector3 size)[]
        {
            (new Vector3(8f, 1f, 6f),     new Vector3(4f, 2f, 1f)),
            (new Vector3(-9f, 1f, 7f),    new Vector3(1f, 2f, 5f)),
            (new Vector3(12f, 1.5f, -5f), new Vector3(2f, 3f, 2f)),
            (new Vector3(-12f, 1f, -8f),  new Vector3(5f, 2f, 1f)),
            (new Vector3(4f, 0.75f, -12f),new Vector3(3f, 1.5f, 3f)),
            (new Vector3(-5f, 1f, 12f),   new Vector3(3f, 2f, 1f)),
            (new Vector3(16f, 1f, 12f),   new Vector3(1f, 2f, 6f)),
            (new Vector3(-17f, 1.5f, 2f), new Vector3(2f, 3f, 2f)),
            (new Vector3(0f, 1f, 18f),    new Vector3(8f, 2f, 1f)),
            (new Vector3(-18f, 1f, -16f), new Vector3(4f, 2f, 4f)),
            (new Vector3(20f, 1f, -14f),  new Vector3(1f, 2f, 5f)),
            (new Vector3(-3f, 0.5f, -6f), new Vector3(2f, 1f, 2f)),
        };
        // Create each cover piece.
        for (int i = 0; i < cover.Length; i++)
            // Build one cover block.
            MakeBox("Cover_" + (i + 1), cover[i].pos, cover[i].size, matCover, level);

        // Update the progress bar.
        Progress("Placing spawn points", 0.54f);
        // Parent for the spawn points.
        Transform spawnRoot = new GameObject("SpawnPoints").transform;
        // Eight spots around the edge of the arena where zombies appear.
        Vector3[] spawnPositions =
        {
            new Vector3(0f, 0f, 26f),  new Vector3(0f, 0f, -26f),
            new Vector3(26f, 0f, 0f),  new Vector3(-26f, 0f, 0f),
            new Vector3(21f, 0f, 21f), new Vector3(-21f, 0f, 21f),
            new Vector3(21f, 0f, -21f), new Vector3(-21f, 0f, -21f),
        };
        // List that will hold the spawn point objects.
        var spawnPoints = new List<Transform>();
        // Create each spawn point.
        for (int i = 0; i < spawnPositions.Length; i++)
        {
            // An empty marker object.
            var sp = new GameObject("Spawn_" + (i + 1)).transform;
            // Tidy it under the parent.
            sp.SetParent(spawnRoot, false);
            // Move it into place.
            sp.position = spawnPositions[i];
            // Add it to the list.
            spawnPoints.Add(sp);
        }

        // Update the progress bar.
        Progress("Baking the NavMesh", 0.62f);
        // Calculate where zombies can walk. This must happen after the arena exists.
        BakeNavMesh();

        // Update the progress bar.
        Progress("Building the player", 0.74f);
        // Create the player with camera, weapons and effects. Weapons unlock on waves 1, 3 and 5.
        BuildPlayer(playerLayer, new[] { pistol, rifle, shotgun }, new[] { 1, 3, 5 }, bloodFx, sparkFx);

        // Update the progress bar.
        Progress("Creating managers", 0.86f);
        // Get the player just created.
        GameObject playerObject = GameObject.FindGameObjectWithTag("Player");

        // The game manager: game over, win, restart, pause.
        new GameObject("GameManager").AddComponent<GameManager>();

        // Old HUD stays (other scripts may call it); ZombiesHUD draws the Black Ops style HUD and disables the old one at runtime.
        // Object for the on-screen display.
        var hudObject = new GameObject("HUD");
        // The older HUD (kept because other scripts may use it).
        hudObject.AddComponent<HUD>();
        // The newer Black Ops style HUD.
        hudObject.AddComponent<ZombiesHUD>();

        // Night fog, moonlight and lightning.
        new GameObject("Atmosphere").AddComponent<AtmosphereController>();
        // Add the rain.
        CreateRain(matRain);

        // Decides what zombies drop.
        var dropper = new GameObject("PickupDropper").AddComponent<PickupDropper>();
        // Give it the health pickup.
        SetRef(dropper, "healthPickupPrefab", healthPickup);
        // Give it the ammo pickup.
        SetRef(dropper, "ammoPickupPrefab", ammoPickup);

        // The wave spawner.
        var spawner = new GameObject("WaveSpawner").AddComponent<WaveSpawner>();
        // Fill in its settings: runners from wave 3, tanks from wave 6.
        ConfigureSpawner(spawner, playerObject != null ? playerObject.transform : null, spawnPoints,
            // The three zombie prefabs.
            new[] { walker, runner, tank },
            // Their names.
            new[] { "Walker", "Runner", "Tank" },
            // How common each is.
            new[] { 1f, 0.5f, 0.25f },
            // The first wave each one appears in.
            new[] { 1, 3, 6 });

        // Title screen "YOU OR HUMANITY" with background music from Assets/ZombieFPS/Audio/.
        // The title screen object.
        var menuObject = new GameObject("MainMenu");
        // Speaker for menu music.
        var menuAudio = menuObject.AddComponent<AudioSource>();
        // The menu script starts the music itself.
        menuAudio.playOnAwake = false;
        // Repeat the music.
        menuAudio.loop = true;
        // 2D sound.
        menuAudio.spatialBlend = 0f;
        // The menu script.
        var mainMenu = menuObject.AddComponent<MainMenu>();
        // Look for a music file.
        AudioClip menuMusic = FindMenuMusic();
        // Assign it if found.
        if (menuMusic != null) SetRef(mainMenu, "music", menuMusic);
        // Otherwise warn that the menu will be silent.
        else Debug.LogWarning(LogTag + $"No music found in {Root}/Audio/. Put an audio file there (e.g. MenuMusic.mp3) and rebuild, or drag one into MainMenu > Music.");

        // Update the progress bar.
        Progress("Saving", 0.94f);
        // Mark the scene as changed.
        EditorSceneManager.MarkSceneDirty(scene);
        // Save the scene file.
        EditorSceneManager.SaveScene(scene, ScenePath);
        // Add the scene to the build list so it can be loaded and restarted.
        AddToBuildSettings(ScenePath);
        // Write the assets to disk.
        AssetDatabase.SaveAssets();
        // Make Unity notice the new files.
        AssetDatabase.Refresh();

        // If the player was created.
        if (playerObject != null)
        {
            // Select the player in the Hierarchy.
            Selection.activeGameObject = playerObject;
            // Highlight it.
            EditorGUIUtility.PingObject(playerObject);
        }

        // Update the progress bar.
        Progress("Validating", 0.98f);
        // Hide the progress bar.
        EditorUtility.ClearProgressBar();
        // Run the final checks and show the result.
        Validate(true);
    }

    // ------------------------------------------------------------------ player

    // Builds the player: body, camera, flashlight, muzzle light, all weapons and the weapon switcher.
    private static void BuildPlayer(int playerLayer, WeaponData[] weaponData, int[] unlockWaves,
                                    GameObject bloodFx, GameObject sparkFx)
    {
        // Create the player object.
        var player = new GameObject("Player");
        // Tag it so zombies and other scripts can find it.
        player.tag = "Player";
        // Put it on the Player layer so shots ignore it.
        if (playerLayer >= 0) player.layer = playerLayer;
        // Start in the middle of the arena.
        player.transform.position = new Vector3(0f, 0.1f, 0f);

        // The capsule that handles walking and collisions.
        var controller = player.AddComponent<CharacterController>();
        // Player height.
        controller.height = 1.8f;
        // Player width.
        controller.radius = 0.4f;
        // Centre of the capsule.
        controller.center = new Vector3(0f, 0.9f, 0f);

        // 150 health (zombie hits were also reduced by about a third) so players can reach the final wave.
        // The player's health.
        var playerHealth = player.AddComponent<Health>();
        // Set it to 150.
        SetFloat(playerHealth, "maxHealth", 150f);
        // Movement and mouse look.
        var fpc = player.AddComponent<FirstPersonController>();

        // The player's eyes.
        var camObject = new GameObject("Main Camera");
        // Tag it as the main camera.
        camObject.tag = "MainCamera";
        // Attach it to the player.
        camObject.transform.SetParent(player.transform, false);
        // Place it at eye height.
        camObject.transform.localPosition = new Vector3(0f, 1.6f, 0f);
        // The camera component.
        var cam = camObject.AddComponent<Camera>();
        // Field of view.
        cam.fieldOfView = 75f;
        // Closest distance the camera can see.
        cam.nearClipPlane = 0.05f;
        // Farthest distance the camera can see.
        cam.farClipPlane = 200f;
        // The "ears": the point sounds are heard from.
        camObject.AddComponent<AudioListener>();
        // Tell the controller which object is the camera.
        SetRef(fpc, "cameraPivot", camObject.transform);

        // Camera shake on hits and shots.
        camObject.AddComponent<CameraShake>();
        // Falling camera when the player dies.
        camObject.AddComponent<DeathCamera>();
        // The flashlight.
        camObject.AddComponent<Flashlight>();

        // Muzzle light shared by all weapons (the Weapon script switches it on for a moment per shot).
        // A light that flashes when firing, shared by all guns.
        var muzzleObject = new GameObject("MuzzleLight");
        // Attach it to the camera.
        muzzleObject.transform.SetParent(camObject.transform, false);
        // Place it near the gun barrel.
        muzzleObject.transform.localPosition = new Vector3(0.15f, -0.1f, 0.6f);
        // The light component.
        var muzzle = muzzleObject.AddComponent<Light>();
        // A light that shines in all directions.
        muzzle.type = LightType.Point;
        // Orange fire colour.
        muzzle.color = new Color(1f, 0.7f, 0.3f);
        // Brightness.
        muzzle.intensity = 2.5f;
        // How far it reaches.
        muzzle.range = 6f;
        // No shadows (cheaper).
        muzzle.shadows = LightShadows.None;
        // Off until a shot is fired.
        muzzle.enabled = false;

        // Layers shots can hit: everything except the Player layer.
        int hitMask = playerLayer >= 0 ? ~(1 << playerLayer) : ~0;
        // The three weapons.
        string[] names = { "Pistol", "Rifle", "Shotgun" };
        // Array to hold the weapon scripts.
        var weapons = new Weapon[names.Length];

        // Build each weapon.
        for (int i = 0; i < names.Length; i++)
        {
            // An object for this weapon.
            var weaponObject = new GameObject(names[i]);
            // Attach it to the camera.
            weaponObject.transform.SetParent(camObject.transform, false);

            // The weapon script.
            var weapon = weaponObject.AddComponent<Weapon>();
            // Give it its data file.
            SetRef(weapon, "data", weaponData[i]);
            // Shots start at the camera.
            SetRef(weapon, "aimOrigin", camObject.transform);
            // Set which layers it can hit.
            SetMask(weapon, "hitMask", hitMask);
            // Link the player for recoil.
            SetRef(weapon, "player", fpc);
            // Link the muzzle light.
            SetRef(weapon, "muzzleLight", muzzle);
            // Spark effect for walls.
            SetRef(weapon, "hitEffectPrefab", sparkFx);
            // Blood effect for zombies.
            SetRef(weapon, "bloodEffectPrefab", bloodFx);

            // Audio: without an AudioSource the fire / empty / reload clips cannot play.
            // A speaker so the gun sounds can play.
            var audio = weaponObject.AddComponent<AudioSource>();
            // Silent until fired.
            audio.playOnAwake = false;
            // 2D sound.
            audio.spatialBlend = 0f; // 2D: the player's own gun
            // Link the speaker.
            SetRef(weapon, "audioSource", audio);

            // 3D model: Assets/ZombieFPS/Models/<Pistol|Rifle|Shotgun>.prefab (optional).
            // Add the 3D gun model if one exists.
            AttachWeaponModel(weaponObject, names[i], playerLayer);

            // Remember this weapon for the switcher.
            weapons[i] = weapon;
        }

        // The script that swaps weapons.
        var switcher = camObject.AddComponent<WeaponSwitcher>();
        // Right mouse button zoom.
        camObject.AddComponent<WeaponZoom>(); // hold right mouse to aim down sights
        // Lets us edit the switcher's private fields from this editor script.
        var so = new SerializedObject(switcher);
        // The switcher's list of weapon slots.
        SerializedProperty slots = Prop(so, "slots");
        // If the list exists.
        if (slots != null)
        {
            // Make room for each weapon.
            slots.arraySize = weapons.Length;
            // Fill each slot.
            for (int i = 0; i < weapons.Length; i++)
            {
                // Get this slot.
                SerializedProperty slot = slots.GetArrayElementAtIndex(i);
                // Put the weapon in the slot.
                slot.FindPropertyRelative("weapon").objectReferenceValue = weapons[i];
                // Set the wave that unlocks it.
                slot.FindPropertyRelative("unlockWave").intValue = unlockWaves[i];
            }
            // Apply the changes.
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    /// <summary>Picks the menu music from Assets/ZombieFPS/Audio/ - a clip with "menu" in its name, otherwise the first clip.</summary>
    // Looks in the Audio folder for menu music. Prefers a file with "menu" in its name, otherwise uses the first sound found.
    private static AudioClip FindMenuMusic()
    {
        // The folder to search.
        string folder = Root + "/Audio";
        // Create it if missing.
        EnsureFolder(folder);

        // The first clip found (the fallback).
        AudioClip first = null;
        // Look at every audio file in the folder.
        foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { folder }))
        {
            // Load it.
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid));
            // Skip anything that failed to load.
            if (clip == null) continue;
            // A file named "menu" wins at once.
            if (clip.name.ToLowerInvariant().Contains("menu")) return clip;
            // Otherwise remember the first one.
            if (first == null) first = clip;
        }
        // Use the fallback.
        return first;
    }

    // Adds a 3D gun model to a weapon if a prefab exists. Optional.
    private static void AttachWeaponModel(GameObject weaponObject, string weaponName, int playerLayer)
    {
        // Look for the model prefab.
        var modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Models/{weaponName}.prefab");
        // None found.
        if (modelPrefab == null)
        {
            // Warn that the gun will be invisible.
            Debug.LogWarning(LogTag + $"No model at {Root}/Models/{weaponName}.prefab - {weaponName} will be invisible.");
            // Nothing to attach.
            return;
        }

        // Create a copy of the model in the scene.
        var model = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab);
        // Attach it to the weapon.
        model.transform.SetParent(weaponObject.transform, false);
        // Place it at the hip position (lower right, in front).
        model.transform.localPosition = new Vector3(0.25f, -0.25f, 0.5f); // hip position: right, down, forward
        // No rotation.
        model.transform.localRotation = Quaternion.identity;

        // The gun must not block its own shots.
        // Remove colliders so the gun does not block its own shots.
        foreach (var c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        // If the Player layer exists.
        if (playerLayer >= 0)
            // Put the whole model on the Player layer so shots ignore it.
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = playerLayer;
    }

    // ------------------------------------------------------------------ spawner

    // Fills in the wave spawner's settings from code.
    private static void ConfigureSpawner(WaveSpawner spawner, Transform player, List<Transform> points,
                                         GameObject[] prefabs, string[] names, float[] weights, int[] firstWaves)
    {
        // Lets us edit private fields.
        var so = new SerializedObject(spawner);

        // The list of zombie kinds.
        SerializedProperty types = Prop(so, "zombieTypes");
        // If it exists.
        if (types != null)
        {
            // Make room for each kind.
            types.arraySize = prefabs.Length;
            // Fill each entry.
            for (int i = 0; i < prefabs.Length; i++)
            {
                // Get this entry.
                SerializedProperty t = types.GetArrayElementAtIndex(i);
                // Its name.
                t.FindPropertyRelative("name").stringValue = names[i];
                // Its prefab.
                t.FindPropertyRelative("prefab").objectReferenceValue = prefabs[i];
                // How common it is.
                t.FindPropertyRelative("weight").floatValue = weights[i];
                // The first wave it appears in.
                t.FindPropertyRelative("firstWave").intValue = firstWaves[i];
            }
        }

        // The list of spawn points.
        SerializedProperty pts = Prop(so, "spawnPoints");
        // If it exists.
        if (pts != null)
        {
            // Make room.
            pts.arraySize = points.Count;
            // Fill each entry.
            for (int i = 0; i < points.Count; i++)
                // Store the spawn point.
                pts.GetArrayElementAtIndex(i).objectReferenceValue = points[i];
        }

        // The player reference.
        SerializedProperty playerProp = Prop(so, "player");
        // Assign the player.
        if (playerProp != null) playerProp.objectReferenceValue = player;

        // The debug text setting.
        SerializedProperty overlay = Prop(so, "showDebugOverlay");
        // Turn the debug text off, because the HUD replaces it.
        if (overlay != null) overlay.boolValue = false; // the HUD replaces it

        // Apply the changes.
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ------------------------------------------------------------------ prefabs

    // Builds one zombie prefab (a placeholder capsule zombie) and saves it as an asset.
    private static GameObject MakeZombiePrefab(string name, Material body, Material face, float hp,
                                               float minSpeed, float maxSpeed, float damage, float cooldown)
    {
        // Start from a Unity capsule shape.
        var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        // Give it the zombie's name.
        go.name = name;
        // Apply the body colour.
        go.GetComponent<MeshRenderer>().sharedMaterial = body;

        // The head hit zone only works if the head collider is hit BEFORE the body collider.
        // So the body gets one capsule covering the lower part, and the head a separate sphere on top (no overlap).
        // Remove the default collider, because the head and body get separate ones.
        Object.DestroyImmediate(go.GetComponent<CapsuleCollider>());

        // Child object for the body collider.
        var bodyObject = new GameObject("Body");
        // Attach it.
        bodyObject.transform.SetParent(go.transform, false);
        // The body collider.
        var bodyCollider = bodyObject.AddComponent<CapsuleCollider>();
        // Body width.
        bodyCollider.radius = 0.5f;
        // Body height.
        bodyCollider.height = 1.4f;
        // Position of the body collider.
        bodyCollider.center = new Vector3(0f, -0.3f, 0f); // spans y -1.0 to 0.4

        // Child object for the head.
        var headObject = new GameObject("Head");
        // Attach it.
        headObject.transform.SetParent(go.transform, false);
        // Put it on top of the body.
        headObject.transform.localPosition = new Vector3(0f, 0.7f, 0f); // sphere spans y 0.4 to 1.0
        // The head collider.
        var headCollider = headObject.AddComponent<SphereCollider>();
        // Head size.
        headCollider.radius = 0.3f;
        // Mark it as the headshot zone (extra damage).
        headObject.AddComponent<HitZone>();

        // A dark "face" block so you can see which way the zombie is looking.
        // A small block to show where the zombie faces.
        var faceObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
        // Name it.
        faceObject.name = "Face";
        // Remove its collider, because it should not block shots.
        Object.DestroyImmediate(faceObject.GetComponent<BoxCollider>());
        // Attach it.
        faceObject.transform.SetParent(go.transform, false);
        // Place it at the front of the head.
        faceObject.transform.localPosition = new Vector3(0f, 0.55f, 0.42f);
        // Make it a flat patch.
        faceObject.transform.localScale = new Vector3(0.45f, 0.18f, 0.2f);
        // Give it the dark face colour.
        faceObject.GetComponent<MeshRenderer>().sharedMaterial = face;

        // The pathfinding and movement component.
        var agent = go.AddComponent<NavMeshAgent>();
        // Agent height.
        agent.height = 2f;
        // Agent width.
        agent.radius = 0.5f;
        // The capsule's centre is 1 metre above its feet, so lift the agent's base to match.
        agent.baseOffset = 1f; // the capsule's pivot is its centre, 1m above the feet
        // How fast it speeds up.
        agent.acceleration = 14f;
        // How fast it turns.
        agent.angularSpeed = 300f;

        // The zombie's health.
        var health = go.AddComponent<Health>();
        // Set its health.
        SetFloat(health, "maxHealth", hp);

        // The zombie's brain.
        var ai = go.AddComponent<ZombieAI>();
        // Slowest speed.
        SetFloat(ai, "minSpeed", minSpeed);
        // Fastest speed.
        SetFloat(ai, "maxSpeed", maxSpeed);
        // Damage per hit.
        SetFloat(ai, "attackDamage", damage);
        // Time between hits.
        SetFloat(ai, "attackCooldown", cooldown);

        // Flash red when hit.
        go.AddComponent<HitFlash>();

        // Where to save the prefab.
        string path = $"{Root}/Prefabs/{name}.prefab";
        // Save it as a reusable prefab.
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        // Remove the temporary object from the scene.
        Object.DestroyImmediate(go);
        // Return the saved prefab.
        return prefab;
    }

    // Builds a health or ammo pickup prefab.
    private static GameObject MakePickupPrefab(string name, PickupType type, float amount, Material material)
    {
        // A glowing ball.
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        // Name it.
        go.name = name;
        // Make it small.
        go.transform.localScale = Vector3.one * 0.4f;
        // Apply the glowing material.
        go.GetComponent<MeshRenderer>().sharedMaterial = material;

        // Its collider.
        var col = go.GetComponent<SphereCollider>();
        // A trigger detects the player without blocking them.
        col.isTrigger = true;
        // Pickup range (2 x the 0.4 scale = 0.8 metres).
        col.radius = 2f; // x scale 0.4 = 0.8m pickup range

        // The pickup script.
        var pickup = go.AddComponent<Pickup>();
        // Health or ammo.
        SetEnum(pickup, "type", (int)type);
        // How much it gives.
        SetFloat(pickup, "amount", amount);
        // It disappears after 25 seconds.
        SetFloat(pickup, "lifetime", 25f);

        // Where to save it.
        string path = $"{Root}/Prefabs/{name}.prefab";
        // Save it as a prefab.
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        // Remove the temporary object.
        Object.DestroyImmediate(go);
        // Return the prefab.
        return prefab;
    }

    // Builds a short particle burst (blood or sparks) and saves it as a prefab.
    private static GameObject MakeBurstEffect(string name, Color color, int count, float speedMin, float speedMax,
                                              float sizeMin, float sizeMax, float life, float gravity)
    {
        // Empty object for the effect.
        var go = new GameObject(name);
        // Add a particle system.
        var ps = go.AddComponent<ParticleSystem>();

        // The main settings.
        var main = ps.main;
        // Plays for half a second.
        main.duration = 0.5f;
        // Plays once.
        main.loop = false;
        // Starts as soon as it appears.
        main.playOnAwake = true;
        // How long each particle lives.
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
        // How fast particles fly out.
        main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
        // How big each particle is.
        main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
        // Particle colour.
        main.startColor = color;
        // How strongly particles fall.
        main.gravityModifier = gravity;
        // Particles stay in the world instead of following the object.
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        // The emission settings.
        var emission = ps.emission;
        // No continuous stream.
        emission.rateOverTime = 0f;
        // Release all particles at once.
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

        // The shape settings.
        var shape = ps.shape;
        // Particles fly out along the forward direction, which the weapon aims along the surface normal.
        shape.shapeType = ParticleSystemShapeType.Cone; // emits along +Z, which Weapon aims along the surface normal
        // Width of the spray.
        shape.angle = 30f;
        // Small origin point.
        shape.radius = 0.02f;

        // The renderer that draws the particles.
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        // Use a material that works in the current render pipeline.
        renderer.sharedMaterial = GetParticleMaterial();

        // Where to save it.
        string path = $"{Root}/Prefabs/{name}.prefab";
        // Save it as a prefab.
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
        // Remove the temporary object.
        Object.DestroyImmediate(go);
        // Return the prefab.
        return prefab;
    }

    // ------------------------------------------------------------------ assets

    // Creates (or updates) a weapon data asset with the given numbers.
    private static WeaponData MakeWeaponData(string fileName, string weaponName, float damage, float range, int pellets,
        float spread, float fireRate, bool automatic, int magazine, int startReserve, int maxReserve,
        float reload, float recoilPitch, float recoilYaw)
    {
        // Where the asset is saved.
        string path = $"{Root}/Data/{fileName}.asset";
        // Check whether it already exists.
        var data = AssetDatabase.LoadAssetAtPath<WeaponData>(path);
        // It does not exist yet.
        if (data == null)
        {
            // Create a new one.
            data = ScriptableObject.CreateInstance<WeaponData>();
            // Save it to disk.
            AssetDatabase.CreateAsset(data, path);
        }

        // Name.
        data.weaponName = weaponName;
        // Damage per pellet.
        data.damage = damage;
        // Range.
        data.range = range;
        // Pellets per shot.
        data.pellets = pellets;
        // Accuracy spread.
        data.spread = spread;
        // Shots per second.
        data.fireRate = fireRate;
        // Hold to fire.
        data.automatic = automatic;
        // Magazine size.
        data.magazineSize = magazine;
        // Starting spare ammo.
        data.startingReserve = startReserve;
        // Maximum spare ammo.
        data.maxReserve = maxReserve;
        // Reload time.
        data.reloadTime = reload;
        // Upward kick.
        data.recoilPitch = recoilPitch;
        // Sideways kick.
        data.recoilYaw = recoilYaw;

        // Mark it as changed so it is saved.
        EditorUtility.SetDirty(data);
        // Return the data.
        return data;
    }

    // Creates (or updates) a coloured material.
    private static Material MakeMat(string name, Color color, float emission, float smoothness)
    {
        // Where it is saved.
        string path = $"{Root}/Materials/{name}.mat";

        // Pick the right shader for the render pipeline.
        Shader shader = FindLitShader();

        // Check whether it exists.
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        // It does not exist.
        if (mat == null)
        {
            // Create it.
            mat = new Material(shader);
            // Save it.
            AssetDatabase.CreateAsset(mat, path);
        }
        // It exists but uses the wrong shader.
        else if (mat.shader != shader)
        {
            // Fix it. This repairs pink materials.
            mat.shader = shader; // re-running after a pipeline mismatch repairs old pink materials
        }

        // Set the colour (Built-in name).
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        // Set the colour (URP name).
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        // Set the shininess (Built-in name).
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        // Set the shininess (URP name).
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);

        // The material should glow.
        if (emission > 0f)
        {
            // Turn on glowing.
            mat.EnableKeyword("_EMISSION");
            // Set the glow colour and strength.
            mat.SetColor("_EmissionColor", color * emission);
            // It glows visually but does not light other objects.
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }

        // Mark it as changed.
        EditorUtility.SetDirty(mat);
        // Return the material.
        return mat;
    }

    // Creates the rain material.
    private static Material MakeRainMaterial()
    {
        // Sprites/Default is an alpha-blended unlit shader that works in every render pipeline.
        // Where it is saved.
        string path = $"{Root}/Materials/FX_Rain.mat";
        // Check whether it exists.
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        // Not yet created.
        if (mat == null)
        {
            // Create it.
            mat = new Material(Shader.Find("Sprites/Default"));
            // Save it.
            AssetDatabase.CreateAsset(mat, path);
        }
        // Mark it as changed.
        EditorUtility.SetDirty(mat);
        // Return the material.
        return mat;
    }

    // Adds the rain object to the scene.
    private static void CreateRain(Material rainMaterial)
    {
        // Create the object with the rain script.
        var rain = new GameObject("Rain").AddComponent<RainController>();
        // Give it the rain material.
        SetRef(rain, "rainMaterial", rainMaterial);
    }

    // True if the project uses URP (or another scriptable pipeline).
    private static bool UsingScriptableRenderPipeline()
    {
        // A pipeline asset is assigned, so it is URP.
        return UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
    }

    // Chooses the correct lit shader for the project.
    private static Shader FindLitShader()
    {
        // URP (and any other SRP) cannot render the old Standard shader: it shows up magenta.
        // URP cannot draw the old Standard shader (it looks pink), so check the right one first.
        string[] order = UsingScriptableRenderPipeline()
            ? new[] { "Universal Render Pipeline/Lit", "Standard" }
            : new[] { "Standard", "Universal Render Pipeline/Lit" };

        // Try each name in order.
        foreach (string shaderName in order)
        {
            // Look it up.
            Shader shader = Shader.Find(shaderName);
            // Use the first one found.
            if (shader != null) return shader;
        }
        // Nothing found: stop with a clear error.
        throw new System.Exception("Could not find a Lit shader (Standard or Universal Render Pipeline/Lit).");
    }

    // Gets a particle material that works in the current pipeline.
    private static Material GetParticleMaterial()
    {
        // URP or Built-in?
        bool srp = UsingScriptableRenderPipeline();

        // Built-in pipeline.
        if (!srp)
        {
            // Use Unity's default particle material.
            Material builtin = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Particle.mat");
            // Use it.
            if (builtin != null) return builtin;
        }

        // Pick a particle shader, falling back to a basic one.
        Shader shader = srp ? Shader.Find("Universal Render Pipeline/Particles/Unlit") : null;
        // Fallback shader that works everywhere.
        if (shader == null) shader = Shader.Find("Sprites/Default");

        // Where the material is saved.
        string path = $"{Root}/Materials/FX_Particle.mat";
        // Check whether it exists.
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        // Not yet created.
        if (mat == null)
        {
            // Create it.
            mat = new Material(shader);
            // Save it.
            AssetDatabase.CreateAsset(mat, path);
        }
        // Wrong shader.
        else if (mat.shader != shader)
        {
            // Fix it.
            mat.shader = shader;
        }

        // Make the colour white so the particle colour shows properly.
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        // Mark it as changed.
        EditorUtility.SetDirty(mat);
        // Return the material.
        return mat;
    }

    // Creates a solid box (floor, wall or cover).
    private static GameObject MakeBox(string name, Vector3 position, Vector3 size, Material material, Transform parent)
    {
        // Start from a Unity cube.
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        // Name it.
        box.name = name;
        // Attach it to the parent.
        box.transform.SetParent(parent, false);
        // Move it.
        box.transform.position = position;
        // Stretch it to the size.
        box.transform.localScale = size;
        // Apply the material.
        box.GetComponent<MeshRenderer>().sharedMaterial = material;
        // Return it.
        return box;
    }

    // ------------------------------------------------------------------ navmesh

    // Checks that the AI Navigation package is installed. Offers to install it if not.
    private static bool EnsureNavigationPackage()
    {
        // The package is present.
        if (System.Type.GetType(NavSurfaceType) != null) return true;

        // Ask whether to install it.
        bool install = EditorUtility.DisplayDialog("Zombie FPS - AI Navigation package needed",
            "Zombies need a baked NavMesh, which uses the 'AI Navigation' package (com.unity.ai.navigation).\n\n" +
            "It is not installed in this project. Install it now? Afterwards wait for Unity to finish compiling, then run Zombie FPS > Build Test Scene again.",
            "Install", "Cancel");

        // The user agreed.
        if (install)
        {
            // Ask the Package Manager to install it.
            UnityEditor.PackageManager.Client.Add("com.unity.ai.navigation");
            // Tell the user what to do next.
            Debug.Log(LogTag + "Installing com.unity.ai.navigation. When Unity finishes, run Zombie FPS > Build Test Scene again.");
        }
        // Stop the build for now.
        return false;
    }

    // Calculates the NavMesh: the walkable area zombies use to find their way.
    private static void BakeNavMesh()
    {
        // Find the NavMeshSurface class by name.
        System.Type surfaceType = System.Type.GetType(NavSurfaceType);
        // Package missing.
        if (surfaceType == null)
            // Stop with an error.
            throw new System.Exception("AI Navigation package not found.");

        // Object that holds the surface.
        var host = new GameObject("NavMesh");
        // Add the surface component.
        Component surface = host.AddComponent(surfaceType);

        // Run the bake.
        surfaceType.GetMethod("BuildNavMesh", System.Type.EmptyTypes).Invoke(surface, null);

        // Save the baked data as an asset so it survives closing and reopening the scene.
        // Get the baked data.
        var navData = surfaceType.GetProperty("navMeshData").GetValue(surface) as NavMeshData;
        // The bake produced nothing.
        if (navData == null)
        {
            // Warn the user.
            Debug.LogWarning(LogTag + "NavMesh bake produced no data. Check that the floor has a MeshRenderer.");
            // Nothing to save.
            return;
        }

        // An old bake exists.
        if (AssetDatabase.LoadAssetAtPath<Object>(NavMeshAssetPath) != null)
            // Delete it.
            AssetDatabase.DeleteAsset(NavMeshAssetPath);
        // Save the new bake as an asset so it survives reopening the scene.
        AssetDatabase.CreateAsset(navData, NavMeshAssetPath);
        // Mark the surface as changed.
        EditorUtility.SetDirty(surface);
    }

    // ------------------------------------------------------------------ project settings helpers

    // Makes sure a named layer exists. Returns its number, or -1 if none is free.
    private static int EnsureLayer(string layerName)
    {
        // Does it already exist?
        int existing = LayerMask.NameToLayer(layerName);
        // Yes: use it.
        if (existing >= 0) return existing;

        // Open the project's tag and layer settings.
        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        // The list of layers.
        SerializedProperty layers = tagManager.FindProperty("layers");
        // Layers 0 to 7 are built in, so look from 8 onward.
        for (int i = 8; i < layers.arraySize; i++)
        {
            // Get this layer slot.
            SerializedProperty slot = layers.GetArrayElementAtIndex(i);
            // An empty slot.
            if (string.IsNullOrEmpty(slot.stringValue))
            {
                // Name it.
                slot.stringValue = layerName;
                // Save the change.
                tagManager.ApplyModifiedProperties();
                // Return the layer number.
                return i;
            }
        }
        // All layers are used.
        return -1;
    }

    // Adds the scene to the Build Settings list.
    private static void AddToBuildSettings(string scenePath)
    {
        // The current list of scenes.
        var scenes = EditorBuildSettings.scenes.ToList();
        // Is this scene already in the list?
        int index = scenes.FindIndex(s => s.path == scenePath);

        // It is.
        if (index >= 0)
        {
            // Make sure it is enabled.
            scenes[index] = new EditorBuildSettingsScene(scenePath, true);
        }
        // It is not in the list.
        else
        {
            // First in the list so it is build index 0 (GameManager.Restart reloads by build index).
            // Put it first so it is scene number 0 (the restart code reloads by number).
            scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
        }
        // Save the list.
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    // Creates a folder, and any missing parent folders.
    private static void EnsureFolder(string path)
    {
        // It already exists.
        if (AssetDatabase.IsValidFolder(path)) return;
        // Work out the parent folder.
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        // Make sure the parent exists first.
        EnsureFolder(parent);
        // Create the folder.
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    // Shows the progress bar during the build.
    private static void Progress(string message, float t)
    {
        // Show the message and how far along (0 to 1).
        EditorUtility.DisplayProgressBar("Zombie FPS - Build Test Scene", message, t);
    }

    // ------------------------------------------------------------------ serialized field helpers

    // Finds a field by name on a script, and warns if it is missing.
    private static SerializedProperty Prop(SerializedObject so, string field)
    {
        // Look it up.
        SerializedProperty p = so.FindProperty(field);
        // Not found.
        if (p == null)
            // Warn that the script may be a different version than the builder expects.
            Debug.LogWarning(LogTag + $"Field '{field}' was not found on {so.targetObject.GetType().Name}. " +
                             "That script may be an older or different version than the builder expects.");
        // Return it (or nothing).
        return p;
    }

    // Sets a decimal-number field on a script from code.
    private static void SetFloat(Object target, string field, float value)
    {
        // Open the script's data.
        var so = new SerializedObject(target);
        // Find the field.
        SerializedProperty p = Prop(so, field);
        // Not found: skip it.
        if (p == null) return;
        // Set the value.
        p.floatValue = value;
        // Save the change.
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // Sets a dropdown (enum) field on a script from code.
    private static void SetEnum(Object target, string field, int index)
    {
        // Open the script's data.
        var so = new SerializedObject(target);
        // Find the field.
        SerializedProperty p = Prop(so, field);
        // Not found: skip it.
        if (p == null) return;
        // Set the choice.
        p.enumValueIndex = index;
        // Save the change.
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // Sets an object-reference field (a slot in the Inspector) from code.
    private static void SetRef(Object target, string field, Object value)
    {
        // Open the script's data.
        var so = new SerializedObject(target);
        // Find the field.
        SerializedProperty p = Prop(so, field);
        // Not found: skip it.
        if (p == null) return;
        // Assign the object.
        p.objectReferenceValue = value;
        // Save the change.
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // Sets a layer-mask field from code.
    private static void SetMask(Object target, string field, int mask)
    {
        // Open the script's data.
        var so = new SerializedObject(target);
        // Find the field.
        SerializedProperty p = Prop(so, field);
        // Not found: skip it.
        if (p == null) return;
        // Set the mask.
        p.intValue = mask;
        // Save the change.
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // ------------------------------------------------------------------ validation

    // Checks the scene for common setup mistakes and reports them.
    private static void Validate(bool showDialog)
    {
        // Real problems that would break the game.
        var problems = new List<string>();
        // Minor notes (not errors).
        var notes = new List<string>();

        // Project settings.
        // Open the project settings.
        var projectSettings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
        // If they loaded.
        if (projectSettings != null && projectSettings.Length > 0)
        {
            // Read the Active Input Handling setting.
            SerializedProperty handler = new SerializedObject(projectSettings[0]).FindProperty("activeInputHandler");
            // It is set to the new Input System only.
            if (handler != null && handler.intValue == 1)
                // Report it, because the scripts use the classic input.
                problems.Add("Active Input Handling is 'Input System Package (New)'. Set it to 'Both' (Project Settings > Player > Other Settings).");
        }

        // Player.
        // Find the player.
        GameObject player = GameObject.FindGameObjectWithTag("Player");
        // Report a missing player.
        if (player == null) problems.Add("No object is tagged 'Player'.");
        // A player exists.
        else
        {
            // Check for a movement component.
            if (player.GetComponent<CharacterController>() == null) problems.Add("Player has no CharacterController.");
            // Check for health.
            if (player.GetComponent<Health>() == null) problems.Add("Player has no Health component.");
            // Check for the controller.
            if (player.GetComponent<FirstPersonController>() == null) problems.Add("Player has no FirstPersonController.");
            // Note if the player is on the Default layer.
            if (player.layer == 0) notes.Add("Player is on the Default layer, so weapon Hit Masks cannot exclude it. (The builder uses a 'Player' layer.)");
        }

        // Camera and audio.
        // Count the AudioListeners (the "ears").
        int listeners = Object.FindObjectsByType<AudioListener>().Length;
        // None: no sound would be heard.
        if (listeners == 0) problems.Add("No AudioListener in the scene.");
        // More than one: Unity warns about this.
        else if (listeners > 1) problems.Add($"{listeners} AudioListeners in the scene (should be exactly 1).");
        // No main camera.
        if (Camera.main == null) problems.Add("No camera is tagged 'MainCamera'.");

        // Managers.
        // Must be exactly one.
        RequireOne<GameManager>(problems, "GameManager");
        // Must be exactly one.
        RequireOne<HUD>(problems, "HUD");
        // Must be exactly one.
        RequireOne<ZombiesHUD>(problems, "ZombiesHUD");
        // Must be exactly one.
        RequireOne<WaveSpawner>(problems, "WaveSpawner");
        // Must be exactly one.
        RequireOne<PickupDropper>(problems, "PickupDropper");
        // Must be exactly one.
        RequireOne<AtmosphereController>(problems, "AtmosphereController");
        // Must be exactly one.
        RequireOne<WeaponSwitcher>(problems, "WeaponSwitcher");
        // Must be exactly one.
        RequireOne<WeaponZoom>(problems, "WeaponZoom");
        // Must be exactly one.
        RequireOne<MainMenu>(problems, "MainMenu");
        // Find the menu.
        var menuCheck = Object.FindFirstObjectByType<MainMenu>();
        // Note if it has no music.
        if (menuCheck != null && new SerializedObject(menuCheck).FindProperty("music")?.objectReferenceValue == null)
            // The title screen would be silent.
            notes.Add("MainMenu has no music clip - the title screen will be silent.");

        // Weapons.
        // Find all weapons.
        Weapon[] weapons = Object.FindObjectsByType<Weapon>();
        // No weapons.
        if (weapons.Length == 0) problems.Add("No Weapon components found.");
        // Check each weapon.
        foreach (Weapon w in weapons)
        {
            // Open its data.
            var so = new SerializedObject(w);
            // Check it has a WeaponData file.
            if (so.FindProperty("data") != null && so.FindProperty("data").objectReferenceValue == null)
                // Report it.
                problems.Add($"Weapon '{w.name}' has no WeaponData assigned.");

            // The layers it can hit.
            SerializedProperty mask = so.FindProperty("hitMask");
            // The player's layer.
            int playerLayer = player != null ? player.layer : 0;
            // Check the weapon cannot hit the player.
            if (mask != null && playerLayer != 0 && (mask.intValue & (1 << playerLayer)) != 0)
                // You could shoot yourself.
                problems.Add($"Weapon '{w.name}' Hit Mask includes the Player layer (you could shoot yourself).");
        }

        // Find the weapon switcher.
        var switcher = Object.FindFirstObjectByType<WeaponSwitcher>();
        // If it exists.
        if (switcher != null)
        {
            // Its weapon slots.
            SerializedProperty slots = new SerializedObject(switcher).FindProperty("slots");
            // The first slot must contain a weapon.
            if (slots == null || slots.arraySize == 0 || slots.GetArrayElementAtIndex(0).FindPropertyRelative("weapon").objectReferenceValue == null)
                // Report it.
                problems.Add("WeaponSwitcher slot 1 is empty.");
        }
        // Detect a leftover weapon on the camera from an old setup.
        if (Object.FindFirstObjectByType<WeaponSwitcher>() != null && weapons.Any(w => w.transform.parent != null && w.GetComponent<Camera>() != null))
            // Add a note.
            notes.Add("A Weapon sits directly on the camera next to the WeaponSwitcher - make sure it is not a leftover from the old setup.");

        // Spawner and zombie prefabs.
        // Find the spawner.
        var spawner = Object.FindFirstObjectByType<WaveSpawner>();
        // If it exists.
        if (spawner != null)
        {
            // Open its data.
            var so = new SerializedObject(spawner);
            // Its spawn points.
            SerializedProperty points = so.FindProperty("spawnPoints");
            // Its zombie kinds.
            SerializedProperty types = so.FindProperty("zombieTypes");

            // No spawn points.
            if (points == null || points.arraySize == 0) problems.Add("WaveSpawner has no spawn points.");
            // There are spawn points.
            else
            {
                // Check each one.
                for (int i = 0; i < points.arraySize; i++)
                {
                    // Get the point.
                    var t = points.GetArrayElementAtIndex(i).objectReferenceValue as Transform;
                    // An empty slot.
                    if (t == null) { problems.Add($"WaveSpawner spawn point {i + 1} is empty."); continue; }
                    // Check it is near walkable ground.
                    if (!NavMesh.SamplePosition(t.position, out _, 4f, NavMesh.AllAreas))
                        // Report it.
                        problems.Add($"Spawn point '{t.name}' is more than 4m from the NavMesh.");
                }
            }

            // No zombie kinds.
            if (types == null || types.arraySize == 0) problems.Add("WaveSpawner has no zombie types.");
            // There are zombie kinds.
            else
            {
                // Check each kind.
                for (int i = 0; i < types.arraySize; i++)
                {
                    // Get its prefab.
                    var prefab = types.GetArrayElementAtIndex(i).FindPropertyRelative("prefab").objectReferenceValue as GameObject;
                    // No prefab assigned.
                    if (prefab == null) { problems.Add($"Zombie type {i + 1} has no prefab."); continue; }
                    // Missing AI.
                    if (prefab.GetComponent<ZombieAI>() == null) problems.Add($"Zombie prefab '{prefab.name}' has no ZombieAI.");
                    // Missing movement.
                    if (prefab.GetComponent<NavMeshAgent>() == null) problems.Add($"Zombie prefab '{prefab.name}' has no NavMeshAgent.");
                    // No headshot zone.
                    if (prefab.GetComponentInChildren<HitZone>() == null)
                        // Add a note.
                        notes.Add($"Zombie prefab '{prefab.name}' has no HitZone, so headshots will not register.");
                    // A collider on the root.
                    if (prefab.GetComponent<Collider>() != null)
                        // A body collider around the head would block headshots.
                        notes.Add($"Zombie prefab '{prefab.name}' has a collider on its root. A body collider that surrounds the head sphere will block headshots - use separate, non-overlapping colliders.");
                }
            }
        }

        // NavMesh.
        // No NavMesh data exists.
        if (NavMesh.CalculateTriangulation().vertices.Length == 0)
            // Report it, because zombies could not move.
            problems.Add("No baked NavMesh found. Zombies cannot move. (Add a NavMeshSurface and click Bake.)");

        // Build settings.
        // The path of the open scene.
        string activeScene = EditorSceneManager.GetActiveScene().path;
        // The scene was never saved.
        if (string.IsNullOrEmpty(activeScene)) problems.Add("The scene is not saved yet.");
        // The scene is not in Build Settings.
        else if (!EditorBuildSettings.scenes.Any(s => s.enabled && s.path == activeScene))
            // Restart would fail.
            problems.Add("This scene is not in Build Settings. Restart (R) will fail. Use File > Build Profiles > Add Open Scenes.");

        // Report.
        // The text report.
        string summary;
        // No problems.
        if (problems.Count == 0)
        {
            // Success message.
            summary = "All checks passed.";
            // Print it (with any notes).
            Debug.Log(LogTag + summary + (notes.Count > 0 ? "\nNotes:\n- " + string.Join("\n- ", notes) : ""));
        }
        // There were problems.
        else
        {
            // Build the list of problems.
            summary = $"{problems.Count} problem(s) found:\n- " + string.Join("\n- ", problems);
            // Print it as a warning.
            Debug.LogWarning(LogTag + summary + (notes.Count > 0 ? "\nNotes:\n- " + string.Join("\n- ", notes) : ""));
        }

        // Show a popup too.
        if (showDialog)
        {
            // Choose the popup text.
            string body = problems.Count == 0
                ? "Scene built and all checks passed.\n\nPress Play to test. Controls: WASD, Shift sprint, Space jump, mouse look, LMB fire, RMB aim/zoom, R reload, F flashlight, 1-3 / scroll to switch weapons, Esc pause."
                : "Scene built, but " + summary + "\n\n(Full details are in the Console.)";
            // Show the popup.
            EditorUtility.DisplayDialog("Zombie FPS", body, "OK");
        }
    }

    // Checks that exactly one object of a type exists.
    private static void RequireOne<T>(List<string> problems, string label) where T : Object
    {
        // Count them.
        int count = Object.FindObjectsByType<T>().Length;
        // None found.
        if (count == 0) problems.Add($"No {label} in the scene.");
        // Too many found.
        else if (count > 1) problems.Add($"{count} {label} objects in the scene (should be exactly 1).");
    }
}