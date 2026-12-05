using UnityEngine;

/// <summary>Opening narration; re-shown on scene start only until the chapter is done.</summary>
public class IntroTrigger : MonoBehaviour
{
    bool fired;

    void Start() { Invoke(nameof(Fire), 0.7f); }

    void Fire()
    {
        if (fired) return;
        fired = true;
        // Only a COMPLETED chapter skips the intro. The previous gate (fireflies done + trust>=30)
        // silenced the opening narration forever for anyone mid-progress from debug sessions —
        // that read as "диалогов нету": the first dialogue never appeared on scene start.
        if (QuestSystem.IsDone("ember")) return;
        // Task t4: the two nested Talk() calls became ONE node script with the chapter's first
        // choice (intro.main, DESIGN.md §7.5) — Assets/Scripts/Dialogue/Dialogues/IntroDialogue.cs.
        DialogueUI.TalkScript(IntroDialogues.ScriptId);
    }
}
