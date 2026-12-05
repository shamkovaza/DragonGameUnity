using System;

// ─────────────────────────────────────────────────────────────────────────────
// DialogueEffect — one state mutation (DESIGN.md §3).
// Kinds live in DialogueTypes.cs; the applier is DialogueEffects.cs (file name per
// DESIGN.md §0, type name per the t2 file list). DeferredEffect (the RunOnClose*
// queue item) is declared in DialogueEffects.cs, as DESIGN.md §3 pins it there.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// An effect applied on node entry (<c>DialogueNode.onEnter</c>) or on choice
/// confirmation (<c>DialogueChoice.effects</c>). Which fields matter depends on
/// <see cref="kind"/> — see <see cref="DialogueEffects.Apply"/>.
/// </summary>
[Serializable]
public sealed class DialogueEffect
{
    public EffectKind kind;
    /// <summary>questId / flagName / reason / scriptId, depending on <see cref="kind"/>.</summary>
    public string s;
    /// <summary>delta / progress n / flag value, depending on <see cref="kind"/>.</summary>
    public int i;
    /// <summary>For <see cref="EffectKind.Callback"/> and <see cref="EffectKind.RunOnCloseAction"/> — never serialized.</summary>
    [NonSerialized] public Action action;

    public DialogueEffect() { }

    public DialogueEffect(EffectKind kind, string s = null, int i = 0, Action action = null)
    {
        this.kind = kind;
        this.s = s;
        this.i = i;
        this.action = action;
    }

    // Factories used by the fluent builder (DESIGN.md §1.6).

    public static DialogueEffect Trust(int delta, string reason) =>
        new DialogueEffect(EffectKind.AddTrust, reason, delta);

    public static DialogueEffect Flag(string name, bool value = true) =>
        new DialogueEffect(EffectKind.SetFlag, name, value ? 1 : 0);

    public static DialogueEffect QuestAvailable(string questId) =>
        new DialogueEffect(EffectKind.QuestSetAvailable, questId);

    public static DialogueEffect QuestStart(string questId) =>
        new DialogueEffect(EffectKind.QuestStart, questId);

    public static DialogueEffect QuestProgress(string questId, int n = 1) =>
        new DialogueEffect(EffectKind.QuestAddProgress, questId, n);

    /// <summary>Deferred: run <paramref name="callback"/> at DialogueRunner.Close(). Code-only.</summary>
    public static DialogueEffect OnCloseEffect(Action callback) =>
        new DialogueEffect(EffectKind.RunOnCloseAction, null, 0, callback);

    /// <summary>Deferred and JSON-able: open <paramref name="scriptId"/> after the current script closes.</summary>
    public static DialogueEffect OnCloseScriptEffect(string scriptId) =>
        new DialogueEffect(EffectKind.RunOnCloseScript, scriptId);

    /// <summary>Immediate side effect (sound/animation). Code-only.</summary>
    public static DialogueEffect Immediate(Action callback) =>
        new DialogueEffect(EffectKind.Callback, null, 0, callback);

    /// <summary>True when this kind must be executed at close time by the runner.</summary>
    public bool IsDeferred => kind == EffectKind.RunOnCloseAction || kind == EffectKind.RunOnCloseScript;

    public override string ToString() => $"{kind}(s={s}, i={i})";
}
