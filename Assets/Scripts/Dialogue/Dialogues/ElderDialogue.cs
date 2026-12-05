using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// elder.main — Старейшина Борин (DESIGN.md §7.1), migrated from Elder.cs's inline
// else-if bands (task t4).
//
// Authoring pattern used by every band here (and in Villager/Ashwarden content):
//   head node   : band gate + IfRep(own,0,1)         → unique the first time
//   chain node  : band gate + IfRep(prev,1) + IfRep(own,0,1)
//                 → an interrupted conversation RESUMES at the missed line on the
//                  next talk, so no legacy text is lost by pressing ESC
//   greeting    : band gate + IfRep(lastChainNode,1)  → the short repeat line
//   reactions   : band gate + IfRep(greeting,1)       → reachable only from a choice;
//                 the greeting is declared first, so it always wins entry resolution
// Band selection is declaration order (entry = first passing node), which reproduces
// the old else-if chain exactly.
//
// Reaction choices carry IfFlag(<their own flag>, false): once a consequence has been
// recorded, that reaction disappears (§1.3 — a failing condition HIDES the choice), so
// trust deltas from reactions cannot be farmed. When every choice of a node is hidden,
// the node behaves as a plain linear node (§1.2) — the greeting stays readable.
//
// DEVIATIONS from DESIGN.md §7.1 (intentional, reported to the captain):
//  • §7.1 gates bands with script-level IfSeen(0,1)/IfSeenAtLeast(1). That deadlocks
//    the fireflies rite: if the very first talk happened in the t<20 band,
//    seen.elder.main is already ≥1, so the quest-starting intro could never show.
//    Per-node IfRep keeps the intended "unique first time / short greeting on repeat"
//    behaviour per BAND instead of per script.
//  • The legacy `after` fired once per conversation in the same band, so the band head
//    and its greeting re-carry the SAME trust delta with the SAME reason string
//    (+3 "старейшина не прогнал тебя", +5 "Борин начал учить тебя обряду",
//    +2 "вечер у костра"). Existing effect cadence is preserved exactly; the new
//    reaction choices add their own one-time consequences on top.
//  • DragonController.cs is not touched, so a roar choice is a text remark only
//    (§6 offered an optional PlayRoarSfx()). DragonController.Roared is never fired
//    from a dialogue — Altar.OnRoar stays unreachable from choices.
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>
/// Code-authored content for <c>elder.main</c>. The class name is fixed by
/// <see cref="DialogueDatabase"/>'s BuiltinTypeNames (bound by reflection in t2).
/// </summary>
public static class ElderDialogues
{
    public const string ScriptId = "elder.main";

    /// <summary>Speaker baked into the registry entry; <see cref="Ensure"/> re-registers
    /// when the scene's Elder.elderName differs.</summary>
    public const string CanonicalName = "Старейшина Борин";

    /// <summary>DialogueUI.DragonColorHex. Duplicated on purpose: content files must not
    /// depend on the UI file (the core compiles without DialogueUI.cs).</summary>
    const string DragonColor = "#B9D7FF";

    static string appliedSpeaker;

    /// <summary>Registry entry point (DESIGN.md §8): <c>public static DialogueScript Build()</c>.</summary>
    public static DialogueScript Build() => Build(CanonicalName);

    /// <summary>
    /// Makes sure the registered elder.main speaks with <paramref name="speaker"/>.
    /// No-op for the canonical name; re-registers (same script id, so seen.*/rep.*
    /// survive) only when the inspector name differs. A Resources/Dialogues JSON
    /// override of elder.main would be replaced by this call — documented tradeoff.
    /// <para>
    /// The Has() check is load-bearing: DialogueDatabase.Reboot()/Clear() empties the registry
    /// but cannot reset this static, so a cache-only guard would leave elder.main unregistered
    /// and the conversation would silently not open (same defect class as t6 found for tomas.*).
    /// </para>
    /// </summary>
    public static void Ensure(string speaker)
    {
        if (string.IsNullOrEmpty(speaker)) return;
        if (speaker == appliedSpeaker && DialogueDatabase.Has(ScriptId)) return;
        DialogueDatabase.Register(Build(speaker));
        appliedSpeaker = speaker;
    }

    public static DialogueScript Build(string speaker)
    {
        var s = new DScript(ScriptId, string.IsNullOrEmpty(speaker) ? CanonicalName : speaker);

        // ══ band 1: t&lt;20 — the first meeting, then a greeting with reactions ══
        s.Node("n_first", "…Значит, не врали старики. Садись, куда падает свет, и не шевелись.")
            .IfTrust(0, 20).IfRep("n_first", 0, 1)
            .Flag("spoke_elder_once")                        // legacy after → onEnter (§7.6)
            .Then("n_first2");
        s.Node("n_first2", "Пришёл за огнём — бери сперва мою жизнь. Прочие ведь разбегутся.")
            .IfTrust(0).IfRep("n_first", 1).IfRep("n_first2", 0, 1)
            .Trust(3, "старейшина не прогнал тебя");          // terminal of the 1st conversation

        var sit = s.Node("n_sit", "Борин не глядит на тебя, лишь отодвигает у костра гнилушку. Место есть — вспомнил, выходит.")
            .IfTrust(0, 20).IfRep("n_first2", 1)
            .Trust(3, "старейшина не прогнал тебя");
        sit.Choice("Лечь у огня", "r_lie").IfFlag("elder_sat", false);
        sit.Choice("Рыкнуть в ответ", "r_defy").IfFlag("elder_defied", false);
        sit.Choice("Отвести взгляд", "r_turn").IfFlag("elder_turned", false);

        s.Node("r_lie", "(Ложишься, куда лёг свет, и не дышишь, как велено.)", "Ты")
            .Color(DragonColor).IfTrust(0).IfRep("n_sit", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag("elder_sat")
            .Trust(3, "остался у огня, как просил")
            .Then("n_lie");
        s.Node("n_lie", "…Верно. Огонь помнит терпеливых дольше, чем лихих.")
            .IfTrust(0).IfRep("r_lie", 1).IfRep("n_lie", 0, 1).If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null);

        s.Node("r_defy", "(Рычишь в ответ — ни да, ни нет. Только зверь.)", "Ты")
            .Color(DragonColor).IfTrust(0).IfRep("n_sit", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag("elder_defied")
            .Trust(-4, "рыкнул на старейшину")
            .Then("n_defy");
        s.Node("n_defy", "Старик не отшатнулся — лишь костяшки на посохе побелели. Стало быть, всерьёз пришёл за огнём.")
            .IfTrust(0).IfRep("r_defy", 1).IfRep("n_defy", 0, 1).If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null);

        s.Node("r_turn", "(Отворачиваешься к тёмному краю топи.)", "Ты")
            .Color(DragonColor).IfTrust(0).IfRep("n_sit", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag("elder_turned")
            .Trust(-1, "отвернулся от старика")
            .Then("n_turn");
        s.Node("n_turn", "— Горделив, — бросает старик вослед. — Посмотрим, что к утру от тебя останется.")
            .IfTrust(0).IfRep("r_turn", 1).IfRep("n_turn", 0, 1).If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null);

        // ══ band 2: 20≤t&lt;40, fireflies not Done — the spark rite ══
        s.Node("n_spark", "Не тронул Милу. Значит, уши у тебя есть, а не один рык.")
            .IfTrust(20, 40).IfNotQuest("fireflies", QState.Done).IfRep("n_spark", 0, 1)
            .QuestAvailable("fireflies").QuestStart("fireflies")
            .Then("n_spark2");
        s.Node("n_spark2", "Видал искры над тиной? В топях зовут их душеплавом: то хранители прежние легли на воду, когда огонь погас.")
            .IfTrust(20).IfNotQuest("fireflies", QState.Done).IfRep("n_spark", 1).IfRep("n_spark2", 0, 1)
            .Then("n_spark3");
        s.Node("n_spark3", "Сквозь три искры пройди. Топь сперва должна вспомнить твой запах, а уж потом принять голос.")
            .IfTrust(20).IfNotQuest("fireflies", QState.Done).IfRep("n_spark2", 1).IfRep("n_spark3", 0, 1)
            .Trust(5, "Борин начал учить тебя обряду");          // terminal → legacy after cadence

        var sparkRep = s.Node("n_spark_repeat", "Сквозь искры прошёл? Топь помнит твой запах.")
            .IfTrust(20, 40).IfNotQuest("fireflies", QState.Done).IfRep("n_spark3", 1)
            .Trust(5, "Борин начал учить тебя обряду");
        sparkRep.Choice("Склонить голову", "r_nod").IfFlag("elder_bowed", false);
        sparkRep.Choice("Коснуться торфа", "r_claw").IfFlag("elder_saw_claw", false);

        s.Node("r_nod", "(Опускаешь голову не спеша, признавая в нём старика.)", "Ты")
            .Color(DragonColor)
            .IfTrust(20).IfNotQuest("fireflies", QState.Done).IfRep("n_spark_repeat", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag("elder_bowed")
            .Then("n_nod");
        s.Node("n_nod", "— Умно. Искры спеху не любят, как и старики.")
            .IfTrust(20).IfNotQuest("fireflies", QState.Done).IfRep("r_nod", 1).IfRep("n_nod", 0, 1).If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null);

        s.Node("r_claw", "(Касаешься когтем торфа — обряд, которому тебя никто не учил.)", "Ты")
            .Color(DragonColor)
            .IfTrust(20).IfNotQuest("fireflies", QState.Done).IfRep("n_spark_repeat", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag("elder_saw_claw")
            .Trust(2, "жест старого обряда")
            .Then("n_claw");
        s.Node("n_claw", "Старик приметил: — Вот. Испокон так делали; внуки мои и того не помнят.")
            .IfTrust(20).IfNotQuest("fireflies", QState.Done).IfRep("r_claw", 1).IfRep("n_claw", 0, 1).If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null);

        // ══ band 3: rite taught (or t≥40), pond altar not done yet ══
        s.Node("n_to_altar", "Приняли тебя искры. Немногим людям то видать — пойдут слухи по топям.")
            .IfNotQuest("altar", QState.Done).IfRep("n_to_altar", 0, 1)
            .Then("n_to_altar2");
        s.Node("n_to_altar2", "Ныне — алтарь у пруда: он стыл с Последнего Заката. Рыкни у него — и услышишь ответ.")
            .IfNotQuest("altar", QState.Done).IfRep("n_to_altar", 1).IfRep("n_to_altar2", 0, 1)
            .Then("n_to_altar3");
        s.Node("n_to_altar3", "Камень помнит голос драконов. Услышишь — он и доселе отвечает.")
            .IfNotQuest("altar", QState.Done).IfRep("n_to_altar2", 1).IfRep("n_to_altar3", 0, 1);

        s.Node("n_altar_repeat", "Пруд близок, камень далече. Ступай — я подожду у костра.")
            .IfNotQuest("altar", QState.Done).IfRep("n_to_altar3", 1);

        // ══ band 4: pond altar done, ember not ══
        s.Node("n_to_ember", "У пруда горит. Народ шепчется — да уж не «зверь», а «вернулся».")
            .IfQuest("altar", QState.Done).IfNotQuest("ember", QState.Done).IfRep("n_to_ember", 0, 1)
            .Then("n_to_ember2");
        s.Node("n_to_ember2", "На севере, под Скалой, — Последний Алтарь. Без него огонь у пруда до зимы не доживёт.")
            .IfQuest("altar", QState.Done).IfNotQuest("ember", QState.Done).IfRep("n_to_ember", 1).IfRep("n_to_ember2", 0, 1)
            .Then("n_to_ember3");
        s.Node("n_to_ember3", "Путь далёк. Стежку покажет Мила — как станешь для неё не пугалом, а соседом.")
            .IfQuest("altar", QState.Done).IfNotQuest("ember", QState.Done).IfRep("n_to_ember2", 1).IfRep("n_to_ember3", 0, 1);

        s.Node("n_ember_repeat", "Север всё ждёт угля, дракон. Чему мог — научил, и больше слов нет.")
            .IfQuest("altar", QState.Done).IfNotQuest("ember", QState.Done).IfRep("n_to_ember3", 1);

        // ══ band 5: chapter complete ══
        s.Node("n_finale", "Север дышит янтарём, юг отвечает. Впервой за сто лет топи видят оба огня разом.")
            .IfQuest("ember", QState.Done).IfRep("n_finale", 0, 1)
            .Then("n_finale2");
        s.Node("n_finale2", "Садись, дракон. Вечер нынче твой, и легенда — тоже.")
            .IfQuest("ember", QState.Done).IfRep("n_finale", 1).IfRep("n_finale2", 0, 1)
            .Trust(2, "вечер у костра");                       // terminal → legacy after cadence

        var finRep = s.Node("n_finale_repeat", "Старик молча пододвигает тебе пенёк — места у огня довольно.")
            .IfQuest("ember", QState.Done).IfRep("n_finale2", 1)
            .Trust(2, "вечер у костра");
        finRep.Choice("Лечь у огня", "r_evening").IfFlag("elder_sat", false);
        finRep.Choice("Молча сесть", "r_silence");

        s.Node("r_evening", "(Ложишься у огня, закрываешь глаза — не бережась.)", "Ты")
            .Color(DragonColor)
            .IfQuest("ember", QState.Done).IfRep("n_finale_repeat", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag("elder_sat")
            .Then("n_evening");
        s.Node("n_evening", "— Гляди: вся долина видит оба огня. И оба — твои.")
            .IfQuest("ember", QState.Done).IfRep("r_evening", 1).IfRep("n_evening", 0, 1).If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null);

        s.Node("r_silence", "(Молчишь. За тебя говорит треск углей.)", "Ты")
            .Color(DragonColor)
            .IfQuest("ember", QState.Done).IfRep("n_finale_repeat", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Then("n_silence");
        s.Node("n_silence", "Старейшина кивает в ответ. И оба глядят на север, где ровно горит янтарь.")
            .IfQuest("ember", QState.Done).IfRep("r_silence", 1).IfRep("n_silence", 0, 1).If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null);

        // ══ catch-all: guarantees the script always starts (§7.1 #8) ══
        s.Node("n_rest", "Сиди у огня, дракон. Нечего мне прибавить.").End();

        return s.Build();          // validates duplicate ids / dangling transitions
    }
}
