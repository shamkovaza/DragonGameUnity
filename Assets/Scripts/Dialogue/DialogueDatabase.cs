using System;
using System.Collections.Generic;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// Registry of dialogue scripts (DESIGN.md §8).
//
//   source of truth #1 — code: Dialogues/*.cs expose `public static DialogueScript Build()`
//   source of truth #2 — JSON: Resources/Dialogues/<scriptId>.json OVERRIDES the code script
//                          (content fixes without recompiling)
//
// Nothing here references DialogueUI. The runner is driven by whoever calls
// Start()/holds the returned DialogueRunner; DialogueUI will use TalkDialog/TalkScript.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Dialogue script registry + the entry point used by callers that only know a script id.
/// </summary>
public static class DialogueDatabase
{
    static readonly Dictionary<string, DialogueScript> scripts = new Dictionary<string, DialogueScript>();
    static readonly List<string> order = new List<string>();          // stable id order for AllIds
    static readonly List<Func<DialogueScript>> builtinSources = new List<Func<DialogueScript>>();
    static readonly List<string> followUps = new List<string>();       // RunOnCloseScript queue
    static bool booted;

    /// <summary>
    /// The most recently started run (null when nothing is/was open). DialogueUI.ActiveRunner
    /// delegates to this; core keeps it so <see cref="Start(string, IDialogueView)"/> works with no UI.
    /// </summary>
    public static DialogueRunner ActiveRunner { get; private set; }

    /// <summary>View used by <see cref="Start(string, IDialogueView)"/> when the caller passes null (set by DialogueUI).</summary>
    public static IDialogueView DefaultView { get; set; }

    /// <summary>Raised when a script requested a follow-up script (RunOnCloseScript). The subscriber
    /// normally opens it (DialogueUI.TalkScript); the id is also queued for <see cref="TakeFollowUp"/>.</summary>
    public static event Action<string> FollowUpRequested;

    // ── boot ────────────────────────────────────────────────────────────────

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    public static void Boot()
    {
        if (booted) return;
        booted = true;
        BridgeLegacyFlags();
        RegisterBuiltins();
        LoadJsonOverrides();
        Debug.Log($"[Dialogue] database ready: {scripts.Count} script(s)");
    }

    /// <summary>Force a re-boot (debug/tests): clears the registry, then Boot() again.</summary>
    public static void Reboot()
    {
        Clear();
        booted = false;
        Boot();
    }

    /// <summary>Empties the registry (debug/tests) and un-boots, so the next Boot()/Get() rebuilds
    /// builtins and JSON from scratch. Does not touch PlayerPrefs.</summary>
    public static void Clear()
    {
        scripts.Clear();
        order.Clear();
        builtinSources.Clear();
        followUps.Clear();
        ActiveRunner = null;
        booted = false;
    }

    /// <summary>Headless/test entry: Boot() is idempotent, so this is just an explicit alias.</summary>
    public static void BootForTests() => Boot();

    /// <summary>DESIGN.md §3.4: the legacy quest flag becomes a dialogue flag. Old key is left in place.</summary>
    static void BridgeLegacyFlags()
    {
        if (PlayerPrefs.GetInt("q.know.ashwarden", 0) == 1 && !DialogueFlags.GetFlag("kess_known"))
            DialogueFlags.SetFlag("kess_known");
    }

    // ── registration ────────────────────────────────────────────────────────

    /// <summary>Registers (or replaces by id) a script. Logs an error on null / malformed input.</summary>
    public static void Register(DialogueScript s)
    {
        if (s == null) { Debug.LogError("[Dialogue] Register(null) ignored"); return; }
        if (string.IsNullOrEmpty(s.id)) { Debug.LogError("[Dialogue] Register: script without id ignored"); return; }
        if (s.nodes == null || s.nodes.Count == 0)
            Debug.LogError($"[Dialogue] Register: script '{s.id}' has no nodes");
        if (scripts.ContainsKey(s.id))
            Debug.Log($"[Dialogue] '{s.id}' re-registered ({s.nodes?.Count ?? 0} nodes)");

        scripts[s.id] = s;
        if (!order.Contains(s.id)) order.Add(s.id);
    }

    /// <summary>
    /// Adds a lazy builtin source (called once during <see cref="RegisterBuiltins"/>).
    /// Content files (ElderDialogues, …) may register themselves here from their own
    /// static initialiser, or be discovered by name — see <see cref="RegisterBuiltins"/>.
    /// </summary>
    public static void AddBuiltinSource(Func<DialogueScript> factory)
    {
        if (factory == null) { Debug.LogError("[Dialogue] AddBuiltinSource(null) ignored"); return; }
        builtinSources.Add(factory);
    }

    /// <summary>
    /// Registers every built script. DESIGN.md §8 lists the concrete classes explicitly; this
    /// build cannot hard-reference them yet (they are task t4, and t2 must compile alone), so the
    /// same explicit list is kept but bound late by type name. When the classes exist, behaviour is
    /// identical to the direct calls. Additional scripts can also be pushed via AddBuiltinSource.
    /// </summary>
    static void RegisterBuiltins()
    {
        foreach (var typeName in BuiltinTypeNames)
        {
            var t = Type.GetType(typeName + ", Assembly-CSharp");
            if (t == null) t = Type.GetType(typeName);
            if (t == null)
            {
                Debug.Log($"[Dialogue] builtin source '{typeName}' not present yet → skipped");
                continue;
            }
            var m = t.GetMethod("Build", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static,
                                null, Type.EmptyTypes, null);
            if (m == null || m.ReturnType != typeof(DialogueScript))
            {
                Debug.LogError($"[Dialogue] builtin source '{typeName}' has no `public static DialogueScript Build()`");
                continue;
            }
            try
            {
                Register((DialogueScript)m.Invoke(null, null));
            }
            catch (Exception e)
            {
                Debug.LogError($"[Dialogue] {typeName}.Build() threw: {Unwrap(e)}");
            }
        }

        for (int i = 0; i < builtinSources.Count; i++)
        {
            try { Register(builtinSources[i]()); }
            catch (Exception e) { Debug.LogError($"[Dialogue] builtin source #{i} threw: {Unwrap(e)}"); }
        }
    }

    /// <summary>Explicit list of code-authored scripts (DESIGN.md §0). Order = registration order.</summary>
    static readonly string[] BuiltinTypeNames =
    {
        "ElderDialogues",
        "VillagerDialogues",
        "AshwardenDialogues",
        "AltarDialogues",
        "IntroDialogues",
    };

    static string Unwrap(Exception e) => e is AggregateException a && a.InnerException != null ? a.InnerException.Message : e.Message;

    // ── lookup ──────────────────────────────────────────────────────────────

    /// <summary>The script for <paramref name="id"/>, or null (with a warning) when unknown.</summary>
    public static DialogueScript Get(string id)
    {
        if (!booted) Boot();
        if (string.IsNullOrEmpty(id)) return null;
        if (scripts.TryGetValue(id, out var s) && s != null) return s;
        Debug.LogWarning($"[Dialogue] unknown script id '{id}' (registered: {scripts.Count})");
        return null;
    }

    public static bool Has(string id)
    {
        if (!booted) Boot();
        return !string.IsNullOrEmpty(id) && scripts.ContainsKey(id);
    }

    /// <summary>All registered ids in registration order.</summary>
    public static IReadOnlyCollection<string> AllIds => order;

    /// <summary>Pretty JSON for Resources/Dialogues export (DESIGN.md §8). Enum fields are NAME strings
    /// (the documented hand-editable format), delegates are absent by nature.</summary>
    public static string ToJson(string id)
    {
        var s = Get(id);
        if (s == null) return null;
        return JsonUtility.ToJson(JsonScript.From(s), true);
    }

    // ── starting runs ───────────────────────────────────────────────────────

    /// <summary>
    /// Starts a registered script by id. With no view attached the run simply logs (safe no-op for
    /// a headless core). An unfinished previous run is closed first — same rule DESIGN.md §4 п.3
    /// imposes on DialogueUI, so behaviour does not depend on who calls.
    /// </summary>
    public static DialogueRunner Start(string id, IDialogueView view = null)
    {
        var s = Get(id);
        return s == null ? null : Start(s, view);
    }

    /// <summary>Starts an unregistered script (the legacy <c>Talk</c> shim builds one on the fly).</summary>
    public static DialogueRunner Start(DialogueScript script, IDialogueView view = null)
    {
        if (script == null) { Debug.LogError("[Dialogue] Start(null script)"); return null; }

        if (ActiveRunner != null && !ActiveRunner.Closed)
            ActiveRunner.Close();   // DESIGN.md §4 п.3: the replaced run must still run its OnClose queue

        var runner = new DialogueRunner(script) { View = view ?? DefaultView };
        ActiveRunner = runner;
        if (!runner.Start())
        {
            // Nothing passed its conditions → nothing was shown. Close() still drains any queue (empty).
            runner.Close();
            if (ReferenceEquals(ActiveRunner, runner)) ActiveRunner = null;
            return null;
        }
        return runner;
    }

    /// <summary>Convenience: start by id and report success only. Mirrors DialogueUI.TalkScript's return.</summary>
    public static bool TryStart(string id, IDialogueView view = null) => Start(id, view) != null;

    // ── RunOnCloseScript plumbing ───────────────────────────────────────────

    /// <summary>Called by <see cref="DialogueEffects"/> / <see cref="DialogueRunner.Close"/>.
    /// The id is queued (FIFO) and broadcast; if nobody listens, core starts it itself so the
    /// chain never dies silently.</summary>
    public static void RequestScriptAfterClose(string id)
    {
        if (string.IsNullOrEmpty(id)) return;
        followUps.Add(id);
        FollowUpRequested?.Invoke(id);
        if (FollowUpRequested == null && ActiveRunner == null)
            Start(id);   // headless/debug: no UI subscribed → keep the continuation going with the log view
    }

    /// <summary>Oldest queued follow-up id, or null. Lets DialogueUI drain the queue on its own schedule.</summary>
    public static string TakeFollowUp()
    {
        if (followUps.Count == 0) return null;
        var id = followUps[0];
        followUps.RemoveAt(0);
        return id;
    }

    public static int PendingFollowUpCount => followUps.Count;
    public static void ClearFollowUps() => followUps.Clear();

    // ── JSON overrides (DESIGN.md §1.5) ─────────────────────────────────────

    /// <summary>
    /// Loads <c>Resources/Dialogues/*.json</c>. A file always replaces the code script of the same id.
    /// Limitations of the JSON path (documented in DESIGN.md §1.5, enforced here with warnings):
    ///  • delegates cannot be serialized: <c>Callback</c>/<c>RunOnCloseAction</c> conditions and
    ///    effects, and <c>If(...)</c> predicates, are dropped;
    ///  • enum fields are JSON NAME strings ("TrustInRange"); unknown names are dropped;
    ///  • <c>max</c> omitted (or ≤ 0) means ∞, because JsonUtility leaves absent ints at 0.
    /// </summary>
    static void LoadJsonOverrides()
    {
        TextAsset[] assets;
        try { assets = Resources.LoadAll<TextAsset>("Dialogues"); }
        catch (Exception e) { Debug.LogWarning($"[Dialogue] JSON override load failed: {e.Message}"); return; }
        if (assets == null || assets.Length == 0) return;

        int applied = 0;
        for (int i = 0; i < assets.Length; i++)
        {
            var ta = assets[i];
            if (ta == null) continue;
            JsonScript dto = null;
            try { dto = JsonUtility.FromJson<JsonScript>(ta.text); }
            catch (Exception e)
            {
                Debug.LogError($"[Dialogue] Resources/Dialogues/{ta.name}.json is not parseable: {e.Message}");
                continue;
            }
            if (dto == null || dto.nodes == null || dto.nodes.Count == 0)
            {
                Debug.LogError($"[Dialogue] Resources/Dialogues/{ta.name}.json: empty or malformed script → ignored");
                continue;
            }

            string id = string.IsNullOrEmpty(dto.id) ? ta.name : dto.id;
            if (id != ta.name)
                Debug.LogWarning($"[Dialogue] {ta.name}.json declares id '{id}' — the FILE NAME wins for the resource path, the id field wins for lookup");

            var s = dto.ToScript(id, ta.name);
            if (Validate(s)) Register(s);
            applied++;
        }
        if (applied > 0) Debug.Log($"[Dialogue] {applied} JSON override(s) applied from Resources/Dialogues");
    }

    /// <summary>Structural check of a hand-written script (duplicates / dangling transitions).
    /// Logs errors but does not reject: the runner also survives a bad link (DESIGN.md §1.6 rationale).</summary>
    public static bool Validate(DialogueScript s)
    {
        if (s == null) return false;
        bool ok = true;
        var seen = new HashSet<string>();
        foreach (var n in s.nodes)
        {
            if (n == null) { Debug.LogError($"[Dialogue] '{s.id}': null node"); ok = false; continue; }
            if (string.IsNullOrEmpty(n.id)) { Debug.LogError($"[Dialogue] '{s.id}': node with empty id"); ok = false; }
            else if (!seen.Add(n.id)) { Debug.LogError($"[Dialogue] '{s.id}': duplicate node id '{n.id}'"); ok = false; }

            if (!string.IsNullOrEmpty(n.next) && s.Get(n.next) == null)
            { Debug.LogError($"[Dialogue] '{s.id}': node '{n.id}' → unknown next '{n.next}'"); ok = false; }
            if (n.choices == null) continue;
            foreach (var ch in n.choices)
            {
                if (ch == null) continue;
                if (!string.IsNullOrEmpty(ch.next) && s.Get(ch.next) == null)
                { Debug.LogError($"[Dialogue] '{s.id}': choice '{ch.text}' → unknown next '{ch.next}'"); ok = false; }
            }
        }
        return ok;
    }
}

// ─────────────────────────────────────────────────────────────────────────────
// JSON transfer objects for the Resources/Dialogues override path (DESIGN.md §1.5).
//
// Why not JsonUtility.FromJson<DialogueScript> straight onto the model:
//  • JsonUtility does NOT run field initializers, so a JSON object without a
//    "conditions"/"onEnter"/"choices"/"nodes" key would come back with a NULL List<T>
//    (the model guarantees non-null lists everywhere else);
//  • enum handling in JsonUtility is integer-based in practice, while DESIGN.md §1.5
//    fixes the hand-editable format as enum NAME strings ("TrustInRange"). The DTOs keep
//    those fields as strings and parse them, so BOTH names and raw ints load.
// The runtime model types stay exactly as specified in DESIGN.md §1 — only the wire
// format lives here.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>Wire form of <see cref="DialogueScript"/>: one file = one script.</summary>
[Serializable]
sealed class JsonScript
{
    public string id;
    public string defaultSpeaker;
    public bool noHistory;
    public List<JsonNode> nodes = new List<JsonNode>();

    public static JsonScript From(DialogueScript s)
    {
        var j = new JsonScript { id = s.id, defaultSpeaker = s.defaultSpeaker, noHistory = s.noHistory };
        if (s.nodes != null)
            foreach (var n in s.nodes)
                if (n != null) j.nodes.Add(JsonNode.From(n));
        return j;
    }

    public DialogueScript ToScript(string scriptId, string resourceHint)
    {
        var s = new DialogueScript
        {
            id = scriptId,
            defaultSpeaker = defaultSpeaker,
            noHistory = noHistory,
        };
        for (int i = 0; i < nodes.Count; i++)
        {
            var n = nodes[i];
            if (n == null) { Debug.LogError($"[Dialogue] {resourceHint}.json: null node #{i} → skipped"); continue; }
            s.nodes.Add(n.ToNode(scriptId, resourceHint));
        }
        return s;
    }
}

[Serializable]
sealed class JsonNode
{
    public string id;
    public string speaker;
    public string text;
    public string portrait;
    public string colorHex;
    public List<JsonCondition> conditions = new List<JsonCondition>();
    public List<JsonEffect> onEnter = new List<JsonEffect>();
    public string next;
    public List<JsonChoice> choices = new List<JsonChoice>();

    public static JsonNode From(DialogueNode n)
    {
        var j = new JsonNode
        {
            id = n.id, speaker = n.speaker, text = n.text, portrait = n.portrait,
            colorHex = n.colorHex, next = n.next,
        };
        if (n.conditions != null) foreach (var c in n.conditions) if (c != null) j.conditions.Add(JsonCondition.From(c));
        if (n.onEnter != null) foreach (var e in n.onEnter) if (e != null) j.onEnter.Add(JsonEffect.From(e));
        if (n.choices != null) foreach (var ch in n.choices) if (ch != null) j.choices.Add(JsonChoice.From(ch));
        return j;
    }

    public DialogueNode ToNode(string scriptId, string resourceHint)
    {
        var n = new DialogueNode
        {
            id = string.IsNullOrEmpty(id) ? "json_node" : id,
            speaker = speaker, text = text, portrait = portrait, colorHex = colorHex, next = next,
        };
        if (conditions != null)
            for (int i = 0; i < conditions.Count; i++)
            {
                var c = JsonCondition.To(conditions[i], scriptId, resourceHint, n.id);
                if (c != null) n.conditions.Add(c);
            }
        if (onEnter != null)
            for (int i = 0; i < onEnter.Count; i++)
            {
                var e = JsonEffect.To(onEnter[i], resourceHint, n.id);
                if (e != null) n.onEnter.Add(e);
            }
        if (choices != null)
            for (int i = 0; i < choices.Count; i++)
            {
                var ch = choices[i];
                if (ch == null) continue;
                var d = new DialogueChoice { text = ch.text, next = ch.next };
                if (ch.conditions != null)
                    for (int k = 0; k < ch.conditions.Count; k++)
                    {
                        var c = JsonCondition.To(ch.conditions[k], scriptId, resourceHint, n.id);
                        if (c != null) d.conditions.Add(c);
                    }
                if (ch.effects != null)
                    for (int k = 0; k < ch.effects.Count; k++)
                    {
                        var e = JsonEffect.To(ch.effects[k], resourceHint, n.id + ".choice" + i);
                        if (e != null) d.effects.Add(e);
                    }
                n.choices.Add(d);
            }
        return n;
    }
}

[Serializable]
sealed class JsonChoice
{
    public string text;
    public string next;
    public List<JsonCondition> conditions = new List<JsonCondition>();
    public List<JsonEffect> effects = new List<JsonEffect>();

    public static JsonChoice From(DialogueChoice ch)
    {
        var j = new JsonChoice { text = ch.text, next = ch.next };
        if (ch.conditions != null) foreach (var c in ch.conditions) if (c != null) j.conditions.Add(JsonCondition.From(c));
        if (ch.effects != null) foreach (var e in ch.effects) if (e != null) j.effects.Add(JsonEffect.From(e));
        return j;
    }
}

/// <summary>
/// Tolerant enum parsing for the JSON wire format: accepts an enum NAME string
/// ("TrustInRange", case-insensitive) as DESIGN.md §1.5 documents, and also a raw
/// integer, because JsonUtility itself writes/reads enums as numbers.
/// </summary>
static class JsonEnum
{
    public static bool TryParse<T>(string value, out T result) where T : struct, Enum
    {
        result = default;
        if (string.IsNullOrEmpty(value)) return false;
        if (Enum.TryParse(value, true, out result)) return true;
        if (int.TryParse(value, out int raw) && Enum.IsDefined(typeof(T), raw))
        {
            result = (T)Enum.ToObject(typeof(T), raw);
            return true;
        }
        return false;
    }
}

[Serializable]
sealed class JsonCondition
{
    public string kind;
    public string key;
    public int min;
    public int max;               // 0/absent → ∞
    public string questState;
    public bool negate;

    public static JsonCondition From(DialogueCondition c) => new JsonCondition
    {
        kind = c.kind.ToString(),
        key = c.key,
        min = c.min,
        max = c.max,
        questState = c.questState.ToString(),
        negate = c.negate,
    };

    public static DialogueCondition To(JsonCondition j, string scriptId, string resourceHint, string nodeId)
    {
        if (j == null) return null;
        if (!JsonEnum.TryParse(j.kind, out CondKind kind))
        {
            Debug.LogWarning($"[Dialogue] {resourceHint}.json node '{nodeId}': unknown condition kind '{j.kind}' → dropped");
            return null;
        }
        if (kind == CondKind.Callback)
        {
            Debug.LogWarning($"[Dialogue] '{scriptId}': condition kind {kind} ignored in JSON (delegate not serializable) — {resourceHint}.json node '{nodeId}'");
            return null;
        }
        int max = j.max <= 0 ? int.MaxValue : j.max;   // JsonUtility leaves an absent int at 0; §2 says max = ∞
        string key = j.key;
        if (kind == CondKind.Flag && !string.IsNullOrEmpty(key) && key.StartsWith(DialogueFlags.FlagPrefix))
            key = key.Substring(DialogueFlags.FlagPrefix.Length);   // tolerate a prefixed name in hand-written JSON
        return new DialogueCondition(kind, key, j.min, max,
            JsonEnum.TryParse(j.questState, out QState qs) ? qs : QState.Locked, j.negate);
    }
}

[Serializable]
sealed class JsonEffect
{
    public string kind;
    public string s;
    public int i;

    public static JsonEffect From(DialogueEffect e) => new JsonEffect { kind = e.kind.ToString(), s = e.s, i = e.i };

    public static DialogueEffect To(JsonEffect j, string resourceHint, string where)
    {
        if (j == null) return null;
        if (!JsonEnum.TryParse(j.kind, out EffectKind kind))
        {
            Debug.LogWarning($"[Dialogue] {resourceHint}.json '{where}': unknown effect kind '{j.kind}' → dropped");
            return null;
        }
        if (kind == EffectKind.Callback || kind == EffectKind.RunOnCloseAction)
        {
            Debug.LogWarning($"[Dialogue] effect kind {kind} ignored in JSON (delegate not serializable) — {resourceHint}.json '{where}'");
            return null;
        }
        return new DialogueEffect(kind, j.s, j.i);
    }
}
