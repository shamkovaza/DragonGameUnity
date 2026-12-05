using System;
using System.Collections.Generic;

// ─────────────────────────────────────────────────────────────────────────────
// DialogueCondition — one visibility gate on a node or a choice (DESIGN.md §2).
// The kinds live in DialogueTypes.cs; the evaluator is DialogueConditions.cs
// (the file name follows DESIGN.md §0, the type name follows the t2 file list).
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// A condition. Meaning depends on <see cref="kind"/>; the numeric ones read
/// <see cref="min"/> (inclusive) / <see cref="max"/> (exclusive, int.MaxValue = ∞).
/// </summary>
[Serializable]
public sealed class DialogueCondition
{
    public CondKind kind;
    /// <summary>QuestState: questId | Flag: flag name (no prefix) | RepeatCount: full rep-key | SeenCount/Trust: null.</summary>
    public string key;
    /// <summary>Lower bound, inclusive (Trust / Seen / Repeat).</summary>
    public int min;
    /// <summary>Upper bound, EXCLUSIVE; int.MaxValue = ∞. The builder always writes it explicitly.</summary>
    public int max;
    /// <summary>Only for <see cref="CondKind.QuestState"/>.</summary>
    public QState questState;
    /// <summary>Invert the result (applies to every kind).</summary>
    public bool negate;
    /// <summary>Only for <see cref="CondKind.Callback"/> — never serialized (DESIGN.md §1.5: JSON drops it).</summary>
    [NonSerialized] public Func<bool> check;

    public DialogueCondition() { }

    public DialogueCondition(CondKind kind, string key = null, int min = 0, int max = int.MaxValue,
                             QState questState = QState.Locked, bool negate = false, Func<bool> check = null)
    {
        this.kind = kind;
        this.key = key;
        this.min = min;
        this.max = max;
        this.questState = questState;
        this.negate = negate;
        this.check = check;
    }

    // Factories used by the fluent builder (DESIGN.md §1.6).

    public static DialogueCondition Trust(int minIncl, int maxExcl) =>
        new DialogueCondition(CondKind.TrustInRange, null, minIncl, maxExcl);

    public static DialogueCondition Quest(string questId, QState state, bool negate = false) =>
        new DialogueCondition(CondKind.QuestState, questId, 0, int.MaxValue, state, negate);

    /// <summary>shouldBeSet=false → encoded as negate:true, per the DESIGN.md §2 table
    /// (<c>Flag</c> is true when <c>GetFlag(key) == !negate</c>).</summary>
    public static DialogueCondition Flag(string name, bool shouldBeSet = true) =>
        new DialogueCondition(CondKind.Flag, name, 0, int.MaxValue, QState.Locked, !shouldBeSet);

    public static DialogueCondition Seen(int minIncl, int maxExcl) =>
        new DialogueCondition(CondKind.SeenCount, null, minIncl, maxExcl);

    /// <summary><paramref name="fullCounterKey"/> = "rep.&lt;scriptId&gt;.&lt;nodeId&gt;" (see DialogueFlags.RepeatKey).</summary>
    public static DialogueCondition Repeat(string fullCounterKey, int minIncl, int maxExcl) =>
        new DialogueCondition(CondKind.RepeatCount, fullCounterKey, minIncl, maxExcl);

    public static DialogueCondition Callback(Func<bool> predicate) =>
        new DialogueCondition(CondKind.Callback, null, 0, int.MaxValue, QState.Locked, false, predicate);

    public override string ToString() =>
        $"{kind}(key={key}, min={min}, max={(max == int.MaxValue ? "∞" : max.ToString())}, qs={questState}, neg={negate})";
}
