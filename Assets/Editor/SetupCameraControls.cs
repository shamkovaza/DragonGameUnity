using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Wires WoW-style camera + WASD controls into SampleScene once the runtime scripts
/// (DragonController, ThirdPersonCamera) are compiled: adds DragonController to
/// DragonPerson, ThirdPersonCamera to Main Camera (target = DragonPerson), saves the
/// scene and updates the prefab. Auto-runs after compilation; re-runnable via menu.
/// </summary>
[InitializeOnLoad]
public static class SetupCameraControls
{
    const string ScenePath = "Assets/Scenes/SampleScene.unity";
    const string DragonName = "DragonPerson";
    const string PrefabPath = "Assets/Prefabs/DragonPerson.prefab";
    const string MarkerName = "CameraControls.done";

    static double s_deadline;

    static SetupCameraControls()
    {
        if (MarkerExists()) return;
        s_deadline = EditorApplication.timeSinceStartup + 180.0;
        EditorApplication.update += Poll;
    }

    static void Poll()
    {
        if (MarkerExists())
        {
            EditorApplication.update -= Poll;
            return;
        }
        // Wait until the runtime assembly with our scripts exists.
        var ctrlType = System.Type.GetType("DragonController, Assembly-CSharp");
        var camType = System.Type.GetType("ThirdPersonCamera, Assembly-CSharp");
        if (ctrlType != null && camType != null)
        {
            EditorApplication.update -= Poll;
            Apply();
            return;
        }
        if (EditorApplication.timeSinceStartup > s_deadline)
        {
            EditorApplication.update -= Poll;
            Debug.LogWarning("[SetupCameraControls] Timed out waiting for scripts to compile; run Tools > Dragon > Apply Camera WASD Controls manually.");
        }
    }

    [MenuItem("Tools/Dragon/Apply Camera WASD Controls")]
    public static void ApplyMenu()
    {
        DeleteMarker();
        Apply();
    }

    public static void Apply()
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var dragon = GameObject.Find(DragonName);
        if (dragon == null || scene.path.Replace('\\', '/') != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            dragon = GameObject.Find(DragonName);
        }
        if (dragon == null)
        {
            Debug.LogError("[SetupCameraControls] DragonPerson not found in scene. Run the dragon setup first.");
            return;
        }

        var camGo = GameObject.Find("Main Camera");
        if (camGo == null)
        {
            Debug.LogError("[SetupCameraControls] Main Camera not found.");
            return;
        }

        var ctrl = dragon.GetComponent(System.Type.GetType("DragonController, Assembly-CSharp"));
        if (ctrl == null) ctrl = dragon.AddComponent(System.Type.GetType("DragonController, Assembly-CSharp"));

        var camComp = camGo.GetComponent(System.Type.GetType("ThirdPersonCamera, Assembly-CSharp"));
        if (camComp == null) camComp = camGo.AddComponent(System.Type.GetType("ThirdPersonCamera, Assembly-CSharp"));

        // Set target via serialized property (works without compile-time type dependency).
        var so = new SerializedObject(camComp);
        var targetProp = so.FindProperty("target");
        if (targetProp != null) targetProp.objectReferenceValue = dragon.transform;
        so.ApplyModifiedPropertiesWithoutUndo();

        // Tune feel: existing serialized components keep old field values, so write them explicitly.
        var soCtrl = new SerializedObject(ctrl);
        SetF(soCtrl, "turnSpeed", 130f);
        SetF(soCtrl, "footstepIntervalRun", 0.52f);
        SetF(soCtrl, "footstepIntervalSprint", 0.40f);
        soCtrl.ApplyModifiedPropertiesWithoutUndo();
        // v2 "pleasant orbit": direct non-inverted drag, one fast smoothing
        // layer, eased wheel zoom, WoW assist off.
        SetF(so, "sensitivity", 0.16f);
        SetF(so, "followLerp", 12f);
        SetF(so, "mouseDamp", 18f);
        SetF(so, "zoomDamp", 8f);
        SetF(so, "minYawPitch", -20f);
        SetF(so, "maxYawPitch", 70f);
        var assist = so.FindProperty("autoYawFollow");
        if (assist != null) assist.boolValue = false;
        so.ApplyModifiedPropertiesWithoutUndo();

        // Park the camera behind the character (model front is -Z, so behind = +Z of root
        // at identity rotation) so the editor view matches Play mode.
        var look = dragon.transform.position + Vector3.up * 1.5f;
        float yaw = dragon.transform.eulerAngles.y + 180f;
        var rot = Quaternion.Euler(12f, yaw, 0f);
        camGo.transform.SetPositionAndRotation(look - rot * Vector3.forward * 4.5f, rot);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        // Keep the prefab in sync so future instantiations already have the controls.
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null)
            PrefabUtility.SaveAsPrefabAsset(dragon, PrefabPath, out _);

        WriteMarker();
        Debug.Log("[SetupCameraControls] OK: DragonController on DragonPerson + ThirdPersonCamera on Main Camera (target set), scene saved.");
    }

    static void SetF(SerializedObject so, string prop, float v)
    {
        var p = so.FindProperty(prop);
        if (p != null) p.floatValue = v;
    }

    static string MarkerPath => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Library", MarkerName);
    static bool MarkerExists() => File.Exists(MarkerPath);
    static void WriteMarker() { try { File.WriteAllText(MarkerPath, System.DateTime.Now.ToString("s")); } catch { } }
    static void DeleteMarker() { try { if (File.Exists(MarkerPath)) File.Delete(MarkerPath); } catch { } }
}
// retrigger
// retrigger2
