// Core Unity types: MonoBehaviour, GameObject, Canvas, etc.
using UnityEngine;
// Lets us use a coroutine (code that waits a frame, then continues).
using System.Collections;

/// <summary>
/// Stops the two HUDs from drawing on top of each other.
/// The scene has both the old HUD (uGUI canvas) and the big ZombiesHUD (OnGUI). ZombiesHUD switches the old HUD
/// script off, but the old HUD had already built its canvas, so that canvas stayed on screen: doubled zone names,
/// doubled weapon and health panels, and a red damage overlay stuck on the screen.
/// This script keeps ZombiesHUD and fully turns off the old HUD, including the canvas it built.
/// You do not have to add it by hand: AutoAttach() below creates it when the game starts.
/// </summary>
public class HudDeconflict : MonoBehaviour
{
    // Starts automatically after the scene loads (nothing to set up in the editor).
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoAttach()
    {
        // Only one copy, and only in scenes that actually contain the big ZombiesHUD.
        if (FindFirstObjectByType<HudDeconflict>() != null) return;
        if (FindFirstObjectByType<ZombiesHUD>() == null) return;
        new GameObject("HudDeconflict").AddComponent<HudDeconflict>();
    }

    // Runs once; starts the clean-up routine below.
    private IEnumerator Start()
    {
        // Wait two frames so every HUD has finished building itself first.
        yield return null;
        yield return null;
        TurnOffOldHud();

        // Check again a couple of seconds later in case something re-created or re-enabled it.
        yield return new WaitForSeconds(2f);
        TurnOffOldHud();
    }

    // Finds the old HUD and switches off both its script and everything it drew.
    private static void TurnOffOldHud()
    {
        // Every old HUD in the scene, even ones that are already disabled.
        HUD[] oldHuds = FindObjectsByType<HUD>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (HUD hud in oldHuds)
        {
            // Stop the script so it cannot update or redraw anything.
            hud.enabled = false;

            // The old HUD builds its own canvas as a child; turn off every canvas under it.
            Canvas[] canvases = hud.GetComponentsInChildren<Canvas>(true);
            foreach (Canvas canvas in canvases)
                canvas.gameObject.SetActive(false);
        }
    }
}
