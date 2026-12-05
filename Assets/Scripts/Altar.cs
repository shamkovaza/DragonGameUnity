using UnityEngine;

/// <summary>
/// Old fire altar. Roar near it to reawaken the flame (restores trust &amp; light).
/// Pond altar drives the 'altar' quest; the north one is the chapter finale 'ember'.
/// <para>
/// Task t4: the inline line-lists moved to the data-driven scripts <c>altar.*</c>
/// (Assets/Scripts/Dialogue/Dialogues/AltarDialogue.cs, DESIGN.md §7.4). Altar.cs keeps the
/// gameplay — lit state, flame light, RoarPulse, quest SetAvailable/Start/AddProgress — and
/// only picks which script id to show. Trust rewards and the texts are now node effects.
/// </para>
/// </summary>
public class Altar : Interactable
{
    public string questId = "altar";
    public bool isFinal;
    public float roarRadius = 5f;

    public string name_ru = "старый алтарь";

    /// <summary>Raised when an altar's flame state changes (graphics: ember particles subscribe).</summary>
    public static event System.Action<Altar, bool> LitChanged;

    Light flameLight;
    Renderer flameRend;
    FlickerFlame flicker;
    bool lit;

    void Start()
    {
        DragonController.Roared += OnRoar;
        var flame = transform.Find("Flame");
        if (flame != null)
        {
            // Read-only lookup. Never AddComponent<Light>() here: `GetComponent<Light>() ?? AddComponent<Light>()`
            // bypasses Unity's overloaded ==, so a stale/fake-null wrapper (runtime-added Light destroyed on
            // play exit with domain reload disabled) slipped through `??` and threw MissingComponentException
            // on the very next property set (Altar.cs:27 in Editor.log). Light + FlickerFlame must come from
            // the scene builder; if absent we skip all light operations instead of crashing.
            flameRend = flame.TryGetComponent(out Renderer r) ? r : null;
            flameLight = flame.TryGetComponent(out Light l) ? l : null;
            flicker = flame.TryGetComponent(out FlickerFlame ff) ? ff : null;
            if (flameLight != null) flameLight.intensity = 0f;   // unlit until the roar
            if (flicker != null) flicker.baseIntensity = 0f;
            SetFlameVisible(false);
        }

        AltarDialogues.Ensure(name_ru, isFinal);
    }

    void OnDestroy() { DragonController.Roared -= OnRoar; }

    void SetFlameVisible(bool v)
    {
        if (flameRend != null) flameRend.enabled = v;
    }

    void OnRoar(GameObject dragon, Vector3 pos)
    {
        if (lit) return;
        if (Vector3.Distance(pos, transform.position) > roarRadius) return;

        AltarDialogues.Ensure(name_ru, isFinal);

        // On a replay with stale progress the quest may already be Done — don't claim the
        // stone "stays silent" then; only block while the ember quest was never started.
        if (isFinal && QuestSystem.State("ember") != QState.Active && !QuestSystem.IsDone("ember"))
        {
            DialogueUI.TalkScript(AltarDialogues.SilentId);
            return;
        }

        lit = true;
        if (LitChanged != null) LitChanged(this, true); // graphics: enable altar embers
        RoarPulse.Spawn(transform.position + Vector3.up * 0.5f);
        // Unity's overloaded == treats a destroyed (fake-null) component as null, so these
        // guards fully skip light work when the scene has no Light/FlickerFlame on Flame.
        if (flameLight != null) flameLight.intensity = 2.4f;
        if (flicker != null) flicker.baseIntensity = 2.4f;
        SetFlameVisible(true);

        if (QuestSystem.State(questId) == QState.Locked) QuestSystem.SetAvailable(questId);
        QuestSystem.Start(questId);
        bool justCompleted = QuestSystem.AddProgress(questId, QuestSystem.Target(questId));
        // TrustSystem.Add + both texts are now onEnter effects of the chosen script (§7.4).
        DialogueUI.TalkScript(AltarDialogues.RoarId(isFinal, justCompleted));
    }

    public override string Prompt => "Коснуться " + name_ru;

    public override void Interact(GameObject dragon)
    {
        AltarDialogues.Ensure(name_ru, isFinal);
        DialogueUI.TalkScript(AltarDialogues.TouchId(isFinal, lit));
    }
}
