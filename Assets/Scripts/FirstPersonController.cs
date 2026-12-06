// Core Unity types.
using UnityEngine;

/// <summary>
/// Simple, robust first-person controller built on CharacterController.
/// Attach to the Player root. Assign the camera pivot (a child holding the Camera).
/// Uses the classic Input Manager (Horizontal, Vertical, Mouse X, Mouse Y, Jump).
/// </summary>
// This script needs a CharacterController (Unity's built-in capsule mover).
[RequireComponent(typeof(CharacterController))]
// The player's movement and mouse look. Attach it to the Player object.
public class FirstPersonController : MonoBehaviour
{
    // ---- References ----
    [Header("References")]
    [Tooltip("Child object that holds the Camera. It pitches up/down; the body yaws left/right.")]
    // The object holding the camera. It tilts up and down while the body turns left and right.
    [SerializeField] private Transform cameraPivot;

    // ---- Movement settings ----
    [Header("Movement")]
    // Walking speed in metres per second.
    [SerializeField] private float walkSpeed = 4.5f;
    // Speed while holding Shift.
    [SerializeField] private float sprintSpeed = 7f;
    // How high a jump goes in metres.
    [SerializeField] private float jumpHeight = 1.1f;
    // Downward pull (negative number).
    [SerializeField] private float gravity = -20f;
    [Tooltip("Higher = snappier acceleration and stopping.")]
    // Higher = the player speeds up and stops faster.
    [SerializeField] private float responsiveness = 12f;

    // ---- Mouse look settings ----
    [Header("Look")]
    // How fast the view turns with the mouse.
    [SerializeField] private float mouseSensitivity = 2f;
    // How far up or down the player can look, in degrees.
    [SerializeField] private float maxLookAngle = 85f;
    [Tooltip("How quickly the camera settles back down after recoil.")]
    // How quickly the view settles back after weapon recoil.
    [SerializeField] private float recoilRecovery = 10f;

    // Read-only state other systems (footsteps, head bob, weapon sway) can use later.
    // True when standing on the ground. Other scripts can read this.
    public bool IsGrounded { get; private set; }
    // True while sprinting.
    public bool IsSprinting { get; private set; }
    // Current flat speed (ignores falling and jumping).
    public float CurrentSpeed => new Vector3(horizontalVelocity.x, 0f, horizontalVelocity.z).magnitude;

    // The CharacterController component that moves the player.
    private CharacterController controller;
    // Current sideways and forward velocity.
    private Vector3 horizontalVelocity;
    // Current up and down velocity (jump and gravity).
    private float verticalVelocity;
    // Current up or down look angle.
    private float pitch;
    // Temporary upward kick from firing that fades back to zero.
    private float recoilPitch; // visual kick that decays back to zero
    // Optional camera shake found on the camera.
    private CameraShake shake; // optional, found on the camera pivot

    // Runs once at the start.
    private void Awake()
    {
        // Get the mover component.
        controller = GetComponent<CharacterController>();

        // If no camera was assigned, use the main camera.
        if (cameraPivot == null && Camera.main != null)
            // Use it as the pivot.
            cameraPivot = Camera.main.transform;

        // Still no camera: report a clear error.
        if (cameraPivot == null)
            // Print the error in the Console.
            Debug.LogError("FirstPersonController: assign a Camera Pivot (or tag a camera MainCamera).", this);
        // A camera exists.
        else
            // Look for the optional shake script on it.
            shake = cameraPivot.GetComponent<CameraShake>();

        // Hide and lock the mouse cursor for play.
        LockCursor(true);
    }

    // Runs every frame.
    private void Update()
    {
        // Don't process look/move while the cursor is free (pause menu, etc.).
        // Do nothing while the cursor is free (pause menu, game over).
        if (Cursor.lockState != CursorLockMode.Locked) return;

        // Turn the view.
        HandleLook();
        // Move the body.
        HandleMovement();
    }

    // Mouse look.
    private void HandleLook()
    {
        // No camera, so nothing to rotate.
        if (cameraPivot == null) return;

        // Mouse movement left and right.
        float mouseX = Input.GetAxisRaw("Mouse X") * mouseSensitivity;
        // Mouse movement up and down.
        float mouseY = Input.GetAxisRaw("Mouse Y") * mouseSensitivity;

        // Turn the whole body left or right.
        transform.Rotate(Vector3.up * mouseX);

        // Tilt the view up or down, limited so the player cannot flip over.
        pitch = Mathf.Clamp(pitch - mouseY, -maxLookAngle, maxLookAngle);
        // Recoil kicks the view up, then eases back down.
        // Ease the recoil kick back toward zero. The Exp keeps it the same at any frame rate.
        recoilPitch = Mathf.Lerp(recoilPitch, 0f, 1f - Mathf.Exp(-recoilRecovery * Time.deltaTime));
        // Combine the look angle with the recoil kick.
        Quaternion look = Quaternion.Euler(pitch - recoilPitch, 0f, 0f);
        // Apply it to the camera, adding camera shake if present.
        cameraPivot.localRotation = shake != null ? look * shake.Rotation : look;
    }

    /// <summary>Called by weapons. Positive pitchKick raises the view.</summary>
    // Called by weapons when they fire.
    public void AddRecoil(float pitchKick, float yawKick)
    {
        // Kick the view upward.
        recoilPitch += pitchKick;
        // Nudge the view sideways.
        transform.Rotate(Vector3.up * yawKick);
    }

    // Walking, sprinting, jumping and gravity.
    private void HandleMovement()
    {
        // Ask the controller whether we are on the ground.
        IsGrounded = controller.isGrounded;

        // Read the WASD keys.
        Vector3 input = new Vector3(Input.GetAxisRaw("Horizontal"), 0f, Input.GetAxisRaw("Vertical"));
        // Stops diagonal movement being faster.
        input = Vector3.ClampMagnitude(input, 1f); // no faster diagonal movement

        // Sprint only while moving forward.
        // Sprint only while holding Shift and moving forward.
        IsSprinting = Input.GetKey(KeyCode.LeftShift) && input.z > 0.1f;
        // Choose the sprint or walk speed.
        float targetSpeed = IsSprinting ? sprintSpeed : walkSpeed;

        // Turn the keys into a direction relative to where the player faces.
        Vector3 targetVelocity = transform.TransformDirection(input) * targetSpeed;

        // Frame-rate independent smoothing.
        // Smoothing amount, the same at any frame rate.
        float t = 1f - Mathf.Exp(-responsiveness * Time.deltaTime);
        // Ease toward the target speed instead of changing instantly.
        horizontalVelocity = Vector3.Lerp(horizontalVelocity, targetVelocity, t);

        // Gravity and jumping.
        // Standing on the ground and not rising.
        if (IsGrounded && verticalVelocity < 0f)
            // A small downward push keeps the player stuck to slopes.
            verticalVelocity = -2f; // small push keeps the controller grounded on slopes

        // Jump pressed while on the ground.
        if (IsGrounded && Input.GetButtonDown("Jump"))
            // Physics formula giving the exact speed needed to reach the jump height.
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);

        // Gravity pulls the player down more each frame.
        verticalVelocity += gravity * Time.deltaTime;

        // Combine sideways and vertical movement.
        Vector3 velocity = horizontalVelocity + Vector3.up * verticalVelocity;
        // Move the player, with collisions handled by the controller.
        controller.Move(velocity * Time.deltaTime);
    }

    // Locks and hides, or frees and shows, the mouse cursor.
    private static void LockCursor(bool locked)
    {
        // Lock or unlock the cursor.
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        // Show the cursor only when it is unlocked.
        Cursor.visible = !locked;
    }
}