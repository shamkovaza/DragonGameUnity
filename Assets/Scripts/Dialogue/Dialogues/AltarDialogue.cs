using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// altar.* — реплики древних огней (DESIGN.md §7.4), migrated from Altar.cs's inline
// lists (task t4).
//
// Altar.cs still owns the GAMEPLAY (lit flag, flame light, RoarPulse, quest
// SetAvailable/Start/AddProgress) and picks the script id; the TEXTS and the trust
// reward are data here. Id table (§7.4):
//   altar.silent            roar at the north stone before the ember rite was given
//   altar.awaken.pond       pond altar lit for the first time   (+15 "алтарь у пруда пробуждён")
//   altar.awaken.north      north altar lit for the first time  (+20 "Пламя долины восстановлено")
//   altar.rekindle.pond     roar again while the pond quest is already Done
//   altar.rekindle.north    roar again while the ember quest is already Done
//   altar.touch.lit.pond / altar.touch.lit.north / altar.touch.cold.pond /
//   altar.touch.cold.north  the [E] interaction
//
// DEVIATION from §7.4 (intentional): the table lists ONE `altar.touch.cold`, but the
// scene has two Altar instances with different speakers ("алтарь у пруда" and "Последний
// Алтарь") sharing that text, so cold-touch is split by role like touch.lit already is.
// Otherwise a single registered script could only carry one of the two speakers.
//
// Speaker fidelity: the registered ids bake the scene's canonical names; if the inspector
// field differs, Ensure() re-registers this altar's ids with the actual name (the ids — and
// therefore any seen.* / rep.* keys — stay stable).
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>Code-authored content for the altar scripts. Class name is fixed by
/// DialogueDatabase.BuiltinTypeNames.</summary>
public static class AltarDialogues
{
    public const string SilentId = "altar.silent";
    public const string AwakenPondId = "altar.awaken.pond";
    public const string AwakenNorthId = "altar.awaken.north";
    public const string RekindlePondId = "altar.rekindle.pond";
    public const string RekindleNorthId = "altar.rekindle.north";
    public const string TouchColdPondId = "altar.touch.cold.pond";
    public const string TouchColdNorthId = "altar.touch.cold.north";
    public const string TouchLitPondId = "altar.touch.lit.pond";
    public const string TouchLitNorthId = "altar.touch.lit.north";

    /// <summary>Legacy quest/TrustSystem constants from Altar.cs (unchanged strings).</summary>
    public const string PondQuestId = "altar";
    public const string NorthQuestId = "ember";

    public const string PondName = "алтарь у пруда";
    public const string NorthName = "Последний Алтарь";

    /// <summary>Registry entry point: returns altar.awaken.pond and self-registers the rest
    /// (t2 binds ONE script per Build()).</summary>
    public static DialogueScript Build()
    {
        var first = BuildAwaken(false, PondName);
        DialogueDatabase.Register(BuildAwaken(true, NorthName));
        DialogueDatabase.Register(BuildSilent(NorthName));
        DialogueDatabase.Register(BuildRekindle(false, PondName));
        DialogueDatabase.Register(BuildRekindle(true, NorthName));
        DialogueDatabase.Register(BuildTouchCold(false, PondName));
        DialogueDatabase.Register(BuildTouchCold(true, NorthName));
        DialogueDatabase.Register(BuildTouchLit(false, PondName));
        DialogueDatabase.Register(BuildTouchLit(true, NorthName));
        return first;
    }

    static readonly System.Collections.Generic.Dictionary<string, string> applied =
        new System.Collections.Generic.Dictionary<string, string>();

    /// <summary>
    /// Re-registers the ids belonging to one altar instance when its inspector name differs
    /// from the canonical one (called from Altar.Start/Interact-on-demand).
    /// <para>
    /// Same registry check as VillagerDialogues.Ensure: DialogueDatabase.Reboot()/Clear() empties
    /// the registry without clearing this cache, so the guard must also prove the ids are present —
    /// otherwise a roar/touch after a reboot would talk with an unknown id (see t6).
    /// </para>
    /// </summary>
    public static void Ensure(string speaker, bool isFinal)
    {
        if (string.IsNullOrEmpty(speaker)) return;
        string key = isFinal ? "north" : "pond";
        if (applied.TryGetValue(key, out var known) && known == speaker && Registered(isFinal)) return;

        DialogueDatabase.Register(BuildAwaken(isFinal, speaker));
        DialogueDatabase.Register(BuildRekindle(isFinal, speaker));
        DialogueDatabase.Register(BuildTouchCold(isFinal, speaker));
        DialogueDatabase.Register(BuildTouchLit(isFinal, speaker));
        if (isFinal) DialogueDatabase.Register(BuildSilent(speaker));
        applied[key] = speaker;
    }

    // ── id selection (used by Altar.cs) ─────────────────────────────────────

    /// <summary>True when every id this instance's <see cref="Ensure"/> writes is actually in the
    /// registry. Needed because <see cref="DialogueDatabase.Reboot"/>/<see cref="DialogueDatabase.Clear"/>
    /// wipe the registry but cannot reset the static <see cref="applied"/> cache.</summary>
    static bool Registered(bool isFinal) =>
        DialogueDatabase.Has(RoarId(isFinal, true)) && DialogueDatabase.Has(RoarId(isFinal, false))
        && DialogueDatabase.Has(TouchId(isFinal, false)) && DialogueDatabase.Has(TouchId(isFinal, true));

    /// <summary>Roar: quest just completed → awaken; already Done → rekindle; "stone refuses"
    /// is handled by Altar.cs with <see cref="SilentId"/>.</summary>
    public static string RoarId(bool isFinal, bool justCompleted) => isFinal
        ? (justCompleted ? AwakenNorthId : RekindleNorthId)
        : (justCompleted ? AwakenPondId : RekindlePondId);

    /// <summary>[E]: cold stone invites a roar, lit stone comments on the flame.</summary>
    public static string TouchId(bool isFinal, bool lit) => lit
        ? (isFinal ? TouchLitNorthId : TouchLitPondId)
        : (isFinal ? TouchColdNorthId : TouchColdPondId);

    // ── builders ────────────────────────────────────────────────────────────

    /// <summary>«Камень молчит» — self-guarded: it must only open while the ember rite has not
    /// been given (QuestSystem.State("ember") is neither Active nor Done), the exact legacy gate.</summary>
    public static DialogueScript BuildSilent(string speaker)
    {
        var s = new DScript(SilentId, speaker);
        s.Node("n_silent", "Молчание камня. Этот огонь ждёт не твой голос…")
            .IfNotQuest("ember", QState.Active).IfNotQuest("ember", QState.Done)
            .Then("n_silent_hint");
        s.Node("n_silent_hint", "(Сначала — к людям. Долина сама пошлёт тебя к этому камню.)")
            .IfNotQuest("ember", QState.Active).IfNotQuest("ember", QState.Done).IfRep("n_silent", 1);
        return s.Build();
    }

    /// <summary>First roar: the flame wakes. Trust reward moved from Altar.cs's
    /// TrustSystem.Add into this node's onEnter (§7.4) — same delta, same reason string.</summary>
    public static DialogueScript BuildAwaken(bool isFinal, string speaker)
    {
        var s = new DScript(isFinal ? AwakenNorthId : AwakenPondId, speaker);
        s.Node("n_awaken", isFinal
                ? "Огонь… встаёт… Облака на миг — закатом. Небо… будто вспомнило."
                : "Тепло… по камню… Туман над прудом… отходит.")
            .IfQuest(isFinal ? NorthQuestId : PondQuestId, QState.Done)
            .IfRep("n_awaken", 0, 1)     // the +15/+20 is paid ONCE: a second open must not re-award it
            .Trust(isFinal ? 20 : 15, isFinal ? "Пламя долины восстановлено" : "алтарь у пруда пробуждён")
            .Then("n_awaken2");
        s.Node("n_awaken2", isFinal
                ? "Огонь… найден. Камень… помнит. Последний дракон… пришёл не за ним. Отдать."
                : "С берега долетает: «Он разбудил алтарь… может, он не враг?»")
            .IfRep("n_awaken", 1);
        return s.Build();
    }

    /// <summary>Roar again with the quest already Done (old save): the stone recognises you.</summary>
    public static DialogueScript BuildRekindle(bool isFinal, string speaker)
    {
        var s = new DScript(isFinal ? RekindleNorthId : RekindlePondId, speaker);
        s.Node("n_again", "Огонь… откликается. Голос… тот же. Камень помнит.")
            .Then("n_again2");
        s.Node("n_again2", isFinal
                ? "Пламя… держится. Долина… помнит обряд. И того… кто его совершил."
                : "Огонь у пруда… узнал тебя. Снова… с тобой.")
            .IfRep("n_again", 1);
        return s.Build();
    }

    /// <summary>[E] on a cold stone.</summary>
    public static DialogueScript BuildTouchCold(bool isFinal, string speaker)
    {
        var s = new DScript(isFinal ? TouchColdNorthId : TouchColdPondId, speaker);
        s.Node("n_cold", "Холод. В трещинах — жилы… когда-то шло тепло… Сейчас — ничего.")
            .Then("n_cold_hint");
        s.Node("n_cold_hint", "Рыкни сюда… Камень помнит голос… что грел его. Может.")
            .IfRep("n_cold", 1);
        return s.Build();
    }

    /// <summary>[E] on a lit stone — one line, as before.</summary>
    public static DialogueScript BuildTouchLit(bool isFinal, string speaker)
    {
        var s = new DScript(isFinal ? TouchLitNorthId : TouchLitPondId, speaker);
        s.Node("n_lit", isFinal
            ? "Северный огонь держится ровно… как сердце… под камнем."
            : "Камень тёплый. Огонь у пруда… помнит твой голос.");
        return s.Build();
    }
}
