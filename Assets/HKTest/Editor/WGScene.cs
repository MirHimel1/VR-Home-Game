using System.Collections.Generic; using System.IO; using System.Linq; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using UnityEngine.SceneManagement; using Kind = WorldGenerator.Kind;
public static class WGScene
{
    static StreamWriter log; static void L(string s) { log.WriteLine(s); log.Flush(); }
    const string PrefabPath = "Assets/HomeKit/World_Generator.prefab", ScenePath = "Assets/Scenes/Starter Scene.unity";
    [MenuItem("Tools/HomeKit/WG 2 Starter")] static void Starter()
    {
        log = new StreamWriter("Logs/wg_starter.txt");
        try
        {
            L("missing names: " + string.Join(" ", WorldItems.All.Distinct().Where(n => WorldBuilder.Get(n) == null)));
            var used = new HashSet<string>(WorldItems.All.Select(n => n.Split('/').Last())); L("never used: " + string.Join(" ", AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" }).Select(AssetDatabase.GUIDToAssetPath).Where(p => !p.Contains("/Lights/")).Select(Path.GetFileNameWithoutExtension).Where(n => !used.Contains(n))));
            var go = new GameObject("World Generator"); WorldGeneratorWindow.FirstHome(go.AddComponent<WorldGenerator>()); PrefabUtility.SaveAsPrefabAsset(go, PrefabPath); Object.DestroyImmediate(go);
            Scene s = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var ground = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/House_Structure/Floor.prefab")); ground.name = "Ground"; ground.transform.position = new Vector3(0, -.02f, 0); ground.transform.localScale = new Vector3(30, 1, 30);
            var m = AssetDatabase.LoadAssetAtPath<Material>("Assets/HomeKit/_System/Materials/Grass.mat"); foreach (var r in ground.GetComponentsInChildren<Renderer>()) { r.sharedMaterial = m; PrefabUtility.RecordPrefabInstancePropertyModifications(r); }
            PrefabUtility.RecordPrefabInstancePropertyModifications(ground); PrefabUtility.RecordPrefabInstancePropertyModifications(ground.transform);
            var sun = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Lights/Sun_Day.prefab")); sun.transform.position = new Vector3(0, 12, 0); var h = sun.GetComponent<HomeLight>(); h.placed = true; h.ApplyMood(); PrefabUtility.RecordPrefabInstancePropertyModifications(h);
            var pl = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HomeKitRooms.Player)); pl.transform.position = Vector3.zero;
            PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            EditorSceneManager.SaveScene(s, ScenePath); L("saved " + ScenePath + " ground " + HomeKitBuilder.BoundsOf(ground));
        }
        catch (System.Exception e) { L("ERR " + e); }
        finally { log.Close(); }
    }
    [MenuItem("Tools/HomeKit/WG 3 Houses")] static void Houses()
    {
        log = new StreamWriter("Logs/wg_houses.txt"); foreach (string f in Directory.GetFiles("Logs", "wh_*.jpg")) File.Delete(f);
        try
        {
            string[] want = File.Exists("Logs/wg_want.txt") ? File.ReadAllLines("Logs/wg_want.txt") : new[] { "flat 7 0 2 1" };
            foreach (string line in want)
            {
                string[] a = line.Split(' '); if (a.Length < 5) continue; EditorSceneManager.OpenScene(ScenePath); var g = Object.FindObjectOfType<WorldGenerator>(); WGTest.Sets().First(x => x.name == a[0]).make(g); g.houseNumber = int.Parse(a[1]); g.style = (WorldGenerator.Style)int.Parse(a[2]); g.mood = (WorldGenerator.Mood)int.Parse(a[3]); g.lightTheme = a.Length > 5 ? (WorldGenerator.LightTheme)int.Parse(a[5]) : 0;
                g.plan = WorldLayout.Make(g, null); var sw = System.Diagnostics.Stopwatch.StartNew(); var root = WorldBuilder.Generate(g); L($"== {line}: {sw.ElapsedMilliseconds} ms, items {root.GetComponentsInChildren<HomeItem>().Length} lights {root.GetComponentsInChildren<Light>().Length}"); foreach (string n in WorldBuilder.Notes) L("note " + n);
                Check(g, root); if (a[4] == "1") Photos(g, $"{a[0]}{a[1]}s{a[2]}"); if (a[4] == "2") foreach (WorldGenerator.LightTheme th in System.Enum.GetValues(typeof(WorldGenerator.LightTheme))) { g.lightTheme = th; WorldBuilder.SetLightColor(g); var ls = root.GetComponentsInChildren<Light>().Where(l => l.type != LightType.Directional); L($"theme {th}: {ls.Select(l => l.color).Distinct().Count()} colors in {ls.Count()} lights"); var p = g.builtPlan; int li = p.spaces.FindIndex(q => q.kind == Kind.LivingRoom); var s = p.spaces[li]; Vector3 lo = g.builtOffset + new Vector3(s.x0 / 10f, 0, s.z0 / 10f), hi = g.builtOffset + new Vector3(s.x1 / 10f, 0, s.z1 / 10f); var c = new GameObject("c").AddComponent<Camera>(); c.nearClipPlane = .05f; c.fieldOfView = 78; c.transform.position = new Vector3(lo.x + .4f, 2f, lo.z + .4f); c.transform.LookAt((lo + hi) / 2 + Vector3.up * .8f); Shot(c, $"wt_{(int)th:D2}.jpg", 600, 400); Object.DestroyImmediate(c.gameObject); }
            }
            EditorSceneManager.OpenScene(ScenePath);
        }
        catch (System.Exception e) { L("ERR " + e); }
        finally { log.Close(); EditorUtility.ClearProgressBar(); }
    }
    static int Overlaps(List<HomeItem> items, Dictionary<HomeItem, Collider[]> cols)
    {
        int n = 0; var done = new HashSet<(int, int)>(); var set = new HashSet<HomeItem>(items);
        foreach (HomeItem a in items) foreach (Collider c in cols[a]) foreach (Collider o in Physics.OverlapBox(c.bounds.center, c.bounds.extents))
                {
                    if (o.isTrigger || o.transform.IsChildOf(a.transform)) continue; HomeItem b = o.GetComponentInParent<HomeItem>(); if (b == null || b.category == "Floor" || b.name.StartsWith("Rug")) continue; int i = a.GetHashCode(), k = b.GetHashCode(); var key = i < k ? (i, k) : (k, i); if (done.Contains(key)) continue;
                    if (Physics.ComputePenetration(c, c.transform.position, c.transform.rotation, o, o.transform.position, o.transform.rotation, out _, out float d) && d > .03f) { done.Add(key); if (n++ < 14) L($"overlap {d:F2} {a.name} {a.transform.position:F1} x {b.name} in {a.transform.parent?.name}"); }
                }
        return n;
    }
    [MenuItem("Tools/HomeKit/WG 4 Demo Check")] static void Demo()
    {
        log = new StreamWriter("Logs/wg_demo.txt"); EditorSceneManager.OpenScene("Assets/Scenes/Demo Room.unity"); Physics.SyncTransforms(); string[] skip = { "Wall", "Floor", "Ceiling", "Window", "Door_Interactive", "Curtain" };
        var items = Object.FindObjectsOfType<HomeItem>().Where(i => !skip.Contains(i.category) && !i.name.StartsWith("Rug")).ToList(); int n = Overlaps(items, items.ToDictionary(i => i, i => i.GetComponentsInChildren<Collider>().Where(c => !c.isTrigger).ToArray())); L("demo overlaps " + n + " of " + items.Count); log.Close(); EditorSceneManager.OpenScene(ScenePath);
    }
    static void Check(WorldGenerator g, GameObject root)
    {
        Physics.SyncTransforms(); string[] skip = { "Wall", "Floor", "Ceiling", "Window", "Door_Interactive", "Curtain" };
        var items = root.GetComponentsInChildren<HomeItem>().Where(i => !skip.Contains(i.category) && !i.name.StartsWith("Rug")).ToList(); var cols = items.ToDictionary(i => i, i => i.GetComponentsInChildren<Collider>().Where(c => !c.isTrigger).ToArray()); int n = 0;
        n = Overlaps(items, cols);
        L("overlaps " + n + " of " + items.Count);
        var player = Object.FindObjectsOfType<CharacterController>().First(); Transform pr = player.transform.root; var doors = new HashSet<Collider>(root.GetComponentsInChildren<HomeDoor>().SelectMany(d => d.hinge.GetComponentsInChildren<Collider>()));
        const float S = .1f; bool Free(Vector3 p) => Physics.OverlapCapsule(p + Vector3.up * .5f, p + Vector3.up * 1.5f, .19f).All(c => c.isTrigger || doors.Contains(c) || c.transform.IsChildOf(pr) || c.GetComponentInParent<HomeItem>()?.kind == HomeItem.Kind.Movable);
        var pl = g.builtPlan; Vector3 off = g.builtOffset; float x0 = off.x + pl.spaces.Min(q => q.x0) / 10f - 1, x1 = off.x + pl.spaces.Max(q => q.x1) / 10f + 1, z0 = off.z + pl.spaces.Min(q => q.z0) / 10f - 1, z1 = off.z + pl.spaces.Max(q => q.z1) / 10f + 1;
        // indoors only: doors to outside are not used
        var seen = new HashSet<(int, int)>(); var todo = new Queue<(int, int)>(); var st = (Mathf.RoundToInt(pr.position.x / S), Mathf.RoundToInt(pr.position.z / S)); L("start free " + Free(pr.position)); todo.Enqueue(st); seen.Add(st);
        bool In(float x, float z) => pl.spaces.Any(q => x > off.x + q.x0 / 10f - .01f && x < off.x + q.x1 / 10f + .01f && z > off.z + q.z0 / 10f - .01f && z < off.z + q.z1 / 10f + .01f);
        while (todo.Count > 0) { var (x, z) = todo.Dequeue(); foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) { var q = (x + dx, z + dz); if (seen.Contains(q) || !In(q.Item1 * S, q.Item2 * S)) continue; if (Free(new Vector3(q.Item1 * S, 0, q.Item2 * S))) { seen.Add(q); todo.Enqueue(q); } } }
        for (int i = 0; i < pl.spaces.Count; i++) { var q = pl.spaces[i]; float m2 = seen.Count(c => c.Item1 * S > off.x + q.x0 / 10f && c.Item1 * S < off.x + q.x1 / 10f && c.Item2 * S > off.z + q.z0 / 10f && c.Item2 * S < off.z + q.z1 / 10f) * S * S; var t = root.transform.Find(WorldBuilder.GroupName(pl, i)); L($"{(m2 < .5f ? "NOT REACHED " : "")}{WorldBuilder.GroupName(pl, i)} {q.W / 10f}x{q.D / 10f} walk {m2:F1} of {q.W * q.D / 100f:F1}, items {(t ? t.childCount : -1)}: " + (t ? string.Join(" ", t.Cast<Transform>().Where(c => c.GetComponent<HomeItem>()?.kind == HomeItem.Kind.Stationary).Select(c => c.name)) : "")); }
    }
    static void Shot(Camera c, string f, int W, int H) { var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 }; c.targetTexture = rt; c.Render(); RenderTexture.active = rt; var t = new Texture2D(W, H, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, W, H), 0, 0); File.WriteAllBytes("Logs/" + f, t.EncodeToJPG(85)); RenderTexture.active = null; c.targetTexture = null; }
    static void Photos(WorldGenerator g, string name)
    {
        var p = g.builtPlan; Vector3 off = g.builtOffset; var c = new GameObject("c").AddComponent<Camera>(); c.nearClipPlane = .05f; c.allowHDR = true;
        float x0 = off.x + p.spaces.Min(q => q.x0) / 10f, x1 = off.x + p.spaces.Max(q => q.x1) / 10f, z0 = off.z + p.spaces.Min(q => q.z0) / 10f, z1 = off.z + p.spaces.Max(q => q.z1) / 10f;
        var roof = g.house.transform.Find("Ceilings").gameObject; roof.SetActive(false); c.orthographic = true; c.transform.SetPositionAndRotation(new Vector3((x0 + x1) / 2, 20, (z0 + z1) / 2), Quaternion.Euler(90, 0, 0)); float asp = Mathf.Clamp((x1 - x0 + 1) / (z1 - z0 + 1), .4f, 2.5f); c.orthographicSize = (z1 - z0 + 1) / 2 * Mathf.Max(1, (x1 - x0 + 1) / (z1 - z0 + 1) / asp); int W = asp > 1 ? 1500 : (int)(1500 * asp), H = asp > 1 ? (int)(1500 / asp) : 1500; Shot(c, $"wh_{name}_top.jpg", W, H); roof.SetActive(true); c.orthographic = false;
        c.transform.position = new Vector3(x1 + 5, 6, z0 - 7); c.transform.LookAt(new Vector3((x0 + x1) / 2, 0, (z0 + z1) / 2)); c.fieldOfView = 55; Shot(c, $"wh_{name}_out.jpg", 1000, 600);
        for (int i = 0; i < p.spaces.Count; i++)
        {
            var s = p.spaces[i]; Vector3 lo = off + new Vector3(s.x0 / 10f, 0, s.z0 / 10f), hi = off + new Vector3(s.x1 / 10f, 0, s.z1 / 10f), mid = (lo + hi) / 2; var d = p.doors.First(q => q.inside == i || q.other == i); Vector3 at = off + (d.upright ? new Vector3(d.line / 10f, 0, d.at / 10f) : new Vector3(d.at / 10f, 0, d.line / 10f)); at += (d.upright ? Vector3.right * Mathf.Sign(mid.x - at.x) : Vector3.forward * Mathf.Sign(mid.z - at.z)) * .3f;
            c.fieldOfView = 78; c.transform.position = at + Vector3.up * 1.75f; c.transform.LookAt(mid + Vector3.up * .9f); Shot(c, $"wh_{name}_{i:D2}a.jpg", 760, 500);
            Vector3 far = new Vector3(at.x < mid.x ? hi.x - .35f : lo.x + .35f, 2.1f, at.z < mid.z ? hi.z - .35f : lo.z + .35f); c.transform.position = far; c.transform.LookAt(mid + Vector3.up * .6f); Shot(c, $"wh_{name}_{i:D2}b.jpg", 760, 500);
        }
        Object.DestroyImmediate(c.gameObject);
        // contact sheet
        var fs = Directory.GetFiles("Logs", $"wh_{name}_??a.jpg").OrderBy(f => f).SelectMany(f => new[] { f, f.Replace("a.jpg", "b.jpg") }).ToArray(); int cols = 4, rows = (fs.Length + 3) / 4; var sheet = new Texture2D(cols * 500, rows * 329, TextureFormat.RGB24, false);
        for (int k = 0; k < fs.Length; k++) { var t = new Texture2D(2, 2); t.LoadImage(File.ReadAllBytes(fs[k])); var rt = RenderTexture.GetTemporary(500, 329, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); Graphics.Blit(t, rt); RenderTexture.active = rt; sheet.ReadPixels(new Rect(0, 0, 500, 329), k % cols * 500, (rows - 1 - k / cols) * 329); RenderTexture.active = null; RenderTexture.ReleaseTemporary(rt); Object.DestroyImmediate(t); File.Delete(fs[k]); }
        sheet.Apply(); File.WriteAllBytes($"Logs/wh_{name}_rooms.jpg", sheet.EncodeToJPG(85)); Object.DestroyImmediate(sheet);
    }
    [MenuItem("Tools/HomeKit/WG 9 Clean")] static void Clean() { AssetDatabase.DeleteAsset("Assets/HKTest"); }
}
