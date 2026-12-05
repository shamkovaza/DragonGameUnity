using System;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// WoW-style controls: W/S = forward/back along facing, A/D = turn (rotate) like WoW,
/// Q/E = strafe, Space = jump, Shift = sprint (+lean), F = roar.
/// Footstep/land SFX procedural (clips from Resources/Audio). Camera-relative not needed
/// because turning is the character's own yaw; ThirdPersonCamera trails that yaw.
/// This GLB's model front is its local -Z (Blender export).
/// </summary>
public class DragonController : MonoBehaviour
{
    [Header("Speeds (m/s)")]
    public float runSpeed = 4.6f;
    public float sprintSpeed = 7.2f;
    public float strafeSpeed = 3.0f;
    public float turnSpeed = 130f;       // A/D degrees per second (heavy dragon turn)
    public bool sprintIsDefault = true;  // true: Shift = sprint; false: Shift = walk

    [Header("Jump")]
    public float jumpHeight = 2.6f;
    public float gravity = -22f;

    [Header("Lean")]
    public float leanPitch = 6f;
    public float leanRollStrafe = 4f;
    public float leanLerp = 8f;
    public bool modelFacesNegativeZ = true;

    [Header("Sound")]
    public float footstepIntervalRun = 0.52f;
    public float footstepIntervalSprint = 0.40f;
    public float volume = 0.8f;
    public AudioClip footstep1, footstep2, jumpClip, landClip, roarClip;

    /// <summary>Root yaw (world). ThirdPersonCamera trails this.</summary>
    public float FaceYaw { get; private set; }
    /// <summary>Camera orbit yaw that places the camera behind the back.</summary>
    public float CameraYawBehind => FaceYaw + (modelFacesNegativeZ ? 180f : 0f);
    public bool Sprinting { get; private set; }
    public bool IsMoving { get; private set; }

    Animator animator;
    AudioSource audioSource;
    static readonly int RunId = Animator.StringToHash("Run");

    public static DragonController Instance { get; private set; }
    /// <summary>Fired (player, world position) when the dragon roars — altars & NPCs listen.</summary>
    public static event Action<GameObject, Vector3> Roared;

    float verticalVelocity, groundY, stepTimer, strafeAxis;
    bool grounded = true, stepToggle;
    Vector2 tilt;

    void Awake()
    {
        Instance = this;
        animator = GetComponentInChildren<Animator>();

        // Reuse a builder-serialized AudioSource instead of blindly AddComponent (double
        // components + a fake-null stale wrapper survive domain boundaries unreliably).
        if (!TryGetComponent(out audioSource)) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0.6f;
        audioSource.volume = volume;

        footstep1 = Resources.Load<AudioClip>("Audio/footstep1");
        footstep2 = Resources.Load<AudioClip>("Audio/footstep2");
        jumpClip = Resources.Load<AudioClip>("Audio/jump");
        landClip = Resources.Load<AudioClip>("Audio/land");
        roarClip = Resources.Load<AudioClip>("Audio/roar");
    }

    void Start()
    {
        groundY = 0f;
        FaceYaw = transform.eulerAngles.y;
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;

        // Ground = terrain surface (0 until a zone exists).
        groundY = WorldGround.HeightAt(transform.position);
        if (grounded && transform.position.y < groundY)
        {
            var gp = transform.position; gp.y = groundY; transform.position = gp;
        }
        else if (grounded && transform.position.y > groundY + 0.001f)
        {
            float drop = transform.position.y - groundY;
            if (drop <= 0.5f)
            {
                // Gentle downhill: snap to the surface while walking — no hover, no fall-SFX spam.
                var gp = transform.position; gp.y = groundY; transform.position = gp;
            }
            else
            {
                // Stepped off a real ledge: start falling instead of hovering forever.
                grounded = false;
                verticalVelocity = 0f;
            }
        }

        // Movement is locked while a dialogue window is open (F roar stays allowed).
        bool talking = DialogueUI.IsOpen;

        float z = talking ? 0f : (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
        float turn = talking ? 0f : (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
        strafeAxis = talking ? 0f : (kb.eKey.isPressed ? 1f : 0f) - (kb.qKey.isPressed ? 1f : 0f);

        IsMoving = Mathf.Abs(z) > 0.001f || Mathf.Abs(strafeAxis) > 0.001f;
        Sprinting = z > 0f && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);

        // A/D turn the character (WoW); camera assist then follows the back.
        if (Mathf.Abs(turn) > 0.001f)
            FaceYaw += turn * turnSpeed * Time.deltaTime;

        if (kb.fKey.wasPressedThisFrame && roarClip != null && (audioSource == null || !audioSource.isPlaying))
        {
            if (audioSource != null) audioSource.PlayOneShot(roarClip, 1f);
            Roared?.Invoke(gameObject, transform.position);
        }

        if (IsMoving)
        {
            // World front of the model (local -Z at yaw FaceYaw).
            float rad = FaceYaw * Mathf.Deg2Rad;
            var front = new Vector3(-Mathf.Sin(rad), 0f, -Mathf.Cos(rad));
            var right = new Vector3(-front.z, 0f, front.x);

            float speed;
            if (sprintIsDefault) speed = Sprinting ? sprintSpeed : runSpeed;
            else speed = Sprinting ? walkSpeedFallback() : runSpeed;

            var vel = front * (z * speed) + right * (strafeAxis * strafeSpeed);
            transform.position += vel * Time.deltaTime;

            if (grounded && z != 0f)
            {
                stepTimer -= Time.deltaTime;
                if (stepTimer <= 0f)
                {
                    stepTimer = Sprinting ? footstepIntervalSprint : footstepIntervalRun;
                    var clip = stepToggle ? footstep2 : footstep1;
                    stepToggle = !stepToggle;
                    if (clip != null) audioSource.PlayOneShot(clip, 0.9f);
                }
            }
        }
        else stepTimer = 0f;

        if (!talking && kb.spaceKey.wasPressedThisFrame && grounded)
        {
            verticalVelocity = Mathf.Sqrt(2f * -gravity * jumpHeight);
            grounded = false;
            if (jumpClip != null) audioSource.PlayOneShot(jumpClip, 1f);
        }

        if (!grounded)
        {
            var p = transform.position;
            p.y += verticalVelocity * Time.deltaTime;
            verticalVelocity += gravity * Time.deltaTime;
            if (p.y <= groundY)
            {
                p.y = groundY;
                verticalVelocity = 0f;
                grounded = true;
                if (landClip != null) audioSource.PlayOneShot(landClip, 1f);
            }
            transform.position = p;
        }

        float tPitch = Sprinting ? leanPitch : 0f;
        float tRoll = -strafeAxis * leanRollStrafe + (turn != 0f && !IsMoving ? turn * leanRollStrafe * 0.5f : 0f);
        tilt.x = Mathf.Lerp(tilt.x, tPitch, leanLerp * Time.deltaTime);
        tilt.y = Mathf.Lerp(tilt.y, tRoll, leanLerp * Time.deltaTime);

        transform.rotation = Quaternion.Euler(0f, FaceYaw, 0f) * Quaternion.Euler(tilt.x, 0f, tilt.y);

        if (animator != null) animator.SetBool(RunId, IsMoving);
    }

    float walkSpeedFallback() => 2.6f;
}
