using System;
using UnityEngine;

public enum QState { Locked, Available, Active, Done }

/// <summary>Simple persistent quest chain for Chapter 1 (states in PlayerPrefs).</summary>
public static class QuestSystem
{
    public static event Action Changed;

    public static readonly string[] Ids = { "fireflies", "altar", "ember" };

    public static string Title(string id) => id switch
    {
        "fireflies" => "Ловцы искр",
        "altar" => "Память у воды",
        "ember" => "Уголёк для севера",
        _ => id
    };

    public static string Hint(string id) => id switch
    {
        "fireflies" => "Прыгни сквозь 3 искры-светлячка над прудом (Space).",
        "altar" => "Рыкни рядом со старым алтарём у пруда (F).",
        "ember" => "Дойди до Последнего Алтаря на севере и рыкни там (F).",
        _ => ""
    };

    static string K(string s, string k) => $"q.{s}.{k}";

    public static QState State(string id) => (QState)PlayerPrefs.GetInt(K(id, "state"), (int)QState.Locked);
    public static int Progress(string id) => PlayerPrefs.GetInt(K(id, "p"), 0);
    public static int Target(string id) => id == "fireflies" ? 3 : 1;
    public static bool IsDone(string id) => State(id) == QState.Done;

    public static void SetAvailable(string id)
    {
        if (State(id) == QState.Locked) Set(id, QState.Available);
    }

    public static void Start(string id)
    {
        if (State(id) <= QState.Available) Set(id, QState.Active);
    }

    /// <summary>Returns true when the quest just completed.</summary>
    public static bool AddProgress(string id, int n = 1)
    {
        if (State(id) != QState.Active) return false;
        int p = Mathf.Min(Progress(id) + n, Target(id));
        PlayerPrefs.SetInt(K(id, "p"), p);
        PlayerPrefs.Save();
        Changed?.Invoke();
        if (p >= Target(id))
        {
            Set(id, QState.Done);
            return true;
        }
        return false;
    }

    static void Set(string id, QState s)
    {
        PlayerPrefs.SetInt(K(id, "state"), (int)s);
        PlayerPrefs.Save();
        Changed?.Invoke();
    }

    public static void ResetAll()
    {
        foreach (var id in Ids)
        {
            PlayerPrefs.DeleteKey(K(id, "state"));
            PlayerPrefs.DeleteKey(K(id, "p"));
        }
    }
}
