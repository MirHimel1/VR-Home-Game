using System.IO; using System.Linq; using System.Collections; using UnityEngine; using UnityEngine.SceneManagement;
public class HKProbe : MonoBehaviour
{
    static string errs = ""; void Awake() { Application.logMessageReceived += (m, s, t) => { if (t == LogType.Error || t == LogType.Exception) errs += t + " " + m + " | " + s.Split('\n')[0] + "\n"; }; }
    IEnumerator Start()
    {
        yield return new WaitForSeconds(6); string d = Path.GetDirectoryName(Application.dataPath);
        ScreenCapture.CaptureScreenshot(Path.Combine(d, "probe.png")); yield return new WaitForSeconds(2);
        var all = Resources.FindObjectsOfTypeAll<MonoBehaviour>().Where(b => b.gameObject.scene.IsValid());
        File.WriteAllText(Path.Combine(d, "probe.txt"), $"company {Application.companyName}\nproduct {Application.productName}\nversion {Application.version}\nid {Application.identifier}\nbuildGUID {Application.buildGUID}\ncloud '{Application.cloudProjectId}'\nscenes {SceneManager.sceneCountInBuildSettings}\nscreen {Screen.width}x{Screen.height} {Screen.fullScreenMode}\ndata {Application.persistentDataPath}\nroots {string.Join(", ", SceneManager.GetActiveScene().GetRootGameObjects().Select(o => o.name))}\ntypes {string.Join(", ", all.Where(b => b).Select(b => b.GetType().Name).Distinct().OrderBy(x => x))}\nmodes {string.Join(",", all.OfType<SimulatorStarter>().Select(b => b.useSimulator + " " + b.simulatorPrefab))}\nmaps {LightmapSettings.lightmaps.Length} probes {(LightmapSettings.lightProbes ? LightmapSettings.lightProbes.count : 0)} mirrors {FindObjectsOfType<ReflectionProbe>().Length}\nfps {1 / Time.smoothDeltaTime:F0}\nerrors:\n{errs}");
        Application.Quit();
    }
}
