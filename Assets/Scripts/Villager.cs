using UnityEngine;

/// <summary>
/// Villager NPC of Duskfen. Behaviour depends on dragon trust:
/// afraid (&lt;30): flees when the dragon comes close;
/// wary (30-49): talks, sends you to the pond altar;
/// trusted (&gt;=50): sends you to the north (ember) altar.
/// <para>
/// Task t4: all dialogue content moved to the data-driven scripts
/// <c>&lt;slug&gt;.main</c> / <c>&lt;slug&gt;.flee</c>
/// (Assets/Scripts/Dialogue/Dialogues/VillagerDialogue.cs, DESIGN.md §7.2). Movement,
/// Prompt and the inspector fields are unchanged.
/// </para>
/// </summary>
public class Villager : Interactable
{
    public string villagerName = "Мила";
    public string role = "травница";
    public float fleeSpeed = 3.2f;
    public Color robeColor = new Color(0.45f, 0.35f, 0.6f);

    Transform body;
    float bobPhase;

    /// <summary>Per-object cache of the persistent <c>&lt;slug&gt;_warned</c> flag (DESIGN.md §7.2:
    /// cheaper than reading PlayerPrefs every frame). The flag itself — not this field — is the
    /// source of truth, so the warning shout no longer resets between scenes.</summary>
    bool warned;

    void Start()
    {
        bobPhase = Random.value * 6.2832f;
        body = transform.Find("Body");
        // TryGetComponent: a rebuilt figure without a MeshRenderer used to throw
        // MissingComponentException / NullReference on the bare GetComponent chain.
        if (body != null && body.TryGetComponent(out MeshRenderer mr) && mr.sharedMaterial != null)
            mr.sharedMaterial = Tint(mr.sharedMaterial, robeColor);

        warned = DialogueFlags.GetFlag(VillagerDialogues.WarnFlag(villagerName));
    }

    static Material Tint(Material src, Color c)
    {
        var m = new Material(src) { color = c };
        return m;
    }

    void Update()
    {
        var d = DragonController.Instance;
        if (d == null) return;
        Vector3 flat = new Vector3(transform.position.x, 0f, transform.position.z);
        Vector3 dflat = new Vector3(d.transform.position.x, 0f, d.transform.position.z);
        float dist = Vector3.Distance(flat, dflat);

        if (TrustSystem.Flees && dist < 7f)
        {
            var away = (flat - dflat).normalized;
            if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
            transform.position += new Vector3(away.x, 0f, away.z) * fleeSpeed * Time.deltaTime;
            transform.position = new Vector3(transform.position.x, WorldGround.HeightAt(transform.position), transform.position.z);
            transform.rotation = Quaternion.LookRotation(new Vector3(away.x, 0f, away.z));
            if (!warned && dist < 4.5f)
            {
                warned = true;                      // cache first: never retry per frame
                VillagerDialogues.Ensure(villagerName, role);
                // One-shot shout; n_warn writes the persistent flag on entry. false means the
                // flag was already set in an earlier scene → stay quiet (no panel blink).
                DialogueUI.TalkScript(VillagerDialogues.FleeId(villagerName));
            }
        }
        else if (!TrustSystem.Flees && body != null)
        {
            // Idle bob when calm.
            body.localPosition = new Vector3(0f, 1.1f + Mathf.Sin(Time.time * 2f + bobPhase) * 0.05f, 0f);
        }
    }

    public override string Prompt
    {
        get
        {
            if (TrustSystem.Flees) return "Не пугать: " + villagerName + " в страхе — подойти позже";
            return "Поговорить с " + villagerName;
        }
    }

    public override void Interact(GameObject dragon)
    {
        DialogueUI.TalkScript(VillagerDialogues.Ensure(villagerName, role));
    }
}
