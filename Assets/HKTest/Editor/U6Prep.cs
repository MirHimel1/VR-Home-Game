using System; using System.IO; using System.Linq; using UnityEditor; using UnityEngine; using UnityEngine.SceneManagement;
public static class U6Prep
{
    const string Backup = "../Ar_Vr_Done_Backup_2022";
    [MenuItem("Tools/HomeKit/U6 1 Backup")] static void Copy()
    {
        var o = new StreamWriter("Logs/u6_backup.txt");
        try
        {
            o.WriteLine("editor 6 found " + File.Exists(@"D:\Unity\6000.4.7f1\Editor\Unity.exe")); long free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath("."))).AvailableFreeSpace; o.WriteLine($"free {free / 1073741824f:F1} GB, backup exists {Directory.Exists(Backup)}");
            if (free < 12L * 1073741824) { o.WriteLine("NOT ENOUGH SPACE"); return; } if (Directory.Exists(Backup)) { o.WriteLine("STOP: exists"); return; }
            int n = 0; long bytes = 0; var all = new[] { "Assets", "Packages", "ProjectSettings" }.SelectMany(d => Directory.GetFiles(d, "*", SearchOption.AllDirectories)).Concat(Directory.GetFiles(".").Where(f => f.EndsWith("README.md") || Path.GetFileName(f).StartsWith(".git"))).Where(f => !f.Replace('\\', '/').Contains("Assets/HKTest")).ToList();
            foreach (var f in all) { string to = Path.Combine(Backup, f); Directory.CreateDirectory(Path.GetDirectoryName(to)); File.Copy(f, to); n++; bytes += new FileInfo(f).Length; if (n % 200 == 0) EditorUtility.DisplayProgressBar("Safety copy", f, n / (float)all.Count); }
            int bad = all.Count(f => !File.Exists(Path.Combine(Backup, f)) || new FileInfo(Path.Combine(Backup, f)).Length != new FileInfo(f).Length); o.WriteLine($"copied {n} files {bytes / 1048576} MB, wrong {bad}"); o.WriteLine("scene dirty " + SceneManager.GetActiveScene().isDirty + " " + SceneManager.GetActiveScene().path);
        }
        catch (Exception e) { o.WriteLine("ERR " + e); }
        finally { EditorUtility.ClearProgressBar(); o.WriteLine("end"); o.Close(); }
    }
    [MenuItem("Tools/HomeKit/U6 2 Go")] static void Go()
    {
        if (!File.Exists("Logs/u6_backup.txt") || !File.ReadAllText("Logs/u6_backup.txt").Contains("wrong 0") || SceneManager.GetActiveScene().isDirty) { File.WriteAllText("Logs/u6_go.txt", "refused"); return; }
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.GetFullPath("Logs/u6_convert.bat")) { UseShellExecute = true, WorkingDirectory = Path.GetFullPath("Logs") }); File.WriteAllText("Logs/u6_go.txt", "started"); EditorApplication.Exit(0);
    }
}
