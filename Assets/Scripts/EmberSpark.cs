using UnityEngine;

/// <summary>Floating spark (firefly). Touch it mid-jump to collect; feeds the ember quest.</summary>
public class EmberSpark : MonoBehaviour
{
    public string questId = "fireflies";
    public float trustPerSpark = 5;
    Vector3 home;
    float phase;
    bool taken;

    void Start()
    {
        home = transform.position;
        phase = Random.value * 6.28f;
    }

    void Update()
    {
        if (taken) return;
        transform.position = home + Vector3.up * Mathf.PerlinNoise(phase + Time.time * .9f, phase) * 0.7f;
        var d = DragonController.Instance;
        if (d == null) return;
        if (Vector3.Distance(d.transform.position + Vector3.up * 1.5f, transform.position) < 2.2f)
            Collect();
    }

    void Collect()
    {
        taken = true;
        RoarPulse.Spawn(transform.position);
        if (QuestSystem.State(questId) == QState.Locked) QuestSystem.SetAvailable(questId);
        QuestSystem.Start(questId);
        bool done = QuestSystem.AddProgress(questId);
        TrustSystem.Add(done ? (int)trustPerSpark + 5 : (int)trustPerSpark, done ? "все искры собраны" : "искра поймана");
        var go = gameObject;
        // TryGetComponent: Destroy(GetComponent<MeshRenderer>()) threw/warned when the
        // spark had no renderer (builder variant / already stripped).
        if (TryGetComponent(out MeshRenderer mr)) Destroy(mr);
        Destroy(go, 0.01f);
    }
}
