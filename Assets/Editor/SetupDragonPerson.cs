using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Sets up DragonPersonWithAnimation_merged.glb (imported by glTFast) as a game character:
/// builds an AnimatorController with the glb's "idle"/"run" clips, places the character on
/// the Plane in the open scene at ~1.9 m height, saves Assets/Prefabs/DragonPerson.prefab
/// and saves the scene. Auto-runs once after scripts compile; re-run manually via the menu.
/// </summary>
public static class SetupDragonPerson
{
    const string GlbPath = "Assets/Models/DragonPersonWithAnimation_merged.glb";
    const string ControllerPath = "Assets/AnimatorControllers/DragonPerson.controller";
    const string PrefabPath = "Assets/Prefabs/DragonPerson.prefab";
    const string RootName = "DragonPerson";
    const float DesiredHeight = 1.9f; // meters (model is ~9.47 units tall -> scale ~0.2)

    const string MarkerName = "DragonSetup.done";
    const double TimeoutSec = 300.0;

    static double s_deadline;

    [InitializeOnLoadMethod]
    static void AutoSetup()
    {
        if (MarkerExists()) return;
        s_deadline = EditorApplication.timeSinceStartup + TimeoutSec;
        EditorApplication.update -= Poll;
        EditorApplication.update += Poll;
    }

    static void Poll()
    {
        if (MarkerExists())
        {
            EditorApplication.update -= Poll;
            return;
        }
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(GlbPath);
        if (source != null && FindClips(source, out _, out _))
        {
            EditorApplication.update -= Poll;
            Setup();
            return;
        }
        if (EditorApplication.timeSinceStartup > s_deadline)
        {
            EditorApplication.update -= Poll;
            Debug.LogWarning("[SetupDragonPerson] Auto-setup timed out waiting for glb import; run Tools > Dragon > Setup Dragon Person manually.");
        }
    }

    [MenuItem("Tools/Dragon/Setup Dragon Person (force)")]
    public static void SetupMenu()
    {
        DeleteMarker();
        Setup();
    }

    [MenuItem("Tools/Dragon/Remove Dragon Person From Scene")]
    public static void RemoveMenu()
    {
        var go = GameObject.Find(RootName);
        if (go != null)
        {
            Undo.DestroyObjectImmediate(go);
            var scene = go.scene;
            if (scene.IsValid()) EditorSceneManager.MarkSceneDirty(scene);
        }
    }

    public static void Setup()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(GlbPath);
        if (source == null)
        {
            Debug.LogError($"[SetupDragonPerson] No prefab at {GlbPath}. Is glTFast installed and the glb imported?");
            return;
        }
        if (!FindClips(source, out var idle, out var run))
        {
            Debug.LogError("[SetupDragonPerson] idle/run AnimationClips not found in the glb import.");
            return;
        }

        // Replace any previous instance.
        var existing = GameObject.Find(RootName);
        if (existing != null) Object.DestroyImmediate(existing);

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
        instance.name = RootName;
        instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        // Fully unpack -> stable standalone scene object (glb re-imports won't churn it).
        PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        // glTFast puts the Animator on the glTF scene node; fall back to adding on root.
        var animator = instance.GetComponentInChildren<Animator>(true);
        if (animator == null) animator = instance.AddComponent<Animator>();
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        var controller = BuildController(idle, run);
        animator.runtimeAnimatorController = controller;

        // Scale to human height using world bounds at scale 1.
        var renderers = instance.GetComponentsInChildren<Renderer>(true);
        Bounds raw = default;
        float height = 0f;
        bool hasBounds = renderers.Length > 0;
        if (hasBounds)
        {
            raw = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) raw.Encapsulate(renderers[i].bounds);
            height = raw.size.y;
        }
        float scale = height > 0.01f ? DesiredHeight / height : 0.2f;
        instance.transform.localScale = Vector3.one * scale;

        // Re-measure after scaling and stand feet on the Plane (y = 0).
        if (hasBounds)
        {
            raw = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) raw.Encapsulate(renderers[i].bounds);
            instance.transform.position = new Vector3(0f, -raw.min.y, 0f);
        }

        // Save a reusable prefab.
        EnsureFolderFor(PrefabPath);
        PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath, out bool prefabOk);

        // Persist the scene so the character survives reloads.
        var scene = instance.scene;
        if (scene.IsValid())
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        WriteMarker();
        Selection.activeGameObject = instance;
        Debug.Log($"[SetupDragonPerson] OK: {RootName} placed (scale {scale:F3}, height {height * scale:F2} m, anims: idle+run, controller {ControllerPath}, prefab {(prefabOk ? PrefabPath : "save failed")}");
    }

    static bool FindClips(GameObject source, out AnimationClip idle, out AnimationClip run)
    {
        idle = null; run = null;
        foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(GlbPath))
        {
            if (obj is AnimationClip clip)
            {
                if (clip.name.Equals("idle", System.StringComparison.OrdinalIgnoreCase)) idle = clip;
                else if (clip.name.Equals("run", System.StringComparison.OrdinalIgnoreCase)) run = clip;
            }
        }
        return idle != null && run != null;
    }

    static AnimatorController BuildController(AnimationClip idle, AnimationClip run)
    {
        EnsureFolderFor(ControllerPath);
        if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null)
            AssetDatabase.DeleteAsset(ControllerPath);

        var controller = AnimatorController.CreateAnimatorControllerAtPathWithClip(ControllerPath, idle);
        var sm = controller.layers[0].stateMachine;
        var idleState = sm.states[0].state;

        var runState = sm.AddState(run.name, new Vector3(300f, 0f, 0f));
        runState.motion = run;

        controller.AddParameter("Run", AnimatorControllerParameterType.Bool);

        var toRun = idleState.AddTransition(runState);
        toRun.hasExitTime = false;
        toRun.duration = 0.25f;
        toRun.AddCondition(AnimatorConditionMode.If, 0f, "Run");

        var toIdle = runState.AddTransition(idleState);
        toIdle.hasExitTime = false;
        toIdle.duration = 0.25f;
        toIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "Run");

        idleState.name = "Idle";
        runState.name = "Run";
        AssetDatabase.SaveAssets();
        return controller;
    }

    static void EnsureFolderFor(string assetPath)
    {
        var dir = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
        if (string.IsNullOrEmpty(dir) || dir == "Assets" || AssetDatabase.IsValidFolder(dir)) return;
        var parent = Path.GetDirectoryName(dir)?.Replace('\\', '/');
        EnsureFolderFor((string.IsNullOrEmpty(parent) ? "Assets" : parent) + "/x"); // ensure ancestors
        if (!AssetDatabase.IsValidFolder(dir))
            AssetDatabase.CreateFolder(parent, Path.GetFileName(dir));
    }

    static string MarkerPath => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Library", MarkerName);
    static bool MarkerExists() => File.Exists(MarkerPath);
    static void WriteMarker() { try { File.WriteAllText(MarkerPath, System.DateTime.Now.ToString("s")); } catch { } }
    static void DeleteMarker() { try { if (File.Exists(MarkerPath)) File.Delete(MarkerPath); } catch { } }
}
