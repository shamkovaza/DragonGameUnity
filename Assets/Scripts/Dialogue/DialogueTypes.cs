// Enums of the dialogue data model (DESIGN.md §2, §3).
// Placed in its own file per the t2 contract; DESIGN.md §0 grouped them together
// with the model classes in DialogueData.cs — the grouping is cosmetic, the type
// names and members are exactly as specified.

/// <summary>Condition kinds understood by <see cref="DialogueConditions.Pass"/>. DESIGN.md §2.</summary>
public enum CondKind
{
    /// <summary>Always true. An empty condition list is equivalent to this.</summary>
    Always,
    /// <summary>min &lt;= TrustSystem.Trust &lt; max.</summary>
    TrustInRange,
    /// <summary>QuestSystem.State(key) == questState (negate → inequality).</summary>
    QuestState,
    /// <summary>DialogueFlags.GetFlag(key). key is the bare name, WITHOUT the "flag." prefix.</summary>
    Flag,
    /// <summary>min &lt;= seen.&lt;scriptId&gt; &lt; max, using the snapshot taken at Start().</summary>
    SeenCount,
    /// <summary>min &lt;= DialogueFlags.Counter(key) &lt; max. key is a full "rep.&lt;sid&gt;.&lt;nid&gt;" key.</summary>
    RepeatCount,
    /// <summary>check() — code-only, dropped by the JSON path.</summary>
    Callback,
}

/// <summary>Effect kinds understood by <see cref="DialogueEffects.Apply"/>. DESIGN.md §3.</summary>
public enum EffectKind
{
    /// <summary>i = delta, s = reason → TrustSystem.Add.</summary>
    AddTrust,
    /// <summary>s = flag name (bare), i = 0/1 → DialogueFlags.SetFlag.</summary>
    SetFlag,
    /// <summary>s = questId → QuestSystem.SetAvailable.</summary>
    QuestSetAvailable,
    /// <summary>s = questId → QuestSystem.Start.</summary>
    QuestStart,
    /// <summary>s = questId, i = n (0 is treated as 1) → QuestSystem.AddProgress.</summary>
    QuestAddProgress,
    /// <summary>s = reason (unused), action → run when the SCRIPT closes. Code-only.</summary>
    RunOnCloseAction,
    /// <summary>s = scriptId → request that script after the current one closes.</summary>
    RunOnCloseScript,
    /// <summary>action → run immediately (sound/animation). Code-only.</summary>
    Callback,
}
