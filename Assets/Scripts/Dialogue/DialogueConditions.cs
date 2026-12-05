using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Stateless evaluator of <see cref="DialogueCondition"/> (DESIGN.md §2).
///
/// <paramref name="seenSnapshot"/> is the value of <c>seen.&lt;script.id&gt;</c> captured at
/// <see cref="DialogueRunner.Start"/> BEFORE the increment, so all nodes of one run agree on
/// "which visit is this" even though the counter already moved (DESIGN.md §1.2 step 1, §1.4).
/// Pass 0 for scripts built with noHistory / outside a runner.
/// </summary>
public static class DialogueConditions
{
    /// <summary>False when the list exists but no element passed. Empty/null list = true (Always).</summary>
    public static bool AllPass(List<DialogueCondition> list, int seenSnapshot)
    {
        if (list == null || list.Count == 0) return true;
        for (int i = 0; i < list.Count; i++)
            if (!Pass(list[i], seenSnapshot)) return false;
        return true;
    }

    public static bool AllPass(List<DialogueCondition> list) => AllPass(list, 0);

    public static bool Pass(DialogueCondition c, int seenSnapshot)
    {
        if (c == null) return true;
        bool r = Eval(c, seenSnapshot);
        return c.negate ? !r : r;
    }

    public static bool Pass(DialogueCondition c) => Pass(c, 0);

    static bool Eval(DialogueCondition c, int seenSnapshot)
    {
        switch (c.kind)
        {
            case CondKind.Always:
                return true;

            case CondKind.TrustInRange:
                return InRange(TrustSystem.Trust, c.min, c.max);

            case CondKind.QuestState:
                if (string.IsNullOrEmpty(c.key))
                {
                    Debug.LogWarning("[Dialogue] QuestState condition without questId → false");
                    return false;
                }
                return QuestSystem.State(c.key) == c.questState;

            case CondKind.Flag:
                // DESIGN.md table: true when GetFlag(key) == !negate — which is exactly
                // "Eval returns GetFlag(key), Pass flips it when negate", so nothing special here.
                return DialogueFlags.GetFlag(c.key);

            case CondKind.SeenCount:
                return InRange(seenSnapshot, c.min, c.max);

            case CondKind.RepeatCount:
                return InRange(DialogueFlags.Counter(c.key), c.min, c.max);

            case CondKind.Callback:
                if (c.check == null) return true; // lost on the JSON path — the loader already warned
                try { return c.check(); }
                catch (System.Exception e)
                {
                    Debug.LogError($"[Dialogue] Callback condition threw: {e.Message}");
                    return false;
                }

            default:
                Debug.LogWarning($"[Dialogue] Unknown CondKind {c.kind} → false");
                return false;
        }
    }

    /// <summary>min inclusive, max exclusive (int.MaxValue = ∞).</summary>
    static bool InRange(int v, int min, int max) => v >= min && (max == int.MaxValue || v < max);
}
