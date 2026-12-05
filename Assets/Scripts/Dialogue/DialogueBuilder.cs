using System;
using System.Collections.Generic;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// Fluent builder for dialogue scripts (DESIGN.md §1.6). This is the primary
// authoring path ("источник истины №1 — код"); the JSON override path
// (Resources/Dialogues) is the fallback.
//
//   var s = new DScript("elder.main", "Старейшина Борин");
//   s.Node("n_first", "…").IfTrust(0, 20).IfFirstVisit().Flag("spoke_elder_once").Trust(3, "…");
//   s.Node("n_sit", "…").IfTrust(0, 20).IfSeenAtLeast(1)
//     .Choice("Медленно лечь у огня").Trust(3, "…").Flag("elder_sat").End();
//   DialogueDatabase.Register(s.Build());
//
// Build() seals the script and throws InvalidOperationException on duplicate node
// ids or dangling `next` targets, so typos fail early and loudly instead of
// silently truncating a conversation at runtime (DESIGN.md §1.6 end).
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Shared fluent implementation of conditions + effects for both nodes and choices.
/// Subclasses only differ in which lists they write and what they return for chaining.
/// </summary>
public abstract class DTarget<TSelf> where TSelf : class
{
    protected abstract List<DialogueCondition> Conditions { get; }
    protected abstract List<DialogueEffect> Effects { get; }
    /// <summary>Owning script id — needed to build full "rep.&lt;sid&gt;.&lt;nid&gt;" keys.</summary>
    protected abstract string ScriptId { get; }

    protected TSelf Self => this as TSelf;

    // — conditions (AND between them; min inclusive, max exclusive) —

    public TSelf IfTrust(int minIncl, int maxExcl = int.MaxValue)
    { Conditions.Add(DialogueCondition.Trust(minIncl, maxExcl)); return Self; }

    public TSelf IfQuest(string questId, QState state, bool negate = false)
    { Conditions.Add(DialogueCondition.Quest(questId, state, negate)); return Self; }

    /// <summary>shouldBeSet=false → the flag must NOT be set (encoded as negate:true).</summary>
    public TSelf IfFlag(string flag, bool shouldBeSet = true)
    { Conditions.Add(DialogueCondition.Flag(flag, shouldBeSet)); return Self; }

    /// <summary>seen.&lt;scriptId&gt; at the moment the script OPENED (DESIGN.md §2, seenSnapshot).</summary>
    public TSelf IfSeen(int minIncl, int maxExcl = int.MaxValue)
    { Conditions.Add(DialogueCondition.Seen(minIncl, maxExcl)); return Self; }

    /// <summary>How many times a node has been shown. Pass the node's id (usually your own).</summary>
    public TSelf IfRep(string nodeId, int minIncl, int maxExcl = int.MaxValue)
    { Conditions.Add(DialogueCondition.Repeat(DialogueFlags.RepeatKey(ScriptId, nodeId), minIncl, maxExcl)); return Self; }

    /// <summary>Code-only predicate; the JSON path drops it (with a warning).</summary>
    public TSelf If(Func<bool> predicate)
    {
        if (predicate == null) throw new ArgumentNullException(nameof(predicate));
        Conditions.Add(DialogueCondition.Callback(predicate));
        return Self;
    }

    /// <summary>Sugar: the script has never been opened before this run — IfSeen(0, 1).</summary>
    public TSelf IfFirstVisit() => IfSeen(0, 1);

    /// <summary>Sugar: the script was opened at least <paramref name="times"/> times — IfSeen(times).</summary>
    public TSelf IfSeenAtLeast(int times) => IfSeen(times);

    public TSelf IfNotQuest(string questId, QState state) => IfQuest(questId, state, negate: true);

    // — effects (node: applied on ENTER; choice: applied on CONFIRM) —

    /// <summary>TrustSystem.Add(delta, reason). Clamping 0..100 is TrustSystem's job.</summary>
    public TSelf Trust(int delta, string reason = "диалог")
    { Effects.Add(DialogueEffect.Trust(delta, reason)); return Self; }

    public TSelf Flag(string flag, bool value = true)
    { Effects.Add(DialogueEffect.Flag(flag, value)); return Self; }

    public TSelf QuestAvailable(string questId)
    { Effects.Add(DialogueEffect.QuestAvailable(questId)); return Self; }

    public TSelf QuestStart(string questId)
    { Effects.Add(DialogueEffect.QuestStart(questId)); return Self; }

    public TSelf QuestProgress(string questId, int n = 1)
    { Effects.Add(DialogueEffect.QuestProgress(questId, n)); return Self; }

    /// <summary>Immediate effect (sound/animation) — code-only. DESIGN.md: DNode.OnEnter(callback).</summary>
    public TSelf OnEnter(Action callback)
    { Effects.Add(DialogueEffect.Immediate(callback)); return Self; }

    /// <summary>Run the callback when the SCRIPT closes (replacement for the old `after = () =&gt; …`). Code-only.</summary>
    public TSelf OnClose(Action callback)
    { Effects.Add(DialogueEffect.OnCloseEffect(callback)); return Self; }

    /// <summary>Open another script after this one closes (JSON-able continuation).</summary>
    public TSelf OnCloseScript(string scriptId)
    { Effects.Add(DialogueEffect.OnCloseScriptEffect(scriptId)); return Self; }
}

/// <summary>Fluent handle on one <see cref="DialogueChoice"/>.</summary>
public sealed class DChoice : DTarget<DChoice>
{
    readonly DialogueChoice c;
    readonly string scriptId;

    internal DChoice(DialogueChoice choice, string ownerScriptId)
    {
        c = choice;
        scriptId = ownerScriptId;
    }

    protected override List<DialogueCondition> Conditions => c.conditions;
    protected override List<DialogueEffect> Effects => c.effects;
    protected override string ScriptId => scriptId;

    /// <summary>Node to show after this choice.</summary>
    public DChoice Then(string nextId) { c.next = nextId; return this; }

    /// <summary>End of script after this choice (next = null).</summary>
    public DChoice End() { c.next = null; return this; }

    /// <summary>The underlying data object (rarely needed).</summary>
    public DialogueChoice Data => c;
}

/// <summary>Fluent handle on one <see cref="DialogueNode"/>.</summary>
public sealed class DNode : DTarget<DNode>
{
    readonly DialogueNode n;
    readonly string scriptId;

    internal DNode(DialogueNode node, string ownerScriptId)
    {
        n = node;
        scriptId = ownerScriptId;
    }

    protected override List<DialogueCondition> Conditions => n.conditions;
    protected override List<DialogueEffect> Effects => n.onEnter;
    protected override string ScriptId => scriptId;

    public string Id => n.id;
    public DialogueNode Data => n;

    /// <summary>Speaker for this node; null → script.defaultSpeaker.</summary>
    public DNode Say(string speaker) { n.speaker = speaker; return this; }

    public DNode Text(string text) { n.text = text; return this; }

    /// <summary>"#RRGGBB" name colour; null → DialogueUI default.</summary>
    public DNode Color(string hex) { n.colorHex = hex; return this; }

    /// <summary>Reserved for a future UI version — not rendered in v1.</summary>
    public DNode Portrait(string path) { n.portrait = path; return this; }

    // — transitions —

    public DNode Then(string nextId) { n.next = nextId; return this; }

    /// <summary>Linear chain helper: Then(nextId) and returns that node's builder.</summary>
    public DNode ThenNode(DScript owner, string nextId, string text = null, string speaker = null)
    {
        n.next = nextId;
        return owner.Node(nextId, text, speaker);
    }

    /// <summary>End of the linear chain (next = null).</summary>
    public DNode End() { n.next = null; return this; }

    /// <summary>Appends a choice to THIS node. Non-empty choices = the runner waits for input (§1.2).</summary>
    public DChoice Choice(string text, string nextId = null)
    {
        var ch = new DialogueChoice { text = text, next = nextId };
        n.choices.Add(ch);
        return new DChoice(ch, scriptId);
    }
}

/// <summary>Fluent handle on one <see cref="DialogueScript"/>: the authoring entry point.</summary>
public sealed class DScript
{
    readonly DialogueScript s = new DialogueScript();
    readonly List<string> order = new List<string>();

    public DScript(string id, string defaultSpeaker = null)
    {
        if (string.IsNullOrEmpty(id)) throw new ArgumentException("dialogue script id must not be empty", nameof(id));
        s.id = id;
        s.defaultSpeaker = defaultSpeaker;
    }

    public string Id => s.id;

    /// <summary>The half-built script. Use it to register before Build() only if you must; Build() validates.</summary>
    public DialogueScript Data => s;

    /// <summary>Legacy shim mode: this script must not touch seen.*/rep.* counters.</summary>
    public DScript NoHistory() { s.noHistory = true; return this; }

    public DScript Speaker(string defaultSpeaker) { s.defaultSpeaker = defaultSpeaker; return this; }

    /// <summary>Appends a node at the END of the list — declaration order IS entry priority (§1.1).</summary>
    public DNode Node(string nodeId, string text = null, string speaker = null)
    {
        if (string.IsNullOrEmpty(nodeId)) throw new ArgumentException($"node id must not be empty in script '{s.id}'", nameof(nodeId));
        var n = new DialogueNode { id = nodeId, text = text, speaker = speaker };
        s.nodes.Add(n);
        order.Add(nodeId);
        return new DNode(n, s.id);
    }

    /// <summary>True when a node with this id was already declared in this script.</summary>
    public bool HasNode(string nodeId) => s.Get(nodeId) != null;

    /// <summary>Validates and seals the script. Throws InvalidOperationException on structural errors.</summary>
    public DialogueScript Build()
    {
        if (s.nodes == null || s.nodes.Count == 0)
            throw new InvalidOperationException($"[{nameof(DScript)}:{s.id}] script has no nodes");

        var errors = new List<string>();

        // 1) duplicate node ids
        var seen = new HashSet<string>();
        foreach (var n in s.nodes)
        {
            if (n == null) { errors.Add("null node in list"); continue; }
            if (string.IsNullOrEmpty(n.id)) errors.Add("node with empty id");
            else if (!seen.Add(n.id)) errors.Add($"duplicate node id '{n.id}'");
        }

        // 2) dangling transitions (node.next / choice.next must exist in the script or be null)
        foreach (var n in s.nodes)
        {
            if (n == null) continue;
            if (!string.IsNullOrEmpty(n.next) && s.Get(n.next) == null)
                errors.Add($"node '{n.id}' → unknown next '{n.next}'");
            if (n.choices == null) continue;
            for (int i = 0; i < n.choices.Count; i++)
            {
                var ch = n.choices[i];
                if (ch == null) { errors.Add($"node '{n.id}' has a null choice #{i}"); continue; }
                if (string.IsNullOrEmpty(ch.text)) errors.Add($"node '{n.id}' choice #{i} has empty text");
                if (!string.IsNullOrEmpty(ch.next) && s.Get(ch.next) == null)
                    errors.Add($"node '{n.id}' choice '{ch.text}' → unknown next '{ch.next}'");
            }
        }

        if (errors.Count > 0)
            throw new InvalidOperationException(
                $"[{nameof(DScript)}:{s.id}] invalid script ({errors.Count} problem(s)):\n  - " +
                string.Join("\n  - ", errors));

        return s;
    }

    /// <summary>
    /// Builds the throwaway script behind the legacy <c>DialogueUI.Talk(who, lines, done)</c> shim
    /// (DESIGN.md §4): id "$inline", noHistory, one node per line chained n0→n1→…→null, and the
    /// `done` callback attached to n0 as a single RunOnCloseAction.
    /// </summary>
    public static DialogueScript Inline(string who, IList<string> lines, Action done = null)
    {
        var s = new DScript("$inline", who).NoHistory();
        if (lines == null || lines.Count == 0) { s.Node("n0", string.Empty).End(); return s.Build(); }

        for (int i = 0; i < lines.Count; i++)
        {
            var n = s.Node("n" + i, lines[i]);
            if (i == 0 && done != null) n.OnClose(done);
            if (i < lines.Count - 1) n.Then("n" + (i + 1));
            else n.End();
        }
        return s.Build();
    }
}
