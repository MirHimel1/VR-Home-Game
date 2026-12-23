using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Bakes all lights of a scene: the light is painted into the walls and the furniture once,
/// so the headset does not have to calculate a single lamp while playing.
/// Things that can be picked up and doors get their light from light probes.
/// </summary>
public static class LightBaking
{
    public const string StarterScene = "Assets/Scenes/Starter Scene.unity";
    private const string SettingsFolder = HomeKitBuilder.Root + "/_System/LightBaking";
    private const string ProbesName = "Light Probes (automatic)";

    private static readonly string[] Lamps = { "Lamp", "Chandelier", "Hanging_Light", "Light_Socket", "Fluorescent", "Lantern", "Candle", "Sconce", "Lightbulb", "CeilingLight", "Ceiling_Light", "Ceiling_Fan" };

    public static bool Running { get; private set; }
    private static LightBaker current;
    private static double started;

    // ---------- Start and finish ----------

    /// Prepares the scene and starts baking. The scene must have been saved as a file.
    public static bool Bake(LightBaker baker)
    {
        if (Running || Lightmapping.isRunning || Application.isPlaying) return false;
        Scene scene = baker.gameObject.scene;
        if (string.IsNullOrEmpty(scene.path)) return false;
        SceneManager.SetActiveScene(scene);
        started = EditorApplication.timeSinceStartup;
        try
        {
            BackToLive(scene);
            Undo.ClearAll();
            EditorUtility.DisplayProgressBar("Light Baker", "Looking at the furniture", 0.1f);
            Prepare(scene);
            EditorUtility.DisplayProgressBar("Light Baker", "Placing light probes", 0.9f);
            Physics.SyncTransforms();
            baker.probes = PlaceProbes(scene, baker);
            LightsToBaked(scene, baker);
            Lightmapping.lightingSettings = Settings(baker.quality);
            Lightmapping.giWorkflowMode = Lightmapping.GIWorkflowMode.OnDemand;
            EditorUtility.SetDirty(baker);
            EditorSceneManager.MarkSceneDirty(scene);
        }
        finally { EditorUtility.ClearProgressBar(); }

        current = baker;
        Running = true;
        Lightmapping.bakeCompleted -= Finished;
        Lightmapping.bakeCompleted += Finished;
        EditorApplication.update -= Watch;
        EditorApplication.update += Watch;
        if (Lightmapping.BakeAsync()) return true;
        Stop();
        BackToLive(scene);
        return false;
    }

    public static void Cancel()
    {
        if (!Running) return;
        LightBaker baker = current;
        Stop();
        Lightmapping.ForceStop();
        if (baker != null) { baker.lastBake = "Cancelled. The lights are live."; baker.baked = true; BackToLive(baker.gameObject.scene); }
    }

    private static void Stop()
    {
        Running = false;
        current = null;
        Lightmapping.bakeCompleted -= Finished;
        EditorApplication.update -= Watch;
    }

    // Baking can end without telling anyone, for example when it is cancelled in Unity's own progress bar.
    private static void Watch()
    {
        if (!Running || Lightmapping.isRunning || EditorApplication.timeSinceStartup - started < 5.0) return;
        if (LightmapSettings.lightmaps.Length > 0) Finished();
        else if (current != null) { LightBaker b = current; Stop(); b.baked = true; b.lastBake = "Baking stopped. The lights are live."; BackToLive(b.gameObject.scene); }
        else Stop();
    }

    private static void Finished()
    {
        if (!Running) return;
        LightBaker baker = current;
        double seconds = EditorApplication.timeSinceStartup - started;
        Stop();
        if (baker == null) return;
        baker.baked = true;
        baker.lastBake = $"Baked {baker.lights.Count} lights in {(seconds < 90 ? $"{seconds:0} seconds" : $"{seconds / 60:0.#} minutes")}.";
        EditorUtility.SetDirty(baker);
        PrefabUtility.RecordPrefabInstancePropertyModifications(baker);
        Undo.ClearAll();
        EditorSceneManager.MarkSceneDirty(baker.gameObject.scene);
        EditorSceneManager.SaveScene(baker.gameObject.scene);
    }

    /// Removes the baked light and switches every lamp back to how it was.
    public static void BackToLive(Scene scene)
    {
        LightBaker baker = Find(scene);
        if (baker == null || (!baker.baked && baker.lights.Count == 0 && baker.probes == null)) return;
        if (Running) { Stop(); Lightmapping.ForceStop(); }
        foreach (LightBaker.Before b in baker.lights)
        {
            if (b.light == null) continue;
            b.light.lightmapBakeType = (LightmapBakeType)b.mode;
            b.light.shadows = b.shadows;
            b.light.shapeRadius = b.radius;
            b.light.shadowAngle = b.angle;
            b.light.bounceIntensity = b.bounce;
            PrefabUtility.RecordPrefabInstancePropertyModifications(b.light);
        }
        baker.lights.Clear();
        if (baker.probes != null) Object.DestroyImmediate(baker.probes);
        baker.probes = null;
        if (baker.baked)
        {
            Scene active = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(scene);
            Lightmapping.Clear();
            Lightmapping.lightingDataAsset = null;
            SceneManager.SetActiveScene(active);
        }
        baker.baked = false;
        EditorUtility.SetDirty(baker);
        PrefabUtility.RecordPrefabInstancePropertyModifications(baker);
        Undo.ClearAll();
        EditorSceneManager.MarkSceneDirty(scene);
    }

    public static LightBaker Find(Scene scene) => scene.isLoaded ? scene.GetRootGameObjects().Select(o => o.GetComponentInChildren<LightBaker>(true)).FirstOrDefault(b => b != null) : null;

    public static bool IsBaked(Scene scene) { LightBaker b = Find(scene); return b != null && b.baked; }

    // ---------- Lights ----------

    private static void LightsToBaked(Scene scene, LightBaker baker)
    {
        foreach (Light l in All<Light>(scene))
        {
            if (!l.isActiveAndEnabled || Moves(l.transform)) continue; // a torch in the hand stays a live light
            baker.lights.Add(new LightBaker.Before { light = l, mode = (int)l.lightmapBakeType, shadows = l.shadows, radius = l.shapeRadius, angle = l.shadowAngle, bounce = l.bounceIntensity });
            l.lightmapBakeType = LightmapBakeType.Baked;
            l.shadows = LightShadows.Soft; // otherwise the light would shine through the walls
            l.shapeRadius = 0.07f;
            l.shadowAngle = 1.2f;
            l.bounceIntensity = Mathf.Min(l.bounceIntensity, 0.8f); // pale walls throw a lot of light around
            PrefabUtility.RecordPrefabInstancePropertyModifications(l);
        }
    }

    // ---------- Walls and furniture ----------

    private static List<T> All<T>(Scene scene) where T : Component => scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<T>(false)).ToList();

    private static bool Moves(Transform t)
    {
        HomeItem item = t.GetComponentInParent<HomeItem>();
        if (item != null && item.kind == HomeItem.Kind.Movable) return true;
        if (t.GetComponentInParent<Rigidbody>() != null || t.GetComponentInParent<Animator>() != null) return true;
        return t.root.GetComponentInChildren<CharacterController>(true) != null; // the player
    }

    private static bool Glass(MeshRenderer r) => r.sharedMaterials.Length > 0 && r.sharedMaterials.All(m => m != null && m.renderQueue >= (int)RenderQueue.Transparent);

    private static void Prepare(Scene scene)
    {
        List<MeshRenderer> painted = new List<MeshRenderer>(); // these get their own piece of the light picture
        foreach (MeshRenderer r in All<MeshRenderer>(scene))
        {
            MeshFilter f = r.GetComponent<MeshFilter>();
            if (f == null || f.sharedMesh == null) continue;
            HomeItem item = r.GetComponentInParent<HomeItem>();
            HomeDoor door = r.GetComponentInParent<HomeDoor>();
            Vector3 size = r.bounds.size;
            float longest = Mathf.Max(size.x, size.y, size.z);
            bool moves = Moves(r.transform), panel = door != null && door.hinge != null && r.transform.IsChildOf(door.hinge) || r.GetComponentInParent<HomeOpener>() != null;
            bool lamp = item != null && Lamps.Any(n => item.name.Contains(n));

            if (moves || lamp || Glass(r)) { Set(r, false, false, 1f); continue; }
            if (panel || longest < 0.3f) { Set(r, longest > 0.12f, false, 1f); continue; } // closed doors keep the light in, but can still swing
            float area = size.x * size.z;
            // Unity's own cube gives all six sides the same space. A flat wall or floor then gets too little, so it asks for more.
            bool board = f.sharedMesh.name == "Cube" && longest > 1f && Mathf.Min(size.x, size.y, size.z) < longest * 0.25f;
            Set(r, true, true, area > 300f ? 0.12f : longest < 0.8f ? 0.7f : board ? 2f : 1f);
            painted.Add(r);
        }

        // The light picture needs its own flat layout ("UV2") of every shape.
        HashSet<string> models = new HashSet<string>();
        HashSet<Mesh> seen = new HashSet<Mesh>();
        foreach (MeshRenderer r in painted)
        {
            Mesh m = r.GetComponent<MeshFilter>().sharedMesh;
            if (!seen.Add(m)) continue;
            HomeWall wall = r.GetComponentInParent<HomeWall>();
            if (wall != null && wall.cutPieces != null && r.transform.IsChildOf(wall.cutPieces)) { FlatLayout(m, r.transform.lossyScale); continue; }
            if (m.HasVertexAttribute(VertexAttribute.TexCoord1)) continue;
            string path = AssetDatabase.GetAssetPath(m);
            if (string.IsNullOrEmpty(path)) Unwrapping.GenerateSecondaryUVSet(m);
            else if (AssetImporter.GetAtPath(path) is ModelImporter) models.Add(path);
        }
        if (models.Count == 0) return;
        bool wasPaused = HomeKitWatcher.Paused;
        HomeKitWatcher.Paused = true; // the prefabs do not need to be built again for this
        try
        {
            int n = 0;
            foreach (string path in models)
            {
                EditorUtility.DisplayProgressBar("Light Baker", $"Preparing {Path.GetFileNameWithoutExtension(path)} (only the first time)", 0.1f + 0.8f * n++ / models.Count);
                ModelImporter importer = (ModelImporter)AssetImporter.GetAtPath(path);
                if (importer.generateSecondaryUV) continue;
                importer.generateSecondaryUV = true;
                importer.SaveAndReimport();
            }
        }
        finally { HomeKitWatcher.Paused = wasPaused; }
    }

    /// The layout for a wall that was cut for doors and windows: every flat side stays in one piece,
    /// so that no edges show around the holes.
    private static void FlatLayout(Mesh m, Vector3 scale)
    {
        Vector3[] p = m.vertices, n = m.normals;
        if (p.Length == 0 || n.Length != p.Length) return;
        scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        var sides = new Dictionary<(int axis, int sign, int plane), List<int>>();
        for (int i = 0; i < p.Length; i++)
        {
            p[i] = Vector3.Scale(p[i], scale);
            Vector3 a = new Vector3(Mathf.Abs(n[i].x), Mathf.Abs(n[i].y), Mathf.Abs(n[i].z));
            int axis = a.x >= a.y && a.x >= a.z ? 0 : a.y >= a.z ? 1 : 2;
            var key = (axis, n[i][axis] < 0f ? -1 : 1, Mathf.RoundToInt(p[i][axis] * 200f));
            if (!sides.TryGetValue(key, out List<int> list)) sides[key] = list = new List<int>();
            list.Add(i);
        }
        // Lay the sides next to each other in rows, tallest first.
        const float gap = 0.12f;
        var parts = sides.Select(k =>
        {
            int u = k.Key.axis == 0 ? 2 : 0, v = k.Key.axis == 1 ? 2 : 1;
            Vector2 lo = new Vector2(k.Value.Min(i => p[i][u]), k.Value.Min(i => p[i][v])), hi = new Vector2(k.Value.Max(i => p[i][u]), k.Value.Max(i => p[i][v]));
            return (list: k.Value, u, v, lo, size: hi - lo);
        }).OrderByDescending(q => q.size.y).ToList();
        float wide = Mathf.Max(parts.Max(q => q.size.x) + 2f * gap, Mathf.Sqrt(parts.Sum(q => (q.size.x + gap) * (q.size.y + gap))) * 1.1f);
        float x = gap, y = gap, row = 0f;
        Vector2[] uv = new Vector2[p.Length];
        foreach (var q in parts)
        {
            if (x + q.size.x + gap > wide) { x = gap; y += row + gap; row = 0f; }
            foreach (int i in q.list) uv[i] = new Vector2(x + p[i][q.u] - q.lo.x, y + p[i][q.v] - q.lo.y);
            x += q.size.x + gap;
            row = Mathf.Max(row, q.size.y);
        }
        float all = Mathf.Max(wide, y + row + gap);
        for (int i = 0; i < uv.Length; i++) uv[i] /= all;
        m.uv2 = uv;
    }

    private static void Set(MeshRenderer r, bool blocksLight, bool painted, float scale)
    {
        StaticEditorFlags had = GameObjectUtility.GetStaticEditorFlags(r.gameObject), want = blocksLight ? had | StaticEditorFlags.ContributeGI : had & ~StaticEditorFlags.ContributeGI;
        if (had != want) { GameObjectUtility.SetStaticEditorFlags(r.gameObject, want); PrefabUtility.RecordPrefabInstancePropertyModifications(r.gameObject); }
        ReceiveGI from = painted ? ReceiveGI.Lightmaps : ReceiveGI.LightProbes;
        bool changed = false;
        if (blocksLight && r.receiveGI != from) { r.receiveGI = from; changed = true; }
        if (!Mathf.Approximately(r.scaleInLightmap, scale)) { r.scaleInLightmap = scale; changed = true; }
        if (!painted && r.lightProbeUsage != LightProbeUsage.BlendProbes) { r.lightProbeUsage = LightProbeUsage.BlendProbes; changed = true; }
        if (changed) PrefabUtility.RecordPrefabInstancePropertyModifications(r);
    }

    // ---------- Light probes: they light everything that moves ----------

    private static GameObject PlaceProbes(Scene scene, LightBaker baker)
    {
        GameObject root = new GameObject(ProbesName);
        root.transform.SetParent(baker.transform, false);
        root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        List<Vector3> points = new List<Vector3>();
        List<Bounds> floors = All<HomeItem>(scene).Where(i => i.category == "Floor").Select(i => HomeKitBuilder.BoundsOf(i.gameObject)).Where(b => b.size.x * b.size.z < 900f).ToList();
        if (floors.Count == 0)
        {
            foreach (MeshRenderer r in All<MeshRenderer>(scene).Where(r => r.bounds.size.x * r.bounds.size.z < 900f)) floors.Add(r.bounds);
            if (floors.Count == 0) floors.Add(new Bounds(Vector3.zero, new Vector3(8f, 0f, 8f)));
        }
        Bounds all = floors[0];
        foreach (Bounds b in floors) all.Encapsulate(b);

        // A plan of the scene on squared paper: which squares have a floor, and which are blocked by a wall or a door.
        float cell = Mathf.Clamp(Mathf.Sqrt(all.size.x * all.size.z / 60000f), 0.2f, 1f);
        int nx = Mathf.CeilToInt(all.size.x / cell), nz = Mathf.CeilToInt(all.size.z / cell);
        float[,] ground = new float[nx, nz];
        for (int x = 0; x < nx; x++) for (int z = 0; z < nz; z++) ground[x, z] = float.NaN;
        foreach (Bounds b in floors)
            for (int x = Mathf.Max(0, Mathf.CeilToInt((b.min.x - all.min.x) / cell - 0.5f)); x < nx && all.min.x + (x + 0.5f) * cell <= b.max.x; x++)
                for (int z = Mathf.Max(0, Mathf.CeilToInt((b.min.z - all.min.z) / cell - 0.5f)); z < nz && all.min.z + (z + 0.5f) * cell <= b.max.z; z++) ground[x, z] = b.max.y;
        Vector3 At(int x, int z) => new Vector3(all.min.x + (x + 0.5f) * cell, ground[x, z], all.min.z + (z + 0.5f) * cell);
        string[] walls = { "Wall", "Window", "Door_Interactive" };
        bool Wall(int x, int z) => Physics.OverlapBox(At(x, z) + Vector3.up * 1.3f, new Vector3(cell * 0.51f, 0.15f, cell * 0.51f)).Any(c => { HomeItem i = c.GetComponentInParent<HomeItem>(); return i != null && walls.Contains(i.category); });

        int[,] room = new int[nx, nz];
        int rooms = 0;
        for (int sx = 0; sx < nx; sx++) for (int sz = 0; sz < nz; sz++)
        {
            if (room[sx, sz] != 0 || float.IsNaN(ground[sx, sz])) continue;
            if (Wall(sx, sz)) { room[sx, sz] = -1; continue; }
            rooms++;
            List<(int x, int z)> cells = new List<(int, int)>();
            Stack<(int, int)> todo = new Stack<(int, int)>();
            todo.Push((sx, sz));
            room[sx, sz] = rooms;
            while (todo.Count > 0)
            {
                (int x, int z) = todo.Pop();
                cells.Add((x, z));
                void Go(int a, int b)
                {
                    if (a < 0 || b < 0 || a >= nx || b >= nz || room[a, b] != 0 || float.IsNaN(ground[a, b])) return;
                    if (Wall(a, b)) { room[a, b] = -1; return; }
                    room[a, b] = rooms;
                    todo.Push((a, b));
                }
                Go(x + 1, z); Go(x - 1, z); Go(x, z + 1); Go(x, z - 1);
            }
            float area = cells.Count * cell * cell;
            if (area < 0.4f) continue;

            // Probes in the whole room, closer together in small rooms.
            int step = Mathf.Max(1, Mathf.RoundToInt((area < 12f ? 0.7f : area < 60f ? 1.1f : 2f) / cell));
            foreach ((int x, int z) in cells)
            {
                bool edge = false; // also right beside the walls
                if (x % step != step / 2 || z % step != step / 2)
                {
                    edge = (x % step == step / 2 || z % step == step / 2) && ((x == 0 || room[x - 1, z] <= 0) || (z == 0 || room[x, z - 1] <= 0) || (x == nx - 1 || room[x + 1, z] <= 0) || (z == nz - 1 || room[x, z + 1] <= 0));
                    if (!edge) continue;
                }
                foreach (float h in new[] { 0.2f, 1.1f, 2.1f })
                {
                    Vector3 p = At(x, z) + Vector3.up * h;
                    if (!Physics.CheckSphere(p, 0.06f, ~0, QueryTriggerInteraction.Ignore)) points.Add(p);
                }
            }

            // One reflection picture per room, so that metal and glass mirror the room and not the sky.
            Vector3 lo = At(cells.Min(c => c.x), cells.Min(c => c.z)), hi = At(cells.Max(c => c.x), cells.Max(c => c.z));
            lo = new Vector3(Mathf.Min(lo.x, hi.x), 0f, Mathf.Min(lo.z, hi.z));
            Vector3 middle = (lo + hi) / 2f;
            (int mx, int mz) = cells.OrderBy(c => (At(c.x, c.z) - middle).sqrMagnitude).First();
            Vector3 eye = At(mx, mz) + Vector3.up * 1.6f;
            if (!Physics.Raycast(eye, Vector3.up, 6f, ~0, QueryTriggerInteraction.Ignore)) continue; // open air: the sky is right
            ReflectionProbe mirror = new GameObject("Reflection " + rooms).AddComponent<ReflectionProbe>();
            mirror.transform.SetParent(root.transform, false);
            mirror.transform.position = eye;
            mirror.mode = ReflectionProbeMode.Baked;
            mirror.boxProjection = true;
            mirror.resolution = baker.quality == LightBaker.Quality.QuickTest ? 64 : 128;
            mirror.nearClipPlane = 0.05f;
            mirror.farClipPlane = 60f;
            mirror.size = new Vector3(hi.x - lo.x + cell + 0.2f, 3.2f, hi.z - lo.z + cell + 0.2f);
            mirror.center = new Vector3((lo.x + hi.x) / 2f - eye.x, ground[mx, mz] + 1.5f - eye.y, (lo.z + hi.z) / 2f - eye.z);
        }

        // A few around the house, for whoever walks outside.
        for (float x = all.min.x - 6f; x <= all.max.x + 6f; x += 3f) for (float z = all.min.z - 6f; z <= all.max.z + 6f; z += 3f)
        {
            int cx = Mathf.FloorToInt((x - all.min.x) / cell), cz = Mathf.FloorToInt((z - all.min.z) / cell);
            if (cx >= 0 && cz >= 0 && cx < nx && cz < nz && !float.IsNaN(ground[cx, cz])) continue;
            foreach (float h in new[] { 0.3f, 2f, 4.5f }) points.Add(new Vector3(x, all.max.y + h, z));
        }

        LightProbeGroup group = root.AddComponent<LightProbeGroup>();
        group.dering = true;
        group.probePositions = points.ToArray();
        return root;
    }

    // ---------- Quality ----------

    private static LightingSettings Settings(LightBaker.Quality q)
    {
        HomeKitBuilder.MakeFolder(SettingsFolder);
        string path = $"{SettingsFolder}/{q}.lighting";
        LightingSettings s = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
        bool fresh = s == null;
        if (fresh) s = new LightingSettings();
        int k = (int)q;
        s.name = q.ToString();
        s.autoGenerate = false;
        s.bakedGI = true;
        s.realtimeGI = false;
        s.mixedBakeMode = MixedLightingMode.IndirectOnly;
        s.lightmapper = SystemInfo.graphicsMemorySize >= 3500 ? LightingSettings.Lightmapper.ProgressiveGPU : LightingSettings.Lightmapper.ProgressiveCPU;
        s.directionalityMode = LightmapsMode.NonDirectional; // half the memory, which the headset needs
        s.lightmapResolution = new[] { 10f, 22f, 36f }[k];
        s.lightmapPadding = 3;
        s.lightmapMaxSize = new[] { 1024, 2048, 2048 }[k];
        s.directSampleCount = new[] { 16, 48, 96 }[k];
        s.indirectSampleCount = new[] { 96, 384, 1024 }[k];
        s.environmentSampleCount = new[] { 64, 256, 512 }[k];
        s.lightProbeSampleCountMultiplier = 4f;
        s.maxBounces = new[] { 2, 3, 4 }[k];
        s.filteringMode = LightingSettings.FilterMode.Auto; // removes the noise
        s.ao = true;
        s.aoMaxDistance = 0.5f;
        s.aoExponentIndirect = 1f;
        s.aoExponentDirect = 0f;
        s.lightmapCompression = LightmapCompression.HighQuality;
        if (fresh) AssetDatabase.CreateAsset(s, path); else EditorUtility.SetDirty(s);
        AssetDatabase.SaveAssets();
        return s;
    }

    // ---------- The buttons ----------

    [MenuItem("Tools/HomeKit/Light Baker", priority = 11)]
    private static void FromMenu()
    {
        LightBaker b = Find(SceneManager.GetActiveScene());
        if (b == null)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HomeKitBuilder.Root + "/Light_Baker.prefab");
            if (prefab == null) return;
            b = ((GameObject)PrefabUtility.InstantiatePrefab(prefab)).GetComponent<LightBaker>();
            Undo.RegisterCreatedObjectUndo(b.gameObject, "Add Light Baker");
        }
        Selection.activeGameObject = b.gameObject;
    }

    /// Asks for a scene file first when there is none, or when it is the empty starter scene.
    public static void BakeWithQuestions(LightBaker b)
    {
        Scene scene = b.gameObject.scene;
        if (string.IsNullOrEmpty(scene.path) || scene.path == StarterScene)
        {
            if (!EditorUtility.DisplayDialog("Light Baker", "Baked light belongs to one scene. Save this as your own scene first, so that the Starter Scene stays empty.", "Save as...", "Cancel")) return;
            string path = EditorUtility.SaveFilePanelInProject("Save your scene", "My House", "unity", "Give your scene a name", "Assets/Scenes");
            if (string.IsNullOrEmpty(path)) return;
            if (path == StarterScene) { EditorUtility.DisplayDialog("Light Baker", "Please choose another name than Starter Scene.", "OK"); return; }
            if (!EditorSceneManager.SaveScene(scene, path)) return;
        }
        if (!Bake(b)) EditorUtility.DisplayDialog("Light Baker", "Baking could not start. Is the game still playing, or is something else baking?", "OK");
    }
}

/// <summary> What you see when the Light Baker is selected. </summary>
[CustomEditor(typeof(LightBaker))]
public class LightBakerInspector : Editor
{
    private static readonly GUIContent[] Names = { new GUIContent("Quick test"), new GUIContent("Good"), new GUIContent("Best (slow)") };

    public override bool RequiresConstantRepaint() => LightBaking.Running;

    public override void OnInspectorGUI()
    {
        LightBaker b = (LightBaker)target;
        if (EditorUtility.IsPersistent(b)) { EditorGUILayout.HelpBox("Drag this into a scene first.", MessageType.Info); return; }
        GUILayout.Space(6f);
        if (LightBaking.Running)
        {
            Rect bar = GUILayoutUtility.GetRect(10f, 24f, GUILayout.ExpandWidth(true));
            float done = Mathf.Clamp01(Lightmapping.buildProgress);
            EditorGUI.ProgressBar(bar, done, $"Baking the lights... {done * 100f:0}%");
            if (GUILayout.Button("Cancel", GUILayout.Height(24f))) LightBaking.Cancel();
            EditorGUILayout.HelpBox("Please don't change the scene until it is done. It saves itself.", MessageType.Info);
            return;
        }
        EditorGUI.BeginChangeCheck();
        LightBaker.Quality q = (LightBaker.Quality)EditorGUILayout.Popup(new GUIContent("Quality"), (int)b.quality, Names);
        if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(b, "Quality"); b.quality = q; PrefabUtility.RecordPrefabInstancePropertyModifications(b); }
        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button(b.baked ? "Bake all lights again" : "Bake all lights", new GUIStyle(GUI.skin.button) { fontSize = 14, fontStyle = FontStyle.Bold }, GUILayout.Height(38f))) EditorApplication.delayCall += () => { if (b != null) LightBaking.BakeWithQuestions(b); };
            if (b.baked && GUILayout.Button("Back to live lights", GUILayout.Height(24f))) EditorApplication.delayCall += () => { if (b != null) LightBaking.BackToLive(b.gameObject.scene); };
        }
        if (b.lastBake != "") EditorGUILayout.HelpBox(b.lastBake + (b.baked ? " If you move furniture or lamps, bake again." : ""), MessageType.Info);
    }
}
