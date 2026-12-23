using System.Collections.Generic; using System.IO; using System.Linq; using UnityEditor; using UnityEditor.SceneManagement; using UnityEngine; using UnityEngine.SceneManagement; using Kind = WorldGenerator.Kind;
public static class WGTest
{
    static StreamWriter log; static void L(string s) { log.WriteLine(s); log.Flush(); }
    static WorldGenerator Fresh() { foreach (var o in Object.FindObjectsOfType<WorldGenerator>()) if (o.name == "wgtest") Object.DestroyImmediate(o.gameObject); return new GameObject("wgtest").AddComponent<WorldGenerator>(); }
    static WorldGenerator.Room Add(WorldGenerator g, Kind k, float w = 0, float d = 0, int baths = 0, int terr = 0) { var r = WorldGeneratorWindow.NewRoom(g, k); if (w > 0) { r.width = w; r.depth = d; } for (int i = 0; i < baths; i++) r.extras.Add(new WorldGenerator.Extra()); for (int i = 0; i < terr; i++) r.extras.Add(new WorldGenerator.Extra { terrace = true, width = 5, depth = 3.4f }); g.rooms.Add(r); return r; }
    static string Bad(WorldGenerator g, WorldGenerator.Plan p)
    {
        var s = p.spaces; for (int i = 0; i < s.Count; i++) for (int k = 0; k < i; k++) if (s[i].x0 < s[k].x1 && s[k].x0 < s[i].x1 && s[i].z0 < s[k].z1 && s[k].z0 < s[i].z1) return "overlap " + s[i].name + s[k].name;
        foreach (var r in g.rooms.Select((r, i) => (r, i))) { var q = s.Where(x => x.room == r.i && x.extra < 0).ToList(); if (q.Count != 1) return "count"; if (s.Count(x => x.room == r.i && x.extra >= 0) != r.r.extras.Count) return "extras"; int w = WorldLayout.Tenths(r.r.width), d = WorldLayout.Tenths(r.r.depth); if (!(q[0].W == w && q[0].D == d || q[0].W == d && q[0].D == w)) return "size"; }
        foreach (var d in p.doors) if (!p.walls.Any(w => w.upright == d.upright && w.line == d.line && w.from <= d.at - 7 && w.to >= d.at + 7 && (w.a == d.inside && w.b == d.other || w.b == d.inside && w.a == d.other))) return "door not in wall " + s[d.inside].name + "/" + (d.other < 0 ? "out" : s[d.other].name);
        var seen = new HashSet<int> { p.doors.First(d => d.other < 0).inside }; bool more = true; while (more) { more = false; foreach (var d in p.doors) if (d.other >= 0 && seen.Contains(d.inside) != seen.Contains(d.other)) { seen.Add(d.inside); seen.Add(d.other); more = true; } for (int i = 0; i < s.Count; i++) if (s[i].open && seen.Contains(i) != seen.Contains(s[i].parent)) { seen.Add(i); seen.Add(s[i].parent); more = true; } } if (seen.Count != s.Count) return "unreachable";
        for (int i = 0; i < s.Count; i++) if (s[i].open) { var a = s[i]; var b = s[s[i].parent]; int ox = Mathf.Min(a.x1, b.x1) - Mathf.Max(a.x0, b.x0), oz = Mathf.Min(a.z1, b.z1) - Mathf.Max(a.z0, b.z0); if (Mathf.Max(ox, oz) < 14 || Mathf.Min(ox, oz) != 0) return "hall gap"; }
        foreach (var w in p.windows) foreach (var d in p.doors) if (d.upright == w.upright && d.line == w.line && Mathf.Abs(d.at - w.at) < 11) return "window on door";
        return null;
    }
    [MenuItem("Tools/HomeKit/WG 1 Layouts")] static void Layouts()
    {
        log = new StreamWriter("Logs/wg_layouts.txt"); var g = Fresh(); var rnd = new System.Random(5);
        try
        {
            int fail = 0, bad = 0, diff = 0; var sw = System.Diagnostics.Stopwatch.StartNew(); double worst = 0; int N = 500;
            for (int t = 0; t < N; t++)
            {
                g.rooms.Clear(); int n = 1 + rnd.Next(t % 10 == 0 ? 16 : 8); for (int i = 0; i < n; i++) { var k = (Kind)rnd.Next(9); var r = Add(g, k); if (rnd.Next(2) == 0) { r.width = Mathf.Round(18 + rnd.Next(t % 25 == 0 ? 500 : 60)) / 10f; r.depth = Mathf.Round(18 + rnd.Next(t % 25 == 0 ? 300 : 60)) / 10f; } if (k != Kind.Washroom && k != Kind.Storage) { if (rnd.Next(3) == 0) for (int b = rnd.Next(1, 4); b > 0; b--) r.extras.Add(new WorldGenerator.Extra()); if (rnd.Next(5) == 0) r.extras.Add(new WorldGenerator.Extra { terrace = true, width = 5, depth = 3.4f }); } }
                g.houseNumber = rnd.Next(1, 999999); double t0 = sw.Elapsed.TotalMilliseconds; var p = WorldLayout.Make(g, null); double ms = sw.Elapsed.TotalMilliseconds - t0; if (ms > worst) { worst = ms; L($"slowest {ms:F0} ms rooms {n}"); }
                string desc = string.Join(", ", g.rooms.Select(r => $"{r.kind} {r.width}x{r.depth}+{r.extras.Count(e => !e.terrace)}b{r.extras.Count(e => e.terrace)}t")); if (p == null) { fail++; if (fail < 15) L("FAIL " + desc); continue; }
                string e2 = Bad(g, p); if (e2 != null) { bad++; if (bad < 15) L("BAD " + e2 + " :: " + g.houseNumber + " " + desc); }
                if (t % 4 == 0 && g.rooms.Count > 1) { g.plan = p; int li = rnd.Next(g.rooms.Count); g.rooms[li].locked = true; g.houseNumber++; var q = WorldLayout.Make(g, p); if (q == null) L("LOCK FAIL " + desc); else { var a = p.spaces.First(x => x.room == li && x.extra < 0); var b = q.spaces.First(x => x.room == li && x.extra < 0); if (a.x0 != b.x0 || a.z0 != b.z0 || a.x1 != b.x1) L("LOCK MOVED " + desc); if (Bad(g, q) != null) L("LOCK BAD " + Bad(g, q)); if (JsonUtility.ToJson(p) != JsonUtility.ToJson(q)) diff++; } }
            }
            L($"done {N} fail {fail} bad {bad} lockdiff {diff} avg {sw.Elapsed.TotalMilliseconds / N:F0} ms");
            var list = new List<string>(); foreach (var set in Sets()) { set.make(g); var kinds = new HashSet<string>(); for (int k = 0; k < 40; k++) { g.houseNumber = 100 + k; var p = WorldLayout.Make(g, null); if (p == null) continue; kinds.Add(JsonUtility.ToJson(p)); if (k < 4) list.Add(JsonUtility.ToJson(p)); } L($"{set.name}: {kinds.Count} different of 40"); }
            File.WriteAllText("Logs/wg_plans.json", "[" + string.Join(",\n", list) + "]");
        }
        catch (System.Exception e) { L("ERR " + e); }
        finally { Object.DestroyImmediate(g.gameObject); log.Close(); }
    }
    public static (string name, System.Action<WorldGenerator> make)[] Sets() => new (string, System.Action<WorldGenerator>)[] {
        ("single", g => { g.rooms.Clear(); Add(g, Kind.Bedroom, 0, 0, 1); }),
        ("flat", g => { g.rooms.Clear(); Add(g, Kind.Bedroom, 0, 0, 1); Add(g, Kind.LivingRoom); Add(g, Kind.Kitchen); }),
        ("family", g => { g.rooms.Clear(); Add(g, Kind.Bedroom, 0, 0, 1, 1); Add(g, Kind.Bedroom); Add(g, Kind.KidsRoom); Add(g, Kind.LivingRoom, 0, 0, 0, 1); Add(g, Kind.DiningRoom); Add(g, Kind.Kitchen); Add(g, Kind.Washroom); }),
        ("villa", g => { g.rooms.Clear(); Add(g, Kind.Bedroom, 6, 5, 3); Add(g, Kind.Bedroom, 0, 0, 1); Add(g, Kind.KidsRoom, 0, 0, 1); Add(g, Kind.LivingRoom, 8, 6, 0, 1); Add(g, Kind.DiningRoom); Add(g, Kind.Kitchen, 5, 4); Add(g, Kind.Office); Add(g, Kind.AsianRoom); Add(g, Kind.Storage); Add(g, Kind.Washroom); }),
 ("huge", g => { g.rooms.Clear(); Add(g, Kind.LivingRoom, 20, 60); Add(g, Kind.Bedroom, 12, 10, 2, 1); Add(g, Kind.Kitchen, 9, 8); }),
 ("tiny", g => { g.rooms.Clear(); Add(g, Kind.Bedroom, 2, 2, 1); Add(g, Kind.LivingRoom, 2.6f, 2.4f); Add(g, Kind.Kitchen, 2, 2.4f); g.rooms[0].extras[0].width = 1.6f; g.rooms[0].extras[0].depth = 1.6f; }) };
}
