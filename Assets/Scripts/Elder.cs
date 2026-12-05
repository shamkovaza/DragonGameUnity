using UnityEngine;

/// <summary>
/// Elder Borin — lore keeper at the campfire. He is the one who first dares to speak
/// to the dragon and teaches the spark (firefly) rite.
/// <para>
/// Task t4: the inline else-if bands of Interact() moved to the data-driven script
/// <c>elder.main</c> (Assets/Scripts/Dialogue/Dialogues/ElderDialogue.cs, DESIGN.md §7.1).
/// The body is now just "make sure my script is registered with my name, then show it".
/// </para>
/// </summary>
public class Elder : Interactable
{
    public string elderName = "Старейшина Борин";

    public override string Prompt => "Поговорить со старейшиной";

    public override void Interact(GameObject dragon)
    {
        ElderDialogues.Ensure(elderName);
        DialogueUI.TalkScript(ElderDialogues.ScriptId);
    }
}
