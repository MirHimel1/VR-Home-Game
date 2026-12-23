using System; using System.IO; using System.Linq; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using Object = UnityEngine.Object;
public static class U6Test
{
    const string T = "Assets/HKTest/U6House.unity"; static StreamWriter log; static void L(string s) { log.WriteLine(s); log.Flush(); }
    static void Msg(string m, string s, LogType t) { if (t == LogType.Error || t == LogType.Exception) L("CONSOLE " + m.Split('\n')[0]); }
    static void Shot(string f, WorldGenerator g, WorldGenerator.Kind k) { var p = g.builtPlan; var s = p.spaces.First(q => q.kind == k); Vector3 lo = g.builtOffset + new Vector3(s.x0 / 10f, 0, s.z0 / 10f), hi = g.builtOffset + new Vector3(s.x1 / 10f, 0, s.z1 / 10f); var c = new GameObject("c").AddComponent<Camera>(); c.nearClipPlane = .05f; c.fieldOfView = 78; c.transform.position = new Vector3(lo.x + .4f, 2f, lo.z + .4f); c.transform.LookAt((lo + hi) / 2 + Vector3.up * .8f); var rt = new RenderTexture(760, 500, 24) { antiAliasing = 4 }; c.targetTexture = rt; c.Render(); RenderTexture.active = rt; var t = new Texture2D(760, 500, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 760, 500), 0, 0); RenderTexture.active = null; File.WriteAllBytes("Logs/" + f, t.EncodeToJPG(90)); Object.DestroyImmediate(c.gameObject); }
    [MenuItem("Tools/HomeKit/U6 4 Bake")] static void Bake()
    {
        log = new StreamWriter("Logs/u6_bake.txt"); Application.logMessageReceived += Msg;
        try
        {
            var sc = EditorSceneManager.OpenScene("Assets/Scenes/Starter Scene.unity"); var g = Object.FindObjectOfType<WorldGenerator>(); WGTest.Sets().First(x => x.name == "flat").make(g); g.houseNumber = 43; g.style = WorldGenerator.Style.Modern; g.mood = WorldGenerator.Mood.Day; g.plan = WorldLayout.Make(g, null); WorldBuilder.Generate(g); new GameObject("Probe").AddComponent<HKProbe>(); EditorSceneManager.SaveScene(sc, T);
            Shot("u6_k_live.jpg", g, WorldGenerator.Kind.Kitchen); Shot("u6_l_live.jpg", g, WorldGenerator.Kind.LivingRoom);
            var b = LightBaking.Find(sc); b.quality = LightBaker.Quality.QuickTest; L("bake started " + LightBaking.Bake(b)); double t0 = EditorApplication.timeSinceStartup;
            EditorApplication.CallbackFunction f = null; f = () => { if (LightBaking.Running && EditorApplication.timeSinceStartup - t0 < 900) return; EditorApplication.update -= f; try { L($"{b.lastBake} baked {b.baked} maps {LightmapSettings.lightmaps.Length} probes {(LightmapSettings.lightProbes ? LightmapSettings.lightProbes.count : 0)}"); Shot("u6_k_baked.jpg", g, WorldGenerator.Kind.Kitchen); Shot("u6_l_baked.jpg", g, WorldGenerator.Kind.LivingRoom); } catch (Exception e) { L("ERR " + e); } L("end"); Application.logMessageReceived -= Msg; log.Close(); EditorApplication.delayCall += Export; }; EditorApplication.update += f;
        }
        catch (Exception e) { L("ERR " + e); log.Close(); }
    }
    [MenuItem("Tools/HomeKit/U6 6 Reflect")] static void Reflect()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Starter Scene.unity"); var g = Object.FindObjectOfType<WorldGenerator>(); WGTest.Sets().First(x => x.name == "flat").make(g); g.houseNumber = 43; g.style = WorldGenerator.Style.Modern; g.mood = WorldGenerator.Mood.Day; g.plan = WorldLayout.Make(g, null); WorldBuilder.Generate(g);
        int n = 0; EditorApplication.CallbackFunction f = null; f = () => { SceneView.RepaintAll(); if (++n < 60) return; EditorApplication.update -= f; Shot("u6_k_wait.jpg", g, WorldGenerator.Kind.Kitchen); var q = ReflectionProbe.defaultTexture; File.WriteAllText("Logs/u6_reflect.txt", $"default probe {(q ? q.name + " " + q.width : "none")} mode {RenderSettings.defaultReflectionMode} intensity {RenderSettings.reflectionIntensity}"); }; EditorApplication.update += f;
    }
    [MenuItem("Tools/HomeKit/U6 5 Export")] static void Export()
    {
        log = new StreamWriter("Logs/u6_export.txt"); Application.logMessageReceived += Msg; var c = PlayerSettings.companyName; var p = PlayerSettings.productName; var v = PlayerSettings.bundleVersion; var bs = EditorBuildSettings.scenes; L($"before {c} / {p} / {v} / {string.Join(",", bs.Select(x => x.path))}");
        try
        {
            if (EditorSceneManager.GetActiveScene().path != T) EditorSceneManager.OpenScene(T); var s = Object.FindObjectOfType<ProjectSetup>(); s.gameName = "Test House"; s.display = ProjectSetup.Display.Window720p; s.mouseAndKeyboard = true; PrefabUtility.RecordPrefabInstancePropertyModifications(s); string o = Path.GetFullPath("Logs/u6_builds"); Directory.CreateDirectory(o);
            var sw = System.Diagnostics.Stopwatch.StartNew(); string r = ProjectSetupTool.Export(s, "Test", "1", o, out string problem); L($"export {r} problem '{problem}' {sw.Elapsed.TotalSeconds:F0} s");
            if (r != null) { L("MB " + new DirectoryInfo(r).GetFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) / 1048576); var x = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.Combine(r, "Test House.exe"), "-logFile \"" + Path.GetFullPath("Logs/u6_player.log") + "\"") { UseShellExecute = false }); bool ok = x.WaitForExit(60000); if (!ok) x.Kill(); L("game closed by itself " + ok); foreach (var f in new[] { "probe.txt", "probe.png" }) if (File.Exists(Path.Combine(r, f))) File.Copy(Path.Combine(r, f), "Logs/u6_" + f, true); }
        }
        catch (Exception e) { L("ERR " + e); }
        PlayerSettings.companyName = c; PlayerSettings.productName = p; PlayerSettings.bundleVersion = v; EditorBuildSettings.scenes = bs; AssetDatabase.SaveAssets(); L("end"); Application.logMessageReceived -= Msg; log.Close();
    }
}
