using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Management;
using Object = UnityEngine.Object;

/// <summary>
/// Sets the whole Unity project up for a Windows VR game and exports it with one button.
/// Every export gets its own new IDs, and the simulator and the HomeKit tools stay out of the game.
/// </summary>
public static class ProjectSetupTool
{
    public const string PrefabPath = HomeKitBuilder.Root + "/Project_Setup.prefab";
    internal const string SettingsFile = "ProjectSettings/ProjectSettings.asset";
    private const string Credits = HomeKitBuilder.Root + "/0_StartHere/CREDITS.txt";
    private const string OpenXR = "UnityEngine.XR.OpenXR.OpenXRLoader";

    // These belong to the person at this computer, not to the scene.
    public static string MakerName { get => EditorPrefs.GetString("HomeKit.MakerName", ""); set => EditorPrefs.SetString("HomeKit.MakerName", value); }
    public static string MakerId { get => EditorPrefs.GetString("HomeKit.MakerId", ""); set => EditorPrefs.SetString("HomeKit.MakerId", value); }
    public static string Folder { get => EditorPrefs.GetString("HomeKit.ExportFolder", ""); set => EditorPrefs.SetString("HomeKit.ExportFolder", value); }

    /// True while our own export runs: the new IDs are already made.
    internal static bool Exporting { get; private set; }

    public static ProjectSetup Find(Scene scene) => scene.isLoaded ? scene.GetRootGameObjects().Select(o => o.GetComponentInChildren<ProjectSetup>(true)).FirstOrDefault(p => p != null) : null;

    // ---------- Settings ----------

    /// Changes every project setting that the export needs. The scene must have been saved as a file.
    public static void Apply(ProjectSetup s, string maker, string id)
    {
        maker = Clean(maker); id = Clean(id);
        PlayerSettings.companyName = id == "" ? maker : $"{maker} {id}";
        PlayerSettings.productName = Clean(s.gameName);
        PlayerSettings.bundleVersion = string.IsNullOrWhiteSpace(s.version) ? "1.0" : s.version.Trim();
        PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Unknown, new[] { s.icon });

        (int w, int h, bool full) = Size(s.display);
        PlayerSettings.defaultIsNativeResolution = w == 0;
        PlayerSettings.defaultScreenWidth = w == 0 ? 1920 : w;
        PlayerSettings.defaultScreenHeight = h == 0 ? 1080 : h;
        PlayerSettings.fullScreenMode = full ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        PlayerSettings.resizableWindow = false;
        PlayerSettings.runInBackground = true; // the headset must not freeze when another window is clicked
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);

        EditorUserBuildSettings.development = false;
        EditorUserBuildSettings.allowDebugging = false;
        EditorUserBuildSettings.connectProfiler = false;
        EditorUserBuildSettings.selectedBuildTargetGroup = BuildTargetGroup.Standalone;
        EditorUserBuildSettings.selectedStandaloneTarget = BuildTarget.StandaloneWindows64;

        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(s.gameObject.scene.path, true) };
        HeadsetOn();
        SimulatorOff();
        NewIds();
        AssetDatabase.SaveAssets();
    }

    private static (int w, int h, bool full) Size(ProjectSetup.Display d)
    {
        switch (d)
        {
            case ProjectSetup.Display.FullScreen4K: return (3840, 2160, true);
            case ProjectSetup.Display.FullScreen1440p: return (2560, 1440, true);
            case ProjectSetup.Display.FullScreen1080p: return (1920, 1080, true);
            case ProjectSetup.Display.FullScreen720p: return (1280, 720, true);
            case ProjectSetup.Display.Window1080p: return (1920, 1080, false);
            case ProjectSetup.Display.Window720p: return (1280, 720, false);
            default: return (0, 0, true);
        }
    }

    /// The Windows game starts VR by itself, through OpenXR.
    private static void HeadsetOn()
    {
        XRGeneralSettings xr = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
        if (xr == null || xr.Manager == null) { Debug.LogWarning("Project Setup: VR is not set up for Windows. Open Edit > Project Settings > XR Plug-in Management once and tick OpenXR."); return; }
        if (!xr.InitManagerOnStart) { xr.InitManagerOnStart = true; EditorUtility.SetDirty(xr); }
        if (xr.Manager.activeLoaders.Count == 0) { XRPackageMetadataStore.AssignLoader(xr.Manager, OpenXR, BuildTargetGroup.Standalone); EditorUtility.SetDirty(xr.Manager); }
    }

    /// Unity can start its VR simulator by itself. That must never happen in a finished game.
    private static void SimulatorOff()
    {
        foreach (string guid in AssetDatabase.FindAssets("XRDeviceSimulatorSettings"))
        {
            Object asset = AssetDatabase.LoadMainAssetAtPath(AssetDatabase.GUIDToAssetPath(guid));
            if (!(asset is ScriptableObject)) continue;
            SerializedObject o = new SerializedObject(asset);
            SerializedProperty on = o.FindProperty("m_AutomaticallyInstantiateSimulatorPrefab");
            if (on == null || !on.boolValue) continue;
            on.boolValue = false;
            o.ApplyModifiedPropertiesWithoutUndo();
        }
    }

    // ---------- IDs ----------

    /// A new product ID and application ID, never used before.
    public static void NewIds()
    {
        byte[] fresh = Guid.NewGuid().ToByteArray();
        SerializedObject o = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath(SettingsFile)[0]);
        SerializedProperty p = o.FindProperty("productGUID"), end = p.GetEndProperty();
        int n = 0;
        while (p.Next(true) && !SerializedProperty.EqualContents(p, end) && n < 4) p.longValue = BitConverter.ToUInt32(fresh, 4 * n++);
        o.ApplyModifiedPropertiesWithoutUndo();
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, $"com.{Letters(PlayerSettings.companyName, "maker")}.{Letters(PlayerSettings.productName, "game")}.x{PlayerSettings.productGUID:N}");
        AssetDatabase.SaveAssets();
    }

    /// The short number of an export, taken from its product ID.
    public static string ShortId => PlayerSettings.productGUID.ToString("N").Substring(0, 8).ToUpperInvariant();

    private static string Letters(string text, string otherwise)
    {
        string t = new string(text.Where(c => c < 128 && char.IsLetterOrDigit(c)).ToArray());
        return t == "" ? otherwise : char.IsDigit(t[0]) ? "x" + t : t;
    }

    /// A name that can also be the name of a file.
    public static string Clean(string text) => new string((text ?? "").Where(c => !Path.GetInvalidFileNameChars().Contains(c)).ToArray()).Trim().TrimEnd('.', ' ');

    // ---------- Export ----------

    /// What is still missing, in plain words. Empty when everything is ready.
    public static string Missing(ProjectSetup s, string maker)
    {
        if (Clean(maker) == "") return "Please write your name.";
        if (Clean(s.gameName) == "") return "Please write the name of the game.";
        if (Application.isPlaying) return "Please stop the game first (the Play button).";
        if (LightBaking.Running || Lightmapping.isRunning) return "Please wait until the lights are baked.";
        if (EditorApplication.isCompiling) return "Unity is still busy. Please try again in a moment.";
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64)) return "Windows Build Support is missing. Add it in Unity Hub > Installs > Add modules.";
        if (!s.gameObject.scene.GetRootGameObjects().Any(o => o.GetComponentInChildren<CharacterController>(true) != null)) return "There is no player in this scene. Drag in HomeKit/_System/Player/VR_Player.";
        return "";
    }

    /// Changes the settings and exports the scene. Returns the folder of the finished game, or null with the reason.
    public static string Export(ProjectSetup s, string maker, string id, string folder, out string problem)
    {
        problem = Missing(s, maker);
        if (problem != "") return null;
        Scene scene = s.gameObject.scene;
        if (string.IsNullOrEmpty(scene.path)) { problem = "Please save the scene first."; return null; }
        if (InsideAssets(folder)) { problem = "Please choose a folder outside of Assets."; return null; }

        Apply(s, maker, id);
        EditorSceneManager.SaveScene(scene);
        string game = PlayerSettings.productName, version = PlayerSettings.bundleVersion, shortId = ShortId, sceneName = scene.name;
        string target = Path.Combine(folder, $"{game} v{Clean(version)} {shortId}");
        BuildReport report;
        Exporting = true;
        try
        {
            Directory.CreateDirectory(target);
            report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { scene.path },
                locationPathName = Path.Combine(target, game + ".exe"),
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None
            });
        }
        catch (Exception e) { problem = e.Message; Tidy(target); return null; }
        finally { Exporting = false; UniqueExport.PutBack(); }

        if (report.summary.result != BuildResult.Succeeded)
        {
            List<string> errors = report.steps.SelectMany(q => q.messages).Where(m => m.type == LogType.Error || m.type == LogType.Exception).Select(m => m.content.Split('\n')[0]).Distinct().Take(3).ToList();
            problem = report.summary.result == BuildResult.Cancelled ? "The export was cancelled." : errors.Count > 0 ? string.Join("\n", errors) : "Look in the Console window for the reason.";
            Tidy(target);
            return null;
        }

        foreach (string d in Directory.GetDirectories(target, "*DoNotShip*")) Directory.Delete(d, true); // only for programmers
        StringBuilder info = new StringBuilder();
        info.AppendLine($"Game:       {game}").AppendLine($"Version:    {version}").AppendLine($"Made by:    {Clean(maker)}");
        if (Clean(id) != "") info.AppendLine($"Maker ID:   {Clean(id)}");
        info.AppendLine($"Scene:      {sceneName}").AppendLine($"Exported:   {DateTime.Now:yyyy-MM-dd HH:mm}").AppendLine($"Export ID:  {PlayerSettings.productGUID:N}");
        info.AppendLine().AppendLine($"To play: connect the headset, then start \"{game}.exe\".").AppendLine("Always share this whole folder. The .exe does not work alone.");
        File.WriteAllText(Path.Combine(target, "Game Info.txt"), info.ToString());
        if (File.Exists(Credits)) File.Copy(Credits, Path.Combine(target, "Credits.txt"), true);
        return target;
    }

    private static bool InsideAssets(string folder) => (Path.GetFullPath(folder).Replace('\\', '/').TrimEnd('/') + "/").StartsWith(Path.GetFullPath(Application.dataPath).Replace('\\', '/') + "/", StringComparison.OrdinalIgnoreCase);

    // A failed export leaves nothing behind. The folder is always a new one that only this export used.
    private static void Tidy(string target) { try { if (Directory.Exists(target)) Directory.Delete(target, true); } catch (IOException) { } }

    /// The starter scene must stay empty, so a game always gets its own scene first.
    private static bool OwnScene(ProjectSetup s)
    {
        Scene scene = s.gameObject.scene;
        if (!string.IsNullOrEmpty(scene.path) && scene.path != LightBaking.StarterScene) return true;
        if (!EditorUtility.DisplayDialog("Project Setup", "Save this as your own scene first, so that the Starter Scene stays empty.", "Save as...", "Cancel")) return false;
        string path = EditorUtility.SaveFilePanelInProject("Save your scene", Clean(s.gameName) == "" ? "My House" : Clean(s.gameName), "unity", "Give your scene a name", "Assets/Scenes");
        if (string.IsNullOrEmpty(path)) return false;
        if (path == LightBaking.StarterScene) { Say("Please choose another name than Starter Scene."); return false; }
        return EditorSceneManager.SaveScene(scene, path);
    }

    private static void Say(string text) => EditorUtility.DisplayDialog("Project Setup", text, "OK");

    public static bool ChooseFolder()
    {
        string f = EditorUtility.OpenFolderPanel("Where should the game be saved?", Directory.Exists(Folder) ? Folder : "", "");
        if (string.IsNullOrEmpty(f)) return false;
        if (InsideAssets(f)) { Say("Please choose a folder outside of Assets."); return false; }
        Folder = f;
        return true;
    }

    public static void SettingsWithQuestions(ProjectSetup s)
    {
        string missing = Missing(s, MakerName);
        if (missing != "") { Say(missing); return; }
        if (!OwnScene(s)) return;
        Apply(s, MakerName, MakerId);
        EditorSceneManager.SaveScene(s.gameObject.scene);
        Say("Done. The project is ready to be exported.");
    }

    public static void ExportWithQuestions(ProjectSetup s)
    {
        string missing = Missing(s, MakerName);
        if (missing != "") { Say(missing); return; }
        if (!Directory.Exists(Folder) && !ChooseFolder()) return;
        if (!OwnScene(s)) return;
        Scene scene = s.gameObject.scene;
        bool lamps = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Light>()).Any(l => l.type != LightType.Directional);
        if (lamps && !LightBaking.IsBaked(scene) && !EditorUtility.DisplayDialog("Project Setup", "The lights are not baked yet. The game will run slower.\n\nTo bake them, press Cancel and use the Light_Baker first.", "Export anyway", "Cancel")) return;

        string done = Export(s, MakerName, MakerId, Folder, out string problem);
        if (done == null) { Say("The game could not be exported.\n\n" + problem); return; }
        EditorUtility.RevealInFinder(Directory.GetFiles(done, "*.exe").First(f => !f.Contains("UnityCrashHandler")));
        Say("Your game is ready:\n\n" + done + "\n\nAlways share the whole folder.");
    }
}

/// <summary> New IDs for every export, also when someone uses Unity's own Build window. </summary>
public class UniqueExport : IPreprocessBuildWithReport
{
    public int callbackOrder => -1000;
    public void OnPreprocessBuild(BuildReport report)
    {
        if (!ProjectSetupTool.Exporting) ProjectSetupTool.NewIds();
        // The Unity Cloud ID is the same for everybody who works on this project, so it stays out of the game.
        string id = CloudId;
        if (id == "") return;
        SessionState.SetString(Kept, id);
        CloudId = "";
        EditorApplication.delayCall += PutBack; // runs after the export, also when it failed
    }

    private const string Kept = "HomeKit.CloudId";

    [InitializeOnLoadMethod]
    private static void AfterReload() { if (SessionState.GetString(Kept, "") != "") EditorApplication.delayCall += PutBack; }

    internal static void PutBack()
    {
        string id = SessionState.GetString(Kept, "");
        if (id == "" || BuildPipeline.isBuildingPlayer) return;
        SessionState.EraseString(Kept);
        CloudId = id;
        AssetDatabase.SaveAssets();
    }

    private static string CloudId
    {
        get => Settings().FindProperty("cloudProjectId")?.stringValue ?? "";
        set { SerializedObject o = Settings(); o.FindProperty("cloudProjectId").stringValue = value; o.ApplyModifiedPropertiesWithoutUndo(); }
    }

    private static SerializedObject Settings() => new SerializedObject(AssetDatabase.LoadAllAssetsAtPath(ProjectSetupTool.SettingsFile)[0]);
}

/// <summary>
/// Works around a mistake in Unity's OpenXR package (issue OXRB-624): after a VR project is reopened it leaves out
/// nearly every library, and each export fails with "The name 'Unsafe' does not exist in the current context".
/// This runs after OpenXR's own step and puts the libraries back.
/// </summary>
public class KeepLibraries : IPreprocessBuildWithReport
{
    public int callbackOrder => 10000;

    public void OnPreprocessBuild(BuildReport report)
    {
        XRGeneralSettings xr = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(report.summary.platformGroup);
        bool openXR = xr != null && xr.Manager != null && xr.Manager.activeLoaders.Any(l => l != null && l.GetType().Name.StartsWith("OpenXRLoader"));
        foreach (PluginImporter p in PluginImporter.GetAllImporters())
        {
            if (!p.GetCompatibleWithPlatform(report.summary.platform) || p.ShouldIncludeInBuild()) continue;
            string path = p.assetPath;
            if (path.StartsWith("Packages/com.unity.xr.oculus/")) continue; // decides for itself
            if (path.Contains("/Editor/")) continue; // only for the editor
            if (path.StartsWith("Packages/com.unity.xr.openxr/") && !(openXR && (path.Contains("/RuntimeLoaders/") || path.Contains("UnityOpenXR")))) continue; // the rest is only made for testing
            p.SetIncludeInBuildDelegate(_ => true);
        }
    }
}

/// <summary> Takes the simulator and the HomeKit tools out of the exported copy of a scene. The scene in the project stays as it is. </summary>
public class CleanExport : IProcessSceneWithReport
{
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null) return; // this is Play mode, not an export
        ProjectSetup setup = ProjectSetupTool.Find(scene);
        if (setup == null) return;
        bool mouse = setup.mouseAndKeyboard;
        foreach (SimulatorStarter s in All<SimulatorStarter>(scene))
        {
            s.simulatorPrefab = null;
            s.useSimulator = mouse ? SimulatorStarter.Mode.Automatic : SimulatorStarter.Mode.HeadsetOnly;
        }
        foreach (XRInteractionSimulator s in All<XRInteractionSimulator>(scene)) if (s != null) Object.DestroyImmediate(s.gameObject);
        foreach (XRDeviceSimulator s in All<XRDeviceSimulator>(scene)) if (s != null) Object.DestroyImmediate(s.gameObject);
        foreach (MonoBehaviour tool in All<MonoBehaviour>(scene).Where(m => m is ProjectSetup || m is WorldGenerator || m is LightBaker).ToList())
        {
            if (tool.transform.childCount == 0) Object.DestroyImmediate(tool.gameObject);
            else Object.DestroyImmediate(tool); // the light probes sit under the Light Baker and are needed
        }
    }

    private static List<T> All<T>(Scene scene) where T : Component => scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<T>(true)).ToList();
}

/// <summary> What you see when the Project Setup is selected. </summary>
[CustomEditor(typeof(ProjectSetup))]
public class ProjectSetupInspector : Editor
{
    private static readonly GUIContent[] Displays =
    {
        new GUIContent("Full screen (best)"), new GUIContent("Full screen 3840 x 2160"), new GUIContent("Full screen 2560 x 1440"), new GUIContent("Full screen 1920 x 1080"),
        new GUIContent("Full screen 1280 x 720"), new GUIContent("Window 1920 x 1080"), new GUIContent("Window 1280 x 720")
    };

    public override void OnInspectorGUI()
    {
        ProjectSetup s = (ProjectSetup)target;
        if (EditorUtility.IsPersistent(s)) { EditorGUILayout.HelpBox("Drag this into a scene first.", MessageType.Info); return; }

        GUILayout.Space(6f);
        EditorGUILayout.LabelField("You (remembered on this computer)", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        string maker = EditorGUILayout.TextField("Your name", ProjectSetupTool.MakerName);
        if (EditorGUI.EndChangeCheck()) ProjectSetupTool.MakerName = maker;
        EditorGUI.BeginChangeCheck();
        string id = EditorGUILayout.TextField("Your ID (optional)", ProjectSetupTool.MakerId);
        if (EditorGUI.EndChangeCheck()) ProjectSetupTool.MakerId = id;

        GUILayout.Space(8f);
        EditorGUILayout.LabelField("The game", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        string game = EditorGUILayout.TextField("Game name", s.gameName);
        string version = EditorGUILayout.TextField("Version", s.version);
        ProjectSetup.Display display = (ProjectSetup.Display)EditorGUILayout.Popup(new GUIContent("Screen", "Only the picture on the monitor. The headset always uses its own resolution."), (int)s.display, Displays);
        Texture2D icon = (Texture2D)EditorGUILayout.ObjectField("Icon (optional)", s.icon, typeof(Texture2D), false, GUILayout.Height(EditorGUIUtility.singleLineHeight));
        bool mouse = EditorGUILayout.Toggle(new GUIContent("Mouse and keyboard", "On: the game can also be played on a PC without a headset."), s.mouseAndKeyboard);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(s, "Project Setup");
            s.gameName = game; s.version = version; s.display = display; s.icon = icon; s.mouseAndKeyboard = mouse;
            PrefabUtility.RecordPrefabInstancePropertyModifications(s);
        }
        if (!s.mouseAndKeyboard) EditorGUILayout.HelpBox("The game needs a headset. Without one you can only look at a still picture.", MessageType.None);

        GUILayout.Space(8f);
        EditorGUILayout.LabelField("Save the game in", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            string f = ProjectSetupTool.Folder;
            EditorGUILayout.LabelField(new GUIContent(f == "" ? "No folder chosen" : f, f), EditorStyles.textField);
            if (GUILayout.Button("Choose...", GUILayout.Width(80f))) EditorApplication.delayCall += () => { ProjectSetupTool.ChooseFolder(); Repaint(); };
        }

        GUILayout.Space(8f);
        using (new EditorGUI.DisabledScope(Application.isPlaying))
        {
            if (GUILayout.Button("Export Game", new GUIStyle(GUI.skin.button) { fontSize = 14, fontStyle = FontStyle.Bold }, GUILayout.Height(38f))) { GUI.FocusControl(null); EditorApplication.delayCall += () => { if (s != null) ProjectSetupTool.ExportWithQuestions(s); }; }
            if (GUILayout.Button("Only change the settings", GUILayout.Height(24f))) { GUI.FocusControl(null); EditorApplication.delayCall += () => { if (s != null) ProjectSetupTool.SettingsWithQuestions(s); }; }
        }
        EditorGUILayout.HelpBox("Unity is busy while it exports. The first time can take 10 minutes or more, later about a minute.", MessageType.Info);
    }
}
