using UnityEngine;

/// <summary>
/// Scale+light flicker for flames (campfire, lit altars). Attach to a flame child.
/// Light is OPTIONAL and never created here: the scene builder must add it. Without a
/// Light we still flicker the scale and silently skip the intensity write.
/// </summary>
public class FlickerFlame : MonoBehaviour
{
    public float baseIntensity = 2f;
    public float speed = 7f;
    public float amount = 0.45f;
    Light l;
    Vector3 baseScale;
    float ph;

    void Start()
    {
        ph = Random.value * 6.2832f;
        // TryGetComponent once — no AddComponent fallback, no bare GetComponent<Light>().
        TryGetComponent(out l);
        baseScale = transform.localScale;
    }

    void Update()
    {
        float f = 1f + (Mathf.PerlinNoise(ph, Time.time * speed) - 0.5f) * amount;
        transform.localScale = baseScale * f;
        // Re-validate lazily: a scene rebuild/domain event can destroy the Light. Unity's
        // overloaded == treats a destroyed (fake-null) component as null, so this lookup
        // also covers runtime removal; with no Light we skip the intensity write entirely.
        if (l == null && !TryGetComponent(out l)) return;
        l.intensity = Mathf.Max(0f, baseIntensity) * f;
    }
}
