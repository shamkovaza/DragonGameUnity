using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// kess.main — Дознаватель Кесс / Смотрители Пепла (DESIGN.md §7.3), migrated from
// Ashwarden.cs's inline bands (task t4).
//
// Entry-resolution invariant (same as ElderDialogue.cs): every band is
//   head (IfRep own 0,1) → chain (IfRep prev 1 + own 0,1) → GREETING (IfRep last
//   chain node 1, NO own cap — so it always wins entry after the unique lines are
//   used up) → reaction chains (gated IfRep(greeting,1), reachable only from a
//   choice). Each choice additionally carries IfFlag(<its own flag>, false) so a
//   recorded consequence hides the option (§1.3) and trust deltas cannot be farmed.
//
// Legacy q.know.ashwarden (PlayerPrefs) is NOT dropped: the n_known node writes it
// exactly as before AND sets the dialogue flag kess_known (DESIGN.md §3.4 bridge
// reads the legacy key at boot; writing both keeps the two stores in sync either way).
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>Code-authored content for <c>kess.main</c>. Class name is fixed by
/// DialogueDatabase.BuiltinTypeNames.</summary>
public static class AshwardenDialogues
{
    public const string ScriptId = "kess.main";
    public const string CanonicalSpeaker = "Дознаватель Кесс (Смотрители Пепла)";

    /// <summary>DialogueUI.DragonColorHex — duplicated so content files stay UI-independent.</summary>
    const string DragonColor = "#B9D7FF";

    static string appliedSpeaker;

    /// <summary>Registry entry point (DESIGN.md §8).</summary>
    public static DialogueScript Build() => Build(CanonicalSpeaker);

    /// <summary>Re-registers kess.main if the inspector name differs from the canonical one.
    /// The script id (and therefore seen.*/rep.*) never changes. The Has() check defends
    /// against DialogueDatabase.Reboot()/Clear() wiping the registry while this static cache
    /// survives — a cache-only guard would leave kess.main unregistered (t6 defect class).</summary>
    public static void Ensure(string speaker)
    {
        if (string.IsNullOrEmpty(speaker)) return;
        if (speaker == appliedSpeaker && DialogueDatabase.Has(ScriptId)) return;
        DialogueDatabase.Register(Build(speaker));
        appliedSpeaker = speaker;
    }

    /// <summary>Legacy PlayerPrefs flag Ashwarden.cs used to write (kept alive, see header).</summary>
    public const string LegacyKnowKey = "q.know.ashwarden";
    /// <summary>Dialogue-side mirror of the same fact (DESIGN.md §3.4, §7.7).</summary>
    public const string KnownFlag = "kess_known";

    public static DialogueScript Build(string speaker)
    {
        var s = new DScript(ScriptId, string.IsNullOrEmpty(speaker) ? CanonicalSpeaker : speaker);

        // ══ band A: t&lt;45 — hostility, then a greeting with three reactions ══
        s.Node("n_hostile", "Не подходи, ящерица. Другие бегут к пруду — я стою на месте и записываю.")
            .IfTrust(0, 45).IfRep("n_hostile", 0, 1)
            .Then("n_hostile2");
        s.Node("n_hostile2", "Пока долина боится — у меня работа, у тебя отсрочка. Отмерена неделями.")
            .IfTrust(0).IfRep("n_hostile", 1).IfRep("n_hostile2", 0, 1);

        var greet = s.Node("n_greet", "— Снова ты. — рука на арбалете. Не поднимает. — Отмечено: второй раз.")
            .IfTrust(0, 45).IfRep("n_hostile2", 1);
        greet.Choice("Ответить рыком", "r_growl").IfFlag("kess_growled", false);
        greet.Choice("Молча смотреть", "r_silent").IfFlag("kess_silent", false);
        greet.Choice("Медленно склонить голову", "r_nod").IfFlag("kess_parley", false);

        s.Node("r_growl", "(Рычишь в ответ — тихо, в оскале, без замаха.)", "Ты")
            .Color(DragonColor).IfTrust(0).IfRep("n_greet", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag("kess_growled")
            .Trust(-2, "дознаватель не струсил")
            .Then("n_growl");
        s.Node("n_growl", "Веки его не дрогнули. Перо скребёт по бумаге — он внесёт это в лист.")   // DESIGN.md §7.3 canonical reply
            .IfTrust(0).IfRep("r_growl", 1).IfRep("n_growl", 0, 1).If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null);

        s.Node("r_silent", "(Молчишь и не уходишь — только смотришь, не моргая.)", "Ты")
            .Color(DragonColor).IfTrust(0).IfRep("n_greet", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag("kess_silent")
            .Then("n_silent");
        s.Node("n_silent", "— Принято, — кивает он сам. — Страх — точный язык: им говорите все, и он не лжёт.")
            .IfTrust(0).IfRep("r_silent", 1).IfRep("n_silent", 0, 1).If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null);

        s.Node("r_nod", "(Опускаешь голову — жест, в котором нет мольбы.)", "Ты")
            .Color(DragonColor).IfTrust(0).IfRep("n_greet", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag("kess_parley")
            .Trust(1, "он ответил тебе жестом")
            .Then("n_nod");
        s.Node("n_nod", "Кесс отвечает кивком — коротким, как подпись. На миг в нём видно не охотника, а должника.")
            .IfTrust(0).IfRep("r_nod", 1).IfRep("n_nod", 0, 1).If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null);

        // ══ band B: t≥45 — he shows his hand: the three legacy lines ══
        s.Node("n_known", "Ты зажёг алтари, велено хранить их пепел. В книгах ордена ты — противоречие, а их огонь — и моя добыча.")
            .IfTrust(45).IfRep("n_known", 0, 1)
            .Flag(KnownFlag)
            .OnEnter(LegacyKnow)                         // keep the old PlayerPrefs key alive
            .Then("n_known2");
        s.Node("n_known2", "Северный уголёк достанется тому, кто записал его первым. Я записал — подумай, хранитель.")
            .IfTrust(45).IfRep("n_known", 1).IfRep("n_known2", 0, 1)
            .Then("n_known3");
        s.Node("n_known3", "(Он уходит в туман. У долины будет второй огонь — не тот, что помнят. Дознаватель это запишет.)")
            .IfTrust(45).IfRep("n_known2", 1).IfRep("n_known3", 0, 1);

        var greet2 = s.Node("n_known_greet", "Туман на северной тропе примят сапогами: он снова ждал здесь и записал час твоего прихода.")
            .IfTrust(45).IfRep("n_known3", 1);
        greet2.Choice("Рыкнуть в туман", "r_howl").IfFlag("kess_defied", false);
        greet2.Choice("Не двигаться", "r_wait");

        s.Node("r_howl", "(Рычишь вслед, в туман — тростнику слышнее, чем ему.)", "Ты")
            .Color(DragonColor).IfTrust(0).IfRep("n_known_greet", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag("kess_defied")
            .Trust(-2, "рыкнул вслед дознавателю")
            .Then("n_howl");
        s.Node("n_howl", "Из тумана долетает смех — короткий, без веселья. Он внесёт твой голос в лист с пометкой: пока.")
            .IfTrust(0).IfRep("r_howl", 1).IfRep("n_howl", 0, 1).If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null);

        s.Node("r_wait", "(Стоишь, пока туман не заберёт его совсем.)", "Ты")
            .Color(DragonColor).IfTrust(0).IfRep("n_known_greet", 1) .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Then("n_wait");
        s.Node("n_wait", "На мокрой золе — след подошвы, повёрнутый на север. Тот же путь, что и у тебя; он это отметил.")
            .IfTrust(0).IfRep("r_wait", 1).IfRep("n_wait", 0, 1).If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null);

        // ══ catch-all (§7.3 #3) ══
        s.Node("n_catchall", "Незнакомца уже нет — только туман. Пахнет гарью; в листе строка не закрыта.").End();

        return s.Build();
    }

    /// <summary>Exact legacy write from Ashwarden.cs (only when the key was still 0).</summary>
    static void LegacyKnow()
    {
        if (PlayerPrefs.GetInt(LegacyKnowKey, 0) == 0)
        {
            PlayerPrefs.SetInt(LegacyKnowKey, 1);
            PlayerPrefs.Save();
        }
    }
}
