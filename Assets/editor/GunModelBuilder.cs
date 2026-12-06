// Editor-only tools: menus, AssetDatabase, PrefabUtility and dialogs.
using UnityEditor;
// Used to mark the open scene as changed.
using UnityEditor.SceneManagement;
// Core Unity types: GameObject, Transform, Material, etc.
using UnityEngine;

/// <summary>
/// Builds simple blocky Pistol, Rifle and Shotgun models from cubes, saves them as prefabs, and attaches them
/// to the weapons in the open scene. Use the menu: Zombie FPS > Create Gun Models.
/// Because each gun is a child of its Weapon object, which sits under the player's camera, the guns follow the
/// camera everywhere and are drawn in front of it at the lower right. The prefabs are saved as
/// Assets/ZombieFPS/Models/Pistol.prefab (and Rifle, Shotgun), which is where Build Test Scene looks for them,
/// so a rebuild keeps them. Put this file in an Assets/Editor folder (it is a menu tool, not a component).
/// </summary>
public static class GunModelBuilder
{
    // Folder where the gun prefabs are saved.
    private const string ModelFolder = "Assets/ZombieFPS/Models";
    // Folder for the two materials (metal and wood).
    private const string MaterialFolder = "Assets/ZombieFPS/Materials";
    // Name of the model child, so an old copy can be found and replaced.
    private const string ModelName = "GunModel";
    // Where the gun sits relative to the camera: right, down, forward (the "hip" position).
    private static readonly Vector3 HoldPosition = new Vector3(0.25f, -0.25f, 0.5f);

    // Adds the menu item.
    [MenuItem("Zombie FPS/Create Gun Models", false, 5)]
    public static void CreateGuns()
    {
        // Not allowed while the game is running.
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("Zombie FPS", "Stop Play mode first.", "OK");
            return;
        }

        // Make sure the folders exist.
        EnsureFolder("Assets/ZombieFPS");
        EnsureFolder(ModelFolder);
        EnsureFolder(MaterialFolder);

        // The two materials every gun uses.
        Material metal = MakeMaterial("Gun_Metal", new Color(0.12f, 0.12f, 0.14f), 0.6f);
        Material wood = MakeMaterial("Gun_Wood", new Color(0.35f, 0.22f, 0.12f), 0.15f);

        // Build and save each gun. Each part is: name, material, position, size, tilt in degrees around the sideways axis.
        GameObject pistol = BuildGun("Pistol", new[]
        {
            new Part("Slide",  metal, new Vector3(0f, 0.03f, 0.12f),  new Vector3(0.045f, 0.05f, 0.26f), 0f),
            new Part("Barrel", metal, new Vector3(0f, 0.03f, 0.27f),  new Vector3(0.02f, 0.02f, 0.05f),  0f),
            new Part("Grip",   wood,  new Vector3(0f, -0.07f, 0.03f), new Vector3(0.04f, 0.13f, 0.06f), -10f),
        });
        GameObject rifle = BuildGun("Rifle", new[]
        {
            new Part("Body",   metal, new Vector3(0f, 0f, 0.2f),       new Vector3(0.06f, 0.08f, 0.5f),  0f),
            new Part("Barrel", metal, new Vector3(0f, 0.015f, 0.6f),   new Vector3(0.02f, 0.02f, 0.35f), 0f),
            new Part("Stock",  wood,  new Vector3(0f, -0.02f, -0.15f), new Vector3(0.05f, 0.1f, 0.25f),  0f),
            new Part("Mag",    metal, new Vector3(0f, -0.11f, 0.2f),   new Vector3(0.04f, 0.14f, 0.07f), 0f),
            new Part("Grip",   wood,  new Vector3(0f, -0.09f, 0.02f),  new Vector3(0.04f, 0.1f, 0.05f),  -15f),
            new Part("Sight",  metal, new Vector3(0f, 0.055f, 0.35f),  new Vector3(0.015f, 0.03f, 0.015f), 0f),
        });
        GameObject shotgun = BuildGun("Shotgun", new[]
        {
            new Part("Barrel",   metal, new Vector3(0f, 0.02f, 0.45f),  new Vector3(0.035f, 0.035f, 0.8f), 0f),
            new Part("Pump",     wood,  new Vector3(0f, -0.01f, 0.4f),  new Vector3(0.06f, 0.05f, 0.22f),  0f),
            new Part("Receiver", metal, new Vector3(0f, 0f, 0f),        new Vector3(0.06f, 0.09f, 0.25f),  0f),
            new Part("Stock",    wood,  new Vector3(0f, -0.03f, -0.3f), new Vector3(0.055f, 0.11f, 0.4f),  0f),
            new Part("Grip",     wood,  new Vector3(0f, -0.08f, -0.05f), new Vector3(0.04f, 0.1f, 0.05f),  -15f),
        });

        AssetDatabase.SaveAssets();

        // Put the guns on the weapons in the open scene (if there are any).
        int attached = 0;
        attached += Attach("Pistol", pistol);
        attached += Attach("Rifle", rifle);
        attached += Attach("Shotgun", shotgun);

        // Tell Unity the scene changed so it asks to save.
        if (attached > 0) EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());

        EditorUtility.DisplayDialog("Zombie FPS",
            attached > 0
                ? $"Created 3 gun prefabs in {ModelFolder} and attached {attached} to the weapons in this scene.\n\nSave the scene (Ctrl+S) and press Play."
                : $"Created 3 gun prefabs in {ModelFolder}.\n\nNo Pistol / Rifle / Shotgun weapons were found in the open scene. Run Build Test Scene and the guns will be attached automatically.",
            "OK");
    }

    // One block of a gun: a named cube with a material, position, size and tilt.
    private readonly struct Part
    {
        public readonly string Name;
        public readonly Material Mat;
        public readonly Vector3 Pos;
        public readonly Vector3 Size;
        public readonly float Tilt;

        public Part(string name, Material mat, Vector3 pos, Vector3 size, float tilt)
        {
            Name = name; Mat = mat; Pos = pos; Size = size; Tilt = tilt;
        }
    }

    // Builds one gun from its parts and saves it as a prefab. The barrel points along +Z (forward).
    private static GameObject BuildGun(string gunName, Part[] parts)
    {
        // Empty parent object for the whole gun.
        GameObject root = new GameObject(gunName);

        foreach (Part p in parts)
        {
            // Each block is a Unity cube.
            GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = p.Name;
            // Remove its collider: the gun must never block shots or push the player.
            Object.DestroyImmediate(block.GetComponent<BoxCollider>());
            // Attach it to the gun and set its place, tilt and size.
            block.transform.SetParent(root.transform, false);
            block.transform.localPosition = p.Pos;
            block.transform.localRotation = Quaternion.Euler(p.Tilt, 0f, 0f);
            block.transform.localScale = p.Size;
            // Colour it.
            block.GetComponent<MeshRenderer>().sharedMaterial = p.Mat;
        }

        // Save as a prefab, then remove the temporary object from the scene.
        string path = $"{ModelFolder}/{gunName}.prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    // Puts a gun prefab on the weapon with the given name in the open scene. Returns 1 if done, otherwise 0.
    private static int Attach(string weaponName, GameObject prefab)
    {
        // Find the weapon object by name (including switched-off ones).
        Weapon weapon = null;
        foreach (Weapon w in Object.FindObjectsByType<Weapon>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (w.name == weaponName) { weapon = w; break; }
        if (weapon == null) return 0;

        // Remove an old gun model from an earlier run.
        for (int i = weapon.transform.childCount - 1; i >= 0; i--)
        {
            Transform child = weapon.transform.GetChild(i);
            if (child.name == ModelName || child.name == weaponName) Object.DestroyImmediate(child.gameObject);
        }

        // Make a copy in the scene and attach it to the weapon, which sits under the camera, so it follows the view.
        GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        model.name = ModelName;
        model.transform.SetParent(weapon.transform, false);
        model.transform.localPosition = HoldPosition;
        model.transform.localRotation = Quaternion.identity;

        // Same layer as the weapon (the Player layer), so shots and the camera ignore the gun's own parts.
        foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            t.gameObject.layer = weapon.gameObject.layer;
        return 1;
    }

    // Creates (or updates) a coloured material that works in URP and in the Built-in pipeline.
    private static Material MakeMaterial(string name, Color color, float smoothness)
    {
        // Pick the shader that matches the render pipeline (URP cannot draw the old Standard shader).
        bool urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
        Shader shader = Shader.Find(urp ? "Universal Render Pipeline/Lit" : "Standard");
        if (shader == null) shader = Shader.Find("Standard");

        string path = $"{MaterialFolder}/{name}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (mat.shader != shader)
        {
            // Repair a material made for the other pipeline.
            mat.shader = shader;
        }

        // Set the colour and shininess (the property names differ between the pipelines).
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // Creates a folder if it does not exist yet.
    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int slash = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }
}
