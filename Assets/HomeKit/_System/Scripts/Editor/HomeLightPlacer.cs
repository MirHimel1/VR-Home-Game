using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// When a light from Assets/Prefabs/Lights is dropped in the scene, it goes to its usual height.
/// A new sun switches the old sun off and sets the sky.
/// </summary>
[InitializeOnLoad]
public static class HomeLightPlacer
{
    private static double next;

    static HomeLightPlacer() { EditorApplication.update += Watch; }

    private static void Watch()
    {
        if (EditorApplication.timeSinceStartup < next) return;
        next = EditorApplication.timeSinceStartup + 0.15;
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || GUIUtility.hotControl != 0) return;
        foreach (HomeLight l in Object.FindObjectsOfType<HomeLight>())
            if (!l.placed && l.gameObject.hideFlags == HideFlags.None && l.gameObject.scene.isLoaded && !EditorSceneManager.IsPreviewScene(l.gameObject.scene)) Place(l);
    }

    public static void Place(HomeLight l)
    {
        Undo.RecordObject(l, "Place light");
        Undo.RecordObject(l.transform, "Place light");
        l.placed = true;
        if (l.isSun)
        {
            foreach (Light other in Object.FindObjectsOfType<Light>().Where(o => o.type == LightType.Directional && o.gameObject != l.gameObject && o.gameObject.scene == l.gameObject.scene))
            {
                Undo.RecordObject(other.gameObject, "Place light");
                other.gameObject.SetActive(false);
            }
            if (SceneManager.GetActiveScene() == l.gameObject.scene) l.ApplyMood();
        }
        else if (l.usualHeight > 0f && l.transform.position.y < 0.3f)
            l.transform.position += Vector3.up * l.usualHeight;
        PrefabUtility.RecordPrefabInstancePropertyModifications(l);
        PrefabUtility.RecordPrefabInstancePropertyModifications(l.transform);
        EditorSceneManager.MarkSceneDirty(l.gameObject.scene);
    }
}
