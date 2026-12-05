using UnityEngine;

/// <summary>Expanding roar shockwave ring. Pure visual, spawned by Altar/NPC reactions.</summary>
public class RoarPulse : MonoBehaviour
{
    public float life = 0.9f, maxRadius = 6f;
    SpriteRenderer sr;
    float t;

    public static void Spawn(Vector3 pos)
    {
        var go = new GameObject("RoarPulse");
        go.transform.position = pos + Vector3.up * 1.2f;
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        var p = go.AddComponent<RoarPulse>();
        var sp = go.AddComponent<SpriteRenderer>();
        sp.sprite = Circle();
        sp.color = new Color(1f, .62f, .22f, .8f);
        p.sr = sp;
    }

    static Sprite _circle;
    static Sprite Circle()
    {
        if (_circle == null)
        {
            var tex = new Texture2D(128, 128);
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(64, 64)) / 64f;
                    float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.85f) * 8f);
                    tex.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            tex.Apply();
            _circle = Sprite.Create(tex, new Rect(0, 0, 128, 128), new Vector2(.5f, .5f));
        }
        return _circle;
    }

    void Update()
    {
        t += Time.deltaTime;
        float k = t / life;
        if (k >= 1f) { Destroy(gameObject); return; }
        float s = Mathf.Lerp(0.5f, maxRadius * 2f, k);
        transform.localScale = new Vector3(s, s, 1f);
        sr.color = new Color(1f, .62f, .22f, .8f * (1f - k));
    }
}
