using UnityEngine;

/// <summary>
/// Rival faction: the Ashwardens — humans who hunt dragons for their fire.
/// In Chapter 1 he only scouts and tempts the player (branch hook for Chapter 2).
/// <para>
/// Task t4: the inline bands of Interact() moved to the data-driven script
/// <c>kess.main</c> (Assets/Scripts/Dialogue/Dialogues/AshwardenDialogue.cs, DESIGN.md §7.3),
/// which also carries the dragon's non-verbal reactions and writes the legacy
/// <c>q.know.ashwarden</c> PlayerPrefs key together with the <c>kess_known</c> dialogue flag.
/// </para>
/// </summary>
public class Ashwarden : Interactable
{
    public string name_ru = "Дознаватель Кесс";

    public override string Prompt => "Рассмотреть незнакомца";

    public override void Interact(GameObject dragon)
    {
        AshwardenDialogues.Ensure(name_ru + " (Смотрители Пепла)");
        DialogueUI.TalkScript(AshwardenDialogues.ScriptId);
    }
}
