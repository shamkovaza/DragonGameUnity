using UnityEngine;

/// <summary>
/// Analytic height field of the Valley of the Dying Flame. Editor builder and runtime
/// share this exact function, so the ground mesh and character glue always agree.
/// </summary>
public class ZoneAnchor : MonoBehaviour
{
    public static ZoneAnchor Instance { get; private set; }

    void Awake()
    {
        Instance = this;
        WorldGround.Fn = pos => Height(pos.x, pos.z);
    }

    public static readonly Vector2 PondCenter = new Vector2(35f, 18f);
    public static readonly Vector2 NorthAltarPos = new Vector2(-6f, 92f);

    public static float Height(float x, float z)
    {
        // Two octaves of value noise, gentle.
        float h = (Val(x / 60f, z / 60f) - .5f) * 4.6f
                + (Val(x / 23f + 11.7f, z / 23f + 5.3f) - .5f) * 2.0f;

        // Flatten the spawn meadow around (0,-20).
        float ds = Mathf.Sqrt(x * x + (z + 20f) * (z + 20f));
        h *= Mathf.Clamp01((ds - 14f) / 26f);

        // Northern ridge wall.
        float ridge = S01((z - 62f) / 46f);
        h += ridge * (9f + (Val(x / 28f + 3.1f, 8.2f) - .5f) * 10f);

        // Rock pillar at (-10,118).
        h += 7f * Gauss((x + 10f) / 26f, (z - 118f) / 26f);

        // Valley side walls.
        h += S01((Mathf.Abs(x) - 88f) / 34f) * 10f;

        // Pond basin (shallow enough to leap through sparks from the shore).
        h -= 2.2f * Gauss((x - PondCenter.x) / 11f, (z - PondCenter.y) / 11f);

        // Flat shelf for the north altar.
        h = Pad(h, x, z, NorthAltarPos.x, NorthAltarPos.y, 9f, 8.4f);

        return h;
    }

    /// <summary>Blend a flat circular pad of height t into h.</summary>
    static float Pad(float h, float x, float z, float px, float pz, float r, float t)
    {
        float dx = x - px, dz = z - pz;
        float d = Mathf.Sqrt(dx * dx + dz * dz);
        float w = 1f - S01((d - r * .55f) / (r * .45f));
        return Mathf.Lerp(h, t, Mathf.Clamp01(w) * .85f);
    }

    static float S01(float v) { v = Mathf.Clamp01(v); return v * v * (3f - 2f * v); }
    static float Gauss(float a, float b) { return Mathf.Exp(-(a * a + b * b)); }

    static int H2(int xi, int zi)
    {
        int n = xi * 374761393 + zi * 668265263;
        n = (n ^ (n >> 13)) * 1274126177;
        return (n ^ (n >> 16)) & 0x7fffffff;
    }

    static float Val(float x, float z)
    {
        int xi = Mathf.FloorToInt(x), zi = Mathf.FloorToInt(z);
        float tx = x - xi, tz = z - zi;
        float u = tx * tx * (3f - 2f * tx), v = tz * tz * (3f - 2f * tz);
        float a = H2(xi, zi) / 2147483647f, b = H2(xi + 1, zi) / 2147483647f;
        float c = H2(xi, zi + 1) / 2147483647f, d = H2(xi + 1, zi + 1) / 2147483647f;
        return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
    }
}
