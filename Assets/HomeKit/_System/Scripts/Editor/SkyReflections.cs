using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Unity 6 does not make the reflection of the sky by itself any more. Without it, metal and mirrors look black in the editor.
/// This makes it whenever a scene is opened.
/// </summary>
[InitializeOnLoad]
public static class SkyReflections
{
    static SkyReflections()
    {
        EditorSceneManager.sceneOpened += (scene, mode) => Refresh();
        EditorApplication.delayCall += Refresh;
    }

    private static void Refresh() { if (!EditorApplication.isPlayingOrWillChangePlaymode && RenderSettings.skybox != null) DynamicGI.UpdateEnvironment(); }
}
