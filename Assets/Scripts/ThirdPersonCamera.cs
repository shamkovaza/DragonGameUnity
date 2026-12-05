using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Third-person orbit camera, v2 ("pleasant orbit"):
/// - RMB/MMB drag orbits directly and NON-inverted: mouse right looks right,
///   mouse up looks up (v1 had yaw -= deltaX, i.e. horizontally reversed);
/// - one fast smoothing layer only — no double lag, no rubber-band;
/// - the WoW auto-assist (pull back behind the character + ease pitch to
///   assistPitch) fought the user's hand, so it is OFF by default but kept
///   available;
/// - wheel zoom is eased toward a target distance instead of snapping;
/// - orbit/zoom input is ignored while a dialogue panel is open.
/// Follows the character's y (jump) smoothly; keeps the camera above ground.
/// </summary>
public class ThirdPersonCamera : MonoBehaviour
{
    public Transform target;

    [Header("Framing")]
    public float distance = 4.5f;
    public float minDistance = 1.5f;
    public float maxDistance = 10f;
    public float pitch = 12f;
    public float minYawPitch = -20f;
    public float maxYawPitch = 70f;
    public float heightOffset = 1.5f;

    [Header("Feel")]
    [Tooltip("Degrees of orbit per pixel of mouse movement.")]
    public float sensitivity = 0.16f;
    public bool invertPitch = false;
    [Tooltip("Single smoothing layer: how fast real yaw/pitch catch the input.")]
    public float mouseDamp = 18f;
    [Tooltip("Position follow (vertical/jump smoothing).")]
    public float followLerp = 12f;
    [Tooltip("How fast the eased zoom catches the wheel target.")]
    public float zoomDamp = 8f;

    [Header("Optional WoW assist (off by default)")]
    public bool autoYawFollow = false;
    public bool targetFacesNegativeZ = true; // this GLB's front is its local -Z
    public float assistSpeed = 1.1f;         // pull toward "behind the back"
    public float maxAssistDegPerSec = 32f;   // HARD cap when assist is on
    public float assistPitch = 22f;          // pitch eased to this when assist is on

    [HideInInspector] public float yaw;
    [HideInInspector] public float yawDesired;
    [HideInInspector] public float pitchDesired = 12f;
    [HideInInspector] public float distanceDesired = 4.5f;

    void Start()
    {
        if (target == null)
        {
            var go = GameObject.Find("DragonPerson");
            if (go != null) target = go.transform;
        }
        if (target != null) yaw = yawDesired = BackYaw(); // start behind
        pitch = pitchDesired = Mathf.Clamp(pitch, minYawPitch, maxYawPitch);
        distanceDesired = distance;
        // Guard: DesiredPosition() dereferences target — with no "DragonPerson" in a
        // rebuilt scene this threw NullReferenceException on camera Start.
        if (target != null) transform.position = DesiredPosition();
    }

    /// <summary>World yaw whose camera position sits behind the character's back.</summary>
    float BackYaw()
    {
        if (target == null) return transform.eulerAngles.y;
        var c = target.GetComponent<DragonController>();
        if (c != null) return c.CameraYawBehind;
        return target.eulerAngles.y + (targetFacesNegativeZ ? 180f : 0f);
    }

    void LateUpdate()
    {
        if (target == null) return;

        var mouse = Mouse.current;
        bool blocked = DialogueUI.IsOpen;   // movement is locked in dialogue — orbit too
        bool dragging = false;

        if (mouse != null && !blocked)
        {
            dragging = mouse.rightButton.isPressed || mouse.middleButton.isPressed;
            if (dragging)
            {
                var d = mouse.delta.ReadValue();
                // Non-inverted: mouse right -> view turns right (yaw increases,
                // camera orbits clockwise from above); mouse up -> look up.
                yawDesired += d.x * sensitivity;
                float dy = invertPitch ? -d.y : d.y;
                pitchDesired = Mathf.Clamp(pitchDesired + dy * sensitivity, minYawPitch, maxYawPitch);
            }
            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.001f)
                distanceDesired = Mathf.Clamp(distanceDesired - scroll * 0.9f, minDistance, maxDistance);
        }

        // Optional WoW-like assist (OFF by default): gently steer the desired yaw behind
        // the character, capped so a fast turn cannot snap the view.
        if (autoYawFollow && !dragging && !blocked)
        {
            float err = Mathf.DeltaAngle(yawDesired, BackYaw());
            if (Mathf.Abs(err) > 0.5f)
            {
                float k = 1f - Mathf.Exp(-assistSpeed * Time.deltaTime);
                float step = Mathf.Clamp(err * k, -maxAssistDegPerSec * Time.deltaTime,
                                                 maxAssistDegPerSec * Time.deltaTime);
                yawDesired += step;
            }
            if (pitchDesired > assistPitch)
                pitchDesired = Mathf.Lerp(pitchDesired, assistPitch, 1f - Mathf.Exp(-0.8f * Time.deltaTime));
        }

        // One smoothing layer — responsive but never jittery.
        float kk = 1f - Mathf.Exp(-mouseDamp * Time.deltaTime);
        yaw = Mathf.LerpAngle(yaw, yawDesired, kk);
        pitch = Mathf.Lerp(pitch, pitchDesired, kk);
        distance = Mathf.Lerp(distance, distanceDesired, 1f - Mathf.Exp(-zoomDamp * Time.deltaTime));

        var desired = DesiredPosition();
        transform.position = Vector3.Lerp(transform.position, desired, 1f - Mathf.Exp(-followLerp * Time.deltaTime));
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);

        float floor = WorldGround.HeightAt(transform.position) + 0.4f;
        if (transform.position.y < floor)
        {
            var p = transform.position; p.y = floor; transform.position = p;
        }
    }

    Vector3 DesiredPosition()
    {
        var look = target.position + Vector3.up * heightOffset;
        var rot = Quaternion.Euler(pitch, yaw, 0f);
        return look - rot * Vector3.forward * distance;
    }
}
