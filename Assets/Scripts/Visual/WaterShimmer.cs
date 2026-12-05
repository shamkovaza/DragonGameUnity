using UnityEngine;

/// <summary>
/// Cheap procedural water life for the Pond: slow vertical bob (±1.5 cm) plus a
/// micro-tilt so sun glints travel across the surface. Attached by the builder;
/// all params are serialized so the scene keeps its values.
/// </summary>
public class WaterShimmer : MonoBehaviour
{
    [Tooltip("Anchor position captured on Start; the bob is applied around it.")]
    public Vector3 basePos;
    [Tooltip("Vertical bob amplitude in metres (task: ±1.5 cm).")]
    public float bobAmplitude = 0.015f;
    [Tooltip("Seconds per full bob cycle.")]
    public float bobPeriod = 6.5f;
    [Tooltip("Tilt around X/Z in degrees — moves the specular glint stripe.")]
    public float tiltDegrees = 0.35f;
    [Tooltip("Noise phase seed so several water bodies never sync.")]
    public float phase = 0f;

    void Start()
    {
        if (basePos == Vector3.zero) basePos = transform.position;
        phase = Random.value * 6.2832f;
    }

    void Update()
    {
        float t = Time.time;
        float bob = Mathf.Sin(t * 6.2832f / Mathf.Max(0.1f, bobPeriod) + phase) * bobAmplitude;
        float tilt = Mathf.Sin(t * 0.33f + phase * 1.7f) * tiltDegrees;
        float tilt2 = Mathf.Cos(t * 0.21f + phase) * tiltDegrees;
        transform.position = basePos + new Vector3(0f, bob, 0f);
        transform.rotation = Quaternion.Euler(tilt, 0f, tilt2);
    }
}
