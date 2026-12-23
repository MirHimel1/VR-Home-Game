using UnityEngine;

/// <summary>
/// The Project Setup. Select it in the scene, fill in the few boxes and press "Export Game".
/// It only remembers the answers; all the work happens in the editor and it is not part of the finished game.
/// The maker's name, ID and export folder are kept on each computer, so nobody exports under someone else's name.
/// </summary>
[DisallowMultipleComponent]
public class ProjectSetup : MonoBehaviour
{
    public enum Display { FullScreen, FullScreen4K, FullScreen1440p, FullScreen1080p, FullScreen720p, Window1080p, Window720p }

    [HideInInspector] public string gameName = "";
    [HideInInspector] public string version = "1.0";
    [HideInInspector] public Texture2D icon;
    [HideInInspector] public Display display = Display.FullScreen;
    [HideInInspector] public bool mouseAndKeyboard;
}
