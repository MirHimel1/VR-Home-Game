using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Kind = WorldGenerator.Kind;
using Random = System.Random;
using Object = UnityEngine.Object;

/// <summary>
/// Turns the drawing of a World Generator into a real house made of the ready prefabs.
/// Everything it places is a normal prefab, so it can be moved, turned, deleted or replaced.
/// </summary>
public static class WorldBuilder
{
    public const float High = 3f;            // height of the walls
    private const float WallHalf = 0.072f;   // from the middle of a wall to its surface

    private static readonly Dictionary<string, string> paths = new Dictionary<string, string>();
    private static readonly Dictionary<string, Info> infos = new Dictionary<string, Info>();
    public static readonly List<string> Notes = new List<string>(); // things that did not fit, shown in the window

    // ---------- What we know about a prefab ----------

    public class Info
    {
        public string name;
        public GameObject prefab;
        public Bounds box;      // measured from its pivot, not turned
        public bool movable;
        private Surfaces surfaces;
        public Surfaces Surfaces => surfaces ?? (surfaces = new Surfaces(this));
    }

    public static Info Get(string name)
    {
        if (infos.TryGetValue(name, out Info i) && i.prefab != null) return i;
        if (paths.Count == 0 || !paths.ContainsKey(name)) FindPrefabs();
        if (!paths.TryGetValue(name, out string path)) return null;
        i = new Info { name = name, prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path), movable = path.Contains("/Movable/") };
        if (i.prefab == null) return null;
        GameObject probe = Object.Instantiate(i.prefab, Vector3.zero, Quaternion.identity);
        probe.hideFlags = HideFlags.HideAndDontSave;
        i.box = HomeKitBuilder.BoundsOf(probe);
        Object.DestroyImmediate(probe);
        return infos[name] = i;
    }

    private static void FindPrefabs()
    {
        paths.Clear();
        foreach (string p in AssetDatabase.FindAssets("t:Prefab", new[] { HomeKitBuilder.Ready }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p))
        {
            string n = Path.GetFileNameWithoutExtension(p), room = p.Split('/')[2];
            if (!paths.ContainsKey(n)) paths[n] = p;
            paths[room + "/" + n] = p;
        }
    }

    public static void Forget() { paths.Clear(); infos.Clear(); }

    // ---------- Small geometry ----------

    public struct Box
    {
        public float x0, z0, x1, z1;
        public Box(float a, float b, float c, float d) { x0 = a; z0 = b; x1 = c; z1 = d; }
        public bool Hits(Box o, float gap = 0f) => x0 < o.x1 + gap && o.x0 < x1 + gap && z0 < o.z1 + gap && o.z0 < z1 + gap;
        public bool Inside(Box o) => x0 >= o.x0 - 0.004f && z0 >= o.z0 - 0.004f && x1 <= o.x1 + 0.004f && z1 <= o.z1 + 0.004f;
        public Box Grow(float g) => new Box(x0 - g, z0 - g, x1 + g, z1 + g);
        public float X => (x0 + x1) / 2f;
        public float Z => (z0 + z1) / 2f;
    }

    private static Bounds Turned(Bounds b, float yaw)
    {
        Quaternion q = Quaternion.Euler(0f, yaw, 0f);
        float s = Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad)), c = Mathf.Abs(Mathf.Cos(yaw * Mathf.Deg2Rad));
        return new Bounds(q * b.center, new Vector3(b.size.x * c + b.size.z * s, b.size.y, b.size.x * s + b.size.z * c));
    }

    private static Box Footprint(Info i, Vector3 at, float yaw)
    {
        Bounds b = Turned(i.box, yaw);
        return new Box(at.x + b.min.x, at.z + b.min.z, at.x + b.max.x, at.z + b.max.z);
    }

    // ---------- A piece that has been placed ----------

    public class Piece
    {
        public Info info;
        public GameObject go;
        public Vector3 at;
        public float yaw;
        public Box box;
        public Surfaces.Copy top;
        public Vector3 To(float right, float ahead, float up = 0f) => at + Quaternion.Euler(0f, yaw, 0f) * new Vector3(right, up, ahead);
    }

    private class Part { public string name; public float x, z, yaw; public Part(string n, float a, float b, float y) { name = n; x = a; z = b; yaw = y; } }

    // ---------- Surfaces: where can small things stand ----------

    /// Looks down on a piece of furniture with a fine grid and remembers every flat level and the room above it.
    public class Surfaces
    {
        public const float C = 0.025f;
        public class Level { public float y; public float[,] room; }
        public readonly List<Level> levels = new List<Level>();
        public readonly int nx, nz;
        public readonly Vector3 corner;
        public readonly bool shelf;

        public class Copy { public Surfaces of; public List<Level> levels; }
        public Copy Fresh() => new Copy { of = this, levels = levels.Select(l => new Level { y = l.y, room = (float[,])l.room.Clone() }).ToList() };

        public Surfaces(Info i)
        {
            Bounds b = i.box;
            nx = Mathf.Max(1, Mathf.FloorToInt(b.size.x / C));
            nz = Mathf.Max(1, Mathf.FloorToInt(b.size.z / C));
            corner = new Vector3(b.center.x - nx * C / 2f, 0f, b.center.z - nz * C / 2f);
            Vector3 far = new Vector3(0f, -300f, 0f);
            GameObject probe = Object.Instantiate(i.prefab, far, Quaternion.identity);
            probe.hideFlags = HideFlags.HideAndDontSave;
            Physics.SyncTransforms();
            Collider[] own = probe.GetComponentsInChildren<Collider>().Where(c => !c.isTrigger && c.enabled).ToArray();
            Bounds[] boxes = own.Select(c => c.bounds).ToArray();
            List<float>[,] tops = new List<float>[nx, nz], unders = new List<float>[nx, nz];
            Dictionary<int, int> count = new Dictionary<int, int>();
            for (int x = 0; x < nx; x++) for (int z = 0; z < nz; z++)
            {
                List<float> t = tops[x, z] = new List<float>(), u = unders[x, z] = new List<float>();
                Vector3 p = far + corner + new Vector3((x + 0.5f) * C, 0f, (z + 0.5f) * C);
                for (int k = 0; k < own.Length; k++)
                {
                    Bounds q = boxes[k];
                    if (p.x < q.min.x || p.x > q.max.x || p.z < q.min.z || p.z > q.max.z) continue;
                    if (!own[k].Raycast(new Ray(new Vector3(p.x, far.y + 5f, p.z), Vector3.down), out RaycastHit h, 7f)) continue;
                    float y = h.point.y - far.y;
                    u.Add(own[k].Raycast(new Ray(new Vector3(p.x, far.y - 1f, p.z), Vector3.up), out h, 7f) ? h.point.y - far.y : y);
                    t.Add(y);
                    if (y > 0.06f && y < 2.1f) { int key = Mathf.RoundToInt(y / 0.02f); count[key] = count.TryGetValue(key, out int n) ? n + 1 : 1; }
                }
            }
            Object.DestroyImmediate(probe);

            foreach (int key in count.Where(k => k.Value * C * C > 0.008f).OrderByDescending(k => k.Key).Select(k => k.Key))
            {
                float y = key * 0.02f, best = 0f;
                if (levels.Any(l => Mathf.Abs(l.y - y) < 0.045f)) continue;
                Level level = new Level { room = new float[nx, nz] };
                int cells = 0;
                for (int x = 0; x < nx; x++) for (int z = 0; z < nz; z++)
                {
                    float top = -1f;
                    foreach (float t in tops[x, z]) if (Mathf.Abs(t - y) < 0.016f && t > top) top = t;
                    if (top < 0f)
                    {
                        // Nothing to stand on here. If a post or a side stands in the way, nothing may reach into it.
                        for (int m = 0; m < tops[x, z].Count; m++) if (tops[x, z][m] > y + 0.03f && unders[x, z][m] < y + 0.2f) level.room[x, z] = -2f;
                        continue;
                    }
                    float over = High - 0.3f - top;
                    bool covered = false;
                    for (int m = 0; m < tops[x, z].Count; m++)
                        if (tops[x, z][m] > top + 0.004f) { if (unders[x, z][m] < top + 0.004f) covered = true; else over = Mathf.Min(over, unders[x, z][m] - top); }
                    if (covered) continue;
                    level.room[x, z] = Mathf.Max(0.001f, over);
                    best = Mathf.Max(best, top);
                    cells++;
                }
                level.y = best;
                if (cells * C * C > 0.008f) levels.Add(level);
            }
            shelf = b.size.y > 1.05f && levels.Count > 2;
            if (shelf)
            {
                float hi = levels.Max(l => l.y);
                levels = levels.OrderBy(l => l.y > hi - 0.02f ? 9f : Mathf.Abs(l.y - 1.15f)).ToList();
            }
        }
    }

    // ---------- One room while it is being furnished ----------

    private class Room
    {
        public WorldGenerator g;
        public WorldGenerator.Space s;
        public Random rnd;
        public Transform parent;
        public Box inner;
        public readonly List<Box> solid = new List<Box>(), doors = new List<Box>(), flat = new List<Box>();
        public readonly List<Vector2> doorPoints = new List<Vector2>();
        public readonly List<(int side, float at, float half, float bottom)> windows = new List<(int, float, float, float)>();
        public readonly List<(int side, float at)> doorSides = new List<(int, float)>();
        public readonly List<(int side, float from, float to, float top)> wallUsed = new List<(int, float, float, float)>();
        public Vector3? tableMiddle;
        public readonly Dictionary<string, int> used = new Dictionary<string, int>();
        public float W => inner.x1 - inner.x0;
        public float D => inner.z1 - inner.z0;
        public float Area => W * D;

        public float Rnd() => (float)rnd.NextDouble();

        private bool loose;
        /// For things a room cannot do without: if nothing of the style fits, any other style will do.
        public Piece Must(string[] pool, float front = 0.5f, Where where = Where.Any)
        {
            Piece p = Wall(pool, front, where);
            if (p != null) return p;
            loose = true;
            p = Wall(pool, front, where);
            loose = false;
            return p;
        }

        /// Modern extras: always in the modern styles, now and then in a mixed house, never in an old one.
        public bool Newer => g.style != WorldGenerator.Style.Old && (g.style != WorldGenerator.Style.Mixed || rnd.Next(2) == 0);

        /// The pool in a random order; pieces that suit the style and were not used yet come first.
        public IEnumerable<string> Mix(string[] pool)
        {
            return (loose ? pool.Distinct() : WorldItems.Suiting(pool.Distinct(), g.style)).OrderBy(n =>
            {
                int far = WorldItems.Distance(n, g.style);
                return Rnd() + (used.TryGetValue(n, out int c) ? c * 2f : 0f) + (far == 0 ? 0f : far == 1 ? 1.5f : 50f);
            }).ToList();
        }

        public Piece Put(string name, Vector3 at, float yaw, bool blocks = true)
        {
            Info i = Get(name);
            if (i == null) return null;
            GameObject go = Make(i, at, yaw, parent);
            Piece p = new Piece { info = i, go = go, at = at, yaw = yaw, box = Footprint(i, at, yaw) };
            if (blocks) solid.Add(p.box);
            used[name] = used.TryGetValue(name, out int c) ? c + 1 : 1;
            return p;
        }

        public void Clear()
        {
            for (int i = parent.childCount - 1; i >= 0; i--) Object.DestroyImmediate(parent.GetChild(i).gameObject);
            solid.Clear(); flat.Clear(); keepFree.Clear(); wallUsed.Clear(); used.Clear();
            tableMiddle = null;
        }

        public bool Fits(Box b, float gap = 0.03f) => b.Inside(inner) && !solid.Any(o => o.Hits(b, gap)) && !doors.Any(o => o.Hits(b));

        /// Can the player still walk between all the doors with these extra boxes in the room?
        public bool Walkable(IEnumerable<Box> extra)
        {
            float cell = Mathf.Clamp(Mathf.Sqrt(Area / 5000f), 0.1f, 0.4f);
            int nx = Mathf.Max(1, Mathf.CeilToInt(W / cell)), nz = Mathf.Max(1, Mathf.CeilToInt(D / cell));
            bool[,] shut = new bool[nx, nz];
            foreach (Box o in solid.Concat(extra))
            {
                Box b = o.Grow(0.21f);
                int a0 = Mathf.Max(0, Mathf.CeilToInt((b.x0 - inner.x0) / cell - 0.5f)), a1 = Mathf.Min(nx - 1, Mathf.FloorToInt((b.x1 - inner.x0) / cell - 0.5f));
                int c0 = Mathf.Max(0, Mathf.CeilToInt((b.z0 - inner.z0) / cell - 0.5f)), c1 = Mathf.Min(nz - 1, Mathf.FloorToInt((b.z1 - inner.z0) / cell - 0.5f));
                for (int x = a0; x <= a1; x++) for (int z = c0; z <= c1; z++) shut[x, z] = true;
            }
            int margin = Mathf.CeilToInt(0.2f / cell - 0.5f);
            for (int x = 0; x < nx; x++) for (int z = 0; z < nz; z++) if (x < margin || z < margin || x >= nx - margin || z >= nz - margin) shut[x, z] = true;
            if (doorPoints.Count == 0) return true;
            (int, int) Cell(Vector2 p) => (Mathf.Clamp((int)((p.x - inner.x0) / cell), margin, Mathf.Max(margin, nx - 1 - margin)), Mathf.Clamp((int)((p.y - inner.z0) / cell), margin, Mathf.Max(margin, nz - 1 - margin)));
            int free = 0, seen = 0;
            foreach (bool b in shut) if (!b) free++;
            bool[,] been = new bool[nx, nz];
            Stack<(int, int)> todo = new Stack<(int, int)>();
            (int sx, int sz) = Cell(doorPoints[0]);
            if (sx >= nx || sz >= nz) return true;
            todo.Push((sx, sz));
            been[sx, sz] = true;
            while (todo.Count > 0)
            {
                (int x, int z) = todo.Pop();
                seen++;
                void Go(int a, int b) { if (a >= 0 && b >= 0 && a < nx && b < nz && !shut[a, b] && !been[a, b]) { been[a, b] = true; todo.Push((a, b)); } }
                Go(x + 1, z); Go(x - 1, z); Go(x, z + 1); Go(x, z - 1);
            }
            foreach (Vector2 d in doorPoints) { (int x, int z) = Cell(d); if (x < nx && z < nz && !been[x, z]) return false; }
            return seen >= free * 0.82f;
        }

        // ----- against a wall: side 0 = low z, 1 = low x, 2 = high z, 3 = high x -----

        public static float Yaw(int side) => side == 0 ? 0f : side == 1 ? 90f : side == 2 ? 180f : 270f;
        public float From(int side) => side % 2 == 0 ? inner.x0 : inner.z0;
        public float To(int side) => side % 2 == 0 ? inner.x1 : inner.z1;

        public Vector3 AtWall(Info i, int side, float along, float y = 0f, float gap = 0.012f)
        {
            Bounds b = Turned(i.box, Yaw(side));
            switch (side)
            {
                case 0: return new Vector3(along - b.center.x, y, inner.z0 + gap - b.min.z);
                case 1: return new Vector3(inner.x0 + gap - b.min.x, y, along - b.center.z);
                case 2: return new Vector3(along - b.center.x, y, inner.z1 - gap - b.max.z);
                default: return new Vector3(inner.x1 - gap - b.max.x, y, along - b.center.z);
            }
        }

        public bool WindowBehind(int side, float along, float half, float top) => windows.Any(w => w.side == side && Mathf.Abs(w.at - along) < w.half + half && top > w.bottom);

        public static Box Ahead(Box b, int side, float far) => side == 0 ? new Box(b.x0, b.z1, b.x1, b.z1 + far) : side == 1 ? new Box(b.x1, b.z0, b.x1 + far, b.z1)
            : side == 2 ? new Box(b.x0, b.z0 - far, b.x1, b.z0) : new Box(b.x0 - far, b.z0, b.x0, b.z1);

        public enum Where { Any, Middle, Corner, FarFromDoor }

        /// Puts one piece of the pool with its back against a wall.
        public Piece Wall(string[] pool, float front = 0.5f, Where where = Where.Any, float beside = 0f, int only = -1, Func<Info, bool> allow = null)
        {
            foreach (string name in Mix(pool))
            {
                Info i = Get(name);
                if (i == null || (allow != null && !allow(i))) continue;
                List<(float score, int side, float at)> spots = new List<(float, int, float)>();
                for (int side = 0; side < 4; side++)
                {
                    if (only >= 0 && side != only) continue;
                    float half = i.box.size.x / 2f, lo = From(side) + half + 0.015f, hi = To(side) - half - 0.015f, mid = (lo + hi) / 2f;
                    if (hi < lo) continue;
                    float step = Mathf.Max(0.12f, (hi - lo) / 40f);
                    int n = Mathf.Max(1, Mathf.CeilToInt((hi - lo) / step));
                    for (int k = 0; k <= n; k++)
                    {
                        float at = Mathf.Lerp(lo, hi, n == 0 ? 0f : k / (float)n), score = Rnd() * 1.2f;
                        if (where == Where.Middle) score += Mathf.Abs(at - mid) * 1.5f;
                        else if (where == Where.Corner) score += Mathf.Min(at - lo, hi - at) * 2.5f;
                        if (where == Where.FarFromDoor || where == Where.Middle)
                        {
                            Vector3 p = AtWall(i, side, at);
                            foreach (Vector2 d in doorPoints) score -= Mathf.Min(3f, Vector2.Distance(d, new Vector2(p.x, p.z))) * 0.5f;
                            if (doorSides.Any(d => d.side == side)) score += 0.8f;
                        }
                        spots.Add((score, side, at));
                    }
                }
                int checks = 0;
                foreach ((float _, int side, float at) in spots.OrderBy(s => s.score))
                {
                    Vector3 p = AtWall(i, side, at);
                    Box b = Footprint(i, p, Yaw(side));
                    if (!Fits(b) || WindowBehind(side, at, i.box.size.x / 2f, i.box.size.y - 0.05f)) continue;
                    if (beside > 0f && !Fits(side % 2 == 0 ? new Box(b.x0 - beside, b.z0, b.x1 + beside, b.z1) : new Box(b.x0, b.z0 - beside, b.x1, b.z1 + beside))) continue;
                    Box ahead = Ahead(b, side, front);
                    if (front > 0f && (!ahead.Inside(inner) || solid.Any(o => o.Hits(ahead)))) continue;
                    if (!Walkable(new[] { b })) { if (++checks > 8) break; continue; }
                    Piece done = Put(name, p, Yaw(side));
                    if (front > 0f && front < 1f) keepFree.Add(ahead);
                    wallUsed.Add((side, at - i.box.size.x / 2f, at + i.box.size.x / 2f, i.box.size.y));
                    return done;
                }
            }
            return null;
        }
        public readonly List<Box> keepFree = new List<Box>();

        public static int SideOf(Piece p) => Mathf.RoundToInt(p.yaw / 90f) % 4 == 0 ? 0 : Mathf.RoundToInt(p.yaw / 90f) % 4 == 1 ? 1 : Mathf.RoundToInt(p.yaw / 90f) % 4 == 2 ? 2 : 3;

        /// Next to a piece that stands against a wall, left (-1) or right (1).
        public Piece Beside(Piece p, string[] pool, int hand)
        {
            int side = SideOf(p);
            foreach (string name in pool)
            {
                Info i = Get(name);
                if (i == null) continue;
                Vector3 middle = p.To(p.info.box.center.x + hand * (p.info.box.size.x / 2f + i.box.size.x / 2f + 0.04f), 0f);
                float along = side % 2 == 0 ? middle.x : middle.z;
                Vector3 at = AtWall(i, side, along);
                if (!Fits(Footprint(i, at, p.yaw), 0.01f) || WindowBehind(side, along, i.box.size.x / 2f, i.box.size.y - 0.05f)) continue;
                wallUsed.Add((side, along - i.box.size.x / 2f, along + i.box.size.x / 2f, i.box.size.y));
                return Put(name, at, p.yaw);
            }
            return null;
        }

        /// Hangs something on a wall, above whatever stands there.
        public Piece Hang(string[] pool, float middle, int only = -1, float at = float.NaN)
        {
            foreach (string name in Mix(pool))
            {
                Info i = Get(name);
                if (i == null) continue;
                float half = i.box.size.x / 2f + 0.08f, high = i.box.size.y / 2f, y = middle;
                for (int t = 0; t < 24; t++)
                {
                    int side = only >= 0 ? only : rnd.Next(4);
                    float a = !float.IsNaN(at) ? at : Mathf.Lerp(From(side) + half + 0.1f, To(side) - half - 0.1f, Rnd());
                    if (a - half < From(side) || a + half > To(side)) continue;
                    float low = wallUsed.Where(w => w.side == side && w.from < a + half && w.to > a - half).Select(w => w.top).DefaultIfEmpty(0f).Max();
                    y = Mathf.Max(middle, low + high + 0.12f);
                    if (y + high > High - 0.2f || windows.Any(w => w.side == side && Mathf.Abs(w.at - a) < w.half + half) || doorSides.Any(d => d.side == side && Mathf.Abs(d.at - a) < 0.62f + half)) { if (!float.IsNaN(at)) break; continue; }
                    Vector3 p = AtWall(i, side, a, y - i.box.center.y, 0.004f);
                    Piece done = Put(name, p, Yaw(side), false);
                    wallUsed.Add((side, a - half, a + half, 99f));
                    return done;
                }
            }
            return null;
        }

        // ----- groups: a sofa with its table, a table with its chairs -----

        public List<Piece> Group(List<Part> parts, Vector3 at, float yaw, bool test)
        {
            Quaternion q = Quaternion.Euler(0f, yaw, 0f);
            List<Box> boxes = new List<Box>();
            foreach (Part p in parts)
            {
                Info i = Get(p.name);
                if (i == null) return null;
                Vector3 c = at + q * new Vector3(p.x, 0f, p.z), pivot = c - Quaternion.Euler(0f, yaw + p.yaw, 0f) * new Vector3(i.box.center.x, 0f, i.box.center.z);
                Box b = Footprint(i, pivot, yaw + p.yaw);
                if (!Fits(b, 0.02f) || keepFree.Any(k => k.Hits(b))) return null;
                boxes.Add(b);
            }
            if (!Walkable(boxes)) return null;
            if (test) return new List<Piece>();
            List<Piece> made = new List<Piece>();
            foreach (Part p in parts)
            {
                Info i = Get(p.name);
                Vector3 c = at + q * new Vector3(p.x, 0f, p.z), pivot = c - Quaternion.Euler(0f, yaw + p.yaw, 0f) * new Vector3(i.box.center.x, 0f, i.box.center.z);
                made.Add(Put(p.name, pivot, (yaw + p.yaw + 720f) % 360f));
            }
            return made;
        }

        /// Tries a group in many places. The middle of the room first, or anywhere.
        public List<Piece> FreeGroup(List<Part> parts, bool middle, int tries = 70)
        {
            for (int t = 0; t < tries; t++)
            {
                float spread = middle ? t / (float)tries : 1f, yaw = 90f * rnd.Next(4);
                if (middle && t < 2) yaw = (W >= D ? 0f : 90f) + 180f * rnd.Next(2);
                else if (middle && t < 4) yaw = (W >= D ? 90f : 0f);
                Vector3 at = new Vector3(inner.X + (Rnd() - 0.5f) * W * spread, 0f, inner.Z + (Rnd() - 0.5f) * D * spread);
                List<Piece> made = Group(parts, at, yaw, false);
                if (made != null) return made;
            }
            return null;
        }

        /// A piece turned towards the middle of the room, in a corner.
        public Piece Corner(string[] pool, float yawOffset = 0f)
        {
            foreach (string name in Mix(pool))
            {
                Info i = Get(name);
                if (i == null) continue;
                foreach (int c in Enumerable.Range(0, 4).OrderBy(_ => rnd.Next()))
                {
                    float yaw = c == 0 ? 45f : c == 1 ? 135f : c == 2 ? 225f : 315f;
                    if (i.box.size.x < 0.75f && Mathf.Abs(i.box.size.x - i.box.size.z) < 0.1f) yaw = c * 90f;
                    Bounds b = Turned(i.box, yaw + yawOffset);
                    // corner 0 = low x low z, 1 = low x high z, 2 = high x high z, 3 = high x low z
                    float x = c < 2 ? inner.x0 + 0.05f - b.min.x : inner.x1 - 0.05f - b.max.x, z = c == 0 || c == 3 ? inner.z0 + 0.05f - b.min.z : inner.z1 - 0.05f - b.max.z;
                    Vector3 at = new Vector3(x, 0f, z);
                    Box f = Footprint(i, at, yaw + yawOffset);
                    if (!Fits(f) || keepFree.Any(k => k.Hits(f)) || (i.box.size.y > 1.2f && windows.Any(w => (w.side == (c < 2 ? 1 : 3) && f.Hits(Strip(w))) || (w.side == (c == 0 || c == 3 ? 0 : 2) && f.Hits(Strip(w)))) && i.box.size.y > 1.6f) || !Walkable(new[] { f })) continue;
                    return Put(name, at, yaw + yawOffset);
                }
            }
            return null;
        }
        private Box Strip((int side, float at, float half, float bottom) w) => w.side % 2 == 0 ? new Box(w.at - w.half, inner.z0 - 1f, w.at + w.half, inner.z1 + 1f) : new Box(inner.x0 - 1f, w.at - w.half, inner.x1 + 1f, w.at + w.half);

        public void Rug(float x, float z, float yaw)
        {
            foreach (string name in Mix(WorldItems.Rugs))
            {
                Info i = Get(name);
                if (i == null) continue;
                Box b = Footprint(i, new Vector3(x, 0f, z), yaw);
                if (!b.Inside(inner) || flat.Any(f => f.Hits(b)) || doors.Any(d => d.Hits(b))) continue;
                flat.Add(b);
                Put(name, new Vector3(x, 0f, z), yaw, false);
                return;
            }
        }

        // ----- small things on top -----

        /// Stands small things on the surfaces of a piece. "share" is how many of the list are used.
        public void Fill(Piece p, IEnumerable<string> items, float share = 1f, bool shuffle = true)
        {
            if (p == null || !g.smallThings) return;
            List<string> list = WorldItems.Suiting(items, g.style);
            if (p.info.box.size.y > 1.7f && p.info.box.size.y < 2.4f && Mathf.Abs(p.yaw % 90f) < 1f) // things on top of a tall cabinet: hang nothing right above it
            {
                int side = SideOf(p);
                wallUsed.Add((side, side % 2 == 0 ? p.box.x0 : p.box.z0, side % 2 == 0 ? p.box.x1 : p.box.z1, 2.7f));
            }
            if (shuffle) list = list.Where(n => !n.StartsWith("Book_") && !n.StartsWith("Binder")).OrderBy(n => rnd.NextDouble() - (WorldItems.Wanted(g.style) > 0 && WorldItems.Level(n) > 1 ? 0.5 : 0.0)).Concat(list.Where(n => n.StartsWith("Book_") || n.StartsWith("Binder"))).ToList();
            if (p.top == null) p.top = p.info.Surfaces.Fresh();
            bool shelf = p.info.Surfaces.shelf;
            if (shelf) list = list.OrderBy(n => n.StartsWith("Book_") || n.StartsWith("Binder") ? 0 : 1).ToList();
            int max = Mathf.CeilToInt(list.Count * Mathf.Clamp01(share)), done = 0, turn = rnd.Next(3);
            foreach (string name in list)
            {
                if (done >= max) break;
                if (p.info.name == "Wooden_Display_Shelves_01" && Get(name) != null && Mathf.Max(Get(name).box.size.x, Get(name).box.size.z) > 0.26f) continue; // wider than its cubes
                if (OnTop(p, name, float.NaN, float.NaN, shelf ? 0f : rnd.Next(-14, 15), ref turn)) done++;
            }
        }

        public Piece last; // what OnTop placed

        /// One thing on top: at a spot measured from the middle of the piece, or anywhere there is room.
        public bool OnTop(Piece p, string name, float dx, float dz, float yaw, ref int turn)
        {
            Info i = Get(name);
            if (i == null || p == null) return false;
            if (p.top == null) p.top = p.info.Surfaces.Fresh();
            Surfaces s = p.info.Surfaces;
            const float C = Surfaces.C;
            bool book = name.StartsWith("Book_") || name.StartsWith("Binder"), exact = !float.IsNaN(dx);
            for (int attempt = 0; attempt < (exact ? 1 : 3); attempt++)
            {
                float a = attempt == 0 ? yaw : attempt == 1 ? 0f : 90f;
                Bounds b = Turned(i.box, a);
                int cw = Mathf.CeilToInt((b.size.x + (book ? 0.002f : 0.02f)) / C), cd = Mathf.CeilToInt((b.size.z + 0.004f) / C);
                int need = Mathf.CeilToInt(cw * cd * (s.shelf ? 0.8f : 0.96f));
                IEnumerable<Surfaces.Level> order = p.top.levels;
                if (s.shelf && p.top.levels.Count > 1)
                {
                    int n = p.top.levels.Count - 1, k = book ? turn / 4 % n : turn % n;
                    order = p.top.levels.Take(n).Skip(k).Concat(p.top.levels.Take(k)).Concat(p.top.levels.Skip(n));
                }
                foreach (Surfaces.Level level in order)
                {
                    List<(float score, int x, int z)> spots = new List<(float, int, int)>();
                    if (exact)
                    {
                        int x = Mathf.RoundToInt(s.nx / 2f + dx / C - cw / 2f), z = Mathf.RoundToInt(s.nz / 2f + dz / C - cd / 2f);
                        if (x >= 0 && z >= 0 && x + cw <= s.nx && z + cd <= s.nz) spots.Add((0f, x, z));
                    }
                    else if (cw <= s.nx && cd <= s.nz)
                    {
                        if (s.shelf) { for (int x = 0; x + cw <= s.nx; x++) for (int z = 0; z + cd <= s.nz; z++) spots.Add((x * 2 + Mathf.Abs(z + cd * 0.5f - s.nz * 0.5f) * 6f, x, z)); }
                        else for (int t = 0; t < 60; t++) spots.Add((t, rnd.Next(s.nx - cw + 1), rnd.Next(s.nz - cd + 1)));
                    }
                    else if (s.shelf && cw <= s.nx && cd <= s.nz * 1.25f) for (int x = 0; x + cw <= s.nx; x++) spots.Add((x, x, 0));
                    foreach ((float _, int x0, int z0) in spots.OrderBy(q => q.score))
                    {
                        int ok = 0;
                        bool bad = false;
                        for (int x = x0; x < x0 + cw && !bad; x++) for (int z = z0; z < z0 + cd; z++)
                        {
                            if (x >= s.nx || z >= s.nz) continue;
                            float r = level.room[x, z];
                            if (r < 0f || (r > 0f && r <= i.box.size.y + 0.01f)) { bad = true; break; }
                            if (r > 0f) ok++;
                        }
                        if (bad || ok < need) continue;
                        Vector3 middle = s.corner + new Vector3((x0 + cw * 0.5f) * C, 0f, (z0 + cd * 0.5f) * C);
                        Vector3 pivot = p.at + Quaternion.Euler(0f, p.yaw, 0f) * (middle - new Vector3(b.center.x, 0f, b.center.z));
                        pivot.y = p.at.y + level.y + 0.002f - Mathf.Min(0f, i.box.min.y);
                        last = Put(name, pivot, p.yaw + a, false);
                        for (int x = x0; x < Mathf.Min(s.nx, x0 + cw); x++) for (int z = z0; z < Mathf.Min(s.nz, z0 + cd); z++) level.room[x, z] = -1f;
                        turn++;
                        return true;
                    }
                }
            }
            return false;
        }
        public bool OnTop(Piece p, string name, float dx = float.NaN, float dz = float.NaN, float yaw = 0f) { int t = 0; return OnTop(p, name, dx, dz, yaw, ref t); }

        public void Glow(string light, Vector3 at)
        {
            if (g.lights) Lamp(light, at, parent, true);
        }
    }

    // ---------- Making things ----------

    private static GameObject Make(Info i, Vector3 at, float yaw, Transform parent)
    {
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(i.prefab, parent);
        go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
        return go;
    }

    private static void Stretch(GameObject go, float x, float z)
    {
        go.transform.localScale = new Vector3(x, 1f, z);
        PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform);
    }

    private static GameObject Lamp(string name, Vector3 at, Transform parent, bool shadows)
    {
        Info i = Get(name);
        if (i == null) return null;
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(i.prefab, parent);
        go.transform.SetPositionAndRotation(at, i.prefab.transform.rotation);
        if (go.TryGetComponent(out HomeLight h)) { h.placed = true; PrefabUtility.RecordPrefabInstancePropertyModifications(h); }
        if (!shadows && go.TryGetComponent(out Light l)) { l.shadows = LightShadows.None; PrefabUtility.RecordPrefabInstancePropertyModifications(l); }
        return go;
    }

    private static string Pick(string[] pool, WorldGenerator g, Random rnd)
    {
        List<string> list = WorldItems.Suiting(pool.Where(n => Get(n) != null), g.style);
        int near = list.Min(n => WorldItems.Distance(n, g.style));
        list = list.Where(n => WorldItems.Distance(n, g.style) == near).ToList();
        return list[rnd.Next(list.Count)];
    }

    // ---------- The whole house ----------

    /// Undo and copied scenes can lose the link between the generator and its house. This finds it again.
    public static void Find(WorldGenerator g)
    {
        if (g.house != null || g.builtPlan.spaces.Count == 0 || !g.gameObject.scene.isLoaded) return;
        g.house = g.gameObject.scene.GetRootGameObjects().FirstOrDefault(o => o.name == HouseName && o.transform.Find("Ceilings") != null);
    }
    private const string HouseName = "House";

    public static GameObject Generate(WorldGenerator g)
    {
        Find(g);
        Notes.Clear();
        HomeKitBuilder_Pause(true);
        try
        {
            LightBaking.BackToLive(g.gameObject.scene); // baked light belongs to the old house
            NoUndo();
            if (g.house != null) Object.DestroyImmediate(g.house);
            GameObject root = new GameObject(HouseName);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, g.gameObject.scene);
            WorldGenerator.Plan p = JsonUtility.FromJson<WorldGenerator.Plan>(JsonUtility.ToJson(g.plan));
            float mx = (p.spaces.Min(s => s.x0) + p.spaces.Max(s => s.x1)) / 2f, mz = (p.spaces.Min(s => s.z0) + p.spaces.Max(s => s.z1)) / 2f;
            Vector3 offset = new Vector3(Mathf.Round(g.transform.position.x - mx / 10f), 0f, Mathf.Round(g.transform.position.z - mz / 10f));

            g.builtPlan = p;
            g.builtOffset = offset;
            g.house = root;

            Structure(g, root.transform);
            WallCutter.RefreshScene(g.gameObject.scene, false);
            SetMood(g);
            for (int i = 0; i < p.spaces.Count; i++)
            {
                EditorUtility.DisplayProgressBar("World Generator", p.spaces[i].name, i / (float)p.spaces.Count);
                Furnish(g, i);
            }
            Settle(root.transform);
            Ground(g);
            PlacePlayer(g);
            EditorUtility.SetDirty(g);
            EditorSceneManager.MarkSceneDirty(g.gameObject.scene);
            return root;
        }
        finally
        {
            HomeKitBuilder_Pause(false);
            EditorUtility.ClearProgressBar();
            NoUndo();
        }
    }

    private static void HomeKitBuilder_Pause(bool on) { HomeKitWatcher.Paused = on; }

    /// New furniture for one room of the house. Everything else stays as it is.
    public static void Refurnish(WorldGenerator g, int room)
    {
        if (g.house == null) return;
        Notes.Clear();
        NoUndo();
        LightBaking.BackToLive(g.gameObject.scene);
        g.rooms[room].furniture++;
        for (int i = 0; i < g.builtPlan.spaces.Count; i++)
        {
            if (g.builtPlan.spaces[i].room != room) continue;
            Transform old = g.house.transform.Find(GroupName(g.builtPlan, i));
            int at = old != null ? old.GetSiblingIndex() : -1;
            if (old != null) Object.DestroyImmediate(old.gameObject);
            Transform made = Furnish(g, i);
            Settle(made);
            if (at >= 0) made.SetSiblingIndex(at);
        }
        EditorUtility.SetDirty(g);
        EditorSceneManager.MarkSceneDirty(g.gameObject.scene);
        NoUndo();
    }

    /// Ctrl+Z must not reach back over a generated house: hundreds of objects are made and removed at once,
    /// and undoing that can crash Unity. Everything done after it can be undone as usual.
    private static void NoUndo() => Undo.ClearAll();

    public static string GroupName(WorldGenerator.Plan p, int i)
    {
        WorldGenerator.Space s = p.spaces[i];
        string name = s.extra >= 0 && s.parent >= 0 ? p.spaces[s.parent].name + " - " + s.name : s.name;
        int same = 0;
        for (int k = 0; k < i; k++) if (p.spaces[k].name == s.name && (s.extra < 0 || p.spaces[k].parent == s.parent)) same++;
        return same == 0 ? name : name + " " + (same + 1);
    }

    private static void Structure(WorldGenerator g, Transform root)
    {
        WorldGenerator.Plan p = g.builtPlan;
        Vector3 o = g.builtOffset;
        Random rnd = new Random(g.houseNumber * 31 + 5);
        Transform Group(string n) { Transform t = new GameObject(n).transform; t.SetParent(root, false); return t; }
        Transform walls = Group("Walls"), floors = Group("Floors"), roof = Group("Ceilings"), openings = Group("Doors and Windows");

        Info wall = Get("Wall"), corner = Get("Wall_Corner"), floor = Get("Floor"), ceiling = Get("Ceiling");
        Dictionary<(int, int), int> ends = new Dictionary<(int, int), int>(); // which directions walls leave a point
        void End(int x, int z, int dir) => ends[(x, z)] = (ends.TryGetValue((x, z), out int d) ? d : 0) | dir;
        foreach (WorldGenerator.Wall w in p.walls)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt((w.to - w.from) / 20f), 1, 12);
            float len = (w.to - w.from) / 10f / n;
            for (int k = 0; k < n; k++)
            {
                float along = w.from / 10f + (k + 0.5f) * len;
                GameObject go = Make(wall, o + (w.upright ? new Vector3(w.line / 10f, 0f, along) : new Vector3(along, 0f, w.line / 10f)), w.upright ? 90f : 0f, walls);
                Stretch(go, len / 2f, 1f);
            }
            if (w.upright) { End(w.line, w.from, 1); End(w.line, w.to, 2); } else { End(w.from, w.line, 4); End(w.to, w.line, 8); }
        }
        foreach (KeyValuePair<(int x, int z), int> e in ends)
            if ((e.Value & 3) != 0 && (e.Value & 12) != 0 && (e.Value & 3) != 3 && (e.Value & 12) != 12)
                Make(corner, o + new Vector3(e.Key.x / 10f, 0f, e.Key.z / 10f), 0f, walls);

        foreach (WorldGenerator.Space s in p.spaces)
        {
            int nx = Mathf.Clamp(Mathf.RoundToInt(s.W / 20f), 1, 10), nz = Mathf.Clamp(Mathf.RoundToInt(s.D / 20f), 1, 10);
            float w = s.W / 10f / nx, d = s.D / 10f / nz;
            for (int x = 0; x < nx; x++) for (int z = 0; z < nz; z++)
            {
                Vector3 at = o + new Vector3(s.x0 / 10f + (x + 0.5f) * w, 0f, s.z0 / 10f + (z + 0.5f) * d);
                Stretch(Make(floor, at, 0f, floors), w / 2f, d / 2f);
                if (s.kind != Kind.Terrace) Stretch(Make(ceiling, at + Vector3.up * High, 0f, roof), w / 2f, d / 2f);
            }
        }

        string inside = Pick(WorldItems.RoomDoors, g, rnd), front = WorldItems.FrontDoors[rnd.Next(WorldItems.FrontDoors.Length)], window = Pick(WorldItems.Windows, g, rnd);
        foreach (WorldGenerator.Door d in p.doors)
        {
            WorldGenerator.Space to = p.spaces[d.inside];
            string name = d.other < 0 ? front : to.kind == Kind.Terrace ? WorldItems.TerraceDoor : to.kind == Kind.Washroom ? WorldItems.BathDoor
                : to.kind == Kind.LivingRoom || to.kind == Kind.Kitchen ? WorldItems.GlassDoor : inside;
            bool high = d.upright ? to.x0 >= d.line : to.z0 >= d.line; // the room lies on the high side
            Make(Get(name), o + At(d.upright, d.line, d.at), (d.upright ? 90f : 0f) + (high ? 0f : 180f), openings);
        }
        foreach (WorldGenerator.Opening w in p.windows)
        {
            WorldGenerator.Space to = p.spaces[w.space];
            string name = WindowName(g, w, window);
            bool high = d2(w, to);
            Make(Get(name), o + At(w.upright, w.line, w.at) + Vector3.up * WindowHeight(to.kind, name), (w.upright ? 90f : 0f) + (high ? 0f : 180f), openings);
        }
        bool d2(WorldGenerator.Opening w, WorldGenerator.Space to) => w.upright ? to.x0 >= w.line : to.z0 >= w.line;
    }

    private static string WindowName(WorldGenerator g, WorldGenerator.Opening w, string usual) =>
        g.builtPlan.spaces[w.space].kind == Kind.Washroom || g.builtPlan.spaces[w.space].kind == Kind.Kitchen ? "Window_White" : w.wide && g.style != WorldGenerator.Style.Old ? WorldItems.WideWindow : usual;

    private static float WindowHeight(Kind k, string name) => k == Kind.Kitchen || k == Kind.Washroom || k == Kind.Storage ? 1.12f : name == WorldItems.WideWindow ? 0.95f : 0.85f;

    private static Vector3 At(bool upright, int line, int at) => upright ? new Vector3(line / 10f, 0f, at / 10f) : new Vector3(at / 10f, 0f, line / 10f);

    // ---------- Furnishing ----------

    private static Transform Furnish(WorldGenerator g, int index)
    {
        WorldGenerator.Plan p = g.builtPlan;
        WorldGenerator.Space s = p.spaces[index];
        Transform group = new GameObject(GroupName(p, index)).transform;
        group.SetParent(g.house.transform, false);
        Vector3 o = g.builtOffset;
        group.position = o + new Vector3((s.x0 + s.x1) / 20f, 0f, (s.z0 + s.z1) / 20f);
        int again = s.room >= 0 && s.room < g.rooms.Count ? g.rooms[s.room].furniture : 0;
        float edge = s.kind == Kind.Terrace ? 0.05f : WallHalf;
        Room r = new Room
        {
            g = g, s = s, parent = group, rnd = new Random(unchecked(g.houseNumber * 613 + index * 9973 + again * 7577 + 3)),
            inner = new Box(o.x + s.x0 / 10f + edge, o.z + s.z0 / 10f + edge, o.x + s.x1 / 10f - edge, o.z + s.z1 / 10f - edge)
        };
        foreach (WorldGenerator.Door d in p.doors)
        {
            if (d.inside != index && d.other != index) continue;
            int side = d.upright ? (d.line == s.x0 ? 1 : 3) : (d.line == s.z0 ? 0 : 2);
            float at = d.at / 10f + (d.upright ? o.z : o.x), deep = s.kind == Kind.Washroom || s.kind == Kind.Hall ? 0.9f : 1.05f, half = 0.56f;
            Box b = r.inner;
            Box zone = side == 0 ? new Box(at - half, b.z0 - 0.1f, at + half, b.z0 + deep) : side == 2 ? new Box(at - half, b.z1 - deep, at + half, b.z1 + 0.1f)
                : side == 1 ? new Box(b.x0 - 0.1f, at - half, b.x0 + deep, at + half) : new Box(b.x1 - deep, at - half, b.x1 + 0.1f, at + half);
            r.doors.Add(zone);
            r.doorSides.Add((side, at));
            r.doorPoints.Add(side == 0 ? new Vector2(at, b.z0 + 0.4f) : side == 2 ? new Vector2(at, b.z1 - 0.4f) : side == 1 ? new Vector2(b.x0 + 0.4f, at) : new Vector2(b.x1 - 0.4f, at));
        }
        foreach (WorldGenerator.Space q in p.spaces) // open ends of a hallway stay open
        {
            if (q == s || q.kind != Kind.Hall || s.kind != Kind.Hall) continue;
            int x0 = Math.Max(q.x0, s.x0), x1 = Math.Min(q.x1, s.x1), z0 = Math.Max(q.z0, s.z0), z1 = Math.Min(q.z1, s.z1);
            if (x0 > x1 || z0 > z1 || (x0 == x1 && z0 == z1)) continue;
            r.doors.Add(new Box(o.x + x0 / 10f, o.z + z0 / 10f, o.x + x1 / 10f, o.z + z1 / 10f).Grow(0.9f));
            r.doorPoints.Add(new Vector2(Mathf.Clamp(o.x + (x0 + x1) / 20f, r.inner.x0 + 0.4f, r.inner.x1 - 0.4f), Mathf.Clamp(o.z + (z0 + z1) / 20f, r.inner.z0 + 0.4f, r.inner.z1 - 0.4f)));
            int side = x0 == x1 ? (x0 == s.x0 ? 1 : 3) : (z0 == s.z0 ? 0 : 2);
            for (float a = (x0 == x1 ? z0 : x0) / 10f + 0.5f; a < (x0 == x1 ? z1 : x1) / 10f; a += 0.8f) r.doorSides.Add((side, a + (x0 == x1 ? o.z : o.x)));
        }
        foreach (WorldGenerator.Opening w in p.windows)
        {
            // Windows of the house stick out a little over a terrace, so they count there too.
            bool beside = s.kind == Kind.Terrace && (w.upright ? (w.line == s.x0 || w.line == s.x1) && w.at > s.z0 - 9 && w.at < s.z1 + 9 : (w.line == s.z0 || w.line == s.z1) && w.at > s.x0 - 9 && w.at < s.x1 + 9);
            if (w.space != index && !beside) continue;
            int side = w.upright ? (w.line == s.x0 ? 1 : 3) : (w.line == s.z0 ? 0 : 2);
            string name = WindowName(g, w, "Window_Wooden");
            r.windows.Add((side, w.at / 10f + (w.upright ? o.z : o.x), Get(name).box.size.x / 2f + 0.04f, WindowHeight(p.spaces[w.space].kind, name) - (beside ? 0.12f : 0f)));
        }

        if (g.furniture)
        {
            switch (s.kind)
            {
                case Kind.Bedroom: Bedroom(r); break;
                case Kind.KidsRoom: Kids(r); break;
                case Kind.LivingRoom: Living(r); break;
                case Kind.DiningRoom: Dining(r); break;
                case Kind.Kitchen: Kitchen(r); break;
                case Kind.Washroom: Washroom(r); break;
                case Kind.Office: Office(r); break;
                case Kind.AsianRoom: Asian(r); break;
                case Kind.Storage: Storage(r); break;
                case Kind.Hall: Hall(r); break;
                case Kind.Terrace: Terrace(r); break;
            }
        }
        if (g.lights) Lights(r);
        if (s.kind == Kind.Hall) // narrow and pale: the same lamps look much brighter here
            foreach (Light l in group.GetComponentsInChildren<Light>()) { l.intensity *= 0.55f; PrefabUtility.RecordPrefabInstancePropertyModifications(l); }
        ColorLights(g, group);
        return group;
    }

    private static void Missing(Room r, string what) => Notes.Add($"{r.parent.name}: no space for {what}");

    private static void Bedroom(Room r)
    {
        bool small = r.Area < 9f;
        string[] doubles = WorldItems.Beds.Where(n => !n.StartsWith("Bed_Single")).ToArray();
        Piece bed = small ? null : r.Wall(doubles, 0.6f, Room.Where.Middle, 0.6f) ?? r.Wall(doubles, 0.5f, Room.Where.Middle);
        bed = bed ?? r.Wall(WorldItems.Beds, 0.5f, Room.Where.Middle) ?? r.Wall(WorldItems.SmallBeds, 0.4f, Room.Where.Corner) ?? r.Must(WorldItems.SmallBeds, 0f, Room.Where.Corner);
        if (bed == null) Missing(r, "a bed");
        else
        {
            string[] stand = r.Mix(WorldItems.Nightstands).ToArray();
            foreach (int hand in new[] { -1, 1 })
            {
                Piece n = r.Beside(bed, stand, hand);
                if (n == null) continue;
                if (r.Mix(WorldItems.TableLamps).Any(l => r.OnTop(n, l, 0f, -0.04f) || r.OnTop(n, l))) r.Glow("Lamp_Bedside", r.last.at + Vector3.up * 0.42f);
                r.Fill(n, WorldItems.OnNightstand, 0.3f * r.g.clutter);
            }
            if (bed.info.name == "Bed_Upholstered" || bed.info.name == "Gothic_Bed_01") r.OnTop(bed, "Throw_Pillows_01", 0f, -bed.info.box.size.z / 2f + 0.62f);
            int side = Room.SideOf(bed);
            r.Hang(WorldItems.Pictures, 1.75f, side, side % 2 == 0 ? bed.box.X : bed.box.Z);
            Vector3 foot = bed.To(bed.info.box.center.x, bed.info.box.max.z + 0.25f);
            r.Rug(foot.x, foot.z, bed.yaw);
            if (r.Area > 15f) { Part[] bench = { new Part(r.Mix(WorldItems.Ottomans).First(), 0f, 0f, 0f) }; r.Group(bench.ToList(), bed.To(bed.info.box.center.x, bed.info.box.max.z + 0.42f), bed.yaw, false); }
        }
        Piece closet = r.Wall(WorldItems.Wardrobes, 0.6f, Room.Where.Corner);
        if (closet == null && r.Area > 7f) Missing(r, "a wardrobe");
        if (r.Area > 10f) Dresser(r);
        if (r.Area > 13f) Reading(r);
        More(r, WorldItems.BedroomExtras, WorldItems.OnDresser, 18f);
        Cooler(r);
        Art(r, 1);
        Big(r, 45f);
    }

    private static void Cooler(Room r) { if (r.Newer) r.Hang(new[] { WorldItems.AirConditioner }, 2.45f); }

    private static void Cushions(Room r, Piece sofa)
    {
        if (!r.g.smallThings || !r.Newer || sofa == null) return;
        Vector3 size = sofa.info.box.size;
        int turn = 0;
        foreach (int hand in new[] { -1, 1 })
        {
            if (r.Rnd() > 0.35f + r.g.clutter) continue;
            string c = r.Mix(WorldItems.Cushions).First();
            for (float z = -size.z / 2f + 0.15f; z < size.z / 2f - 0.15f; z += 0.05f) if (r.OnTop(sofa, c, hand * (size.x / 2f - 0.45f), z, 0f, ref turn)) break;
        }
    }

    /// The television: a flat one hangs above the cabinet, the others stand on it.
    private static void Tv(Room r, Piece cabinet)
    {
        foreach (string name in r.Mix(WorldItems.Televisions))
        {
            if (!name.Contains("Flat")) { if (r.OnTop(cabinet, name, 0f, 0f) || r.OnTop(cabinet, name)) return; continue; }
            Bounds t = Get(name).box, c = cabinet.info.box;
            if (t.size.x > c.size.x + 0.8f) continue;
            r.Put(name, cabinet.To(c.center.x - t.center.x, c.min.z + 0.004f - t.min.z, c.max.y + 0.14f - t.min.y), cabinet.yaw, false);
            return;
        }
    }

    private static void Dresser(Room r)
    {
        Piece d = r.Wall(WorldItems.Dressers, 0.55f);
        r.Fill(d, WorldItems.OnDresser, 0.28f * r.g.clutter);
        if (d != null) { int side = Room.SideOf(d); r.Hang(WorldItems.Mirrors.Concat(WorldItems.Pictures).ToArray(), 1.6f, side, side % 2 == 0 ? d.box.X : d.box.Z); }
    }

    private static void Reading(Room r)
    {
        Piece c = r.Corner(WorldItems.Armchairs);
        r.Corner(WorldItems.FloorPlants);
        if (c != null && r.Area > 18f) r.Corner(new[] { "FloorLamp" });
    }

    /// More pieces along the walls, as many as the size of the room asks for.
    private static void More(Room r, string[] pool, string[] onTop, float each)
    {
        int n = Mathf.Clamp(Mathf.FloorToInt(r.Area / each), 0, 40);
        for (int i = 0; i < n; i++)
        {
            Piece p = r.Wall(pool, 0.6f);
            if (p == null) break;
            if (p.info.name.Contains("Sofa") || p.info.name.Contains("Bench") || p.info.name.Contains("Day_Bed") || p.info.name.Contains("Clock") || p.info.name.Contains("Screen") || p.info.name.Contains("chalk") || p.info.name.Contains("Mirror") || p.info.name.Contains("Ottoman")) continue;
            bool books = p.info.name.Contains("helf") || p.info.name.Contains("helves");
            r.Fill(p, books && onTop == WorldItems.OnDresser ? WorldItems.OnShelf : onTop, (books ? 0.9f : 0.3f) * r.g.clutter);
        }
    }

    private static void Art(Room r, int least)
    {
        int n = Mathf.Clamp(least + Mathf.FloorToInt(r.Area / 14f), 1, 16);
        for (int i = 0; i < n; i++) if (r.Hang(WorldItems.Pictures, 1.6f) == null) break;
    }

    /// Very big rooms get islands of seats and plants, so that they are not empty.
    private static void Big(Room r, float from)
    {
        int n = Mathf.Clamp(Mathf.FloorToInt((r.Area - from) / 24f) + 1, 0, 40);
        if (r.Area < from) return;
        for (int i = 0; i < n; i++) { if (i % 3 == 2) TableGroup(r, false); else Seats(r, false); }
        for (int i = 0; i < Mathf.Min(8, n); i++) r.Wall(WorldItems.FloorPlants, 0f);
    }

    private static List<Part> SeatParts(Room r, bool chairs)
    {
        string sofa = r.Mix(WorldItems.Sofas).First(), table = r.Mix(WorldItems.CoffeeTables).First();
        Info s = Get(sofa), t = Get(table);
        float tz = s.box.size.z / 2f + 0.42f + t.box.size.z / 2f;
        List<Part> parts = new List<Part> { new Part(sofa, 0f, 0f, 0f), new Part(table, 0f, tz, 0f) };
        if (chairs)
        {
            string chair = r.Mix(WorldItems.Armchairs).First();
            Info c = Get(chair);
            float x = Mathf.Max(t.box.size.x / 2f, s.box.size.x / 2f - 0.3f) + 0.3f + c.box.size.z / 2f;
            parts.Add(new Part(chair, x, tz + 0.1f, 270f));
            if (r.rnd.Next(2) == 0) parts.Add(new Part(chair, -x, tz + 0.1f, 90f));
        }
        return parts;
    }

    private static bool Seats(Room r, bool middle)
    {
        for (int k = 0; k < 3; k++)
        {
            List<Piece> made = r.FreeGroup(SeatParts(r, k == 0), middle, 40);
            if (made == null) continue;
            r.Rug(made[1].box.X, made[1].box.Z, made[0].yaw);
            Cushions(r, made[0]);
            r.Fill(made[1], WorldItems.OnCoffeeTable, 0.3f * r.g.clutter);
            return true;
        }
        return false;
    }

    private static void Living(Room r)
    {
        bool done = false;
        List<int> sides = Enumerable.Range(0, 4).OrderBy(i => (r.doorSides.Any(d => d.side == i) ? 1 : 0) + r.Rnd()).ToList();
        // The television stands on a wall and the sofa looks at it.
        for (int k = 0; k < 6 && !done; k++)
        {
            List<Part> seat = SeatParts(r, k < 3);
            Info sofa = Get(seat[0].name);
            foreach (string stand in r.Mix(WorldItems.TvStands))
            {
                Info tv = Get(stand);
                foreach (int side in sides)
                {
                    float deep = side % 2 == 0 ? r.D : r.W, wide = side % 2 == 0 ? r.W : r.D;
                    float far = seat[1].z + Get(seat[1].name).box.size.z / 2f + 0.95f + tv.box.size.z; // from the sofa's middle to the wall
                    float back = deep - far - sofa.box.size.z / 2f;
                    if (back < 0.02f) continue;
                    if (back < 1f) far = deep - sofa.box.size.z / 2f - 0.03f; // not enough space to walk behind: put it on the wall
                    else far += Mathf.Min(0.5f, back - 0.95f);
                    for (int t = 0; t < 7 && !done; t++)
                    {
                        float along = Mathf.Lerp(r.From(side), r.To(side), t == 0 ? 0.5f : 0.2f + 0.6f * r.Rnd());
                        Vector3 wall = side == 0 ? new Vector3(along, 0f, r.inner.z0) : side == 1 ? new Vector3(r.inner.x0, 0f, along) : side == 2 ? new Vector3(along, 0f, r.inner.z1) : new Vector3(r.inner.x1, 0f, along);
                        Vector3 ahead = Quaternion.Euler(0f, Room.Yaw(side), 0f) * Vector3.forward;
                        if (r.WindowBehind(side, along, tv.box.size.x / 2f, tv.box.size.y + 0.4f)) continue;
                        List<Part> all = seat.Append(new Part(stand, 0f, far - 0.012f - tv.box.size.z / 2f, 180f)).ToList();
                        List<Piece> made = r.Group(all, wall + ahead * far, Room.Yaw(side) + 180f, false);
                        if (made == null) continue;
                        Piece cabinet = made[made.Count - 1];
                        r.wallUsed.Add((side, along - tv.box.size.x / 2f, along + tv.box.size.x / 2f, tv.box.size.y + 0.5f));
                        Tv(r, cabinet);
                        Cushions(r, made[0]);
                        r.Fill(cabinet, WorldItems.OnTvStand, 0.5f * r.g.clutter);
                        r.Rug(made[1].box.X, made[1].box.Z, made[0].yaw);
                        r.Fill(made[1], WorldItems.OnCoffeeTable, 0.35f * r.g.clutter);
                        done = true;
                    }
                    if (done) break;
                }
                if (done) break;
            }
        }
        if (!done)
        {
            Piece sofa = r.Wall(WorldItems.Sofas, 0.4f, Room.Where.Middle);
            if (sofa == null) Missing(r, "a sofa");
            else
                foreach (string t in r.Mix(WorldItems.CoffeeTables))
                {
                    List<Piece> made = r.Group(new List<Part> { new Part(t, 0f, 0f, 0f) }, sofa.To(sofa.info.box.center.x, sofa.info.box.max.z + 0.4f + Get(t).box.size.z / 2f), sofa.yaw, false);
                    if (made == null) continue;
                    r.Fill(made[0], WorldItems.OnCoffeeTable, 0.3f * r.g.clutter);
                    break;
                }
            Piece tv = r.Must(WorldItems.TvStands, 0.4f);
            if (tv == null) Missing(r, "a television");
            else Tv(r, tv);
        }
        if (r.Area > 16f && WorldItems.Wanted(r.g.style) < 2 && r.rnd.Next(3) > 0)
        {
            Piece fire = r.Wall(WorldItems.Heaters, 0.8f);
            if (fire != null) r.Glow("Fireplace_Flicker", fire.To(fire.info.box.center.x, fire.info.box.max.z + 0.1f, 0.6f));
        }
        More(r, WorldItems.LivingWalls, WorldItems.OnDresser, 11f);
        r.Corner(WorldItems.FloorPlants);
        r.Corner(new[] { "FloorLamp" });
        if (r.Area > 22f) r.Corner(WorldItems.Armchairs);
        Cooler(r);
        Art(r, 1);
        Big(r, 42f);
    }

    private static List<Part> TableParts(string table, string chair, bool ends)
    {
        Info t = Get(table), c = Get(chair);
        List<Part> parts = new List<Part> { new Part(table, 0f, 0f, 0f) };
        float hx = t.box.size.x / 2f, hz = t.box.size.z / 2f, off = c.box.size.z / 2f + 0.03f;
        int n = Mathf.Max(1, Mathf.FloorToInt((t.box.size.x - 0.1f) / 0.68f));
        for (int i = 0; i < n; i++)
        {
            float x = -hx + (i + 0.5f) * 2f * hx / n;
            parts.Add(new Part(chair, x, hz + off, 180f));
            parts.Add(new Part(chair, x, -hz - off, 0f));
        }
        if (ends) { parts.Add(new Part(chair, hx + off, 0f, 270f)); parts.Add(new Part(chair, -hx - off, 0f, 90f)); }
        return parts;
    }

    private static List<Piece> TableGroup(Room r, bool middle)
    {
        string chair = r.Mix(WorldItems.DiningChairs).First();
        // A big room gets a big table.
        List<string> tables = r.Mix(WorldItems.DiningTables).OrderBy(n => middle && r.Area > 14f && Get(n).box.size.x < 1.5f ? 1 : 0).ToList();
        foreach (bool ends in new[] { true, false })
            foreach (string t in tables)
            {
                List<Piece> made = r.FreeGroup(TableParts(t, chair, ends), middle, 40);
                if (made == null) continue;
                Piece table = made[0];
                if (r.g.smallThings)
                {
                    int turn = 0;
                    string cake = r.Mix(WorldItems.Cakes).First(), plate = r.Mix(WorldItems.Plates).First();
                    r.OnTop(table, cake, 0f, 0f, 0f, ref turn);
                    foreach (Piece c in made.Skip(1)) // a plate and a cup in front of every chair
                    {
                        Vector3 local = Quaternion.Euler(0f, -table.yaw, 0f) * (new Vector3(c.box.X, 0f, c.box.Z) - new Vector3(table.box.X, 0f, table.box.Z));
                        float ex = table.info.box.size.x / 2f - 0.2f, ez = table.info.box.size.z / 2f - 0.2f;
                        Vector2 spot = new Vector2(Mathf.Clamp(local.x, -ex, ex), Mathf.Clamp(local.z, -ez, ez));
                        if (t.Contains("Round")) spot = new Vector2(local.x, local.z).normalized * (ex - 0.02f);
                        r.OnTop(table, plate, spot.x, spot.y, 0f, ref turn);
                        Vector2 hand = new Vector2(-local.z, local.x).normalized * 0.22f;
                        if (r.Rnd() < 0.4f + r.g.clutter) r.OnTop(table, r.Mix(WorldItems.Drinks).First(), spot.x + hand.x, spot.y + hand.y, 0f, ref turn);
                    }
                }
                return made;
            }
        return null;
    }

    private static void Dining(Room r)
    {
        List<Piece> made = TableGroup(r, true);
        if (made == null) Missing(r, "a table with chairs");
        else { r.tableMiddle = new Vector3(made[0].box.X, 0f, made[0].box.Z); }
        Piece c = r.Area > 9f ? r.Wall(WorldItems.DiningWalls, 0.5f) : null;
        r.Fill(c, WorldItems.InCupboard, 0.5f * r.g.clutter);
        More(r, WorldItems.DiningWalls, WorldItems.OnDresser, 15f);
        r.Corner(WorldItems.FloorPlants);
        Art(r, 1);
        if (r.Area > 40f) for (int i = 0; i < Mathf.Min(30, (int)(r.Area / 26f)); i++) if (TableGroup(r, false) == null) break;
    }

    private static void Kitchen(Room r)
    {
        // A whole kitchen in one piece, or one straight row: fridge, counters, sink and stove.
        Piece whole = null;
        if (r.g.style == WorldGenerator.Style.Modern ? r.rnd.Next(3) > 0 : r.g.style == WorldGenerator.Style.Mixed && r.rnd.Next(4) == 0) whole = r.Wall(WorldItems.KitchenSets, 0.95f, Room.Where.Middle);
        string counter = r.Mix(WorldItems.Counters).First(), ending = counter.StartsWith("Counter_") ? counter.Substring(8) : "none";
        bool HasSink = Get("Kitchen_Sink_" + ending) != null;
        string Alike(string[] pool) => r.Mix(pool).OrderBy(n => WorldItems.Level(n) == WorldItems.Level(counter) ? 0 : 1).First(); // a row in one style
        string fridge = Alike(WorldItems.Fridges), stove = Alike(WorldItems.Stoves);
        float best = -1f, bestStart = 0f, deep = 0f;
        int bestSide = 0;
        List<string> bestRow = null;
        for (int counters = 1; counters <= 4 && whole == null; counters++)
        {
            List<string> row = new List<string> { fridge, counter, stove };
            if (counters > 1) row.Add(HasSink ? "Kitchen_Sink_" + ending : counter);
            for (int k = 2; k < counters; k++) row.Add(counter);
            float len = row.Sum(n => Get(n).box.size.x) + 0.02f * (row.Count - 1);
            deep = row.Max(n => Get(n).box.size.z) + 0.02f;
            for (int side = 0; side < 4; side++) for (int f = 0; f < 2; f++) for (float a = r.From(side) + 0.02f; a + len <= r.To(side) + 0.001f; a += 0.2f)
            {
                float wide = Get(fridge).box.size.x, fr = f == 0 ? a : a + len - wide;
                if (r.WindowBehind(side, fr + wide / 2f, wide / 2f, 1.8f)) continue;
                Box space = Strip(r, side, a, a + len, deep), front = Strip(r, side, a, a + len, deep + 0.83f);
                if (!r.Fits(space) || r.solid.Any(o => o.Hits(front)) || !front.Inside(r.inner) || !r.Walkable(new[] { space })) continue;
                float score = counters * 1.5f - Mathf.Min(a - r.From(side), r.To(side) - a - len) * 1.2f + r.Rnd();
                if (counters > 2 && r.Area < 9f) score -= 2f;
                if (score > best) { best = score; bestSide = side; bestStart = a; bestRow = f == 1 ? Enumerable.Reverse(row).ToList() : row; }
            }
        }
        if (whole != null)
        {
            r.Fill(whole, WorldItems.OnCounter, 0.4f * r.g.clutter);
            if (whole.info.name.Contains("Sage") && r.Wall(WorldItems.Stoves, 0.5f) == null) Missing(r, "a stove");
            if (r.Must(WorldItems.Fridges) == null) Missing(r, "a fridge");
        }
        else if (bestRow == null)
        {
            if (r.Must(WorldItems.Stoves) == null) Missing(r, "a stove");
            r.Fill(r.Must(WorldItems.Counters), WorldItems.OnCounter, 0.3f * r.g.clutter);
            if (r.Must(WorldItems.Fridges) == null) Missing(r, "a fridge");
        }
        else
        {
            float a = bestStart;
            bool oven = false;
            List<(string name, float at)> above = new List<(string, float)>();
            foreach (string n in bestRow)
            {
                Info i = Get(n);
                float at = a + i.box.size.x / 2f;
                Piece p = r.Put(n, r.AtWall(i, bestSide, at), Room.Yaw(bestSide));
                r.wallUsed.Add((bestSide, a, a + i.box.size.x, i.box.size.y));
                a += i.box.size.x + 0.02f;
                if (n == stove && ending != "none") above.Add((WorldItems.Hood, at));
                if (n == stove && r.g.smallThings) r.OnTop(p, "Pot_Enamel_01", -0.1f, 0.05f);
                if ((n == counter || n.StartsWith("Kitchen_Sink")) && ending != "none") above.Add(("Wall_Cabinet_" + ending, at));
                if (n != counter) continue;
                if (!oven && r.g.smallThings) oven = r.Mix(WorldItems.Microwaves).Any(m => r.OnTop(p, m, 0.25f, -0.05f));
                r.Fill(p, WorldItems.OnCounter, 0.28f * r.g.clutter + 0.05f);
            }
            foreach ((string name, float at) in above) if (Get(name) != null) r.Hang(new[] { name }, 1.85f, bestSide, at);
            r.keepFree.Add(Strip(r, bestSide, bestStart, a, deep + 0.78f));
        }
        if (r.Area > 13f)
        {
            string top = r.Mix(WorldItems.Islands).First();
            Info t = Get(top);
            List<string> stools = r.Mix(WorldItems.BarStools).ToList();
            List<Part> island = new List<Part> { new Part(top, 0f, 0f, 0f) };
            float apart = Mathf.Min(0.62f, t.box.size.x / 3f);
            for (int i = 0; i < 3; i++) island.Add(new Part(stools[top.StartsWith("Painted") ? i % stools.Count : 0], (i - 1) * apart, -t.box.size.z / 2f - 0.3f, 0f));
            List<Piece> made = r.FreeGroup(island, true);
            if (made != null) { r.tableMiddle = new Vector3(made[0].box.X, 0f, made[0].box.Z); r.Fill(made[0], WorldItems.OnKitchenTable, 0.75f * r.g.clutter + 0.1f, false); }
        }
        r.Wall(WorldItems.Bins, 0.3f, Room.Where.Corner);
        int walls = Mathf.Clamp(Mathf.FloorToInt(r.Area / 9f), 0, 20);
        for (int i = 0; i < walls; i++) { Piece p = r.Wall(WorldItems.KitchenWalls, 0.5f); if (p == null) break; r.Fill(p, WorldItems.InCupboard, 0.5f * r.g.clutter); }
        if (r.Area > 36f) for (int i = 0; i < Mathf.Min(24, (int)(r.Area / 30f)); i++) if (TableGroup(r, false) == null) break;
        r.Hang(new[] { "Wall_Clock" }, 1.95f);
    }

    private static Box Strip(Room r, int side, float from, float to, float deep) => side == 0 ? new Box(from, r.inner.z0, to, r.inner.z0 + deep) : side == 1 ? new Box(r.inner.x0, from, r.inner.x0 + deep, to)
        : side == 2 ? new Box(from, r.inner.z1 - deep, to, r.inner.z1) : new Box(r.inner.x1 - deep, from, r.inner.x1, to);

    private static void Washroom(Room r)
    {
        // Small rooms are a puzzle: try a few ways until everything has a place.
        Piece toilet = null, sink = null, tub = null;
        bool wantTub = r.Area > 3.6f;
        for (int t = 0; t < 10; t++)
        {
            r.Clear();
            bool last = t == 9;
            if (wantTub && !last) tub = r.Wall(WorldItems.Bathtubs, 0.3f, Room.Where.Corner);
            toilet = r.Wall(WorldItems.Toilets, last ? 0.3f : 0.45f, Room.Where.Corner);
            sink = r.Wall(WorldItems.Sinks, last ? 0.35f : 0.5f);
            if (wantTub && last) tub = r.Wall(WorldItems.Bathtubs, 0.3f, Room.Where.Corner);
            if (toilet != null && sink != null && (tub != null || !wantTub)) break;
        }
        if (toilet == null) Missing(r, "a toilet");
        if (sink == null) Missing(r, "a sink");
        else { int side = Room.SideOf(sink); r.Hang(WorldItems.Mirrors, 1.62f, side, side % 2 == 0 ? sink.box.X : sink.box.Z); }
        if (tub == null && r.Area > 4.4f) Missing(r, "a bathtub");
        if (tub != null && r.g.smallThings) r.OnTop(tub, "Rubber_Duck_Toy");
        if (tub != null && r.Newer) { int side = Room.SideOf(tub); r.Hang(WorldItems.Showers, 1.45f, side, side % 2 == 0 ? tub.box.X : tub.box.Z); }
        if (r.Newer) r.Hang(new[] { WorldItems.TowelRack }, 1.5f);
        if (r.Area > 6.5f && r.Newer) r.Wall(new[] { WorldItems.Washer }, 0.5f, Room.Where.Corner);
        if (r.Area > 4.2f) r.Fill(r.Wall(WorldItems.BathShelves, 0.35f, Room.Where.Corner), WorldItems.OnBathShelf, 0.5f + 0.5f * r.g.clutter);
        if (toilet != null && r.Newer)
        {
            int side = Room.SideOf(toilet);
            float at = side % 2 == 0 ? toilet.box.X : toilet.box.Z, off = toilet.info.box.size.x / 2f + 0.22f;
            foreach (float a in new[] { at + off, at - off })
                if (!r.solid.Any(o => o.Hits(Strip(r, side, a - 0.13f, a + 0.13f, 0.12f))) && r.Hang(new[] { WorldItems.TissueHolder }, 0.75f, side, a) != null) break;
        }
        if (r.g.smallThings && r.g.clutter > 0.3f)
        {
            if (toilet != null) r.Beside(toilet, new[] { "Plunger" }, r.rnd.Next(2) * 2 - 1);
            if (r.Area > 5f && WorldItems.Wanted(r.g.style) <= 0) r.Wall(new[] { "Wooden_Bucket_02" }, 0f, Room.Where.Corner);
            if (r.Area > 6f) r.Corner(new[] { "Plastic_Broom" });
        }
        for (int i = 0; i < Mathf.Clamp((int)(r.Area / 14f), 0, 8); i++) { r.Wall(WorldItems.Sinks.Concat(WorldItems.Toilets).Concat(WorldItems.Bathtubs).ToArray(), 0.5f); r.Wall(WorldItems.FloorPlants, 0.1f); }
    }

    private static void Kids(Room r)
    {
        Piece bed = r.Wall(WorldItems.KidsBeds, 0.4f, Room.Where.Corner) ?? r.Wall(WorldItems.SmallBeds, 0f, Room.Where.Corner);
        if (bed == null) Missing(r, "a bed");
        else { Vector3 m = bed.To(bed.info.box.center.x, bed.info.box.max.z + 0.9f); r.Rug(m.x, m.z, bed.yaw); }
        if (r.Area > 16f) r.Wall(WorldItems.KidsBeds, 0.5f, Room.Where.Corner);
        if (WorldItems.Wanted(r.g.style) < 2) DeskSet(r, "School_Desk_01", "School_Chair_01");
        else DeskSet(r, r.Mix(WorldItems.Desks).First(), r.Mix(WorldItems.OfficeChairs).First());
        Piece shelf = r.Wall(new[] { "Wooden_Display_Shelves_01" }, 0.5f);
        r.Fill(shelf, WorldItems.OnKidsShelf, 0.4f + 0.6f * r.g.clutter);
        r.Wall(new[] { "Treasure_Chest" }, 0.4f);
        if (r.Area > 11f) { Piece t = r.Wall(new[] { "Side_Table_01", "Small_Wooden_Table_01" }, 0.5f); if (t != null) { if (WorldItems.Wanted(r.g.style) <= 0) r.OnTop(t, "Television_02"); else r.Fill(t, WorldItems.OnKidsShelf, 0.25f); } }
        if (r.Area > 12f) r.Wall(new[] { "Standing_Chalkboard_01" }, 0.4f);
        r.Hang(new[] { "Dartboard" }, 1.6f);
        if (r.g.smallThings)
            foreach (string b in r.Mix(WorldItems.KidsFloor).Take(1 + (int)(2f * r.g.clutter))) r.FreeGroup(new List<Part> { new Part(b, 0f, 0f, 0f) }, false, 20);
        Art(r, 0);
        More(r, new[] { "Wooden_Display_Shelves_01", "Bed_Single", "Treasure_Chest", "Shelf_01" }, WorldItems.OnKidsShelf, 26f);
        Big(r, 45f);
    }

    private static Piece DeskSet(Room r, string desk, string chair)
    {
        Info c = Get(chair);
        int before = r.keepFree.Count;
        Piece d = r.Wall(new[] { desk }, c.box.size.z + 0.35f);
        if (d == null) return null;
        if (r.keepFree.Count > before) r.keepFree.RemoveAt(before); // the chair stands there
        r.Group(new List<Part> { new Part(chair, 0f, 0f, 180f) }, d.To(d.info.box.center.x, d.info.box.max.z + c.box.size.z / 2f + 0.03f), d.yaw, false);
        if (r.g.smallThings && !r.Mix(WorldItems.Computers).Any(n => r.OnTop(d, n, 0f, 0f) || r.OnTop(d, n))) r.Fill(d, WorldItems.OnDesk.Take(1), 1f, false);
        r.Fill(d, WorldItems.OnDesk.Skip(1), 0.65f * r.g.clutter);
        if (d.info.box.size.x > 1f && r.Mix(WorldItems.TableLamps).Any(l => r.OnTop(d, l))) r.Glow("Lamp_Neutral", r.last.at + Vector3.up * 0.5f);
        return d;
    }

    private static void Office(Room r)
    {
        string chair = r.Mix(WorldItems.OfficeChairs).First(), used = "Metal_Office_Desk";
        Piece desk = null;
        foreach (string d in r.Mix(WorldItems.Desks)) { desk = DeskSet(r, d, d == "School_Desk_01" ? "School_Chair_01" : chair); if (desk != null) { used = d; break; } }
        if (desk == null) Missing(r, "a desk");
        int n = Mathf.Clamp(1 + Mathf.FloorToInt(r.Area / 7f), 1, 30);
        for (int i = 0; i < n; i++)
        {
            Piece p = r.Wall(WorldItems.OfficeWalls, 0.55f);
            if (p == null) break;
            if (!p.info.name.Contains("Sofa") && !p.info.name.Contains("Screen") && !p.info.name.Contains("board")) r.Fill(p, WorldItems.OnOfficeShelf, 0.35f + 0.6f * r.g.clutter);
        }
        r.Corner(WorldItems.FloorPlants);
        Art(r, 0);
        if (r.Area > 40f) for (int i = 0; i < Mathf.Min(24, (int)(r.Area / 18f)); i++) DeskSet(r, used, chair);
        Big(r, 40f);
    }

    private static void Asian(Room r)
    {
        Piece sofa = r.Wall(new[] { "Chinese_Sofa" }, 1.3f, Room.Where.Middle) ?? r.Wall(new[] { "Chinese_Armchair" }, 0.9f, Room.Where.Middle);
        if (sofa == null) Missing(r, "a sofa");
        else
        {
            Vector3 at = sofa.To(sofa.info.box.center.x, sofa.info.box.max.z + 0.38f + 0.42f);
            List<Part> set = new List<Part> { new Part("Chinese_Tea_Table", 0f, 0f, 0f), new Part("Chinese_Stool", 0.8f, 0f, 270f), new Part("Chinese_Armchair", -0.76f, 0f, 90f) };
            List<Piece> made = r.Group(set, at, sofa.yaw, false) ?? r.Group(set.Take(2).ToList(), at, sofa.yaw, false) ?? r.Group(set.Take(1).ToList(), at, sofa.yaw, false);
            if (made != null) { r.Rug(at.x, at.z, sofa.yaw); r.Fill(made[0], new[] { "Tea_Set_01_H", "Tea_Set_01_A", "Tea_Set_01_C", "Sungka_Board" }, 0.5f + 0.5f * r.g.clutter, false); }
        }
        int n = Mathf.Clamp(1 + Mathf.FloorToInt(r.Area / 5f), 1, 24);
        for (int i = 0; i < n; i++) { Piece p = r.Wall(WorldItems.AsianWalls, 0.45f); if (p == null) break; if (!p.info.name.Contains("Screen")) r.Fill(p, WorldItems.OnAsian, 0.35f * r.g.clutter + 0.1f); }
        r.Corner(WorldItems.FloorPlants);
        Art(r, 1);
        Big(r, 45f);
    }

    private static void Storage(Room r)
    {
        int n = Mathf.Clamp(1 + Mathf.FloorToInt(r.Area / 2.2f), 1, 50);
        for (int i = 0; i < n; i++)
        {
            Piece p = r.Wall(WorldItems.StorageWalls, 0.55f, Room.Where.Any, 0f, -1, q => r.Area > 9f || (q.name != "Old_Bed_Frame" && q.name != "Steel_Frame_Shelves_03"));
            if (p == null) break;
            if (p.info.name.Contains("Rack") || p.info.name.Contains("Shelves") || p.info.name.Contains("Table")) r.Fill(p, WorldItems.OnStorageShelf, 0.35f + 0.6f * r.g.clutter);
        }
        if (r.g.smallThings)
        {
            r.Corner(new[] { "Plastic_Broom" });
            int loose = Mathf.Clamp((int)(r.Area / 5f * (0.4f + r.g.clutter)), 0, 12);
            for (int i = 0; i < loose; i++) r.Wall(WorldItems.StorageFloor, 0.1f);
        }
    }

    private static void Hall(Room r)
    {
        float len = Mathf.Max(r.W, r.D);
        int n = Mathf.Clamp(Mathf.FloorToInt(len / 3.2f), 0, 24);
        for (int i = 0; i < n; i++)
        {
            Piece p = r.Wall(WorldItems.HallWalls, 0.85f, Room.Where.Any, 0f, -1, q => q.box.size.z < 0.62f);
            if (p == null) break;
            if (!p.info.name.Contains("Bench")) r.Fill(p, WorldItems.OnHall, 0.25f * r.g.clutter + 0.08f);
        }
        if (len > 3f) r.Corner(WorldItems.FloorPlants);
        for (int i = 0; i < Mathf.Clamp(1 + (int)(len / 3f), 1, 20); i++)
        {
            Piece p = r.Hang(WorldItems.HallArt, 1.75f);
            if (p == null) break;
            if (p.info.name.StartsWith("Industrial") || p.info.name.StartsWith("Wall_Lamp")) r.Glow("Lamp_Bedside", p.To(0f, 0.35f, 0.2f));
        }
    }

    private static void Terrace(Room r)
    {
        bool set = false;
        if (r.Area > 24f) { List<Piece> t = r.FreeGroup(new List<Part> { new Part("Wooden_Picnic_Table", 0f, 0f, 0f) }, true); if (t != null) { set = true; r.Fill(t[0], WorldItems.OnTerrace, 0.4f * r.g.clutter); } }
        int sets = Mathf.Clamp((int)(r.Area / 14f), 1, 20);
        for (int i = 0; i < sets; i++)
        {
            string table = r.Mix(WorldItems.TerraceTables).First(), chair = r.Mix(WorldItems.TerraceChairs).First();
            List<Part> parts = TableParts(table, chair, r.rnd.Next(2) == 0);
            List<Piece> made = i % 3 == 1 ? null : r.FreeGroup(parts, !set) ?? r.FreeGroup(parts.Take(3).ToList(), false);
            if (made == null && Get("Outdoor_Table_Chair_Set_01") != null) made = r.FreeGroup(new List<Part> { new Part("Outdoor_Table_Chair_Set_01", 0f, 0f, 0f) }, !set);
            if (made == null) continue;
            if (made.Count > 1) { r.Fill(made[0], WorldItems.OnTerrace, 0.3f * r.g.clutter + 0.1f); if (r.last != null && r.last.info.name.Contains("Lamp")) r.Glow("Candle_Flicker", new Vector3(made[0].box.X, 1.35f, made[0].box.Z)); }
            set = true;
        }
        if (r.Area > 11f) r.Wall(new[] { "Painted_Wooden_Sofa" }, 0.7f);
        if (r.Area > 18f) r.Corner(WorldItems.Statues);
        int plants = Mathf.Clamp((int)((r.W + r.D) / 2.5f), 1, 24);
        for (int i = 0; i < plants; i++) if (r.Wall(WorldItems.TerraceEdge, 0f) == null) break;
        if (r.g.smallThings && r.rnd.Next(2) == 0) r.Corner(new[] { "Garden_Gnome" });
    }

    // ---------- Lights ----------

    private static void Lights(Room r)
    {
        Kind k = r.s.kind;
        Vector3 mid = new Vector3(r.inner.X, 0f, r.inner.Z);
        if (k == Kind.Terrace)
        {
            // Warm lamps along the house wall.
            int n = Mathf.Clamp(Mathf.RoundToInt(r.Area / 14f), 1, 8);
            for (int i = 0; i < n; i++) Lamp("Spot_Warm", new Vector3(Mathf.Lerp(r.inner.x0, r.inner.x1, (i + 0.5f) / n), 2.85f, r.inner.Z), r.parent, false);
            return;
        }
        string main = k == Kind.Kitchen || k == Kind.Washroom || k == Kind.KidsRoom || k == Kind.Storage ? "Ceiling_Neutral" : k == Kind.Office ? "Ceiling_Cool" : k == Kind.Hall ? "Ceiling_Dim_Cozy" : "Ceiling_Warm";
        string[] lamps = k == Kind.Bedroom ? WorldItems.BedroomLamps : k == Kind.LivingRoom ? WorldItems.LivingLamps : k == Kind.Hall ? WorldItems.HallLamps : k == Kind.Kitchen ? WorldItems.KitchenLamps : k == Kind.DiningRoom ? WorldItems.DiningLamps
            : k == Kind.Washroom ? WorldItems.BathLamps : new[] { k == Kind.KidsRoom ? "Ceiling_Fan" : k == Kind.Office ? "Mounted_Fluorescent_Lights_A" : k == Kind.AsianRoom ? "Chinese_Chandelier" : "Pull_Chain_Light_Socket" };
        string fixture = Pick(lamps, r.g, r.rnd);
        int nx = Mathf.Clamp(Mathf.RoundToInt(r.W / 4.2f), 1, 6), nz = Mathf.Clamp(Mathf.RoundToInt(r.D / 4.2f), 1, 6);
        bool table = r.tableMiddle.HasValue && nx * nz == 1;
        if (table) mid = r.tableMiddle.Value;
        bool shadows = r.g.builtPlan.spaces.Count <= 16 && nx * nz <= 6;
        int count = 0;
        for (int x = 0; x < nx; x++) for (int z = 0; z < nz; z++)
        {
            Vector3 at = nx * nz == 1 ? mid : new Vector3(Mathf.Lerp(r.inner.x0, r.inner.x1, (x + 0.5f) / nx), 0f, Mathf.Lerp(r.inner.z0, r.inner.z1, (z + 0.5f) / nz));
            Vector3 lightAt = at + Vector3.up * 2.85f;
            Info f = Get(fixture);
            bool low = High - f.box.size.y < 1.9f && !(table && count == 0); // too low to walk under
            if (f != null && !low)
            {
                float yaw = r.W >= r.D ? 0f : 90f;
                Bounds b = Turned(f.box, yaw);
                r.Put(fixture, new Vector3(at.x - b.center.x, High - 0.05f - f.box.max.y, at.z - b.center.z), yaw, false);
                if (f.box.size.y > 0.4f)
                {
                    // Beside the lamp, so that it does not stand in its own light; a soft glow hangs inside it.
                    lightAt += r.W >= r.D ? new Vector3(Mathf.Min(0.75f, r.W / 4f), 0f, 0f) : new Vector3(0f, 0f, Mathf.Min(0.75f, r.D / 4f));
                    Lamp(k == Kind.Kitchen || k == Kind.Office ? "Lamp_Neutral" : "Lamp_Warm", new Vector3(at.x, High - f.box.size.y * 0.75f, at.z), r.parent, false);
                }
            }
            Lamp(main, lightAt, r.parent, shadows);
            count++;
        }
        if (table && k == Kind.DiningRoom) Lamp("Spot_Dining_Table", mid + Vector3.up * 1.6f, r.parent, false);
    }

    /// Gives all lamps of the house the color of the light theme. Works at any moment.
    /// All of them get the same color, fire and candles too. Only the sun belongs to the time of day.
    public static void SetLightColor(WorldGenerator g)
    {
        Find(g);
        if (g.house == null || !ColorLights(g, g.house.transform, true)) return;
        LightBaking.BackToLive(g.gameObject.scene);
        ColorLights(g, g.house.transform);
        EditorSceneManager.MarkSceneDirty(g.gameObject.scene);
    }

    private static bool ColorLights(WorldGenerator g, Transform root, bool onlyLook = false)
    {
        bool changed = false;
        foreach (Light l in root.GetComponentsInChildren<Light>(true))
        {
            if (l.type == LightType.Directional) continue;
            Color c = g.ThemeColor;
            if (l.color == c) continue;
            changed = true;
            if (onlyLook) return true;
            l.color = c;
            PrefabUtility.RecordPrefabInstancePropertyModifications(l);
        }
        return changed;
    }

    /// Changes the time of day. Works at any moment.
    public static void SetMood(WorldGenerator g)
    {
        Find(g);
        if (g.house == null) return;
        Transform old = g.house.transform.Find("Sun");
        LightBaking.BackToLive(g.gameObject.scene);
        NoUndo();
        if (old != null) Object.DestroyImmediate(old.gameObject);
        string name = g.mood == WorldGenerator.Mood.Morning ? "Sun_Morning" : g.mood == WorldGenerator.Mood.Day ? "Sun_Day" : g.mood == WorldGenerator.Mood.Evening ? "Sun_Golden_Evening" : "Moon_Night";
        GameObject sun = Lamp(name, g.builtOffset + Vector3.up * 12f, g.house.transform, true);
        if (sun == null) return;
        sun.name = "Sun";
        foreach (Light l in Object.FindObjectsOfType<Light>())
            if (l.type == LightType.Directional && l.gameObject != sun && l.gameObject.scene == g.gameObject.scene) { l.gameObject.SetActive(false); PrefabUtility.RecordPrefabInstancePropertyModifications(l.gameObject); }
        sun.GetComponent<HomeLight>().ApplyMood();
        EditorSceneManager.MarkSceneDirty(g.gameObject.scene);
        NoUndo();
    }

    // ---------- Finishing ----------

    /// Lets loose things come to rest, without touching anything else in the scene.
    private static void Settle(Transform root)
    {
        Physics.SyncTransforms();
        List<Rigidbody> mine = root.GetComponentsInChildren<Rigidbody>().Where(b => !b.isKinematic).ToList();
        if (mine.Count == 0) return;
        List<(Rigidbody b, bool k)> others = Object.FindObjectsOfType<Rigidbody>().Where(b => !b.transform.IsChildOf(root) && !b.isKinematic).Select(b => (b, b.isKinematic)).ToList();
        foreach ((Rigidbody b, bool _) in others) b.isKinematic = true;
        Dictionary<Rigidbody, (Vector3, Quaternion)> start = mine.ToDictionary(b => b, b => (b.transform.position, b.transform.rotation));
        SimulationMode mode = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        for (int i = 0; i < 90; i++) Physics.Simulate(0.02f);
        Physics.simulationMode = mode;
        foreach ((Rigidbody b, bool k) in others) b.isKinematic = k;
        foreach (Rigidbody b in mine)
        {
            (Vector3 p, Quaternion q) = start[b];
            b.linearVelocity = Vector3.zero;
            b.angularVelocity = Vector3.zero;
            float moved = Vector3.Distance(b.transform.position, p);
            if (moved > 0.2f || b.transform.position.y < p.y - 0.12f) { if (p.y > 0.15f) { Object.DestroyImmediate(b.gameObject); continue; } b.transform.SetPositionAndRotation(p, q); }
            PrefabUtility.RecordPrefabInstancePropertyModifications(b.transform);
        }
    }

    /// The ground of the starter scene grows when the house is bigger.
    private static void Ground(WorldGenerator g)
    {
        GameObject ground = g.gameObject.scene.GetRootGameObjects().FirstOrDefault(o => o.name == "Ground");
        if (ground == null) return;
        float w = (g.builtPlan.spaces.Max(s => s.x1) - g.builtPlan.spaces.Min(s => s.x0)) / 10f + 16f, d = (g.builtPlan.spaces.Max(s => s.z1) - g.builtPlan.spaces.Min(s => s.z0)) / 10f + 16f;
        Vector3 size = ground.transform.localScale;
        ground.transform.localScale = new Vector3(Mathf.Max(size.x, w / 2f), size.y, Mathf.Max(size.z, d / 2f));
        ground.transform.position = new Vector3(g.transform.position.x, ground.transform.position.y, g.transform.position.z);
        PrefabUtility.RecordPrefabInstancePropertyModifications(ground.transform);
    }

    /// The player starts in the first bedroom, or in the first room if there is none.
    private static void PlacePlayer(WorldGenerator g)
    {
        CharacterController body = Object.FindObjectsOfType<CharacterController>().FirstOrDefault(c => c.gameObject.scene == g.gameObject.scene);
        if (body == null) return;
        WorldGenerator.Plan p = g.builtPlan;
        int room = p.spaces.FindIndex(s => s.kind == Kind.Bedroom);
        if (room < 0) room = p.spaces.FindIndex(s => s.room >= 0 && s.extra < 0);
        WorldGenerator.Door door = p.doors.First(d => d.inside == room || d.other == room);
        WorldGenerator.Space sp = p.spaces[room];
        Vector3 at = g.builtOffset + At(door.upright, door.line, door.at), middle = g.builtOffset + new Vector3((sp.x0 + sp.x1) / 20f, 0f, (sp.z0 + sp.z1) / 20f);
        Vector3 into = door.upright ? new Vector3(sp.x0 >= door.line ? 1f : -1f, 0f, 0f) : new Vector3(0f, 0f, sp.z0 >= door.line ? 1f : -1f);
        at += into * 0.65f;
        Transform player = body.transform.root;
        Vector3 look = middle - at;
        look.y = 0f;
        player.SetPositionAndRotation(new Vector3(at.x, 0f, at.z), Quaternion.LookRotation(look.sqrMagnitude > 0.1f ? look : into));
        PrefabUtility.RecordPrefabInstancePropertyModifications(player);
    }
}
