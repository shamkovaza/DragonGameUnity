using System;
using UnityEngine;

/// <summary>
/// Faction trust model: villagers fear the last dragon (start 10).
/// Actions move trust; tiers change NPC behaviour and unlock quests. Persisted via PlayerPrefs.
/// </summary>
public static class TrustSystem
{
    public const string Faction = "СумеречныеFireflies";
    const string PrefsKey = "trust.duskfen";

    public static event Action<float, string> Changed; // delta, reason

    static int _trust = -1;
    public static int Trust
    {
        get
        {
            if (_trust < 0) _trust = PlayerPrefs.GetInt(PrefsKey, 10);
            return _trust;
        }
    }

    public static void Add(int delta, string reason)
    {
        if (delta == 0) return;
        _trust = Mathf.Clamp(Trust + delta, 0, 100);
        PlayerPrefs.SetInt(PrefsKey, _trust);
        PlayerPrefs.Save();
        Changed?.Invoke(delta, reason);
        Debug.Log($"[Trust] {delta:+#;-#;0} ({reason}) → {_trust}");
    }

    public static void Reset() { _trust = 10; PlayerPrefs.DeleteKey(PrefsKey); }

    public static string TierName => Trust < 20 ? "боятся" : Trust < 50 ? "настороже" : "доверяют";
    public static bool Flees => Trust < 30;
    public static bool UnlocksSecond => Trust >= 35;
}
