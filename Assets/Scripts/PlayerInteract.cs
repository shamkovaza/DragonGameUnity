using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>E-interaction: finds the nearest Interactable and shows its prompt.</summary>
public class PlayerInteract : MonoBehaviour
{
    public float radius = 3.4f;
    Interactable nearest;

    void Update()
    {
        nearest = null;
        float best = radius;
        // FindObjectsSortMode overload is deprecated in Unity 6 (CS0618); the parameterless
        // overload keeps the same all-active behaviour. `it == null` uses Unity's overloaded
        // ==, so destroyed (fake-null) interactables from a scene rebuild are skipped safely.
        foreach (var it in Object.FindObjectsByType<Interactable>())
        {
            if (it == null) continue;
            float d = Vector3.Distance(transform.position, it.transform.position);
            if (d < best) { best = d; nearest = it; }
        }
        DialogueUI.SetPrompt(nearest != null && !DialogueUI.IsOpen ? "[E] " + nearest.Prompt : "");
        var kb = Keyboard.current;
        // Time.frameCount check: the E press that closed the final dialogue line lands on the
        // same frame as the panel going away — without it the NPC instantly re-opens Interact.
        if (kb != null && kb.eKey.wasPressedThisFrame && nearest != null && !DialogueUI.IsOpen
            && Time.frameCount != DialogueUI.LastCloseFrame)
            nearest.Interact(gameObject);
    }
}
