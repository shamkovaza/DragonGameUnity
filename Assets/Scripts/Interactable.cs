using UnityEngine;

/// <summary>Base for anything the player can talk to / activate with E.</summary>
public abstract class Interactable : MonoBehaviour
{
    public abstract string Prompt { get; }
    public abstract void Interact(GameObject dragon);
}
