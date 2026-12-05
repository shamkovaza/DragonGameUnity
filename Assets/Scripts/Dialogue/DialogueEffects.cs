using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// An effect that must NOT run now: <c>RunOnCloseAction</c> / <c>RunOnCloseScript</c>
/// are queued by the runner and executed by <see cref="DialogueRunner.Close"/> in
/// enqueue order (DESIGN.md §3).
///
/// Declared in the global namespace — this is deliberately NOT System.DeferredEffect
/// (DESIGN.md §3 calls this out explicitly).
/// </summary>
[Serializable]
public struct DeferredEffect
{
    public EffectKind kind;
    /// <summary>scriptId for RunOnCloseScript; reason/label otherwise.</summary>
    public string s;
    /// <summary>The callback for RunOnCloseAction.</summary>
    public Action action;

    public DeferredEffect(EffectKind kind, string s = null, Action action = null)
    {
        this.kind = kind;
        this.s = s;
        this.action = action;
    }
}

/// <summary>
/// Stateless applier of <see cref="DialogueEffect"/> (DESIGN.md §3).
///
/// <paramref name="deferSink"/> decides the timing: null → everything applies
/// immediately (deferred kinds run on the spot, which is what the legacy shim and any
/// non-runner caller wants); non-null → <c>RunOnClose*</c> effects are handed to the sink
/// (the runner's queue) and every other kind applies now.
/// </summary>
public static class DialogueEffects
{
    public static void Apply(DialogueEffect e, Action<DeferredEffect> deferSink = null)
    {
        if (e == null) return;
        switch (e.kind)
        {
            case EffectKind.AddTrust:
                TrustSystem.Add(e.i, string.IsNullOrEmpty(e.s) ? "диалог" : e.s);
                break;

            case EffectKind.SetFlag:
                DialogueFlags.SetFlag(e.s, e.i != 0);
                break;

            case EffectKind.QuestSetAvailable:
                QuestSystem.SetAvailable(e.s);
                break;

            case EffectKind.QuestStart:
                QuestSystem.Start(e.s);
                break;

            case EffectKind.QuestAddProgress:
                QuestSystem.AddProgress(e.s, e.i == 0 ? 1 : e.i);
                break;

            case EffectKind.RunOnCloseAction:
                if (e.action == null)
                {
                    Debug.LogWarning("[Dialogue] RunOnCloseAction effect has no action (lost by the JSON path?) → skipped");
                    break;
                }
                if (deferSink != null) deferSink(new DeferredEffect(e.kind, e.s, e.action));
                else SafeInvoke(e.action);
                break;

            case EffectKind.RunOnCloseScript:
                if (string.IsNullOrEmpty(e.s))
                {
                    Debug.LogWarning("[Dialogue] RunOnCloseScript effect without scriptId → skipped");
                    break;
                }
                if (deferSink != null) deferSink(new DeferredEffect(e.kind, e.s, null));
                else DialogueDatabase.RequestScriptAfterClose(e.s); // no runner: fire the queue immediately
                break;

            case EffectKind.Callback:
                if (e.action == null)
                {
                    Debug.LogWarning("[Dialogue] Callback effect has no action (lost by the JSON path?) → skipped");
                    break;
                }
                SafeInvoke(e.action);
                break;

            default:
                Debug.LogWarning($"[Dialogue] Unknown EffectKind {e.kind} → skipped");
                break;
        }
    }

    public static void ApplyAll(List<DialogueEffect> list, Action<DeferredEffect> deferSink = null)
    {
        if (list == null) return;
        for (int i = 0; i < list.Count; i++) Apply(list[i], deferSink);
    }

    /// <summary>Runs a user callback so one throwing NPC script cannot break the dialogue machine.</summary>
    static void SafeInvoke(Action a)
    {
        try { a(); }
        catch (Exception e) { Debug.LogError($"[Dialogue] effect callback threw: {e.Message}"); }
    }
}
