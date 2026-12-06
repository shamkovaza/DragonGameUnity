using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds "Assets/Scenes/Valley.unity" — Chapter 1 of the Valley of the Dying Flame:
/// procedural height-field ground (ZoneAnchor.Height), pond with ember sparks, village
/// with campfire + elder + villagers, pond altar, north altar, an Ashwarden scout,
/// and the DragonPerson placed at the spawn meadow with camera & interactions.
/// Visual pass: procedural sunset skybox, global volume (bloom/colour/vignette/tonemap),
/// transparent shimmering water, ember & dust particles, bushes/reeds/flowers/lanterns/
/// fence/log props, north trail submesh and longer shadows.
/// Runs once automatically after scripts compile; re-runnable from the menu.
/// </summary>
[InitializeOnLoad]
public static class BuildValleyZone
{
    const string ScenePath = "Assets/Scenes/Valley.unity";
    const string MarkerName = "ValleyZone.done";
    const string DragonPrefabPath = "Assets/Prefabs/DragonPerson.prefab";
    const string SkyMatPath = "Assets/Materials/ValleySky.mat";
    const string ParticleMatPath = "Assets/Materials/EmberParticleAdditive.mat";
    const string VolumeProfilePath = "Assets/Settings/ValleyVolume.asset";
    static double deadline;

    // URP Lit shader for all procedural props.
    static readonly Color GrassCol = new Color(0.28f, 0.36f, 0.24f);   // warmer dusk grass (p.6)
    static readonly Color RockCol = new Color(0.35f, 0.32f, 0.38f);    // violet dusk rock (p.6)
    static readonly Color SandCol = new Color(0.361f, 0.333f, 0.282f);
    static readonly Color PathCol = new Color(0.44f, 0.37f, 0.27f);    // pale troopa dirt (p.6)
    static readonly Color WaterCol = new Color(0.075f, 0.185f, 0.265f, 0.75f); // deep blue-grey, alpha .75
    static readonly Color TrunkCol = new Color(0.239f, 0.184f, 0.137f);
    static readonly Color LeafCol = new Color(0.141f, 0.271f, 0.196f);
    static readonly Color ReedCol = new Color(0.30f, 0.34f, 0.25f);
    static readonly Color FlowerCol = new Color(0.95f, 0.72f, 0.28f);
    static readonly Color EmberCol = new Color(1f, 0.75f, 0.25f);

    static Material matLit, matGrass, matRock, matSand, matPath, matWater, matTrunk, matLeaf, matEmber, matStone,
                    matRobe, matRoof, matFlame, matParticle, matReed, matFlower, matGlint, matSky;

    /// <summary>Prop placement exclusion points (huts, actors, altars ...).</summary>
    static readonly System.Collections.Generic.List<Vector3> s_Occupied =
        new System.Collections.Generic.List<Vector3>();

    static BuildValleyZone()
    {
        if (MarkerExists()) return;
        deadline = EditorApplication.timeSinceStartup + 240.0;
        EditorApplication.update += Poll;
    }

    static void Poll()
    {
        if (MarkerExists()) { EditorApplication.update -= Poll; return; }
        bool ok = true;
        string[] types =
        {
            "ZoneAnchor, Assembly-CSharp", "Villager, Assembly-CSharp", "Elder, Assembly-CSharp",
            "Altar, Assembly-CSharp", "EmberSpark, Assembly-CSharp", "PlayerInteract, Assembly-CSharp",
            "FlickerFlame, Assembly-CSharp", "IntroTrigger, Assembly-CSharp", "Ashwarden, Assembly-CSharp",
            "RoarPulse, Assembly-CSharp", "WaterShimmer, Assembly-CSharp", "EmberParticles, Assembly-CSharp"
        };
        foreach (var t in types) if (System.Type.GetType(t) == null) { ok = false; break; }
        if (ok) { EditorApplication.update -= Poll; Build(); return; }
        if (EditorApplication.timeSinceStartup > deadline)
        {
            EditorApplication.update -= Poll;
            Debug.LogWarning("[BuildValleyZone] Waiting for scripts timed out; run Tools > Dragon > Build Valley Zone.");
        }
    }

    [MenuItem("Tools/Dragon/Build Valley Zone")]
    public static void BuildMenu() { DeleteMarker(); Build(); }

    [MenuItem("Tools/Dragon/Delete Valley Zone Marker (allow rebuild)")]
    public static void ClearMarkerMenu() { DeleteMarker(); Debug.Log("[BuildValleyZone] Marker deleted — the zone rebuilds on next editor reload/focus."); }

    [MenuItem("Tools/Dragon/Reset Chapter 1 Progress (quests + trust)")]
    public static void ResetProgressMenu()
    {
        QuestSystem.ResetAll();
        TrustSystem.Reset();
        PlayerPrefs.DeleteKey("q.know.ashwarden");
        PlayerPrefs.DeleteKey("intro.seen");
        PlayerPrefs.Save();
        Debug.Log("[BuildValleyZone] Chapter 1 progress reset — quests Locked, trust 10. Play Valley scene for a fresh start.");
    }

    public static void Build()
    {
        try { BuildInner(); WriteMarker(); }
        catch (Exception e) { Debug.LogError("[BuildValleyZone] FAILED: " + e); }
    }

    static void BuildInner()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        s_Occupied.Clear();

        matLit = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/URP-Lit-Procedural.mat");
        if (matLit == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");
            var sh = Shader.Find("Universal Render Pipeline/Lit");
            matLit = new Material(sh);
            AssetDatabase.CreateAsset(matLit, "Assets/Materials/URP-Lit-Procedural.mat");
        }
        matGrass = Col(GrassCol); matRock = Col(RockCol); matSand = Col(SandCol); matPath = Col(PathCol);
        matTrunk = Col(TrunkCol); matLeaf = Col(LeafCol); matStone = Col(new Color(0.30f, 0.29f, 0.32f));
        matRobe = Col(new Color(0.45f, 0.35f, 0.6f)); matRoof = Col(new Color(0.30f, 0.18f, 0.14f));
        matEmber = Emissive(EmberCol, 3f);
        matFlame = Emissive(new Color(1f, 0.45f, 0.12f), 4f);
        matWater = Transparent(WaterCol, 0.92f, 0.05f);
        matReed = Col(ReedCol); matFlower = Col(FlowerCol);
        matGlint = Emissive(new Color(0.35f, 0.6f, 0.75f), 0.9f);
        matGlint.SetColor("_BaseColor", new Color(0.1f, 0.25f, 0.32f));
        matParticle = ParticleAdditiveMaterial();
        matSky = SkyMaterial();

        BuildEnvironment();
        BuildLights();
        BuildSky();
        var dragon = BuildDragon();
        BuildPondProps();
        BuildVillage(dragon);
        BuildAltars();
        BuildProps();
        BuildWaterFX();
        BuildAirFX();
        BuildIntro();
        BuildGlobalVolume();
        CameraWire(dragon);

        if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
            AssetDatabase.CreateFolder("Assets", "Scenes");
        EditorSceneManager.SaveScene(scene, ScenePath);

        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(ScenePath, true),
            new EditorBuildSettingsScene("Assets/Scenes/SampleScene.unity", true),
        };
        Debug.Log("[BuildValleyZone] OK: Valley.unity built — meadow, village, pond sparks, 2 altars, ashwarden, "
                  + "plus visual pass (procedural sky, global volume bloom/colour/vignette/ACES, transparent shimmering "
                  + "water, ember + dust particle systems, bushes/reeds/flowers/lanterns/fence/log, north trail, 80 m shadows). Play!");
    }

    // ---------------- environment ----------------

    static void BuildEnvironment()
    {
        // Height-field mesh, 4 submeshes: grass / rock / pond sand / north trail.
        float x0 = -140, x1 = 140, z0 = -70, z1 = 175, step = 3f;
        int nx = Mathf.CeilToInt((x1 - x0) / step) + 1, nz = Mathf.CeilToInt((z1 - z0) / step) + 1;
        var verts = new Vector3[nx * nz];
        var norms = new Vector3[nx * nz];
        for (int zi = 0; zi < nz; zi++)
            for (int xi = 0; xi < nx; xi++)
            {
                float x = x0 + xi * step, z = z0 + zi * step;
                verts[zi * nx + xi] = new Vector3(x, ZoneAnchor.Height(x, z), z);
            }
        // normals by neighbours
        for (int zi = 0; zi < nz; zi++)
            for (int xi = 0; xi < nx; xi++)
            {
                Vector3 p = verts[zi * nx + xi];
                Vector3 r = xi + 1 < nx ? verts[zi * nx + xi + 1] : p + Vector3.right;
                Vector3 u = zi + 1 < nz ? verts[(zi + 1) * nx + xi] : p + Vector3.forward;
                norms[zi * nx + xi] = Vector3.Normalize(Vector3.Cross(r - p, u - p) * -1f);
            }

        var grass = new System.Collections.Generic.List<int>();
        var rock = new System.Collections.Generic.List<int>();
        var sand = new System.Collections.Generic.List<int>();
        var path = new System.Collections.Generic.List<int>();
        float waterY = ZoneAnchor.Height(ZoneAnchor.PondCenter.x, ZoneAnchor.PondCenter.y) + 2.6f;

        // Trail: village green (6,0) -> north altar, light dirt stripe (p.6).
        Vector2 pa = new Vector2(6f, 0f), pb = ZoneAnchor.NorthAltarPos;
        Vector2 ab = pb - pa; float abLen2 = Mathf.Max(0.001f, ab.sqrMagnitude);

        for (int zi = 0; zi < nz - 1; zi++)
            for (int xi = 0; xi < nx - 1; xi++)
            {
                int a = zi * nx + xi, b = a + 1, c = a + nx, d = c + 1;
                Vector3 nrm = (norms[a] + norms[b] + norms[c] + norms[d]) * 0.25f;
                float h = (verts[a].y + verts[b].y + verts[c].y + verts[d].y) * 0.25f;
                var tri = new int[6] { a, c, b, b, c, d };

                float cx = (verts[a].x + verts[d].x) * 0.5f, cz = (verts[a].z + verts[d].z) * 0.5f;
                float t = Mathf.Clamp01(((cx - pa.x) * ab.x + (cz - pa.y) * ab.y) / abLen2);
                float px = pa.x + ab.x * t, pz = pa.y + ab.y * t;
                float dPath = Mathf.Sqrt((cx - px) * (cx - px) + (cz - pz) * (cz - pz));
                float width = 3.1f + 1.35f * Mathf.Sin(cx * 0.19f) * Mathf.Cos(cz * 0.13f);

                var dst = nrm.y < 0.78f ? rock
                        : (h < waterY ? sand
                        : (dPath < width && t > 0.02f && t < 0.98f ? path : grass));
                dst.AddRange(tri);
            }

        var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.vertices = verts; mesh.normals = norms;
        mesh.subMeshCount = 4;
        mesh.SetTriangles(grass, 0); mesh.SetTriangles(rock, 1);
        mesh.SetTriangles(sand, 2); mesh.SetTriangles(path, 3);
        mesh.RecalculateBounds();

        var go = new GameObject("ValleyGround");
        var mf = go.AddComponent<MeshFilter>(); mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = new[] { matGrass, matRock, matSand, matPath };
        var col = go.AddComponent<MeshCollider>(); col.sharedMesh = mesh;

        // Pond water disc — transparent, no collider, shimmer animation (p.3).
        var pond = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pond.name = "Pond";
        DestroyImmediate(pond.GetComponent<Collider>());
        pond.transform.position = new Vector3(ZoneAnchor.PondCenter.x, waterY, ZoneAnchor.PondCenter.y);
        pond.transform.localScale = new Vector3(15.5f, 0.12f, 15.5f);
        var pr = pond.GetComponent<MeshRenderer>();
        pr.sharedMaterial = matWater;
        pr.shadowCastingMode = ShadowCastingMode.Off;
        pr.receiveShadows = false;
        var sh = pond.AddComponent<WaterShimmer>();
        sh.basePos = pond.transform.position;
        sh.bobAmplitude = 0.015f;
        sh.tiltDegrees = 0.3f;

        // Anchor (defines height fn).
        new GameObject("ZoneAnchor").AddComponent(System.Type.GetType("ZoneAnchor, Assembly-CSharp"));

        // Scatter trees & rocks deterministically.
        var rng = new System.Random(1337);
        int placed = 0, tries = 0;
        while (placed < 46 && tries < 600)
        {
            tries++;
            float x = (float)(rng.NextDouble() * 260 - 140);
            float z = (float)(rng.NextDouble() * 230 - 65);
            float h = ZoneAnchor.Height(x, z);
            if (h < 1.4f || h > 11f) continue; // no trees in pond/peaks
            if (Dist(x, z, 0, -20) < 20f) continue;          // spawn meadow clear
            if (Dist(x, z, ZoneAnchor.PondCenter.x, ZoneAnchor.PondCenter.y) < 12f) continue; // pond shore clear
            if (Mathf.Abs(x) < 14f && z > -20f && z < 95f) continue; // keep a path north
            float s = 0.8f + (float)rng.NextDouble() * 0.9f;
            var tree = new GameObject("Tree");
            tree.transform.position = new Vector3(x, h, z);
            Occupy(tree.transform.position);
            var tr = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tr.name = "Trunk"; tr.transform.SetParent(tree.transform, false);
            tr.transform.localScale = new Vector3(0.5f * s, 1.6f * s, 0.5f * s);
            tr.transform.localPosition = new Vector3(0, 1.6f * s, 0);
            tr.GetComponent<MeshRenderer>().sharedMaterial = matTrunk;
            var top = MakeCone(tree.transform, "Canopy");
            top.transform.localScale = new Vector3(2.6f * s, 3.4f * s, 2.6f * s);
            top.transform.localPosition = new Vector3(0, 4.4f * s, 0);
            top.GetComponent<MeshRenderer>().sharedMaterial = matLeaf;
            DestroyImmediate(tree.GetComponent<Collider>());
            placed++;
            if (placed % 3 == 0)
            {
                var rk = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                rk.name = "Rock";
                rk.transform.position = new Vector3(x + 2f, h + 0.2f, z - 1.4f);
                rk.transform.localScale = new Vector3(1.1f, 0.8f, 1.1f) * s;
                rk.GetComponent<MeshRenderer>().sharedMaterial = matStone;
                DestroyImmediate(rk.GetComponent<Collider>());
            }
        }
    }

    static void BuildLights()
    {
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.25f, 0.24f, 0.40f);
        RenderSettings.ambientEquatorColor = new Color(0.34f, 0.24f, 0.22f);  // warmer horizon band (p.7)
        RenderSettings.ambientGroundColor = new Color(0.18f, 0.14f, 0.16f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = new Color(0.44f, 0.33f, 0.36f);             // matches sky horizon
        RenderSettings.fogDensity = 0.0085f;

        var lightGo = new GameObject("Directional Light");
        var li = lightGo.AddComponent<Light>();
        li.type = LightType.Directional;
        li.color = new Color(1f, 0.62f, 0.42f); // low sun of a dying flame
        li.intensity = 1.35f;
        li.shadows = LightShadows.Soft;
        lightGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
        RenderSettings.sun = li;

        // Long, crisp dusk shadows (p.7). QualitySettings for the built-in path ...
        QualitySettings.shadowDistance = 80f;
        QualitySettings.shadowResolution = UnityEngine.ShadowResolution.High;
        QualitySettings.shadowCascades = 4;
        // ... and on the active URP asset (URP reads its own shadowDistance, not QualitySettings).
        // Persist it: without SetDirty/Save the PC_RPAsset.asset keeps m_ShadowDistance: 50.
        var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline
                  as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
        if (urp != null)
        {
            urp.shadowDistance = 80f;
            EditorUtility.SetDirty(urp);
            AssetDatabase.SaveAssetIfDirty(urp);
            Debug.Log("[BuildValleyZone] URP asset shadow distance -> 80 m (saved).");
        }
    }

    // ---------------- sky & post (visual pass) ----------------

    /// <summary>Procedural sunset skybox material asset (p.1).</summary>
    static Material SkyMaterial()
    {
        var sh = Shader.Find("Skybox/Procedural");
        if (sh == null) { Debug.LogWarning("[BuildValleyZone] 'Skybox/Procedural' not found — sky stays default."); return null; }

        var m = AssetDatabase.LoadAssetAtPath<Material>(SkyMatPath);
        if (m == null || m.shader != sh)
        {
            if (m != null) AssetDatabase.DeleteAsset(SkyMatPath);
            m = new Material(sh) { name = "ValleySky" };
            if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");
            AssetDatabase.CreateAsset(m, SkyMatPath);
        }
        m.SetFloat("_SunDisk", 2f);            // high quality sun disc + glow
        m.SetFloat("_SunSize", 0.055f);
        m.SetFloat("_SunSizeConvergence", 3.5f);
        m.SetFloat("_AtmosphereThickness", 0.92f); // thick haze -> red horizon
        m.SetColor("_SkyTint", new Color(0.86f, 0.62f, 0.55f));
        m.SetColor("_GroundColor", new Color(0.20f, 0.16f, 0.19f));
        m.SetFloat("_Exposure", 1.05f);
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssetIfDirty(m);
        return m;
    }

    static void BuildSky()
    {
        if (matSky != null) RenderSettings.skybox = matSky;
    }

    /// <summary>
    /// Global volume: Bloom / ColorAdjustments / Vignette / Tonemapping.
    /// VolumeProfile is a runtime ScriptableObject (UnityEngine.Rendering.VolumeProfile);
    /// its override components are saved as sub-assets of the profile.
    /// </summary>
    static void BuildGlobalVolume()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Settings")) AssetDatabase.CreateFolder("Assets", "Settings");
        // Re-run safety: old profile (with its sub-assets) must go before CreateAsset on the same path.
        if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath) != null)
            AssetDatabase.DeleteAsset(VolumeProfilePath);

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "ValleyVolume";
        AssetDatabase.CreateAsset(profile, VolumeProfilePath);

        var bloom = profile.Add<UnityEngine.Rendering.Universal.Bloom>(true);
        bloom.threshold.value = 0.9f;
        bloom.intensity.value = 0.7f;
        bloom.scatter.value = 0.7f;
        bloom.highQualityFiltering.value = true;
        bloom.tint.value = new Color(1f, 0.87f, 0.74f);
        AssetDatabase.AddObjectToAsset(bloom, profile);

        var col = profile.Add<UnityEngine.Rendering.Universal.ColorAdjustments>(true);
        col.postExposure.value = 0.15f;
        col.contrast.value = 8f;
        col.saturation.value = 10f;
        col.colorFilter.value = Color.white;
        AssetDatabase.AddObjectToAsset(col, profile);

        var vig = profile.Add<UnityEngine.Rendering.Universal.Vignette>(true);
        vig.intensity.value = 0.25f;
        vig.smoothness.value = 0.45f;
        vig.color.value = new Color(0.05f, 0.03f, 0.05f);
        AssetDatabase.AddObjectToAsset(vig, profile);

        var ton = profile.Add<UnityEngine.Rendering.Universal.Tonemapping>(true);
        ton.mode.value = UnityEngine.Rendering.Universal.TonemappingMode.ACES;
        AssetDatabase.AddObjectToAsset(ton, profile);

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssetIfDirty(profile);

        var go = new GameObject("Global Volume");
        var vol = go.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.priority = 1.5f;
        vol.blendDistance = 0f;
        vol.sharedProfile = profile;   // serialized reference (profile would go to the transient internal copy)
    }

    // ---------------- actors ----------------

    static GameObject BuildDragon()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(DragonPrefabPath);
        if (prefab == null) throw new Exception("DragonPerson prefab missing — run dragon setup first.");
        var dragon = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        dragon.name = "DragonPerson";
        float h = ZoneAnchor.Height(0f, -20f);
        dragon.transform.position = new Vector3(0f, h, -20f);
        dragon.transform.rotation = Quaternion.Euler(0f, 180f, 0f); // front (-Z) faces the valley north
        Occupy(dragon.transform.position);
        var ctrlType = System.Type.GetType("DragonController, Assembly-CSharp");
        if (dragon.GetComponent(ctrlType) == null) dragon.AddComponent(ctrlType);
        dragon.AddComponent(System.Type.GetType("PlayerInteract, Assembly-CSharp"));
        return dragon;
    }

    static void BuildPondProps()
    {
        // 3 ember sparks above the pond (jump rings for the 'fireflies' quest).
        var sparkT = System.Type.GetType("EmberSpark, Assembly-CSharp");
        Vector2 c = ZoneAnchor.PondCenter;
        float surfY = ZoneAnchor.Height(c.x, c.y) + 2.6f;
        Vector3[] spots =
        {
            new Vector3(c.x - 3.2f, surfY + 0.9f, c.y - 2.6f),
            new Vector3(c.x + 2.4f, surfY + 1.4f, c.y + 0.8f),
            new Vector3(c.x - 0.6f, surfY + 1.9f, c.y + 4.0f),
        };
        foreach (var s in spots)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "EmberSpark";
            go.transform.position = s;
            go.transform.localScale = Vector3.one * 0.55f;
            go.GetComponent<MeshRenderer>().sharedMaterial = matEmber;
            DestroyImmediate(go.GetComponent<Collider>());
            go.AddComponent(sparkT);
        }
    }

    static void BuildVillage(GameObject dragon)
    {
        var root = new GameObject("Village");
        Vector3 fire = new Vector3(8f, 0f, -4f); fire.y = ZoneAnchor.Height(fire.x, fire.z);
        Occupy(fire);

        // Campfire: stones + flame.
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f;
            var st = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            st.name = "Stone"; st.transform.SetParent(root.transform, false);
            st.transform.position = fire + new Vector3(Mathf.Cos(a) * 1.15f, 0.15f, Mathf.Sin(a) * 1.15f);
            st.transform.localScale = new Vector3(0.55f, 0.4f, 0.55f);
            st.GetComponent<MeshRenderer>().sharedMaterial = matStone;
            DestroyImmediate(st.GetComponent<Collider>());
        }
        var flame = MakeCone(root.transform, "CampFlame");
        flame.transform.position = fire + Vector3.up * 0.85f;
        flame.transform.localScale = new Vector3(0.9f, 1.4f, 0.9f);
        flame.GetComponent<MeshRenderer>().sharedMaterial = matFlame;
        var fl = flame.AddComponent(System.Type.GetType("FlickerFlame, Assembly-CSharp"));
        var flLight = flame.AddComponent<Light>();
        flLight.type = LightType.Point; flLight.color = new Color(1f, 0.55f, 0.2f);
        flLight.range = 12f; flLight.intensity = 2.2f; flLight.shadows = LightShadows.None;
        SetF(fl, "baseIntensity", 2.2f);

        // Huts. The one at (-2,6) is Nikita's real model (House.prefab from hause.glb).
        Hut(root.transform, new Vector3(-6f, 0f, -6f), 15f);
        Hut(root.transform, new Vector3(16f, 0f, 6f), -40f);
        House(root.transform, new Vector3(-2f, 0f, 6f));

        // Elder at the fire. Ground height must be sampled at the EXACT spot — the campfire
        // area slopes, reusing fire.y left the figure hovering.
        var elderPos = GroundAt(fire.x + 2.2f, fire.z + 1.4f);
        var elder = Figure(root.transform, "Elder_Borin", elderPos, new Color(0.75f, 0.72f, 0.68f));
        elder.AddComponent(System.Type.GetType("Elder, Assembly-CSharp"));

        // Villagers. (y=0 here put them ~1 m above the basin floor — visible floating NPCs.)
        var mil = Figure(root.transform, "Villager_Mila", GroundAt(12.5f, 1f), new Color(0.45f, 0.35f, 0.6f));
        mil.AddComponent(System.Type.GetType("Villager, Assembly-CSharp"));
        SetStr(mil, "villagerName", "Мила"); SetStr(mil, "role", "травница");
        var to = Figure(root.transform, "Villager_Tomas", GroundAt(-4.5f, -2f), new Color(0.3f, 0.4f, 0.5f));
        to.AddComponent(System.Type.GetType("Villager, Assembly-CSharp"));
        SetStr(to, "villagerName", "Томас"); SetStr(to, "role", "рыбак");
    }

    static Vector3 GroundAt(float x, float z) => new Vector3(x, ZoneAnchor.Height(x, z), z);

    static void BuildAltars()
    {
        var altarT = System.Type.GetType("Altar, Assembly-CSharp");
        // Pond altar.
        Vector2 p = new Vector2(ZoneAnchor.PondCenter.x + 8f, ZoneAnchor.PondCenter.y - 6f);
        var a1 = new GameObject("Altar_Pond");
        a1.transform.position = new Vector3(p.x, ZoneAnchor.Height(p.x, p.y), p.y);
        Occupy(a1.transform.position);
        AltarShape(a1.transform);
        var al1 = a1.AddComponent(altarT);
        SetStr(al1, "questId", "altar"); SetStr(al1, "name_ru", "алтарь у пруда"); SetB(al1, "isFinal", false);
        // North altar on its pad.
        var n = ZoneAnchor.NorthAltarPos;
        var a2 = new GameObject("Altar_North");
        a2.transform.position = new Vector3(n.x, ZoneAnchor.Height(n.x, n.y), n.y);
        Occupy(a2.transform.position);
        AltarShape(a2.transform);
        var al2 = a2.AddComponent(altarT);
        SetStr(al2, "questId", "ember"); SetStr(al2, "name_ru", "Последний Алтарь"); SetB(al2, "isFinal", true);
    }

    static void BuildIntro()
    {
        // Ashwarden scout midway up the path.
        var aw = Figure(null, "Ashwarden_Kess", new Vector3(-18f, ZoneAnchor.Height(-18f, 34f), 34f), new Color(0.12f, 0.11f, 0.15f));
        aw.AddComponent(System.Type.GetType("Ashwarden, Assembly-CSharp"));
        Occupy(aw.transform.position);

        var intro = new GameObject("IntroTrigger");
        intro.AddComponent(System.Type.GetType("IntroTrigger, Assembly-CSharp"));
    }

    // ---------------- visual extras ----------------

    /// <summary>
    /// Prop trunk (p.5): bushes, reeds on the pond ring, flowers, village fence,
    /// fallen log. Deterministic rng, keeps the spawn meadow / pond / path / actors clear.
    /// </summary>
    static void BuildProps()
    {
        var rng = new System.Random(90210);
        var root = new GameObject("Props");
        Vector2 pond = ZoneAnchor.PondCenter;

        // --- bushes: 60 flattened spheres ---
        var bushRoot = new GameObject("Bushes"); bushRoot.transform.SetParent(root.transform, false);
        int placed = 0, tries = 0;
        while (placed < 60 && tries < 900)
        {
            tries++;
            float x = Rng(rng, -130f, 130f), z = Rng(rng, -60f, 165f);
            if (!FreeSpot(x, z, 2.2f)) continue;
            float h = ZoneAnchor.Height(x, z);
            float s = Rng(rng, 0.8f, 1.7f);
            var b = Prim(PrimitiveType.Sphere, "Bush", bushRoot.transform,
                         new Vector3(x, h + 0.25f * s, z), new Vector3(1.5f * s, 0.85f * s, 1.5f * s), matLeaf);
            b.transform.rotation = Quaternion.Euler(0f, Rng(rng, 0f, 360f), 0f);
            Occupy(b.transform.position);
            placed++;
        }

        // --- reeds: ~24 thin cylinders on the pond ring 9-12 m ---
        var reedRoot = new GameObject("Reeds"); reedRoot.transform.SetParent(root.transform, false);
        for (int i = 0; i < 24; i++)
        {
            float a = i * Mathf.PI * 2f / 24f + Rng(rng, -0.06f, 0.06f);
            float r = Rng(rng, 9f, 12f);
            float x = pond.x + Mathf.Cos(a) * r, z = pond.y + Mathf.Sin(a) * r;
            float h = ZoneAnchor.Height(x, z);
            float hh = Rng(rng, 0.85f, 1.35f);
            var reed = Prim(PrimitiveType.Cylinder, "Reed", reedRoot.transform,
                            new Vector3(x, h + hh * 0.8f, z), new Vector3(0.1f, hh * 0.55f, 0.1f), matReed);
            reed.transform.rotation = Quaternion.Euler(Rng(rng, -7f, 7f), Rng(rng, 0f, 360f), Rng(rng, -7f, 7f));
        }

        // --- flowers: 40 tiny ember/yellow dots on the meadow grass ---
        var flowerRoot = new GameObject("Flowers"); flowerRoot.transform.SetParent(root.transform, false);
        placed = 0; tries = 0;
        while (placed < 40 && tries < 700)
        {
            tries++;
            float x = Rng(rng, -90f, 90f), z = Rng(rng, -30f, 90f);
            if (!FreeSpot(x, z, 1.2f)) continue;
            float h = ZoneAnchor.Height(x, z);
            if (h < 1.6f) continue; // grass only, never in the pond
            var f = Prim(PrimitiveType.Sphere, "Flower", flowerRoot.transform,
                         new Vector3(x, h + 0.09f, z), Vector3.one * 0.16f,
                         placed % 4 == 0 ? matEmber : matFlower);
            placed++;
        }

        // --- fence of stakes around the village green ---
        // t4-B: the village sits in the dry pond basin (Height ≈ -2..0 there), so the old
        // absolute h>=1.2 cutoff killed every segment. Place stakes at the ACTUAL height and
        // only exclude: the north gateway (trail), the spawn meadow r20, the pond shore.
        var fenceRoot = new GameObject("Fence"); fenceRoot.transform.SetParent(root.transform, false);
        Vector2 fc = new Vector2(5f, 0f);
        int segs = 34;
        const float fr = 17f;
        var fAng = new float[segs];
        var fx = new float[segs]; var fz = new float[segs]; var fh = new float[segs];
        var kept = new bool[segs];
        for (int i = 0; i < segs; i++)
        {
            float a = i * Mathf.PI * 2f / segs;
            fAng[i] = a;
            fx[i] = fc.x + Mathf.Cos(a) * fr;
            fz[i] = fc.y + Mathf.Sin(a) * fr;
            fh[i] = ZoneAnchor.Height(fx[i], fz[i]);
            float deg = a * Mathf.Rad2Deg;
            kept[i] = !(deg > 60f && deg < 120f)                        // north gateway to the trail
                   && Dist(fx[i], fz[i], 0f, -20f) >= 20f               // spawn meadow stays open
                   && Dist(fx[i], fz[i], pond.x, pond.y) >= 10f;        // never on the pond
        }
        for (int i = 0; i < segs; i++)
        {
            if (!kept[i]) continue;
            Prim(PrimitiveType.Cylinder, "Stake", fenceRoot.transform,
                 new Vector3(fx[i], fh[i] + 0.55f, fz[i]), new Vector3(0.16f, 0.62f, 0.16f), matTrunk);
            int j = (i + 1) % segs;
            if (!kept[j] || Mathf.Abs(fh[j] - fh[i]) > 3f) continue;
            var mid = new Vector3((fx[i] + fx[j]) * .5f, (fh[i] + fh[j]) * .5f + 0.95f, (fz[i] + fz[j]) * .5f);
            var rail = Prim(PrimitiveType.Cylinder, "Rail", fenceRoot.transform, mid,
                            new Vector3(0.07f, 0.07f, Dist(fx[i], fz[i], fx[j], fz[j]) * 0.5f), matTrunk);
            rail.transform.rotation = Quaternion.LookRotation(new Vector3(fx[j] - fx[i], fh[j] - fh[i], fz[j] - fz[i])) * Quaternion.Euler(90f, 0f, 0f);
        }

        // --- fallen log beside the trail ---
        var log = Prim(PrimitiveType.Cylinder, "FallenLog", root.transform,
                       new Vector3(3.5f, ZoneAnchor.Height(3.5f, 22f) + 0.3f, 22f),
                       new Vector3(0.62f, 1.5f, 0.62f), matTrunk);
        log.transform.rotation = Quaternion.Euler(0f, 0f, 90f) * Quaternion.Euler(0f, 26f, 0f);
        var moss = Prim(PrimitiveType.Sphere, "LogMoss", log.transform,
                        new Vector3(0f, 0.5f, 0.2f), new Vector3(0.7f, 0.22f, 1.6f), matLeaf);
    }

    /// <summary>Ember sparks: campfire plume, altar plumes (hidden until lit), pond dust (p.4).</summary>
    static void BuildAirFX()
    {
        // Campfire embers.
        var fire = new Vector3(8f, ZoneAnchor.Height(8f, -4f), -4f);
        var camp = new GameObject("CampEmbers");
        camp.transform.position = fire + Vector3.up * 1.5f;
        Wire(camp, EmberParticles.Kind.Fire);

        // Pond dust.
        Vector2 c = ZoneAnchor.PondCenter;
        var dust = new GameObject("PondDust");
        dust.transform.position = new Vector3(c.x, ZoneAnchor.Height(c.x, c.y) + 3.6f, c.y);
        Wire(dust, EmberParticles.Kind.Dust);

        // Altar embers are created inside AltarShape (children of each altar).
    }

    /// <summary>
    /// Attaches EmberParticles; its Awake() builds and configures the ParticleSystem
    /// + renderer itself (the ParticleSystem must exist BEFORE Start runs on it),
    /// so the builder only assigns the material asset here.
    /// </summary>
    static void Wire(GameObject go, EmberParticles.Kind kind)
    {
        var ep = go.AddComponent<EmberParticles>();
        ep.kind = kind;
        ep.particleMat = matParticle;
    }

    static void BuildWaterFX()
    {
        // A faint spark glint over the pond bottom (subtle, no gameplay role).
        var root = new GameObject("WaterFX");
        Vector2 c = ZoneAnchor.PondCenter;
        var glint = Prim(PrimitiveType.Sphere, "PondGlint", root.transform,
                         new Vector3(c.x - 1.5f, ZoneAnchor.Height(c.x, c.y) + 2.5f, c.y + 1f),
                         new Vector3(2.6f, 0.08f, 2.6f), matGlint);
        glint.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    static void CameraWire(GameObject dragon)
    {
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.Skybox;
        camGo.AddComponent<AudioListener>();
        // URP: post-processing is per-camera; the builder creates the camera manually,
        // so enable it or the global volume would be ignored.
        var camData = cam.GetUniversalAdditionalCameraData();
        camData.renderPostProcessing = true;
        var t = System.Type.GetType("ThirdPersonCamera, Assembly-CSharp");
        var tc = camGo.AddComponent(t);
        var so = new SerializedObject(tc);
        so.FindProperty("target").objectReferenceValue = dragon.transform;
        so.FindProperty("yaw").floatValue = 0f;          // CameraYawBehind at dragon yaw 180
        so.FindProperty("yawDesired").floatValue = 0f;
        so.FindProperty("pitch").floatValue = 12f;
        so.FindProperty("pitchDesired").floatValue = 12f;
        so.ApplyModifiedPropertiesWithoutUndo();
        Vector3 look = dragon.transform.position + Vector3.up * 1.5f;
        var rot = Quaternion.Euler(12f, 0f, 0f);
        camGo.transform.SetPositionAndRotation(look - rot * Vector3.forward * 4.5f, rot);
    }

    // ---------------- props helpers ----------------

    static Mesh _cone;
    static Mesh Cone()
    {
        if (_cone == null)
        {
            _cone = new Mesh();
            int seg = 22;
            var verts = new System.Collections.Generic.List<Vector3> { Vector3.up, Vector3.zero };
            var tris = new System.Collections.Generic.List<int>();
            for (int i = 0; i < seg; i++)
            {
                float a = i * 2f * Mathf.PI / seg;
                verts.Add(new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)));
            }
            for (int i = 0; i < seg; i++)
            {
                tris.Add(0); tris.Add(2 + i); tris.Add(2 + (i + 1) % seg);
                tris.Add(1); tris.Add(2 + (i + 1) % seg); tris.Add(2 + i);
            }
            _cone.vertices = verts.ToArray();
            _cone.triangles = tris.ToArray();
            _cone.RecalculateNormals();
            _cone.RecalculateBounds();
        }
        return _cone;
    }

    static GameObject MakeCone(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = Cone();
        go.AddComponent<MeshRenderer>();
        return go;
    }

    static void Hut(Transform parent, Vector3 groundPos, float yaw)
    {
        var hut = new GameObject("Hut");
        hut.transform.SetParent(parent, false);
        float h = ZoneAnchor.Height(groundPos.x, groundPos.z);
        hut.transform.position = new Vector3(groundPos.x, h, groundPos.z);
        hut.transform.rotation = Quaternion.Euler(0, yaw, 0);
        Occupy(hut.transform.position);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        wall.name = "Walls"; wall.transform.SetParent(hut.transform, false);
        wall.transform.localScale = new Vector3(3.4f, 1.5f, 3.4f);
        wall.transform.localPosition = new Vector3(0, 1.5f, 0);
        wall.GetComponent<MeshRenderer>().sharedMaterial = matTrunk;
        var roof = MakeCone(hut.transform, "Roof");
        roof.transform.localScale = new Vector3(4.4f, 2.2f, 4.4f);
        roof.transform.localPosition = new Vector3(0, 3.6f, 0);
        roof.GetComponent<MeshRenderer>().sharedMaterial = matRoof;

        // Lantern by each hut (p.5).
        Vector3 lp = hut.transform.position + hut.transform.rotation * new Vector3(2.6f, 0f, 1.6f);
        Lantern(parent, lp);
    }

    /// <summary>
    /// Nikita's house model (Assets/Prefabs/House.prefab, imported from hause.glb by glTFast;
    /// the prefab root has its pivot at ground centre, footprint ~7.0 x 7.4 m, height ~3.7 m).
    /// Faces the village green (6,0). Falls back to the procedural Hut if the prefab is missing.
    /// </summary>
    static void House(Transform parent, Vector3 groundPos)
    {
        var pf = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/House.prefab");
        if (pf == null) { Hut(parent, groundPos, 90f); return; }
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(pf);
        inst.transform.SetParent(parent, false);
        float h = ZoneAnchor.Height(groundPos.x, groundPos.z);
        inst.transform.position = new Vector3(groundPos.x, h, groundPos.z);
        var toGreen = new Vector3(6f - groundPos.x, 0f, 0f - groundPos.z).normalized;
        inst.transform.rotation = Quaternion.LookRotation(toGreen, Vector3.up);
        Occupy(inst.transform.position);
        // Occupy the four eave corners so bushes/flowers keep clear of the house.
        var r = inst.transform.rotation;
        foreach (var off in new[] { new Vector3(3.9f, 0f, 4.4f), new Vector3(-3.9f, 0f, 4.4f),
                                    new Vector3(3.9f, 0f, -4.4f), new Vector3(-3.9f, 0f, -4.4f) })
            Occupy(inst.transform.position + r * off);
        // Lantern at the far side, away from the green (the old hut-90 spot would be under the eave).
        var outDir = new Vector3(groundPos.x - 6f, 0f, groundPos.z).normalized;
        Lantern(parent, groundPos + outDir * 5.6f);
    }

    static void Lantern(Transform parent, Vector3 groundPos)
    {
        var go = new GameObject("Lantern");
        go.transform.SetParent(parent, false);
        float h = ZoneAnchor.Height(groundPos.x, groundPos.z);
        go.transform.position = new Vector3(groundPos.x, h, groundPos.z);
        Occupy(go.transform.position);

        var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "Pole"; pole.transform.SetParent(go.transform, false);
        pole.transform.localScale = new Vector3(0.1f, 1.0f, 0.1f);
        pole.transform.localPosition = new Vector3(0, 1.0f, 0);
        pole.GetComponent<MeshRenderer>().sharedMaterial = matTrunk;
        DestroyImmediate(pole.GetComponent<Collider>());

        var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        lamp.name = "Lamp"; lamp.transform.SetParent(go.transform, false);
        lamp.transform.localScale = Vector3.one * 0.3f;
        lamp.transform.localPosition = new Vector3(0, 2.05f, 0);
        lamp.GetComponent<MeshRenderer>().sharedMaterial = Emissive(new Color(1f, 0.66f, 0.26f), 3.2f);
        DestroyImmediate(lamp.GetComponent<Collider>());

        var ll = lamp.AddComponent<FlickerFlame>();
        ll.baseIntensity = 1.2f;
        var li = lamp.AddComponent<Light>();
        li.type = LightType.Point;
        li.color = new Color(1f, 0.6f, 0.28f);
        li.range = 6f;
        li.intensity = 1.2f;
        li.shadows = LightShadows.None;
    }

    static GameObject Figure(Transform parent, string name, Vector3 pos, Color robe)
    {
        var go = new GameObject(name);
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.position = pos;
        Occupy(pos);
        var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body"; body.transform.SetParent(go.transform, false);
        body.transform.localScale = new Vector3(0.55f, 0.75f, 0.55f);
        body.transform.localPosition = new Vector3(0, 1.1f, 0);
        var mr = body.GetComponent<MeshRenderer>();
        var m = new Material(matLit) { color = robe };
        m.SetColor("_BaseColor", robe);
        mr.sharedMaterial = m;
        var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        head.name = "Head"; head.transform.SetParent(go.transform, false);
        head.transform.localScale = Vector3.one * 0.42f;
        head.transform.localPosition = new Vector3(0, 1.95f, 0);
        head.GetComponent<MeshRenderer>().sharedMaterial = Col(new Color(0.78f, 0.62f, 0.5f));
        return go;
    }

    static void AltarShape(Transform t)
    {
        var base1 = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        base1.name = "Base"; base1.transform.SetParent(t, false);
        base1.transform.localScale = new Vector3(2.4f, 0.5f, 2.4f);
        base1.transform.localPosition = new Vector3(0, 0.5f, 0);
        base1.GetComponent<MeshRenderer>().sharedMaterial = matStone;
        var pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pillar.name = "Pillar"; pillar.transform.SetParent(t, false);
        pillar.transform.localScale = new Vector3(1.1f, 1.1f, 1.1f);
        pillar.transform.localPosition = new Vector3(0, 1.6f, 0);
        pillar.GetComponent<MeshRenderer>().sharedMaterial = matStone;
        var flame = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        flame.name = "Flame"; flame.transform.SetParent(t, false);
        flame.transform.localScale = new Vector3(0.85f, 1.1f, 0.85f);
        flame.transform.localPosition = new Vector3(0, 2.9f, 0);
        var fr = flame.GetComponent<MeshRenderer>();
        var fm = new Material(matFlame);
        fr.sharedMaterial = fm;

        // Flame light + flicker must exist in the SAVED SCENE (Altar.cs only reads them —
        // runtime AddComponent caused the MissingComponentException).
        var al = flame.AddComponent<Light>();
        al.type = LightType.Point;
        al.color = new Color(1f, 0.55f, 0.18f);
        al.range = 9f;
        al.intensity = 0f;              // Altar.Start keeps it dark until the roar
        al.shadows = LightShadows.None;
        var ff = flame.AddComponent<FlickerFlame>();
        ff.baseIntensity = 0f;

        // Ember plume above the flame; silent/invisible until Altar.LitChanged(true).
        var embers = new GameObject("AltarEmbers");
        embers.transform.SetParent(flame.transform, false);
        embers.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        Wire(embers, EmberParticles.Kind.Altar);
    }

    // ---------------- small utils ----------------

    static Material Col(Color c)
    {
        var m = new Material(matLit);
        m.SetColor("_BaseColor", c);
        return m;
    }

    static Material Emissive(Color c, float strength)
    {
        var m = new Material(matLit);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_BaseColor", c * 0.6f);
        m.SetColor("_EmissionColor", c * strength);
        return m;
    }

    /// <summary>URP Lit clone in transparent alpha-blend surface mode (water, p.3).</summary>
    static Material Transparent(Color c, float smoothness, float metallic)
    {
        var m = new Material(matLit);
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Surface", 1f);                       // Transparent
        m.SetFloat("_Blend", 0f);                         // Alpha
        m.SetFloat("_BlendModePreserveSpecular", 0f);     // plain SrcAlpha blend
        m.SetFloat("_Cutoff", 0.5f);
        m.SetFloat("_Cull", 2f);                          // back
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_BlendOp", (float)BlendOp.Add);
        m.SetFloat("_AlphaClip", 0f);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", metallic);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.DisableKeyword("_ALPHAMODULATE_ON");
        m.DisableKeyword("_ALPHATEST_ON");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)RenderQueue.Transparent;
        return m;
    }

    /// <summary>Additive URP particle material asset (p.4).</summary>
    static Material ParticleAdditiveMaterial()
    {
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (sh == null)
        {
            Debug.LogWarning("[BuildValleyZone] URP Particles/Unlit not found — particles use the lit ember material.");
            return matEmber;
        }
        var m = AssetDatabase.LoadAssetAtPath<Material>(ParticleMatPath);
        if (m == null || m.shader != sh)
        {
            if (m != null) AssetDatabase.DeleteAsset(ParticleMatPath);
            if (!AssetDatabase.IsValidFolder("Assets/Materials")) AssetDatabase.CreateFolder("Assets", "Materials");
            m = new Material(sh) { name = "EmberParticleAdditive" };
            AssetDatabase.CreateAsset(m, ParticleMatPath);
        }
        m.SetColor("_BaseColor", new Color(1f, 0.78f, 0.45f, 1f));
        m.SetFloat("_Surface", 1f);                        // Transparent
        m.SetFloat("_Blend", 2f);                          // Additive
        m.SetFloat("_Cull", 0f);                           // off — billboards seen from behind
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_BlendOp", (float)BlendOp.Add);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.One);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_AlphaClip", 0f);
        m.SetFloat("_SoftParticlesEnabled", 1f);
        m.SetFloat("_SoftParticlesFarFadeDistance", 0.6f);
        m.SetFloat("_SoftParticlesNearFadeDistance", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.EnableKeyword("_SOFTPARTICLES_ON");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.DisableKeyword("_ALPHAMODULATE_ON");
        m.DisableKeyword("_COLORADDSUBDIFF_ON");
        m.SetOverrideTag("RenderType", "Transparent");
        m.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssetIfDirty(m);
        return m;
    }

    /// <summary>Primitive prop with its collider removed (props are never obstacles).</summary>
    static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 worldPos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        if (parent != null) go.transform.SetParent(parent, false);
        go.transform.position = worldPos;
        go.transform.localScale = scale;
        var c = go.GetComponent<Collider>();
        if (c != null) DestroyImmediate(c);
        var r = go.GetComponent<MeshRenderer>();
        if (r != null && mat != null) r.sharedMaterial = mat;
        return go;
    }

    static bool FreeSpot(float x, float z, float clearance)
    {
        float h = ZoneAnchor.Height(x, z);
        if (h < 1.5f || h > 12f) return false;                          // no pond basin / ridge tops
        if (Dist(x, z, 0f, -20f) < 20f) return false;                   // spawn meadow stays clear
        if (Dist(x, z, ZoneAnchor.PondCenter.x, ZoneAnchor.PondCenter.y) < 11f) return false;
        if (Mathf.Abs(x) < 10f && z > 2f && z < 95f) return false;      // north trail corridor
        var p = new Vector3(x, h, z);
        for (int i = 0; i < s_Occupied.Count; i++)
            if ((s_Occupied[i] - p).sqrMagnitude < clearance * clearance) return false;
        return true;
    }

    static void Occupy(Vector3 p) { s_Occupied.Add(p); }

    static float Rng(System.Random r, float lo, float hi) { return lo + (float)r.NextDouble() * (hi - lo); }

    static float Dist(float ax, float az, float bx, float bz)
    {
        float dx = ax - bx, dz = az - bz; return Mathf.Sqrt(dx * dx + dz * dz);
    }

    static void SetStr(UnityEngine.Object obj, string prop, string val)
    {
        var so = new SerializedObject(obj); var p = so.FindProperty(prop);
        if (p != null) { p.stringValue = val; so.ApplyModifiedPropertiesWithoutUndo(); }
    }
    static void SetF(UnityEngine.Object obj, string prop, float val)
    {
        var so = new SerializedObject(obj); var p = so.FindProperty(prop);
        if (p != null) { p.floatValue = val; so.ApplyModifiedPropertiesWithoutUndo(); }
    }
    static void SetB(UnityEngine.Object obj, string prop, bool val)
    {
        var so = new SerializedObject(obj); var p = so.FindProperty(prop);
        if (p != null) { p.boolValue = val; so.ApplyModifiedPropertiesWithoutUndo(); }
    }

    static string MarkerPath => System.IO.Path.Combine(System.IO.Directory.GetParent(Application.dataPath).FullName, "Library", MarkerName);
    static bool MarkerExists() => System.IO.File.Exists(MarkerPath);
    static void WriteMarker() { try { System.IO.File.WriteAllText(MarkerPath, DateTime.Now.ToString("s")); } catch { } }
    static void DeleteMarker() { try { if (System.IO.File.Exists(MarkerPath)) System.IO.File.Delete(MarkerPath); } catch { } }
    static void DestroyImmediate(UnityEngine.Object o) => UnityEngine.Object.DestroyImmediate(o);
}
