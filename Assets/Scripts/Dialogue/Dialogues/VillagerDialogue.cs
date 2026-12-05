using System.Collections.Generic;
using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// mila.main / mila.flee — the wary villagers (DESIGN.md §7.2), migrated from
// Villager.cs's inline bands (task t4).
//
// The scene hosts TWO Villager components (Мила/травница and Томас/рыбак,
// Assets/Editor/BuildValleyZone.cs), so every instance gets its own slug-based
// script pair "<slug>.main" + "<slug>.flee" — "mila.main" / "mila.flee" for the
// canonical Мила, i.e. exactly the ids DESIGN.md §7.2 fixes. Flags are slug-prefixed
// (mila_met, mila_warned, mila_saw_gesture, mila_bowed …) so the two villagers never
// overwrite each other's state. New strings interpolate the name; every LEGACY line stays
// byte-identical for Мила (there the name-interpolation and the V() voice switch are no-ops).
//
// Band priority mirrors the legacy else-if chain exactly:
//   t<20 → fear;  20≤t<50 → wary;  t≥50 → (ember Done ? after : send-ember).
// Chain nodes carry IfRep resume-gates (the pattern documented in ElderDialogue.cs):
// an ESC mid-conversation resumes at the missed line on the next talk.
//
// DEVIATIONS (intentional, reported to the captain):
//  • §7.2 describes n_warn + a conditionless catch-all for mila.flee while also requiring
//    Start() to return false on repeat attempts. A conditionless node always passes, so
//    the flee script has NO catch-all and its second node is capped by IfRep(n_warn2,0,1):
//    once the shout has been heard (persistent flag <slug>_warned), nothing passes and the
//    panel never blinks.
//  • Trust(+5,"Мила заговорила с тобой") keeps its literal legacy reason string for Мила;
//    the other villagers get their own name in the same reason (t7), delta/quest untouched.
//  • Text voice: Мила speaks the legacy lines byte-for-byte. Every other villager reuses the
//    same nodes but the gendered/Мила-centred wording is swapped by V() (t7) — node ids,
//    conditions, effects and structure are identical, only the strings differ.
//  • The ember-quest kick is an OnEnter callback that repeats the legacy condition
//    (IsDone("altar") && State("ember") != Done), because the legacy band also plays before
//    the pond altar is done and must not start ember there.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>Code-authored content for the villager scripts. Class name is fixed by
/// DialogueDatabase.BuiltinTypeNames.</summary>
public static class VillagerDialogues
{
    public const string MilaSlug = "mila";
    /// <summary>Canonical (registry) ids for Мила — DESIGN.md §7.2.</summary>
    public const string MilaMainId = "mila.main";
    public const string MilaFleeId = "mila.flee";
    public const string MilaSpeaker = "Мила (травница)";

    /// <summary>DialogueUI.DragonColorHex, duplicated so content never depends on the UI file.</summary>
    const string DragonColor = "#B9D7FF";

    static readonly Dictionary<string, string> registeredSpeakers = new Dictionary<string, string>();

    /// <summary>Registry entry point: returns mila.main and self-registers mila.flee
    /// (t2 binds ONE script per Build(); extras must register themselves).</summary>
    public static DialogueScript Build()
    {
        DialogueDatabase.Register(BuildFlee(MilaSlug, MilaSpeaker));
        registeredSpeakers[MilaSlug] = MilaSpeaker;
        return BuildMain(MilaSlug, MilaSpeaker);
    }

    /// <summary>
    /// Ensures "&lt;slug&gt;.main" / "&lt;slug&gt;.flee" exist for this instance and returns the
    /// main id. Re-registers only when the scene name/role changed (ids are stable, so
    /// seen.*/rep.* survive).
    /// <para>
    /// The speaker cache alone is NOT enough: DialogueDatabase.Reboot()/Clear() (scene reload,
    /// debug reset, a JSON-override reload, any test entry) empties the registry but cannot
    /// clear this static — a cache-only guard then returns an id that is no longer registered,
    /// and the talk silently opens nothing (found by t6: tomas.main vanished after Reboot).
    /// So the guard also requires the id to actually be in the registry.
    /// </para>
    /// </summary>
    public static string Ensure(string villagerName, string role)
    {
        string slug = Slug(villagerName);
        string speaker = villagerName + " (" + role + ")";
        string mainId = slug + ".main";
        if (registeredSpeakers.TryGetValue(slug, out var known) && known == speaker
            && DialogueDatabase.Has(mainId) && DialogueDatabase.Has(slug + ".flee")) return mainId;

        DialogueDatabase.Register(BuildFlee(slug, speaker));
        DialogueDatabase.Register(BuildMain(slug, speaker));
        registeredSpeakers[slug] = speaker;
        return mainId;
    }

    public static string FleeId(string villagerName) => Slug(villagerName) + ".flee";
    /// <summary>Persistent flee-shout flag backing Villager.warned (the old bool field).</summary>
    public static string WarnFlag(string villagerName) => Slug(villagerName) + "_warned";

    /// <summary>
    /// Voice variant for a shared node (t7): Мила keeps the legacy line byte-for-byte, every
    /// other villager gets its own wording. Only the STRING differs — ids, conditions, effects
    /// and structure are untouched, so the legacy corpus check stays green (all 47 old lines
    /// are still present verbatim in mila.main / the other scripts).
    /// </summary>
    static string V(string slug, string milaText, string otherText) => slug == MilaSlug ? milaText : otherText;

    /// <summary>The legacy trust reason "Мила заговорила с тобой" verbatim for Мила, the same
    /// phrase with the other villager's own name otherwise (t7 #2 — per-villager, no delta change).
    /// Other gendered reason strings go through V() inside BuildMain.</summary>
    static string SpokeReason(string slug, string name)
        => slug == MilaSlug ? "Мила заговорила с тобой" : name + " заговорил с тобой";

    /// <summary>Slug = transliterated first word of the name (Мила→mila, Томас→tomas).</summary>
    public static string Slug(string villagerName)
    {
        if (string.IsNullOrEmpty(villagerName)) return MilaSlug;
        string s = Transliterate(villagerName.Trim().Split(' ')[0]).ToLowerInvariant();
        return string.IsNullOrEmpty(s) ? MilaSlug : s;
    }

    // Standard scientific-ish transliteration; the two tables must stay in step.
    const string RuLower = "абвгдеёжзийклмнопрстуфхцчшщъыьэюя";
    static readonly string[] RuMap =
    {
        "a","b","v","g","d","e","yo","zh","z","i","y","k","l","m","n","o",
        "p","r","s","t","u","f","kh","ts","ch","sh","shch","","y","","e","yu","ya"
    };

    static string Transliterate(string s)
    {
        if (RuMap.Length != RuLower.Length) return string.Empty;   // table drift → no slug
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (char c in s.ToLowerInvariant())
        {
            int i = RuLower.IndexOf(c);
            if (i >= 0) sb.Append(RuMap[i]);
            else if (char.IsLetterOrDigit(c) && c < 128) sb.Append(c);
        }
        return sb.ToString();
    }

    // ── <slug>.main ──────────────────────────────────────────────────────────

    public static DialogueScript BuildMain(string slug, string speaker)
    {
        string name = NameOf(speaker);
        var s = new DScript(slug + ".main", speaker);
        // Gendered wording (t7): the canonical Мила keeps the legacy strings byte-for-byte, other
        // villagers go through V()/SpokeReason(). Deltas, flags, quests and node ids are untouched.

        // ══ band A: t&lt;20 — fear (one-shot), then a greeting with reactions ══
        s.Node("n_fear", "П-пожалуйста… не ешь! Мы ничего не сделали — только прячемся в камышах.")
            .IfTrust(0, 20).IfRep("n_fear", 0, 1)
            .Flag(slug + "_met")                                 // DESIGN.md §7.7
            .Then("n_fear2");
        s.Node("n_fear2", V(slug,
                "Старейшина Борин у костра говорит, ты пришёл за огнём. Я тебя не выдам… уходи, пока я не закричала!",
                "Борин у костра бормочет, что ты за огнём пришёл. Не выдам — но и не укрою. Уходи, пока я не закричал!"))
            .IfTrust(0).IfRep("n_fear", 1).IfRep("n_fear2", 0, 1);

        var fearRep = s.Node("n_fear_repeat", V(slug,
                name + " отступает к чёрной воде, прижимая корзинку с сушеницей к груди.",
                name + " отступает к воде, заслоняясь пустой сетью, как щитом."))
            .IfTrust(0, 20).IfRep("n_fear2", 1);
        fearRep.Choice("Показать пустую пасть", "r_paws").IfFlag(slug + "_saw_gesture", false);
        fearRep.Choice("Медленно склонить голову", "r_bow").IfFlag(slug + "_bowed", false);
        fearRep.Choice("Отвести взгляд", "r_turn").IfFlag(slug + "_turned_away", false);

        s.Node("r_paws", "(Ты приоткрываешь пасть — пустую, без клыков — и складываешь когти, как люди показывают пустые ладони.)", "Ты")
            .Color(DragonColor).IfTrust(0).IfRep("n_fear_repeat", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Then("n_paws");
        s.Node("n_paws", name + " смотрит на твою лапу, не моргая. — Пустая пасть… когти сложены. Не такой, как в сказках.")
            .IfTrust(0).IfRep("r_paws", 1).IfRep("n_paws", 0, 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag(slug + "_saw_gesture")
            .Trust(2, V(slug, name + " заметила жест", name + " заметил жест"));

        s.Node("r_bow", V(slug,
                "(Ты медленно опускаешь голову, не сводя с неё глаз.)",
                "(Ты медленно опускаешь голову, не сводя с него глаз.)"), "Ты")
            .Color(DragonColor).IfTrust(0).IfRep("n_fear_repeat", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Then("n_bow");
        s.Node("n_bow", V(slug,
                "— Кивает? — она хихикает сквозь слёзы — первый человеческий звук за вечер. — Вежливый зверь.",
                "— Кивает? — он усмехается, утирая лицо рукавом. — Ну, зверь не гордый. И то ладно."))
            .IfTrust(0).IfRep("r_bow", 1).IfRep("n_bow", 0, 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag(slug + "_bowed")
            .Trust(1, V(slug, name + " ответила на кивок", name + " ответил на кивок"));

        s.Node("r_turn", V(slug,
                "(Ты отводишь взгляд к тростникам, оставляя ей воздух.)",
                "(Ты отводишь взгляд к тростникам, оставляя ему воздух.)"), "Ты")
            .Color(DragonColor).IfTrust(0).IfRep("n_fear_repeat", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Then("n_turn");
        s.Node("n_turn", V(slug,
                "Она не дышит, пока ты смотришь в сторону. Как ты отвёл глаза — пять быстрых шагов назад.",
                "Он не шевелится, пока ты смотришь в тростник. Чуть ослабишь шею — и пять шагов назад, по пояс в тину."))
            .IfTrust(0).IfRep("r_turn", 1).IfRep("n_turn", 0, 1).Flag(slug + "_turned_away").If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null);

        // ══ band B: 20≤t&lt;50 — wary: the pond altar hint ══
        s.Node("n_wary", "Ты… не сжёг луг — гарью тянет, а трава цела. Все шепчутся: последний дракон вернулся за огнём.")
            .IfTrust(20, 50).IfRep("n_wary", 0, 1)
            .Trust(5, SpokeReason(slug, name))                      // legacy after → onEnter
            .QuestAvailable("altar").QuestStart("altar")
            .Then("n_wary2");
        s.Node("n_wary2", "У пруда, в тине, старый алтарь — он помнит голос драконов. Разбуди: может, тогда поверю, что ты не зверь.")
            .IfTrust(20).IfRep("n_wary", 1).IfRep("n_wary2", 0, 1);

        var awaitRep = s.Node("n_wary_await", "Ну что? Камень у пруда заговорил?")
            .IfTrust(20, 50).IfNotQuest("altar", QState.Done).IfRep("n_wary2", 1)
            .Trust(5, SpokeReason(slug, name));                 // legacy `after` fired per band-B conversation
        awaitRep.Choice("Промолчать", "r_await_silence");
        awaitRep.Choice("Медленно склонить голову", "r_await_nod").IfFlag(slug + "_awaited_nod", false);

        s.Node("r_await_silence", V(slug,
                "(Ты молчишь. Она решает, что молчание — это ответ.)",
                "(Ты молчишь. Он решает, что молчание — это ответ.)"), "Ты")
            .Color(DragonColor).IfTrust(20).IfNotQuest("altar", QState.Done).IfRep("n_wary_await", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Then("n_await_silence");
        s.Node("n_await_silence", V(slug,
                "— Иди уже, — она машет рукой. — Только не наступай в сеть Томаса: он кричит громче, чем я боялась.",
                "— Иди, чего уж. Только не топчи снасти: я их всю ночь ставил, а Мила за них горло мне перегрызёт."))
            .IfTrust(20).IfRep("r_await_silence", 1).IfRep("n_await_silence", 0, 1).If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null);

        s.Node("r_await_nod", "(Ты киваешь в сторону пруда — мол, ещё нет.)", "Ты")
            .Color(DragonColor).IfTrust(20).IfNotQuest("altar", QState.Done).IfRep("n_wary_await", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Then("n_await_nod");
        s.Node("n_await_nod", V(slug,
                "— Тогда чего стоишь? — впервые за вечер в её голосе нет страха, только нетерпение.",
                "— Ну? Ещё нет? — он плюёт в тину. — Чего же ты ждёшь, зверь?"))
            .IfTrust(20).IfRep("r_await_nod", 1).IfRep("n_await_nod", 0, 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag(slug + "_awaited_nod")
            .Trust(1, name + " ждёт от тебя огня");

        s.Node("n_wary_ready", V(slug,
                "Камень у пруда вспыхнул — я видела от самого костра. Значит, в тебе есть не только зубы.",
                "Вспыхнул, сам видел с берега. Не зверь, выходит. Только рано ещё грудь колотить."))
            .IfTrust(20, 50).IfQuest("altar", QState.Done).IfRep("n_wary2", 1)
            .Trust(5, SpokeReason(slug, name));                 // same per-conversation cadence

        // ══ band C: t≥50, chapter already complete (old save) — legacy order: ember first ══
        s.Node("n_after_ember", "Огонь на севере горит по-настоящему. Мы не забудем этого, дракон.")
            .IfTrust(50).IfQuest("ember", QState.Done).IfRep("n_after_ember", 0, 1)
            .Then("n_after_ember2");
        s.Node("n_after_ember2", "Вернёшься к костру — Борин расскажет, как легенды переписывают долину под себя.")
            .IfTrust(50).IfQuest("ember", QState.Done).IfRep("n_after_ember", 1).IfRep("n_after_ember2", 0, 1);
        s.Node("n_after_ember_repeat", "У огня на севере теперь есть имя — твоё. Ступай, гости у костра ждут.")
            .IfTrust(50).IfQuest("ember", QState.Done).IfRep("n_after_ember2", 1);

        // ══ band D: t≥50, ember still out there — the north road ══
        s.Node("n_send_ember", V(slug,
                "Пламя у пруда видели все — даже старухи с той топи. Прости, что убегала.",
                "Пламя у пруда видели все. Прости, что бежал, подняв крик на всю долину."))
            .IfTrust(50).IfNotQuest("ember", QState.Done).IfRep("n_send_ember", 0, 1)
            .Then("n_send_ember2");
        s.Node("n_send_ember2", "На севере, у Скалы, стоит Последний Алтарь. Без него долина угаснет, как мокрая лучина.")
            .IfTrust(50).IfNotQuest("ember", QState.Done).IfRep("n_send_ember", 1).IfRep("n_send_ember2", 0, 1)
            .Then("n_send_ember3");
        s.Node("n_send_ember3", "Дойдёшь — рыкни у него изо всех сил. Мы будем помнить тебя не как страх, а как свет.")
            .IfTrust(50).IfNotQuest("ember", QState.Done).IfRep("n_send_ember2", 1).IfRep("n_send_ember3", 0, 1)
            .OnEnter(StartEmberIfEarned);                          // legacy `after`, condition intact

        var emberRep = s.Node("n_ember_repeat", V(slug,
                "Север всё там же, за топью. " + name + " всё ещё верит. Ступай.",
                "Север всё там же, за топью. Я всё ещё верю тебе. Ступай."))
            .IfTrust(50).IfNotQuest("ember", QState.Done).IfRep("n_send_ember3", 1)
            .OnEnter(StartEmberIfEarned);                          // resume path must not lose the kick
        emberRep.Choice("Медленно склонить голову", "r_ember_nod").IfFlag(slug + "_bowed", false);
        emberRep.Choice("Коснуться земли", "r_ember_claw").IfFlag(slug + "_saw_glyph", false);

        s.Node("r_ember_nod", "(Ты опускаешь голову — как прощающийся перед дальней дорогой.)", "Ты")
            .Color(DragonColor).IfTrust(50).IfNotQuest("ember", QState.Done).IfRep("n_ember_repeat", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Then("n_ember_nod");
        s.Node("n_ember_nod", V(slug,
                "— Вернёшься? — спрашивает и сама кивает себе, не дожидаясь ответа. — Скажи Борину: мы держим огонь.",
                "— Вернёшься? — он не ждёт ответа, только кивает на север. — Скажи Борину: огонь у нас ещё горит."))
            .IfTrust(50).IfRep("r_ember_nod", 1).IfRep("n_ember_nod", 0, 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag(slug + "_bowed")
            .Trust(1, name + " проводит тебя на север");

        s.Node("r_ember_claw", "(Ты чертишь когтем по мокрой земле короткую дугу — знак из старых преданий.)", "Ты")
            .Color(DragonColor).IfTrust(50).IfNotQuest("ember", QState.Done).IfRep("n_ember_repeat", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Then("n_ember_claw");
        s.Node("n_ember_claw", V(slug,
                "Она читает знак. Травница помнит больше, чем говорит. — До долины дойдёт: ты не враг.",
                "Он читает знак, молчит. — Мила растолкует: старый жест примирения. Долина узнает, что ты не враг."))
            .IfTrust(50).IfRep("r_ember_claw", 1).IfRep("n_ember_claw", 0, 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag(slug + "_saw_glyph")
            .Trust(2, V(slug, name + " прочла твой знак", name + " прочёл твой знак"));

        // ══ catch-all (§7.2 #7) ══
        s.Node("n_rest", V(slug,
                "Мила молча перебирает сушёную траву, исподлобья поглядывая на тебя.",
                name + " молча правит ячею за ячеей, поглядывая на воду — и на тебя.")).End();

        return s.Build();
    }

    /// <summary>Exactly the legacy `after` of the t≥50 band.</summary>
    static void StartEmberIfEarned()
    {
        if (QuestSystem.IsDone("altar") && QuestSystem.State("ember") != QState.Done)
        {
            QuestSystem.SetAvailable("ember");
            QuestSystem.Start("ember");
        }
    }

    // ── <slug>.flee ──────────────────────────────────────────────────────────

    /// <summary>
    /// One-shot warning shout. The persistent flag is written by the LAST node, so it means
    /// "the shout was delivered":
    ///  • fresh save → n_warn passes, n_warn2 follows, flag set;
    ///  • afterwards → n_warn fails the flag gate and n_warn2 fails its own IfRep cap, so NO
    ///    node passes and the script never opens (TalkScript returns false — no panel blink);
    ///  • ESC after the first line → the flag is still unset, so the next approach RESUMES at
    ///    the missed line exactly once.
    /// </summary>
    public static DialogueScript BuildFlee(string slug, string speaker)
    {
        string name = NameOf(speaker);
        var s = new DScript(slug + ".flee", speaker);
        s.Node("n_warn", "С-с-стой! Старейшины говорили — драконы вернулись, чтобы сжечь долину! Чую гарь, чую!")
            .IfFlag(slug + "_warned", false)
            .IfRep("n_warn", 0, 1)                                 // line 1 is never repeated
            .Then("n_warn2");
        s.Node("n_warn2", "Беги, " + name + "… в пруд, в камыши! Там не достанет… не дыши, не дыши…")
            .IfFlag(slug + "_warned", false)                       // cleared only by this entry
            .IfRep("n_warn", 1).IfRep("n_warn2", 0, 1)
            .Flag(slug + "_warned");                               // replaces the runtime bool field
        return s.Build();
    }

    /// <summary>"Мила (травница)" → "Мила" for name-interpolated strings.</summary>
    static string NameOf(string speaker)
    {
        int i = speaker.IndexOf(" (");
        return i > 0 ? speaker.Substring(0, i) : speaker;
    }
}
