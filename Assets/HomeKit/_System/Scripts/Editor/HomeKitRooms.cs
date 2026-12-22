using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Makes scenes: an empty room with the VR player in it, or a whole home from a blueprint (.json).
/// Menu: Tools > HomeKit.
/// </summary>
public static class HomeKitRooms
{
    public const string Player = HomeKitBuilder.Root + "/_System/Player/VR_Player.prefab";
    public const string Scenes = "Assets/Scenes";
    public const string Blueprints = HomeKitBuilder.Root + "/4_Blueprints";

    [System.Serializable] public class Item { public string prefab; public float x, y, z, rotation; }
    [System.Serializable] public class Blueprint { public string name; public Item player; public List<Item> items = new List<Item>(); }

    [MenuItem("Tools/HomeKit/New Empty Scene", priority = 20)]
    private static void NewEmpty()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        HomeKitBuilder.MakeFolder(Scenes);
        string path = AssetDatabase.GenerateUniqueAssetPath(Scenes + "/New_Home.unity").Replace(" ", "_");
        BuildScene(EmptyPlan(), path);
        EditorSceneManager.OpenScene(path);
    }

    [MenuItem("Tools/HomeKit/Build Home From Blueprint...", priority = 21)]
    private static void FromBlueprint()
    {
        string file = EditorUtility.OpenFilePanel("Choose a blueprint", Path.GetFullPath(Blueprints), "json");
        if (string.IsNullOrEmpty(file) || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Blueprint plan = Read(file);
        HomeKitBuilder.MakeFolder(Scenes);
        string path = AssetDatabase.GenerateUniqueAssetPath($"{Scenes}/{plan.name}.unity").Replace(" ", "_");
        BuildScene(plan, path);
        EditorSceneManager.OpenScene(path);
    }

    public static Blueprint Read(string file)
    {
        Blueprint plan = JsonUtility.FromJson<Blueprint>(File.ReadAllText(file));
        if (string.IsNullOrEmpty(plan.name)) plan.name = Path.GetFileNameWithoutExtension(file);
        return plan;
    }

    /// One room with a floor to start from.
    public static Blueprint EmptyPlan()
    {
        Blueprint plan = new Blueprint { name = "Template_Empty", player = new Item() };
        for (int x = -3; x <= 3; x += 2) for (int z = -3; z <= 3; z += 2)
            plan.items.Add(new Item { prefab = "Floor", x = x, z = z });
        return plan;
    }

    /// Builds the scene next to whatever is open now, saves it and closes it again.
    public static int BuildScene(Blueprint plan, string path)
    {
        Scene before = SceneManager.GetActiveScene();
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        int missing = 0;
        try
        {
            // Soft light from all sides, so rooms are never black, even without baked lighting.
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.60f, .62f, .66f);
            RenderSettings.ambientEquatorColor = new Color(.52f, .51f, .49f);
            RenderSettings.ambientGroundColor = new Color(.40f, .37f, .34f);

            foreach (GameObject go in scene.GetRootGameObjects())
            {
                if (go.GetComponent<Camera>() != null) Object.DestroyImmediate(go); // the VR player has its own
                else if (go.TryGetComponent(out Light sun)) sun.shadows = LightShadows.Soft;
            }

            GameObject player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Player), scene);
            if (plan.player != null)
                player.transform.SetPositionAndRotation(new Vector3(plan.player.x, plan.player.y, plan.player.z), Quaternion.Euler(0, plan.player.rotation, 0));

            Dictionary<string, GameObject> prefabs = AssetDatabase.FindAssets("t:Prefab", new[] { HomeKitBuilder.Ready })
                .Select(AssetDatabase.GUIDToAssetPath).GroupBy(p => Path.GetFileNameWithoutExtension(p).ToLowerInvariant())
                .ToDictionary(g => g.Key, g => AssetDatabase.LoadAssetAtPath<GameObject>(g.First()));

            Dictionary<string, Transform> groups = new Dictionary<string, Transform>();
            foreach (Item i in plan.items)
            {
                if (i.prefab == null || !prefabs.TryGetValue(i.prefab.ToLowerInvariant(), out GameObject prefab))
                {
                    Debug.LogWarning($"[HomeKit] The blueprint asks for \"{i.prefab}\", which is not in Assets/Prefabs.");
                    missing++;
                    continue;
                }
                HomeItem info = prefab.GetComponent<HomeItem>();
                string group = info != null ? info.category : "Other";
                if (!groups.TryGetValue(group, out Transform parent))
                    groups[group] = parent = new GameObject(group).transform;
                GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                go.transform.SetPositionAndRotation(new Vector3(i.x, i.y, i.z), Quaternion.Euler(0, i.rotation, 0));
            }
            WallCutter.RefreshScene(scene, false); // holes for the doors and windows
            EditorSceneManager.SaveScene(scene, path);
            Debug.Log($"[HomeKit] Built {path}: {plan.items.Count - missing} items, {missing} missing.");
        }
        finally
        {
            if (before.IsValid()) SceneManager.SetActiveScene(before);
            EditorSceneManager.CloseScene(scene, true);
        }
        return missing;
    }
}
