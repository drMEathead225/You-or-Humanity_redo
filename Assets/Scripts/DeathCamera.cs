// Needed for coroutines (code that runs over several frames).
using System.Collections;
// Core Unity types.
using UnityEngine;

/// <summary>
/// When the player dies, the camera rolls onto its side and drops toward the floor.
/// Add to the Main Camera. GameManager disables the controller on death, so nothing fights this.
/// </summary>
// When the player dies, the camera tilts onto its side and falls toward the floor.
public class DeathCamera : MonoBehaviour
{
    // How long the fall takes in seconds.
    [SerializeField] private float duration = 0.9f;
    [Tooltip("Sideways roll in degrees (direction is random).")]
    // How far the camera rolls sideways in degrees. The direction is random.
    [SerializeField] private float rollAngle = 65f;
    [Tooltip("Extra downward pitch in degrees.")]
    // Extra downward tilt in degrees.
    [SerializeField] private float pitchDown = 20f;
    [Tooltip("How far the camera falls, in metres.")]
    // How far the camera drops in metres.
    [SerializeField] private float dropDistance = 1.1f;

    // The player's health, so we know when they die.
    private Health playerHealth;

    // Runs once at the start.
    private void Start()
    {
        // Make sure the game manager exists.
        if (GameManager.Instance != null)
            // Get the player's health.
            playerHealth = GameManager.Instance.PlayerHealth;

        // Only listen if we found it.
        if (playerHealth != null)
            // Call HandleDeath when the player dies.
            playerHealth.OnDeath += HandleDeath;
    }

    // Runs when this object is destroyed.
    private void OnDestroy()
    {
        // Only if we were listening.
        if (playerHealth != null)
            // Stop listening.
            playerHealth.OnDeath -= HandleDeath;
    }

    // Called at the moment the player dies.
    private void HandleDeath()
    {
        // Start the falling animation.
        StartCoroutine(FallRoutine());
    }

    // The falling animation, run over several frames.
    private IEnumerator FallRoutine()
    {
        // Remember the starting tilt.
        Quaternion startRotation = transform.localRotation;
        // Remember the starting position.
        Vector3 startPosition = transform.localPosition;

        // Pick a random side to fall toward (left or right).
        float roll = rollAngle * (Random.value < 0.5f ? -1f : 1f);
        // Work out the final tilt: pitched down and rolled over.
        Quaternion endRotation = startRotation * Quaternion.Euler(pitchDown, 0f, roll);
        // Work out the final position: lower down near the floor.
        Vector3 endPosition = startPosition + Vector3.down * dropDistance;

        // Unscaled time: the game is in slow motion while the player dies.
        // Loop until the duration ends. Unscaled time is used because the game is in slow motion when the player dies.
        for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
        {
            // Progress from 0 to 1, smoothed so it starts and ends gently.
            float eased = Mathf.SmoothStep(0f, 1f, t / duration);
            // Blend the tilt toward the end.
            transform.localRotation = Quaternion.Slerp(startRotation, endRotation, eased);
            // Blend the position toward the end.
            transform.localPosition = Vector3.Lerp(startPosition, endPosition, eased);
            // Wait one frame, then continue the loop.
            yield return null;
        }

        // Snap to the exact final tilt.
        transform.localRotation = endRotation;
        // Snap to the exact final position.
        transform.localPosition = endPosition;
    }
}