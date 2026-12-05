using System;
using System.Collections.Generic;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// Notification sink for a dialogue run (task t2: "ядро не обращается к UI
// напрямую"). DESIGN.md §8 drives the UI pull-style (DialogueUI reads
// ActiveRunner.Current / VisibleChoices), so the view is OPTIONAL: every member
// is called only when one is attached, and a null view makes a run a pure
// state machine + Debug.Log. ui-dev may subscribe to the runner events instead
// of (or on top of) polling.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>Implemented by anything that renders a dialogue (DialogueUI, a debug logger, tests).</summary>
public interface IDialogueView
{
    /// <summary>A node became current and is ready to render (typewriter starts here).</summary>
    void ShowNode(DialogueNode node, DialogueScript script);
    /// <summary>Visible choices of the current node changed / became available. Empty list = linear mode.</summary>
    void ShowChoices(DialogueNode node, IReadOnlyList<DialogueChoice> visibleChoices);
    /// <summary>next == null was reached: the run is over, nothing more will be shown. Finalize before Close().</summary>
    void OnScriptFinished(DialogueScript script);
    /// <summary>The run was closed and its queued RunOnClose* effects have been executed.</summary>
    void OnScriptClosed(DialogueScript script);
}

/// <summary>
/// Fallback view used by <see cref="DialogueDatabase.Start(string, IDialogueView)"/> when no UI is
/// connected yet: logs instead of drawing, so starting a dialogue is a safe no-op (t2 readiness).
/// </summary>
public sealed class DialogueLogView : IDialogueView
{
    public static readonly DialogueLogView Instance = new DialogueLogView();

    public void ShowNode(DialogueNode node, DialogueScript script)
    {
        if (node == null) return;
        Debug.Log($"[Dialogue] {script?.id}/{node.id} «{Speaker(node, script)}»: {node.text}");
    }

    public void ShowChoices(DialogueNode node, IReadOnlyList<DialogueChoice> visibleChoices)
    {
        if (node == null || visibleChoices == null || visibleChoices.Count == 0) return;
        for (int i = 0; i < visibleChoices.Count; i++)
            Debug.Log($"[Dialogue]   choice {i + 1}: {visibleChoices[i].text} → {visibleChoices[i].next ?? "END"}");
    }

    public void OnScriptFinished(DialogueScript script) => Debug.Log($"[Dialogue] finished '{script?.id}'");
    public void OnScriptClosed(DialogueScript script) => Debug.Log($"[Dialogue] closed '{script?.id}'");

    static string Speaker(DialogueNode n, DialogueScript s) =>
        string.IsNullOrEmpty(n.speaker) ? (s == null ? "?" : s.defaultSpeaker) : n.speaker;
}

/// <summary>
/// State machine of ONE run of one <see cref="DialogueScript"/> (DESIGN.md §8).
/// Pure logic: it reads TrustSystem / QuestSystem / DialogueFlags and pushes state
/// to an optional <see cref="IDialogueView"/>. It never touches DialogueUI.
///
/// Lifecycle: new DialogueRunner(script) → Start() → (Next() | Choose(i))* →
/// Finished == true → Close(). Deferred RunOnClose* effects run in Close() only,
/// in enqueue order, exactly once.
/// </summary>
public sealed class DialogueRunner
{
    readonly DialogueScript script;
    readonly List<DialogueChoice> visible = new List<DialogueChoice>();
    readonly List<DeferredEffect> deferred = new List<DeferredEffect>();

    DialogueNode current;
    int seenSnapshot;
    bool started;
    bool shown;
    bool finished;
    bool closed;
    int walkBudget;

    // ── notifications (pull-based UI is the primary DESIGN contract; these are extra) ──

    /// <summary>Raised after a node is entered, with its visible choices. `view` is also notified.</summary>
    public event Action<DialogueNode> NodeShown;
    /// <summary>Raised when the current node has ≥1 visible choice (fires after NodeShown).</summary>
    public event Action<IReadOnlyList<DialogueChoice>> ChoiceShown;
    /// <summary>Raised once when the chain hit next == null. Named ScriptFinished because
    /// DESIGN.md §8 fixes <see cref="Finished"/> as a bool property (a member named Finished would collide).</summary>
    public event Action<DialogueScript> ScriptFinished;
    /// <summary>Raised at the end of Close(), after the deferred queue drained.</summary>
    public event Action<DialogueScript> ScriptClosed;

    /// <summary>Optional renderer. Null → the runner only logs through Debug (safe without UI).</summary>
    public IDialogueView View;

    public DialogueRunner(DialogueScript script)
    {
        this.script = script ?? throw new ArgumentNullException(nameof(script));
    }

    // ── public state (DESIGN.md §8) ─────────────────────────────────────────

    public DialogueScript Script => script;

    /// <summary>null before Start() and after Finish() (per DESIGN.md §8).</summary>
    public DialogueNode Current => current;

    /// <summary>Current node's choices filtered by conditions, in declaration order. Empty in linear mode.</summary>
    public IReadOnlyList<DialogueChoice> VisibleChoices => visible;

    public bool HasChoices => current != null && visible.Count > 0;

    /// <summary>True when the chain ended (next == null) or the script had no startable node.</summary>
    public bool Finished => finished;

    /// <summary>True after Close() ran (deferred effects are spent).</summary>
    public bool Closed => closed;

    /// <summary>Value of seen.&lt;script.id&gt; captured at Start() BEFORE the increment (DESIGN.md §1.4).</summary>
    public int SeenSnapshot => seenSnapshot;

    /// <summary>node.speaker ?? script.defaultSpeaker — one place for the §1.1 inheritance rule.</summary>
    public string CurrentSpeaker => EffectiveSpeaker(current);

    public string EffectiveSpeaker(DialogueNode node)
    {
        if (node == null) return script.defaultSpeaker;
        return string.IsNullOrEmpty(node.speaker) ? script.defaultSpeaker : node.speaker;
    }

    // ── lifecycle ───────────────────────────────────────────────────────────

    /// <summary>
    /// Entry resolution: the FIRST node in declaration order whose conditions all pass
    /// (DESIGN.md §1.1). Bumps seen.&lt;id&gt; on success (unless noHistory) after the snapshot.
    /// </summary>
    /// <returns>true when the first node is shown.</returns>
    public bool Start()
    {
        if (started)
        {
            Debug.LogWarning($"[Dialogue] Start() on an already started run of '{script.id}'");
            return current != null && !finished;
        }
        started = true;

        seenSnapshot = DialogueFlags.Seen(script.id);

        DialogueNode entry = null;
        if (script.nodes != null)
            for (int i = 0; i < script.nodes.Count; i++)
            {
                var n = script.nodes[i];
                if (n == null) continue;
                if (DialogueConditions.AllPass(n.conditions, seenSnapshot)) { entry = n; break; }
            }

        if (entry == null)
        {
            // Nothing to say: the script does not open, so seen must NOT be bumped (DESIGN.md §1.1/§1.4).
            finished = true;
            Debug.Log($"[Dialogue] '{script.id}': no node passed its conditions — script not started");
            return false;
        }

        if (!script.noHistory) DialogueFlags.BumpSeen(script.id); // conditions already saw the old value
        return Enter(entry);
    }

    /// <summary>
    /// Advances the linear chain from the current node, skipping nodes whose conditions fail
    /// (a failing node is TRANSPARENT: skipped, its onEnter not applied — DESIGN.md §1.2).
    /// Ignored while the current node is waiting for a choice.
    /// </summary>
    /// <returns>true = another node was shown; false = the script finished (see <see cref="Finished"/>).</returns>
    public bool Next()
    {
        if (!EnsureAdvanceable("Next")) return false;
        if (HasChoices)
        {
            Debug.LogWarning($"[Dialogue] Next() ignored on '{script.id}/{current.id}': the node is waiting for Choose()");
            return true;
        }
        return Walk(current.next);
    }

    /// <summary>
    /// Confirms the choice at index <paramref name="visibleIndex"/> of <see cref="VisibleChoices"/>:
    /// applies its effects, then walks its <c>next</c> (with condition-skipping) or finishes the script.
    /// </summary>
    public void Choose(int visibleIndex)
    {
        if (!EnsureAdvanceable("Choose")) return;
        if (visibleIndex < 0 || visibleIndex >= visible.Count)
        {
            Debug.LogError($"[Dialogue] Choose({visibleIndex}) out of range (0..{visible.Count - 1}) on '{script.id}/{current?.id}'");
            return;
        }
        var ch = visible[visibleIndex];
        if (ch == null) return;

        DialogueEffects.ApplyAll(ch.effects, EnqueueDeferred);
        Walk(ch.next);
    }

    /// <summary>
    /// Idempotent teardown: runs the queued RunOnClose* effects strictly in enqueue order
    /// (DESIGN.md §3) and clears the queue. Safe to call when the script never started or already finished.
    /// </summary>
    public void Close()
    {
        if (closed) return;
        closed = true;

        for (int i = 0; i < deferred.Count; i++)
        {
            var d = deferred[i];
            switch (d.kind)
            {
                case EffectKind.RunOnCloseAction:
                    if (d.action != null)
                    {
                        try { d.action(); }
                        catch (Exception e) { Debug.LogError($"[Dialogue] OnClose callback of '{script.id}' threw: {e.Message}"); }
                    }
                    break;
                case EffectKind.RunOnCloseScript:
                    DialogueDatabase.RequestScriptAfterClose(d.s);
                    break;
                default:
                    Debug.LogWarning($"[Dialogue] unexpected deferred kind {d.kind} in '{script.id}' → skipped");
                    break;
            }
        }
        deferred.Clear();
        current = null;
        visible.Clear();

        // A run that never displayed a node must not announce a close (Start() returned false →
        // nothing was open; DialogueUI never showed a panel).
        if (!shown) return;

        ScriptClosed?.Invoke(script);
        View?.OnScriptClosed(script);
    }

    // ── internals ───────────────────────────────────────────────────────────

    bool EnsureAdvanceable(string op)
    {
        if (!started) { Debug.LogError($"[Dialogue] {op}() before Start() on '{script.id}'"); return false; }
        if (finished || closed) { Debug.Log($"[Dialogue] {op}() on a finished/closed run of '{script.id}' → ignored"); return false; }
        if (current == null) { Debug.LogWarning($"[Dialogue] {op}() with no current node in '{script.id}' → ignored"); return false; }
        return true;
    }

    /// <summary>Follows a chain of <c>next</c> ids, entering the first node that passes its conditions.</summary>
    bool Walk(string nextId)
    {
        walkBudget = (script.nodes?.Count ?? 1) + 2; // guards against cyclic next-chains in hand-edited data
        var id = nextId;
        while (!string.IsNullOrEmpty(id))
        {
            var n = script.Get(id);
            if (n == null)
            {
                Debug.LogError($"[Dialogue] '{script.id}': unknown node id '{id}' → ending the run");
                break;
            }
            if (DialogueConditions.AllPass(n.conditions, seenSnapshot)) return Enter(n);
            id = n.next;              // transparent node: skip, do NOT apply its onEnter
            if (--walkBudget < 0)
            {
                Debug.LogError($"[Dialogue] '{script.id}': cyclic next-chain detected around '{id}' → ending the run");
                break;
            }
        }
        Finish();
        return false;
    }

    /// <summary>DESIGN.md §1.2 steps 2–4 for a node whose conditions have already passed.</summary>
    bool Enter(DialogueNode node)
    {
        current = node;
        shown = true;
        RebuildVisibleChoices(node);

        if (!script.noHistory)
            DialogueFlags.BumpCounter(DialogueFlags.RepeatKey(script.id, node.id));

        DialogueEffects.ApplyAll(node.onEnter, EnqueueDeferred);

        if (View == null) LogNode(node);   // no UI attached: the run must still be traceable (§9, safe no-op/log)

        NodeShown?.Invoke(node);
        View?.ShowNode(node, script);

        if (visible.Count > 0)
        {
            ChoiceShown?.Invoke(visible);
            View?.ShowChoices(node, visible);
            if (View == null) for (int i = 0; i < visible.Count; i++)
                    Debug.Log($"[Dialogue]   choice {i + 1}: {visible[i].text} → {visible[i].next ?? "END"}");
        }
        return true;
    }

    /// <summary>Headless mirror of DialogueLogView — only used when no view is attached.</summary>
    void LogNode(DialogueNode node)
        => Debug.Log($"[Dialogue] {script.id}/{node.id} «{EffectiveSpeaker(node)}»: {node.text}");

    /// <summary>Choice visibility is re-evaluated on entry only — the run is short and state may change mid-node.</summary>
    void RebuildVisibleChoices(DialogueNode node)
    {
        visible.Clear();
        if (node?.choices == null) return;
        for (int i = 0; i < node.choices.Count; i++)
        {
            var ch = node.choices[i];
            if (ch == null || string.IsNullOrEmpty(ch.text)) continue;
            if (DialogueConditions.AllPass(ch.conditions, seenSnapshot)) visible.Add(ch);
        }
    }

    void Finish()
    {
        if (finished) return;
        finished = true;
        current = null;              // DESIGN.md §8: Current is null after Finish
        visible.Clear();
        ScriptFinished?.Invoke(script);
        View?.OnScriptFinished(script);
    }

    void EnqueueDeferred(DeferredEffect d) => deferred.Add(d);

    /// <summary>Queued RunOnCloseScript ids handed to DialogueDatabase at Close(); exposed for tests/telemetry.</summary>
    public int PendingDeferredCount => deferred.Count;
}
