using System; using System.Collections.Generic; using System.IO; using System.Linq; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using Object = UnityEngine.Object;
[InitializeOnLoad] public static class U6Check
{
    static U6Check() { File.WriteAllText("Logs/u6_loaded.txt", Application.unityVersion + " compiled " + DateTime.Now); EditorApplication.delayCall += () => { if (!SessionState.GetBool("u6auto", false)) { SessionState.SetBool("u6auto", true); Check(); } }; }
    [MenuItem("Tools/HomeKit/U6 3 Check")] static void Check()
    {
        var o = new StreamWriter("Logs/u6_check.txt");
        try
        {
            var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline; o.WriteLine($"unity {Application.unityVersion} pipeline {(rp ? rp.name + " " + rp.GetType().Name : "NONE")} quality {QualitySettings.names[QualitySettings.GetQualityLevel()]} target {EditorUserBuildSettings.activeBuildTarget}");
            int n = 0, bad = 0; var shaders = new Dictionary<string, int>();
            foreach (string p in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs", "Assets/HomeKit" }).Select(AssetDatabase.GUIDToAssetPath))
            {
                var g = AssetDatabase.LoadAssetAtPath<GameObject>(p); n++; if (!g) { o.WriteLine("no load " + p); bad++; continue; }
                int s = g.GetComponentsInChildren<Transform>(true).Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject)), m = g.GetComponentsInChildren<MeshFilter>(true).Count(f => !f.sharedMesh), x = 0;
                foreach (var r in g.GetComponentsInChildren<Renderer>(true)) foreach (var q in r.sharedMaterials) { if (!q || q.shader.name.Contains("Error") || !q.shader.isSupported) x++; else shaders[q.shader.name] = shaders.TryGetValue(q.shader.name, out int c) ? c + 1 : 1; }
                if (s + m + x > 0) { bad++; if (bad < 40) o.WriteLine($"bad {p} scripts {s} meshes {m} materials {x}"); }
            }
            o.WriteLine($"prefabs {n} bad {bad}; shaders " + string.Join(", ", shaders.Select(k => k.Key + " " + k.Value)));
            foreach (string s in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }).Select(AssetDatabase.GUIDToAssetPath)) { EditorSceneManager.OpenScene(s); var all = Object.FindObjectsOfType<GameObject>(true); o.WriteLine($"{s}: objects {all.Length} missing scripts {all.Sum(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount)} missing prefabs {all.Count(PrefabUtility.IsPrefabAssetMissing)}"); }
            EditorSceneManager.OpenScene("Assets/Scenes/Starter Scene.unity");
        }
        catch (Exception e) { o.WriteLine("ERR " + e); }
        o.WriteLine("end"); o.Close();
    }
}
