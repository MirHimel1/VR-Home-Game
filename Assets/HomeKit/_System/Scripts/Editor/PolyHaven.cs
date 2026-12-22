using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Downloads free CC0 models from Poly Haven (https://polyhaven.com) and turns them into HomeKit prefabs.
/// The list of models and their folders is _System/PolyHaven_List.txt.
/// Step 1 downloads next to the project, step 2 brings them into Unity. Both can be run again and skip what is done.
/// </summary>
public static class PolyHaven
{
    private const string ListFile = HomeKitBuilder.Root + "/_System/PolyHaven_List.txt";
    private const string Cache = "PolyHavenDownloads"; // beside Assets, so Unity ignores it
    private const string LogFile = "Logs/polyhaven.txt";
    private const string Res = "1k";
    private const string UserAgent = "HomeKitVR/1.0 (Unity VR home interior builder)";
    public const string Mark = "/PolyHaven/";

    private static readonly object Lock = new object();
    private static bool downloading;

    private static void Log(string s) { lock (Lock) File.AppendAllText(LogFile, DateTime.Now.ToString("HH:mm:ss ") + s + "\n"); }

    public class Options { public float scale = 1f; public bool loose; public int most = 26; }

    /// Extra wishes from the list: id@0.5 changes the size, id#8 keeps at most 8 of a set, id* splits floating pieces too.
    public static Options OptionsFor(string fbx)
    {
        string name = Path.GetFileNameWithoutExtension(fbx);
        foreach (string word in File.ReadAllLines(ListFile).Where(l => !l.StartsWith("#")).SelectMany(l => l.Split(' ')))
        {
            Match m = Entry.Match(word);
            if (!m.Success || FileName(m.Groups[1].Value) != name) continue;
            var o = new Options { loose = m.Groups[4].Success };
            if (m.Groups[2].Success) o.scale = float.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            if (m.Groups[3].Success) o.most = int.Parse(m.Groups[3].Value);
            return o;
        }
        return new Options();
    }

    private static readonly Regex Entry = new Regex(@"^(\w+)(?:@([\d.]+))?(?:#(\d+))?(\*)?$");
    private static string FileName(string id) => id.StartsWith("food_") ? id.Substring(5) : id;

    private static List<(string folder, string id)> ReadList()
    {
        var all = new List<(string, string)>();
        foreach (string line in File.ReadAllLines(ListFile))
        {
            int colon = line.IndexOf(':');
            if (line.StartsWith("#") || colon < 0) continue;
            foreach (string id in line.Substring(colon + 1).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                all.Add((line.Substring(0, colon).Trim(), Entry.Match(id).Groups[1].Value));
        }
        return all;
    }

    // ---------- Step 1: download ----------

    [MenuItem("Tools/HomeKit/Poly Haven/1. Download Models", priority = 40)]
    public static void Download()
    {
        if (downloading) { Debug.Log("[Poly Haven] Already downloading."); return; }
        downloading = true;
        var list = ReadList();
        Debug.Log($"[Poly Haven] Downloading {list.Count} models in the background. Progress: {LogFile}");
        Task.Run(() => DownloadAll(list.Select(x => x.id).ToList()));
    }

    private static async Task DownloadAll(List<string> ids)
    {
        long bytes = 0;
        int done = 0, failed = 0;
        try
        {
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
            using (var gate = new SemaphoreSlim(5))
            {
                http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
                Directory.CreateDirectory(Cache);
                File.WriteAllText(Cache + "/models.json", await http.GetStringAsync("https://api.polyhaven.com/assets?type=models"));

                await Task.WhenAll(ids.Select(async id =>
                {
                    await gate.WaitAsync();
                    try
                    {
                        long got = await DownloadOne(http, id);
                        Interlocked.Add(ref bytes, got);
                        int n = Interlocked.Increment(ref done);
                        if (n % 10 == 0) Log($"downloaded {n}/{ids.Count}, {Interlocked.Read(ref bytes) / 1000000} MB");
                    }
                    catch (Exception e) { Interlocked.Increment(ref failed); Log($"FAILED {id}: {e.Message}"); }
                    finally { gate.Release(); }
                }));
            }
        }
        catch (Exception e) { Log("STOPPED " + e); }
        downloading = false;
        Log($"DOWNLOAD DONE {done} ok, {failed} failed, {bytes / 1000000} MB");
    }

    private static async Task<long> DownloadOne(HttpClient http, string id)
    {
        string dir = $"{Cache}/{id}";
        if (File.Exists(dir + "/done")) return 0;
        Directory.CreateDirectory(dir);
        var files = Json.Parse(await http.GetStringAsync("https://api.polyhaven.com/files/" + id));
        var fbx = files.At("fbx", Res, "fbx");
        var gltf = files.At("gltf", Res, "gltf");
        if (fbx == null || gltf == null) throw new Exception("no " + Res + " fbx");

        long sum = await Fetch(http, fbx, dir + "/model.fbx") + await Fetch(http, gltf, dir + "/model.gltf");
        if (gltf.At("include") is Dictionary<string, object> extra)
            foreach (var pair in extra)
            {
                string name = Path.GetFileName(pair.Key);
                if (name.EndsWith(".bin")) continue; // the shape comes from the fbx
                sum += await Fetch(http, pair.Value, dir + "/" + name);
            }
        File.WriteAllText(dir + "/done", "");
        return sum;
    }

    private static async Task<long> Fetch(HttpClient http, object file, string path)
    {
        string url = (string)file.At("url"), md5 = (string)file.At("md5");
        if (!url.StartsWith("https://dl.polyhaven.org/")) throw new Exception("unexpected address " + url);
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                byte[] data = await http.GetByteArrayAsync(url);
                using (MD5 hash = MD5.Create())
                    if (BitConverter.ToString(hash.ComputeHash(data)).Replace("-", "").ToLowerInvariant() != md5) throw new Exception("damaged file " + url);
                File.WriteAllBytes(path, data);
                return data.Length;
            }
            catch (Exception) when (attempt < 4) { await Task.Delay(1500 * attempt); }
        }
    }

    // ---------- Step 2: import ----------

    [MenuItem("Tools/HomeKit/Poly Haven/2. Import Downloaded Models", priority = 41)]
    public static void ImportAll() => Import(int.MaxValue);

    [MenuItem("Tools/HomeKit/Poly Haven/2b. Import Next 25", priority = 42)]
    public static void ImportSome() => Import(25);

    private static void Import(int most)
    {
        var sizes = Json.Parse(File.ReadAllText(Cache + "/models.json"));
        var todo = ReadList().Where(x => File.Exists($"{Cache}/{x.id}/done") && !AssetDatabase.IsValidFolder(Folder(x.folder, x.id))).Take(most).ToList();
        int ok = 0, bad = 0;
        HomeKitWatcher.Paused = true;
        try
        {
            for (int i = 0; i < todo.Count; i++)
            {
                if (EditorUtility.DisplayCancelableProgressBar("Poly Haven", $"{todo[i].id}  ({i + 1} of {todo.Count})", i / (float)todo.Count)) break;
                try { Log(ImportOne(todo[i].folder, todo[i].id, sizes)); ok++; }
                catch (Exception e) { bad++; Log($"IMPORT FAILED {todo[i].id}: {e}"); Debug.LogError($"[Poly Haven] {todo[i].id}: {e}"); }
                if (i % 20 == 19) EditorUtility.UnloadUnusedAssetsImmediate();
            }
        }
        finally
        {
            HomeKitWatcher.Paused = false;
            EditorUtility.ClearProgressBar();
            AssetDatabase.SaveAssets();
            HomeKitBuilder.WriteCatalog();
        }
        Log($"IMPORT DONE {ok} ok, {bad} failed");
        Debug.Log($"[Poly Haven] Imported {ok} models, {bad} failed.");
    }

    private static string Folder(string folder, string id) => $"{HomeKitBuilder.Drop}/{folder}{Mark}{id}";

    private static string ImportOne(string folder, string id, object sizes)
    {
        string from = $"{Cache}/{id}", to = Folder(folder, id);
        var gltf = Json.Parse(File.ReadAllText(from + "/model.gltf"));
        string name = FileName(id);
        string fbx = $"{to}/{name}.fbx";

        // Copy the shape and only the textures that the materials use.
        Directory.CreateDirectory(to);
        File.Copy(from + "/model.fbx", fbx, true);
        var masks = new HashSet<string>();
        foreach (object m in gltf.List("materials"))
        {
            CopyTexture(from, to, TextureName(gltf, m.At("pbrMetallicRoughness", "baseColorTexture")));
            CopyTexture(from, to, TextureName(gltf, m.At("normalTexture")));
            CopyTexture(from, to, TextureName(gltf, m.At("emissiveTexture")));
            string arm = TextureName(gltf, m.At("pbrMetallicRoughness", "metallicRoughnessTexture"));
            if (arm != null && masks.Add(arm) && File.Exists($"{from}/{arm}")) MakeMask($"{from}/{arm}", $"{to}/{MaskName(arm)}", arm.Contains("_arm"), IsMetal(m));
        }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        // Give each material of the shape a finished URP material.
        var importer = (ModelImporter)AssetImporter.GetAtPath(fbx);
        var wanted = gltf.List("materials").ToDictionarySafe(m => m.At("name") as string ?? "");
        foreach (Material inside in AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Material>().ToList())
        {
            object data = wanted.TryGetValue(inside.name, out object exact) ? exact
                : wanted.FirstOrDefault(w => Plain(w.Key) == Plain(inside.name)).Value ?? wanted.Values.FirstOrDefault();
            if (data == null) continue;
            string matPath = $"{to}/{Safe(inside.name)}.mat";
            AssetDatabase.CreateAsset(MakeMaterial(gltf, data, to), matPath);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), inside.name), AssetDatabase.LoadAssetAtPath<Material>(matPath));
        }
        importer.SaveAndReimport();

        if (sizes.At(id, "dimensions") is List<object> mm && mm.Count > 0)
            HomeKitBuilder.RealLongest[fbx] = (float)(mm.Max(v => Convert.ToDouble(v, CultureInfo.InvariantCulture)) / 1000.0) * OptionsFor(fbx).scale;
        List<string> made = HomeKitBuilder.BuildModel(fbx);
        return $"{id}: {string.Join(", ", made.Select(Path.GetFileNameWithoutExtension))}";
    }

    private static bool IsMetal(object m) => !(m.At("pbrMetallicRoughness", "metallicFactor") is object f) || F(f) > 0f;

    private static string Plain(string s) => new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
    private static string Safe(string s) => string.Join("_", s.Split(Path.GetInvalidFileNameChars())).Replace('/', '_');
    private static string MaskName(string arm) => Path.GetFileNameWithoutExtension(arm) + "_mask.png";

    private static string TextureName(object gltf, object slot)
    {
        if (slot?.At("index") == null) return null;
        object texture = gltf.List("textures")[Convert.ToInt32(slot.At("index"))];
        if (texture.At("source") == null) return null;
        string uri = gltf.List("images")[Convert.ToInt32(texture.At("source"))].At("uri") as string;
        return uri == null ? null : Path.GetFileName(Uri.UnescapeDataString(uri));
    }

    private static void CopyTexture(string from, string to, string name)
    {
        if (name != null && File.Exists($"{from}/{name}")) File.Copy($"{from}/{name}", $"{to}/{name}", true);
    }

    /// Poly Haven packs shade, roughness and metal. URP wants metal in red, shade in green and smoothness in alpha.
    private static void MakeMask(string from, string to, bool hasShade, bool hasMetal)
    {
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
        tex.LoadImage(File.ReadAllBytes(from));
        Color32[] p = tex.GetPixels32();
        for (int i = 0; i < p.Length; i++) p[i] = new Color32(hasMetal ? p[i].b : (byte)0, hasShade ? p[i].r : (byte)255, 0, (byte)(255 - p[i].g));
        var mask = new Texture2D(tex.width, tex.height, TextureFormat.RGBA32, false, true);
        mask.SetPixels32(p);
        File.WriteAllBytes(to, mask.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        UnityEngine.Object.DestroyImmediate(mask);
    }

    private static Material MakeMaterial(object gltf, object m, string folder)
    {
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        Texture2D Tex(string n) => n == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/{n}");
        object pbr = m.At("pbrMetallicRoughness");

        Color color = Color.white;
        if (pbr.At("baseColorFactor") is List<object> c)
            color = new Color(F(c[0]), F(c[1]), F(c[2]), 1f).gamma * new Color(1, 1, 1, 0) + new Color(0, 0, 0, F(c[3]));
        mat.SetTexture("_BaseMap", Tex(TextureName(gltf, pbr.At("baseColorTexture"))));

        Texture2D normal = Tex(TextureName(gltf, m.At("normalTexture")));
        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", m.At("normalTexture", "scale") == null ? 1f : F(m.At("normalTexture", "scale")));
            mat.EnableKeyword("_NORMALMAP");
        }

        string arm = TextureName(gltf, pbr.At("metallicRoughnessTexture"));
        Texture2D mask = arm == null ? null : Tex(MaskName(arm));
        if (mask != null)
        {
            mat.SetTexture("_MetallicGlossMap", mask);
            mat.SetTexture("_OcclusionMap", mask);
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
            mat.EnableKeyword("_OCCLUSIONMAP");
            mat.SetFloat("_Smoothness", 1f);
        }
        else
        {
            mat.SetFloat("_Metallic", pbr.At("metallicFactor") == null ? 1f : F(pbr.At("metallicFactor")));
            mat.SetFloat("_Smoothness", pbr.At("roughnessFactor") == null ? 0f : 1f - F(pbr.At("roughnessFactor")));
        }

        if (m.At("doubleSided") is bool both && both) { mat.SetFloat("_Cull", 0f); mat.doubleSidedGI = true; }

        string alpha = m.At("alphaMode") as string, called = (m.At("name") as string ?? "").ToLowerInvariant();
        bool textured = pbr.At("baseColorTexture") != null;
        bool named = Regex.IsMatch(called, "glass|lens|window|bulb|crystal");
        float glass = m.At("extensions", "KHR_materials_transmission", "transmissionFactor") is object g ? F(g) : 0f;
        if (textured && !named) glass = 0f; // some files mark a whole lantern as see-through
        if (alpha == "BLEND" && textured && named)
        {
            // Clear glass. Its texture is only a black patch, because the transparency is not in the 1k files.
            mat.SetTexture("_BaseMap", null);
            mat.SetTexture("_MetallicGlossMap", null);
            mat.SetTexture("_OcclusionMap", null);
            mat.DisableKeyword("_METALLICSPECGLOSSMAP");
            mat.DisableKeyword("_OCCLUSIONMAP");
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", 0.95f);
            color = new Color(1f, 1f, 1f, 0.1f);
        }
        if (alpha == "MASK")
        {
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", m.At("alphaCutoff") == null ? 0.5f : F(m.At("alphaCutoff")));
            mat.EnableKeyword("_ALPHATEST_ON");
            mat.renderQueue = 2450;
        }
        else if (alpha == "BLEND" || glass > 0.3f)
        {
            if (glass > 0.3f) color.a = Mathf.Min(color.a, 0.25f);
            mat.SetFloat("_Surface", 1f); mat.SetFloat("_SrcBlend", 5f); mat.SetFloat("_DstBlend", 10f); mat.SetFloat("_ZWrite", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3000;
        }
        mat.SetColor("_BaseColor", color);

        if (m.At("emissiveFactor") is List<object> e && e.Any(v => F(v) > 0f))
        {
            mat.SetColor("_EmissionColor", new Color(F(e[0]), F(e[1]), F(e[2])));
            mat.SetTexture("_EmissionMap", Tex(TextureName(gltf, m.At("emissiveTexture"))));
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        return mat;
    }

    private static float F(object v) => Convert.ToSingle(v, CultureInfo.InvariantCulture);

    private static Dictionary<string, object> ToDictionarySafe(this List<object> list, Func<object, string> key)
    {
        var d = new Dictionary<string, object>();
        foreach (object o in list) d[key(o)] = o;
        return d;
    }
}

/// Import settings for Poly Haven files.
public class PolyHavenImport : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        if (!assetPath.Contains(PolyHaven.Mark)) return;
        var t = (TextureImporter)assetImporter;
        t.maxTextureSize = 1024;
        if (assetPath.Contains("_nor_")) t.textureType = TextureImporterType.NormalMap;
        else if (assetPath.EndsWith("_mask.png")) t.sRGBTexture = false;
    }

    private void OnPreprocessModel()
    {
        if (!assetPath.Contains(PolyHaven.Mark)) return;
        var m = (ModelImporter)assetImporter;
        m.importAnimation = false;
        m.animationType = ModelImporterAnimationType.None;
        m.importCameras = false;
        m.importLights = false;
        m.importBlendShapes = false;
    }
}

/// Small JSON reader: objects become Dictionary, arrays become List, numbers become double.
internal static class Json
{
    public static object Parse(string s) { int i = 0; return Value(s, ref i); }

    public static object At(this object o, params string[] path)
    {
        foreach (string key in path)
        {
            if (!(o is Dictionary<string, object> d) || !d.TryGetValue(key, out o)) return null;
        }
        return o;
    }

    public static List<object> List(this object o, string key) => o.At(key) as List<object> ?? new List<object>();

    private static void Space(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

    private static object Value(string s, ref int i)
    {
        Space(s, ref i);
        switch (s[i])
        {
            case '{':
            {
                var d = new Dictionary<string, object>();
                i++;
                for (Space(s, ref i); s[i] != '}'; Space(s, ref i))
                {
                    if (s[i] == ',') { i++; continue; }
                    string key = Text(s, ref i);
                    Space(s, ref i);
                    i++; // the colon
                    d[key] = Value(s, ref i);
                }
                i++;
                return d;
            }
            case '[':
            {
                var l = new List<object>();
                i++;
                for (Space(s, ref i); s[i] != ']'; Space(s, ref i))
                {
                    if (s[i] == ',') { i++; continue; }
                    l.Add(Value(s, ref i));
                }
                i++;
                return l;
            }
            case '"': return Text(s, ref i);
            case 't': i += 4; return true;
            case 'f': i += 5; return false;
            case 'n': i += 4; return null;
        }
        int start = i;
        while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
        if (i == start) throw new FormatException("Bad JSON at " + i);
        return double.Parse(s.Substring(start, i - start), CultureInfo.InvariantCulture);
    }

    private static string Text(string s, ref int i)
    {
        var b = new StringBuilder();
        i++; // opening quote
        while (s[i] != '"')
        {
            char c = s[i++];
            if (c != '\\') { b.Append(c); continue; }
            c = s[i++];
            if (c == 'u') { b.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber)); i += 4; }
            else b.Append(c == 'n' ? '\n' : c == 't' ? '\t' : c == 'r' ? '\r' : c == 'b' ? '\b' : c == 'f' ? '\f' : c);
        }
        i++;
        return b.ToString();
    }
}
