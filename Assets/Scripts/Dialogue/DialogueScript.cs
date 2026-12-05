using System;
using System.Collections.Generic;

// ─────────────────────────────────────────────────────────────────────────────
// DialogueScript / DialogueNode / DialogueChoice — the data model (DESIGN.md §1.1–§1.3).
// File placement: t2 names DialogueScript.cs, DESIGN.md §0 grouped these into
// DialogueData.cs together with the enum/condition/effect types; the enums moved to
// DialogueTypes.cs, conditions/effects to their evaluator files. Type and member
// names are exactly as specified — the split is cosmetic for Unity (no namespaces).
//
// Every type is [Serializable] in the GLOBAL namespace (like the rest of this
// project) so the JSON override path (DESIGN.md §1.5) can round-trip it. The shape is
// deliberately flat (List<T> + string ids instead of Dictionary) — that is what
// JsonUtility can serialize without a hand-written parser.
//
// NOTE on the JSON path: DialogueDatabase loads DTO classes and converts them into the
// types below, so lists here are always non-null after loading. Readers are still
// written null-tolerant (DialogueConditions.AllPass / DialogueEffects.ApplyAll).
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>A dialogue option (the dragon's body reactions, mostly). DESIGN.md §1.3.</summary>
[Serializable]
public sealed class DialogueChoice
{
    /// <summary>Label, infinitive, no trailing dot: «Промолчать», «Рыкнуть в ответ» (DESIGN.md §6).</summary>
    public string text;
    /// <summary>Node id after the choice, or null = end of script.</summary>
    public string next;
    /// <summary>Failing conditions HIDE the choice; they never block the node itself.</summary>
    public List<DialogueCondition> conditions = new List<DialogueCondition>();
    /// <summary>Applied when the choice is confirmed (DESIGN.md §3, last bullet).</summary>
    public List<DialogueEffect> effects = new List<DialogueEffect>();

    public override string ToString() => $"\"{text}\" → {next ?? "END"}";
}

/// <summary>One line of dialogue, optionally with choices. DESIGN.md §1.2.</summary>
[Serializable]
public sealed class DialogueNode
{
    /// <summary>Unique inside the owning script.</summary>
    public string id;
    /// <summary>null → <see cref="DialogueScript.defaultSpeaker"/> (resolved by DialogueRunner.EffectiveSpeaker).</summary>
    public string speaker;
    /// <summary>The line itself.</summary>
    public string text;
    /// <summary>RESERVED for a later UI version; never rendered in v1. Keep null.</summary>
    public string portrait;
    /// <summary>"#RRGGBB" for the speaker name; null → DialogueUI default (#FFBF59).</summary>
    public string colorHex;
    /// <summary>Node visibility gate (AND between the entries).</summary>
    public List<DialogueCondition> conditions = new List<DialogueCondition>();
    /// <summary>Effects applied on entering the node, after its conditions passed.</summary>
    public List<DialogueEffect> onEnter = new List<DialogueEffect>();
    /// <summary>Next node id, or null = end of the linear chain.</summary>
    public string next;
    /// <summary>Empty = plain line. Non-empty with ≥1 visible choice = the runner waits for Choose().</summary>
    public List<DialogueChoice> choices = new List<DialogueChoice>();

    /// <summary>Any authored choice at all, ignoring conditions (visible ones: DialogueRunner.HasChoices).
    /// DESIGN.md §1.2: a node whose choices are ALL hidden behaves as a linear node.</summary>
    public bool HasAuthoredChoices => choices != null && choices.Count > 0;

    public override string ToString() => $"{id}: {text}";
}

/// <summary>A named, ordered list of nodes. DESIGN.md §1.1.</summary>
[Serializable]
public sealed class DialogueScript
{
    /// <summary>e.g. "elder.main", "mila.flee", "altar.awaken.pond".</summary>
    public string id;
    /// <summary>Nodes inherit it when node.speaker == null.</summary>
    public string defaultSpeaker;
    /// <summary>true → this run leaves no persistent trace at all (seen.* and rep.*); the legacy Talk shim uses it.</summary>
    public bool noHistory;
    /// <summary>Declaration order IS entry priority (first node whose conditions pass starts the script).</summary>
    public List<DialogueNode> nodes = new List<DialogueNode>();

    /// <summary>Linear search by node id; null when absent. Node counts are single-digit, so a dictionary is not worth it.</summary>
    public DialogueNode Get(string nodeId)
    {
        if (nodes == null || string.IsNullOrEmpty(nodeId)) return null;
        for (int i = 0; i < nodes.Count; i++)
            if (nodes[i] != null && nodes[i].id == nodeId) return nodes[i];
        return null;
    }

    public int NodeCount => nodes == null ? 0 : nodes.Count;

    /// <summary>True when no node can start right now (DESIGN.md §1.1: such a script does not open at all).</summary>
    public bool AnyNodeStartable()
    {
        int seen = DialogueFlags.Seen(id);
        if (nodes == null) return false;
        for (int i = 0; i < nodes.Count; i++)
            if (nodes[i] != null && DialogueConditions.AllPass(nodes[i].conditions, seen)) return true;
        return false;
    }
}
