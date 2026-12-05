using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The single persistent key-space of the dialogue system (DESIGN.md §1.4):
/// <code>
///   seen.&lt;scriptId&gt;        int  — how many times the script OPENED successfully
///   rep.&lt;scriptId&gt;.&lt;nodeId&gt; int  — how many times a node was shown
///   flag.&lt;name&gt;          int  — boolean world flag (0/1)
/// </code>
/// Quest keys (<c>q.*</c>) and <c>trust.duskfen</c> belong to QuestSystem /
/// TrustSystem and are never written from here.
///
/// Every write calls <see cref="PlayerPrefs.Save"/> only when something actually
/// changed (same discipline as TrustSystem/QuestSystem).
///
/// File placement: DESIGN.md §0 lists this class inside DialogueData.cs; the t2
/// contract names DialogueFlags.cs, so it lives in its own file. Type name and
/// API are exactly as specified — file layout does not affect compilation.
/// </summary>
public static class DialogueFlags
{
    public const string FlagPrefix = "flag.";
    public const string SeenPrefix = "seen.";
    public const string CounterPrefix = "rep.";

    // ── flags ───────────────────────────────────────────────────────────────

    /// <summary><c>flag.&lt;name&gt; != 0</c>. <paramref name="name"/> may be given with or without the prefix.</summary>
    public static bool GetFlag(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        return PlayerPrefs.GetInt(K(name), 0) != 0;
    }

    public static void SetFlag(string name, bool value = true)
    {
        if (string.IsNullOrEmpty(name))
        {
            Debug.LogError("[Dialogue] SetFlag called with empty flag name");
            return;
        }
        int v = value ? 1 : 0;
        string k = K(name);
        if (PlayerPrefs.GetInt(k, -1) == v) return;      // no factual write → no Save()
        PlayerPrefs.SetInt(k, v);
        NoteWrite(k);
        PlayerPrefs.Save();
    }

    /// <summary>Builds the full key for a flag, tolerating a caller that already prefixed it.</summary>
    static string K(string name) => name.StartsWith(FlagPrefix) ? name : FlagPrefix + name;

    // ── per-script "opened" counter ─────────────────────────────────────────

    public static int Seen(string scriptId)
    {
        if (string.IsNullOrEmpty(scriptId)) return 0;
        return PlayerPrefs.GetInt(SeenPrefix + scriptId, 0);
    }

    /// <summary>Increments <c>seen.&lt;scriptId&gt;</c>. Returns the value BEFORE the increment.</summary>
    public static int BumpSeen(string scriptId)
    {
        int before = Seen(scriptId);
        if (string.IsNullOrEmpty(scriptId)) return before;
        PlayerPrefs.SetInt(SeenPrefix + scriptId, before + 1);
        NoteWrite(SeenPrefix + scriptId);
        PlayerPrefs.Save();
        return before;
    }

    // ── per-node repeat counters ────────────────────────────────────────────

    /// <summary>
    /// Reads a counter by FULL key (e.g. <c>"rep.elder.main.n_intro"</c>).
    /// Bare names are prefixed with <see cref="CounterPrefix"/> for convenience.
    /// </summary>
    public static int Counter(string key)
    {
        if (string.IsNullOrEmpty(key)) return 0;
        string k = key.Contains(".") ? key : CounterPrefix + key;
        return PlayerPrefs.GetInt(k, 0);
    }

    /// <summary>Increments a full counter key. Returns the value BEFORE the increment.</summary>
    public static int BumpCounter(string key, int n = 1)
    {
        int before = Counter(key);
        if (string.IsNullOrEmpty(key) || n == 0) return before;
        string k = key.Contains(".") ? key : CounterPrefix + key;
        PlayerPrefs.SetInt(k, before + n);
        NoteWrite(k);
        PlayerPrefs.Save();
        return before;
    }

    /// <summary>Convenience: full repeat key of a node inside a script (DESIGN.md §1.2 step 2).</summary>
    public static string RepeatKey(string scriptId, string nodeId) => CounterPrefix + scriptId + "." + nodeId;

    // ── debug ───────────────────────────────────────────────────────────────

    // Unity's PlayerPrefs has NO key enumeration (only Get/Set/HasKey/DeleteKey/DeleteAll), so a
    // targeted ResetAll works from the keys this system itself wrote: every key touched since the
    // last domain reload (writtenKeys) plus everything derivable from the registered scripts.
    // Keys written by an older build and never touched again cannot be listed — documented limit
    // of a debug tool (DESIGN.md §1.4 marks ResetAll as debug-only).
    static readonly HashSet<string> writtenKeys = new HashSet<string>();

    static void NoteWrite(string key)
    {
        if (!string.IsNullOrEmpty(key)) writtenKeys.Add(key);
    }

    /// <summary>
    /// Deletes this system's <c>flag.* / seen.* / rep.*</c> keys. Debug/QA only.
    /// Returns how many keys were removed. Never touches <c>q.*</c> or <c>trust.duskfen</c>.
    /// </summary>
    public static int ResetAll()
    {
        var doomed = new HashSet<string>(writtenKeys, StringComparer.Ordinal);
        // snapshot first: Get() may lazily Boot() the database and add ids mid-enumeration
        var ids = new List<string>(DialogueDatabase.AllIds);
        foreach (var id in ids)
        {
            doomed.Add(SeenPrefix + id);
            var s = DialogueDatabase.Get(id);
            if (s == null || s.nodes == null) continue;
            for (int i = 0; i < s.nodes.Count; i++)
            {
                var n = s.nodes[i];
                if (n != null && !string.IsNullOrEmpty(n.id)) doomed.Add(RepeatKey(id, n.id));
            }
        }

        int removed = 0;
        foreach (var k in doomed)
        {
            if (string.IsNullOrEmpty(k)) continue;
            if (!(k.StartsWith(FlagPrefix, StringComparison.Ordinal)
                  || k.StartsWith(SeenPrefix, StringComparison.Ordinal)
                  || k.StartsWith(CounterPrefix, StringComparison.Ordinal)))
                continue;
            if (!PlayerPrefs.HasKey(k)) continue;
            PlayerPrefs.DeleteKey(k);
            removed++;
        }
        if (removed > 0) PlayerPrefs.Save();
        writtenKeys.Clear();
        Debug.Log($"[Dialogue] ResetAll cleared {removed} dialogue key(s)");
        return removed;
    }
}
