using UnityEngine;

// ─────────────────────────────────────────────────────────────────────────────
// intro.main — opening narration of the last dragon (DESIGN.md §7.5), migrated from
// IntroTrigger.cs's nested DialogueUI.Talk calls (task t4).
//
// The legacy code chained two inline conversations via the `done` callback; §7.5
// prefers ONE script with nodes, so the four lines are four nodes and the chain
// cannot be broken by a re-open. The "skip after the chapter" gate stays in
// IntroTrigger.Fire() (QuestSystem.IsDone("ember")) — it is a scene gate, not content.
//
// The chapter's first dragon-side decision lives here (§7.5): at n_prompt the player
// chooses between walking to the fire or roaring at the valley. The roar is a TEXT
// remark (speaker "Ты", #B9D7FF) and costs 1 trust — DragonController.Roared is never
// invoked from a dialogue, so this cannot light an altar (§6).
//
// seen.intro.main grows on every successful open, and after the full chain has played
// once the narration collapses into the short reminder node instead of four lines
// (§7.5's optional "re-entered the chapter" case).
// ─────────────────────────────────────────────────────────────────────────────

/// <summary>Code-authored content for <c>intro.main</c>. Class name is fixed by
/// DialogueDatabase.BuiltinTypeNames.</summary>
public static class IntroDialogues
{
    public const string ScriptId = "intro.main";
    public const string DragonSpeaker = "Последний дракон";

    /// <summary>DialogueUI.DragonColorHex — the narration is the dragon's own voice.</summary>
    const string DragonColor = "#B9D7FF";

    /// <summary>Registry entry point (DESIGN.md §8).</summary>
    public static DialogueScript Build()
    {
        var s = new DScript(ScriptId, DragonSpeaker);

        // 1–2: the two legacy opening lines, each its own node.
        s.Node("n_arrival", "Век ни одно крыло не ложилось тенью на Даскфен. Тень вернулась.")
            .Color(DragonColor).IfRep("n_arrival", 0, 1)
            .Then("n_caution");
        s.Node("n_caution", "Мой дым малые примут за знак конца. Мне придётся дышать тихо.")
            .Color(DragonColor).IfRep("n_arrival", 1).IfRep("n_caution", 0, 1)
            .Then("n_prompt");

        // 3–4: the campfire hint + the controls hint, split by the first real choice.
        var prompt = s.Node("n_prompt", "У того костра — старик. Он один не побежит. Начни с него.")
            .Color(DragonColor).IfRep("n_caution", 1).IfRep("n_prompt", 0, 1);
        prompt.Choice("Сойти к костру", "n_controls");
        prompt.Choice("Рыкнуть в небо", "r_roar").IfFlag("intro_roared", false);

        s.Node("r_roar", "(Один рык — в небо, а не в народ.)", "Ты")
            .Color(DragonColor).IfRep("n_prompt", 1).IfRep("r_roar", 0, 1)
            // dragon remark: legitimate only right after the choice (Choose-walk), never at
            // entry resolution — otherwise a replayed talk would hijack to it and pay −1 trust.
            .If(() => DialogueDatabase.ActiveRunner != null && DialogueDatabase.ActiveRunner.Current != null)
            .Flag("intro_roared")
            .Trust(-1, "первый рык услышала долина")     // §7.5 canonical effect
            .Then("n_echo");
        s.Node("n_echo", "Эхо ушло в туман. Народ услышит — и не поймёт.")   // §7.5 canonical reply
            .Color(DragonColor).IfRep("r_roar", 1).IfRep("n_echo", 0, 1)
            .Then("n_controls");

        s.Node("n_controls", "Тело помнит своё: шаг, прыжок, бег, рык. Камни держат рык. Народ — боится.")
            .Color(DragonColor).IfRep("n_prompt", 1).IfRep("n_controls", 0, 1);

        // Re-entry (chapter not finished, same save): one short reminder instead of four lines.
        s.Node("n_rerun", "Долина не знает о моём возвращении. Старик у костра — на прежнем месте.")
            .Color(DragonColor).IfRep("n_controls", 1);

        return s.Build();
    }
}
