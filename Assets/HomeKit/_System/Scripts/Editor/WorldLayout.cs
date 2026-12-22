using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Kind = WorldGenerator.Kind;
using Space = WorldGenerator.Space;

/// <summary>
/// Decides where every room goes. Rooms grow outwards from a hallway or a living room, so every
/// room can always be reached. Many houses are tried for each house number and a good one is kept.
/// All positions are whole tenths of a metre.
/// </summary>
public static class WorldLayout
{
    public const int HallWide = 20;
    private const int Need = 16;      // shortest shared wall that can hold a door
    private const int DoorApart = 15; // doors of one room keep this distance

    private class Spec { public string name; public Kind kind; public int w, d, room = -1, extra = -1; public List<Spec> extras = new List<Spec>(); }

    public static int Tenths(float metres) => Mathf.Max(10, Mathf.RoundToInt(metres * 10f));
    private static bool Hub(Kind k) => k == Kind.LivingRoom || k == Kind.DiningRoom;

    /// Makes the drawing for these rooms and this house number. Returns null if nothing fits.
    public static WorldGenerator.Plan Make(WorldGenerator g, WorldGenerator.Plan last)
    {
        List<Spec> top = new List<Spec>();
        for (int i = 0; i < g.rooms.Count; i++)
        {
            WorldGenerator.Room r = g.rooms[i];
            Spec s = new Spec { name = r.name, kind = r.kind, w = Tenths(r.width), d = Tenths(r.depth), room = i };
            for (int k = 0; k < r.extras.Count; k++)
                s.extras.Add(new Spec { name = r.extras[k].terrace ? "Terrace" : "Washroom", kind = r.extras[k].terrace ? Kind.Terrace : Kind.Washroom, w = Tenths(r.extras[k].width), d = Tenths(r.extras[k].depth), room = i, extra = k });
            top.Add(s);
        }
        if (top.Count == 0) return new WorldGenerator.Plan();

        List<Space> kept = Locked(g, last, top);
        List<(float score, WorldGenerator.Plan plan)> good = new List<(float, WorldGenerator.Plan)>();
        int wanted = top.Count <= 4 ? 30 : 22;
        for (int t = 0; t < 260 && good.Count < wanted; t++)
        {
            System.Random rnd = new System.Random(unchecked(g.houseNumber * 7919 + t * 104729 + 17));
            List<Space> spaces = Grow(top, kept, rnd);
            if (spaces == null) continue;
            WorldGenerator.Plan p = Finish(spaces, rnd, out float score);
            if (p != null) good.Add((score, p));
        }
        if (good.Count == 0) return null;
        // One of the good ones, not always the very best: otherwise Random would keep giving the same house.
        float best = good.Min(p => p.score);
        List<WorldGenerator.Plan> pick = good.Where(p => p.score <= best + 8f).Select(p => p.plan).ToList();
        return pick[new System.Random(g.houseNumber).Next(pick.Count)];
    }

    /// Locked rooms keep their place, together with everything that leads to them.
    private static List<Space> Locked(WorldGenerator g, WorldGenerator.Plan last, List<Spec> top)
    {
        List<Space> kept = new List<Space>();
        if (last == null || last.spaces.Count == 0 || !g.rooms.Any(r => r.locked)) return kept;
        bool Same(Space s)
        {
            if (s.room < 0) return true;
            if (s.room >= top.Count) return false;
            Spec t = top[s.room];
            if (s.extra >= 0) { if (s.extra >= t.extras.Count) return false; t = t.extras[s.extra]; }
            return t.kind == s.kind && ((t.w == s.W && t.d == s.D) || (t.w == s.D && t.d == s.W));
        }
        HashSet<int> keep = new HashSet<int>();
        for (int i = 0; i < last.spaces.Count; i++)
        {
            Space s = last.spaces[i];
            if (s.room < 0 || s.extra >= 0 || s.room >= g.rooms.Count || !g.rooms[s.room].locked) continue;
            List<int> chain = new List<int>();
            for (int k = i; k >= 0; k = last.spaces[k].parent) chain.Add(k);
            foreach (int c in chain.ToList())
                for (int k = 0; k < last.spaces.Count; k++)
                    if (last.spaces[k].extra >= 0 && last.spaces[k].parent == c) chain.Add(k);
            bool whole = chain.All(c => Same(last.spaces[c])) && chain.Where(c => last.spaces[c].room >= 0 && last.spaces[c].extra < 0)
                .All(c => chain.Count(k => last.spaces[k].extra >= 0 && last.spaces[k].parent == c) == top[last.spaces[c].room].extras.Count);
            if (whole) keep.UnionWith(chain);
        }
        List<int> order = keep.OrderBy(k => k).ToList();
        foreach (int k in order)
        {
            Space s = last.spaces[k].Copy();
            s.parent = s.parent < 0 ? -1 : order.IndexOf(s.parent);
            if (s.room >= 0 && s.extra < 0) s.name = top[s.room].name;
            kept.Add(s);
        }
        return kept;
    }

    // ---------- Growing a house ----------

    private static List<Space> Grow(List<Spec> top, List<Space> kept, System.Random rnd)
    {
        List<Space> s = kept.Select(k => k.Copy()).ToList();
        List<Spec> todo = top.Where(t => !s.Any(k => k.room == t.room && k.extra < 0)).ToList();
        bool terraceLater = rnd.NextDouble() < 0.6;
        List<(int, Spec)> later = new List<(int, Spec)>();
        List<Spec> main = top.Where(t => t.kind != Kind.Washroom && t.kind != Kind.Storage).ToList();
        bool simple = main.Count <= 1; // one real room: everything opens from it

        if (s.Count == 0)
        {
            Spec root = null;
            List<Spec> hubs = top.Where(t => Hub(t.kind) && t.w * t.d >= 900).ToList();
            if (top.Count == 1) root = top[0];
            else if (main.Count == 1) root = main[0];
            else if (hubs.Count > 0 && top.Count <= 7 && rnd.NextDouble() < (top.Count <= 4 ? 0.8 : 0.4)) root = hubs[rnd.Next(hubs.Count)];
            if (root != null)
            {
                bool turn = rnd.Next(2) == 0;
                s.Add(new Space { name = root.name, kind = root.kind, room = root.room, x1 = turn ? root.d : root.w, z1 = turn ? root.w : root.d });
                todo.Remove(root);
                if (!Attach(s, 0, root, terraceLater, later, rnd)) return null;
            }
            else
            {
                int front = todo.Sum(t => Math.Min(t.w, t.d) + (t.extras.Count > 0 ? 8 : 0));
                int len = Mathf.Clamp((int)(front * (0.38 + 0.3 * rnd.NextDouble())), 26, 900);
                bool up = rnd.Next(2) == 0;
                s.Add(new Space { name = "Hall", kind = Kind.Hall, x1 = up ? HallWide : len, z1 = up ? len : HallWide });
            }
        }

        // Rooms that others can open from come first, then big ones, washrooms last.
        List<Spec> order = todo.OrderBy(t => (Hub(t.kind) ? -5000 : t.kind == Kind.Washroom || t.kind == Kind.Storage ? 5000 : 0) - t.w * t.d * (0.3 + rnd.NextDouble())).ToList();
        foreach (Spec t in order)
        {
            bool ok = Put(s, t, simple, terraceLater, later, rnd);
            for (int k = 0; !ok && k < 5; k++)
            {
                if (!MoreHall(s, rnd)) return null;
                ok = Put(s, t, simple, terraceLater, later, rnd);
            }
            if (!ok) return null;
        }
        foreach ((int at, Spec t) in later) if (!Extra(s, at, t, rnd)) return null;
        return s;
    }

    private static bool Put(List<Space> s, Spec t, bool simple, bool terraceLater, List<(int, Spec)> later, System.Random rnd)
    {
        List<int> from = new List<int>();
        for (int i = 0; i < s.Count; i++)
        {
            Space p = s[i];
            if (p.extra >= 0) continue;
            int doors = s.Count(c => c.parent == i) + (p.parent >= 0 ? 1 : 0);
            if (p.kind == Kind.Hall || (simple && i == 0)) from.Add(i);
            else if (Hub(p.kind) && doors < Math.Max(2, (p.W + p.D) / 40)) from.Add(i);
            else if (p.kind == Kind.Kitchen && (t.kind == Kind.DiningRoom || t.kind == Kind.Storage) && doors < 2) from.Add(i);
        }
        foreach (Space c in Places(s, t, from, false, rnd).Take(12))
        {
            int count = s.Count, waiting = later.Count;
            s.Add(c);
            if (Attach(s, count, t, terraceLater, later, rnd)) return true;
            s.RemoveRange(count, s.Count - count);
            later.RemoveRange(waiting, later.Count - waiting);
        }
        return false;
    }

    private static bool Attach(List<Space> s, int at, Spec t, bool terraceLater, List<(int, Spec)> later, System.Random rnd)
    {
        foreach (Spec e in t.extras.OrderBy(e => e.kind == Kind.Terrace ? 1 : 0))
        {
            if (e.kind == Kind.Terrace && terraceLater) { later.Add((at, e)); continue; }
            if (!Extra(s, at, e, rnd)) return false;
        }
        return true;
    }

    private static bool Extra(List<Space> s, int at, Spec e, System.Random rnd)
    {
        Space c = Places(s, e, new List<int> { at }, false, rnd).FirstOrDefault();
        if (c == null) return false;
        s.Add(c);
        return true;
    }

    private static bool MoreHall(List<Space> s, System.Random rnd)
    {
        List<int> from = Enumerable.Range(0, s.Count).Where(i => s[i].kind == Kind.Hall).ToList();
        if (from.Count == 0) from = Enumerable.Range(0, s.Count).Where(i => Hub(s[i].kind)).ToList();
        if (from.Count == 0) from = Enumerable.Range(0, s.Count).Where(i => s[i].extra < 0).ToList();
        Spec t = new Spec { name = "Hall", kind = Kind.Hall, w = HallWide, d = 40 + 10 * rnd.Next(6) };
        Space c = Places(s, t, from, true, rnd).FirstOrDefault();
        if (c == null) return false;
        s.Add(c);
        return true;
    }

    /// Every sensible place for a room next to one of the given spaces, best first.
    private static List<Space> Places(List<Space> s, Spec t, List<int> from, bool hall, System.Random rnd)
    {
        List<(float score, Space c)> all = new List<(float, Space)>();
        int bx0 = s.Min(q => q.x0), bz0 = s.Min(q => q.z0), bx1 = s.Max(q => q.x1), bz1 = s.Max(q => q.z1);
        float box = (bx1 - bx0) * (float)(bz1 - bz0);
        foreach (int i in from)
        {
            Space p = s[i];
            for (int side = 0; side < 4; side++) for (int turn = 0; turn < (t.w == t.d ? 1 : 2); turn++)
            {
                int w = turn == 0 ? t.w : t.d, d = turn == 0 ? t.d : t.w;
                bool upright = side < 2; // the shared wall runs along Z
                int len = upright ? d : w, lo = upright ? p.z0 : p.x0, hi = upright ? p.z1 : p.x1;
                bool open = hall && p.kind == Kind.Hall;
                if (open && (len != HallWide)) continue;
                int need = open ? HallWide : Need;
                List<int> starts = new List<int> { lo, hi - len, lo - 0, lo + rnd.Next(Math.Max(1, hi - lo)) - len / 2, (lo + hi - len) / 2 };
                foreach (Space q in s)
                {
                    starts.Add(upright ? q.z1 : q.x1);
                    starts.Add((upright ? q.z0 : q.x0) - len);
                    starts.Add(upright ? q.z0 : q.x0);
                    starts.Add((upright ? q.z1 : q.x1) - len);
                }
                foreach (int o in starts.Distinct())
                {
                    if (Math.Min(hi, o + len) - Math.Max(lo, o) < need) continue;
                    Space c = new Space { name = t.name, kind = t.kind, room = t.room, extra = t.extra, parent = i, open = open, doorUpright = upright };
                    if (upright) { c.x0 = side == 0 ? p.x0 - w : p.x1; c.z0 = o; } else { c.x0 = o; c.z0 = side == 2 ? p.z0 - d : p.z1; }
                    c.x1 = c.x0 + w;
                    c.z1 = c.z0 + d;
                    if (s.Any(q => c.x0 < q.x1 && q.x0 < c.x1 && c.z0 < q.z1 && q.z0 < c.z1)) continue;
                    c.doorLine = side == 0 ? p.x0 : side == 1 ? p.x1 : side == 2 ? p.z0 : p.z1;
                    if (!open && !DoorSpot(s, c, Math.Max(lo, o), Math.Min(hi, o + len), rnd)) continue;

                    float grow = (Math.Max(bx1, c.x1) - Math.Min(bx0, c.x0)) * (float)(Math.Max(bz1, c.z1) - Math.Min(bz0, c.z0)) - box;
                    int shared = 0, gaps = 0;
                    foreach (Space q in s)
                    {
                        if (q == p) continue;
                        int ox = Math.Min(c.x1, q.x1) - Math.Max(c.x0, q.x0), oz = Math.Min(c.z1, q.z1) - Math.Max(c.z0, q.z0);
                        if (ox == 0 && oz > 0) shared += oz;
                        else if (oz == 0 && ox > 0) shared += ox;
                        else if ((ox < 0 && ox > -22 && oz > 0) || (oz < 0 && oz > -22 && ox > 0)) gaps++;
                    }
                    float score = grow * 0.012f - shared * 0.12f + gaps * 7f + (float)rnd.NextDouble() * 14f;
                    if (Hub(p.kind) && (t.kind == Kind.Bedroom || t.kind == Kind.KidsRoom || t.kind == Kind.Washroom) && t.extra < 0) score += 4f;
                    if (t.kind == Kind.Kitchen && p.kind == Kind.DiningRoom) score -= 8f;
                    if (t.kind == Kind.DiningRoom && (p.kind == Kind.Kitchen || p.kind == Kind.LivingRoom)) score -= 6f;
                    if (t.kind == Kind.Terrace) score += shared * 0.24f; // a terrace needs open air
                    all.Add((score, c));
                }
            }
        }
        return all.OrderBy(a => a.score).Select(a => a.c).ToList();
    }

    private static bool DoorSpot(List<Space> s, Space c, int lo, int hi, System.Random rnd)
    {
        List<int> spots = new List<int> { lo + 8, hi - 8, lo + 9, hi - 9, (lo + hi) / 2, lo + 8 + rnd.Next(Math.Max(1, hi - lo - 16)) };
        if (rnd.Next(2) == 0) spots.Reverse(0, 2);
        for (int a = lo + 8; a <= hi - 8; a += 5) spots.Add(a);
        foreach (int at in spots)
        {
            if (at < lo + 8 || at > hi - 8) continue;
            int x = c.doorUpright ? c.doorLine : at, z = c.doorUpright ? at : c.doorLine;
            bool clash = false;
            for (int k = 0; k < s.Count && !clash; k++)
            {
                Space q = s[k];
                if (q.parent < 0 || q.open || !(q.parent == c.parent || k == c.parent)) continue;
                clash = Near(x, z, q);
            }
            if (clash) continue;
            c.doorAt = at;
            return true;
        }
        return false;
    }

    private static bool Near(int x, int z, Space door)
    {
        int dx = x - (door.doorUpright ? door.doorLine : door.doorAt), dz = z - (door.doorUpright ? door.doorAt : door.doorLine);
        return dx * dx + dz * dz < DoorApart * DoorApart;
    }

    // ---------- Walls, doors, windows and marks ----------

    private static WorldGenerator.Plan Finish(List<Space> s, System.Random rnd, out float score)
    {
        score = 0f;
        for (int i = 0; i < s.Count; i++) if (s[i].kind == Kind.Hall) Trim(s, i);
        WorldGenerator.Plan p = new WorldGenerator.Plan { spaces = s, walls = Walls(s) };
        for (int i = 0; i < s.Count; i++)
            if (s[i].parent >= 0 && !s[i].open)
                p.doors.Add(new WorldGenerator.Door { upright = s[i].doorUpright, line = s[i].doorLine, at = s[i].doorAt, inside = i, other = s[i].parent });

        // Which places outside can be reached from the street?
        int bx0 = s.Min(q => q.x0) - 20, bz0 = s.Min(q => q.z0) - 20, bx1 = s.Max(q => q.x1) + 20, bz1 = s.Max(q => q.z1) + 20;
        const int cell = 5;
        int nx = (bx1 - bx0) / cell + 1, nz = (bz1 - bz0) / cell + 1;
        byte[,] map = new byte[nx, nz]; // 1 = house, 2 = free outside
        foreach (Space q in s)
        {
            if (q.kind == Kind.Terrace) continue;
            for (int x = Math.Max(0, (q.x0 - bx0) / cell); x < nx && bx0 + x * cell + 2 < q.x1; x++)
                for (int z = Math.Max(0, (q.z0 - bz0) / cell); z < nz && bz0 + z * cell + 2 < q.z1; z++)
                    if (bx0 + x * cell + 2 >= q.x0 && bz0 + z * cell + 2 >= q.z0) map[x, z] = 1;
        }
        Stack<(int, int)> todo = new Stack<(int, int)>();
        todo.Push((0, 0));
        map[0, 0] = 2;
        while (todo.Count > 0)
        {
            (int x, int z) = todo.Pop();
            void Go(int a, int b) { if (a >= 0 && b >= 0 && a < nx && b < nz && map[a, b] == 0) { map[a, b] = 2; todo.Push((a, b)); } }
            Go(x + 1, z); Go(x - 1, z); Go(x, z + 1); Go(x, z - 1);
        }
        int holes = 0;
        foreach (byte b in map) if (b == 0) holes++;
        bool Air(bool upright, int line, int at, bool low, int far)
        {
            int x = ((upright ? line + (low ? -far : far) : at) - bx0) / cell, z = ((upright ? at : line + (low ? -far : far)) - bz0) / cell;
            return x >= 0 && z >= 0 && x < nx && z < nz && map[x, z] == 2;
        }

        // The front door.
        (float rank, WorldGenerator.Door door) front = (float.MaxValue, null);
        bool hall = s.Any(q => q.kind == Kind.Hall);
        foreach (WorldGenerator.Wall w in p.walls)
        {
            if ((w.a >= 0) == (w.b >= 0) || w.to - w.from < Need) continue;
            int room = Math.Max(w.a, w.b);
            Kind k = s[room].kind;
            if (s[room].extra >= 0) continue;
            float rank = k == Kind.Hall ? (w.to - w.from <= HallWide ? 0 : 3) : k == Kind.LivingRoom ? (hall ? 5 : 1) : k == Kind.DiningRoom ? (hall ? 14 : 5) : k == Kind.Kitchen ? 16 : room == 0 && !hall ? 8 : 40;
            foreach (int at in new[] { (w.from + w.to) / 2, w.from + 9, w.to - 9, w.from + 8 + rnd.Next(Math.Max(1, w.to - w.from - 16)) })
            {
                if (at < w.from + 8 || at > w.to - 8) continue;
                if (!Air(w.upright, w.line, at, w.a < 0, 4) || !Air(w.upright, w.line, at, w.a < 0, 12)) continue;
                int x = w.upright ? w.line : at, z = w.upright ? at : w.line;
                if (Enumerable.Range(0, s.Count).Any(i => s[i].parent >= 0 && !s[i].open && (i == room || s[i].parent == room) && Near(x, z, s[i]))) continue;
                float r = rank + (float)rnd.NextDouble() * 2f;
                if (r < front.rank) front = (r, new WorldGenerator.Door { upright = w.upright, line = w.line, at = at, inside = room, other = -1 });
            }
        }
        if (front.door == null) return null;
        p.doors.Add(front.door);

        // Windows, only where there is air on the other side.
        HashSet<int> seen = new HashSet<int>();
        foreach (WorldGenerator.Wall w in p.walls)
        {
            bool airA = w.a < 0 || s[w.a].kind == Kind.Terrace, airB = w.b < 0 || s[w.b].kind == Kind.Terrace;
            if (airA == airB) continue;
            int room = airA ? w.b : w.a;
            Kind k = s[room].kind;
            if ((k == Kind.Washroom || k == Kind.Storage || k == Kind.Hall) && seen.Contains(room)) continue;
            List<int> cuts = p.doors.Where(d => d.upright == w.upright && d.line == w.line && d.at > w.from - 10 && d.at < w.to + 10).Select(d => d.at).OrderBy(a => a).ToList();
            int from = w.from + 3;
            foreach (int cut in cuts.Append(int.MaxValue))
            {
                int to = cut == int.MaxValue ? w.to - 3 : cut - 8;
                int len = to - from;
                if (len >= 15)
                {
                    int n = k == Kind.Washroom || k == Kind.Storage || k == Kind.Hall ? 1 : Mathf.Clamp(Mathf.RoundToInt(len / 34f), 1, 14);
                    for (int i = 0; i < n; i++)
                    {
                        int at = from + (int)(len * (i + 0.5f) / n);
                        if (!Air(w.upright, w.line, at, airA, 4)) continue;
                        p.windows.Add(new WorldGenerator.Opening { upright = w.upright, line = w.line, at = at, space = room, wide = len / n >= 24 });
                        seen.Add(room);
                    }
                }
                if (cut != int.MaxValue) from = cut + 8;
            }
        }

        float area = s.Sum(q => q.W * (float)q.D), box = (bx1 - bx0 - 40) * (float)(bz1 - bz0 - 40);
        float longSide = Math.Max(bx1 - bx0, bz1 - bz0) - 40, shortSide = Math.Min(bx1 - bx0, bz1 - bz0) - 40;
        float halls = s.Where(q => q.kind == Kind.Hall).Sum(q => q.W * (float)q.D);
        int dark = Enumerable.Range(0, s.Count).Count(i => s[i].kind < Kind.Hall && s[i].kind != Kind.Washroom && s[i].kind != Kind.Storage && !seen.Contains(i));
        score = box / area * 18f + holes * cell * cell / 100f * 2.5f + dark * 9f + Math.Max(0f, longSide / shortSide - 1.6f) * 7f + front.rank + halls / area * 30f;
        return p;
    }

    /// Cuts the unused ends off a hallway.
    private static void Trim(List<Space> s, int i)
    {
        Space h = s[i];
        bool up = h.D > h.W;
        int lo = int.MaxValue, hi = int.MinValue;
        int h0 = up ? h.z0 : h.x0, h1 = up ? h.z1 : h.x1;
        for (int k = 0; k < s.Count; k++)
        {
            Space q = s[k];
            if (k == i) continue;
            int ox = Math.Min(h.x1, q.x1) - Math.Max(h.x0, q.x0), oz = Math.Min(h.z1, q.z1) - Math.Max(h.z0, q.z0);
            bool sideTouch = up ? ox == 0 && oz > 0 : oz == 0 && ox > 0, endTouch = up ? oz == 0 && ox > 0 : ox == 0 && oz > 0;
            if (sideTouch) { lo = Math.Min(lo, up ? q.z0 : q.x0); hi = Math.Max(hi, up ? q.z1 : q.x1); }
            if (endTouch) { if ((up ? q.z1 : q.x1) == h0) lo = Math.Min(lo, h0); else hi = Math.Max(hi, h1); }
        }
        if (lo > hi) return;
        lo = Math.Max(lo, h0);
        hi = Math.Min(hi, h1);
        if (hi - lo < HallWide) return;
        if (up) { h.z0 = lo; h.z1 = hi; } else { h.x0 = lo; h.x1 = hi; }
    }

    public static List<WorldGenerator.Wall> Walls(List<Space> s)
    {
        List<WorldGenerator.Wall> walls = new List<WorldGenerator.Wall>();
        foreach (bool upright in new[] { true, false })
        {
            int Lo(Space q) => upright ? q.x0 : q.z0;
            int Hi(Space q) => upright ? q.x1 : q.z1;
            int From(Space q) => upright ? q.z0 : q.x0;
            int To(Space q) => upright ? q.z1 : q.x1;
            foreach (int line in s.SelectMany(q => new[] { Lo(q), Hi(q) }).Distinct().OrderBy(v => v))
            {
                List<int> below = Enumerable.Range(0, s.Count).Where(i => Hi(s[i]) == line).ToList(), above = Enumerable.Range(0, s.Count).Where(i => Lo(s[i]) == line).ToList();
                List<int> cuts = below.Concat(above).SelectMany(i => new[] { From(s[i]), To(s[i]) }).Distinct().OrderBy(v => v).ToList();
                WorldGenerator.Wall run = null;
                for (int c = 0; c + 1 < cuts.Count; c++)
                {
                    int At(List<int> list) { foreach (int i in list) if (From(s[i]) <= cuts[c] && To(s[i]) >= cuts[c + 1]) return i; return -1; }
                    int a = At(below), b = At(above);
                    bool openA = a < 0 || s[a].kind == Kind.Terrace, openB = b < 0 || s[b].kind == Kind.Terrace;
                    bool joined = a >= 0 && b >= 0 && s[a].kind == Kind.Hall && s[b].kind == Kind.Hall;
                    if ((openA && openB) || joined) { run = null; continue; }
                    if (run != null && run.a == a && run.b == b) { run.to = cuts[c + 1]; continue; }
                    run = new WorldGenerator.Wall { upright = upright, line = line, from = cuts[c], to = cuts[c + 1], a = a, b = b };
                    walls.Add(run);
                }
            }
        }
        return walls;
    }
}
