using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Watches doors and windows in the scene. Walls they touch get a hole of the right size,
/// and the hole closes when the door or window is moved away or deleted.
/// Works with any wall mesh, also downloaded ones: the mesh itself is cut.
/// </summary>
[InitializeOnLoad]
public static class WallCutter
{
    private const double Every = 0.08;    // seconds between checks
    private const float Reach = 0.6f;     // a door dropped this close to a wall jumps into it
    private const string PiecesName = "Cut (automatic)";

    private struct Hole { public float u0, u1, v0, v1; }

    private static double next;
    private static readonly Dictionary<int, Matrix4x4> Settled = new Dictionary<int, Matrix4x4>();
    private static readonly HashSet<int> KnownScenes = new HashSet<int>();

    static WallCutter() { EditorApplication.update += Watch; }

    private static void Watch()
    {
        if (EditorApplication.timeSinceStartup < next) return;
        next = EditorApplication.timeSinceStartup + Every;
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || BuildPipeline.isBuildingPlayer) return;
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            if (scene.isLoaded) RefreshScene(scene, true);
        }
    }

    /// Brings every wall in the scene up to date. With "settle", doors that were just moved jump into the nearest wall.
    public static int RefreshScene(Scene scene, bool settle)
    {
        List<HomeWall> walls = Find<HomeWall>(scene);
        List<WallOpening> openings = Find<WallOpening>(scene);

        if (settle)
        {
            bool firstLook = KnownScenes.Add(scene.handle);
            bool handBusy = GUIUtility.hotControl != 0;
            foreach (WallOpening o in openings)
            {
                int id = o.GetInstanceID();
                Matrix4x4 now = o.transform.localToWorldMatrix;
                bool known = Settled.TryGetValue(id, out Matrix4x4 old);
                if (known && old == now) continue;
                if (!known && firstLook) { Settled[id] = now; continue; }
                if (handBusy) continue; // still being dragged
                Settle(o, walls);
                Settled[id] = o.transform.localToWorldMatrix;
            }
        }

        int changed = 0;
        foreach (HomeWall wall in walls)
        {
            if (!Frame(wall, out Bounds b, out int u, out int w)) continue;
            List<Hole> holes = openings.Select(o => HoleIn(wall, b, u, w, o)).Where(h => h.HasValue).Select(h => h.Value)
                .OrderBy(h => h.u0).ThenBy(h => h.v0).ToList();
            string wanted = string.Join(" ", holes.Select(h => string.Format(CultureInfo.InvariantCulture, "{0:F3},{1:F3},{2:F3},{3:F3}", h.u0, h.u1, h.v0, h.v1)));
            if (wanted == wall.cutNow && (wanted == "") == (wall.cutPieces == null)) continue;
            Cut(wall, holes, u, w);
            wall.cutNow = wanted;
            EditorUtility.SetDirty(wall);
            PrefabUtility.RecordPrefabInstancePropertyModifications(wall);
            changed++;
        }
        if (changed > 0) EditorSceneManager.MarkSceneDirty(scene);
        return changed;
    }

    private static List<T> Find<T>(Scene scene) where T : Component
    {
        List<T> all = new List<T>();
        foreach (GameObject root in scene.GetRootGameObjects())
            if ((root.hideFlags & HideFlags.HideInHierarchy) == 0) all.AddRange(root.GetComponentsInChildren<T>());
        return all;
    }

    // ---------- Where is the wall, where is the hole ----------

    private static IEnumerable<MeshFilter> Sources(HomeWall wall) =>
        wall.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null && (wall.cutPieces == null || !f.transform.IsChildOf(wall.cutPieces)));

    /// The wall's box in its own space. u = the long side (0 = x, 2 = z), w = the thin side.
    private static bool Frame(HomeWall wall, out Bounds b, out int u, out int w)
    {
        b = new Bounds();
        bool any = false;
        foreach (MeshFilter f in Sources(wall))
        {
            Bounds part = BoxIn(wall.transform, f.transform, f.sharedMesh.bounds);
            if (!any) { b = part; any = true; } else b.Encapsulate(part);
        }
        u = b.size.x >= b.size.z ? 0 : 2;
        w = 2 - u;
        return any;
    }

    private static Bounds BoxIn(Transform space, Transform from, Bounds local)
    {
        Matrix4x4 m = space.worldToLocalMatrix * from.localToWorldMatrix;
        Bounds b = new Bounds(m.MultiplyPoint3x4(local.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
            b.Encapsulate(m.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))));
        return b;
    }

    private static Hole? HoleIn(HomeWall wall, Bounds b, int u, int w, WallOpening o)
    {
        Transform t = wall.transform;
        Vector3 along = Vector3.zero;
        along[u] = 1f;
        if (Mathf.Abs(Vector3.Dot(o.Right, t.TransformDirection(along))) < 0.985f) return null; // not parallel

        float half = o.size.x / 2f * Mathf.Abs(o.transform.lossyScale[o.sideways ? 2 : 0]);
        Vector3 up = o.transform.up * o.size.y * Mathf.Abs(o.transform.lossyScale.y);
        Vector3 low = o.transform.position + o.transform.up * o.bottom * Mathf.Abs(o.transform.lossyScale.y);
        Vector3 a = t.InverseTransformPoint(low - o.Right * half);
        Vector3 c = t.InverseTransformPoint(low + o.Right * half + up);

        float depth = Mathf.Abs((a[w] + c[w]) / 2f - b.center[w]) * Mathf.Abs(t.lossyScale[w]);
        if (depth > b.extents[w] * Mathf.Abs(t.lossyScale[w]) + 0.12f) return null; // in front of the wall, not in it

        Hole h = new Hole { u0 = Mathf.Min(a[u], c[u]), u1 = Mathf.Max(a[u], c[u]), v0 = Mathf.Min(a.y, c.y), v1 = Mathf.Max(a.y, c.y) };
        const float sliver = 0.01f;
        if (h.u0 < b.min[u] + sliver) h.u0 = b.min[u] - sliver;
        if (h.u1 > b.max[u] - sliver) h.u1 = b.max[u] + sliver;
        if (h.v0 < b.min.y + sliver * 3f) h.v0 = b.min.y - sliver;
        if (h.v1 > b.max.y - sliver) h.v1 = b.max.y + sliver;
        bool touches = h.u1 - Mathf.Max(h.u0, b.min[u]) > sliver && Mathf.Min(h.u1, b.max[u]) - h.u0 > sliver
                       && h.u0 < b.max[u] && h.u1 > b.min[u] && h.v0 < b.max.y && h.v1 > b.min.y;
        return touches ? h : (Hole?)null;
    }

    // ---------- Fit a door that was just dropped ----------

    private static void Settle(WallOpening o, List<HomeWall> walls)
    {
        HomeWall best = null;
        float bestDistance = Reach;
        Vector3 at = o.transform.position, middle = at + o.transform.up * o.size.y * 0.5f;
        foreach (HomeWall wall in walls)
        {
            if (!Frame(wall, out Bounds b, out int u, out int w)) continue;
            Vector3 p = wall.transform.InverseTransformPoint(middle);
            if (p[u] < b.min[u] - 0.05f || p[u] > b.max[u] + 0.05f || p.y < b.min.y - 0.5f || p.y > b.max.y + 0.5f) continue;
            float d = Mathf.Abs(p[w] - b.center[w]) * Mathf.Abs(wall.transform.lossyScale[w]);
            // A wall in the same direction as the door wins over one that crosses it.
            Vector3 along = Vector3.zero;
            along[u] = 1f;
            if (Mathf.Abs(Vector3.Dot(o.Right, wall.transform.TransformDirection(along))) < 0.7f) d += 0.15f;
            if (d < bestDistance) { bestDistance = d; best = wall; }
        }
        if (best == null) return;

        Frame(best, out Bounds box, out int bu, out int bw);
        Vector3 local = best.transform.InverseTransformPoint(at);
        local[bw] = box.center[bw];
        if (o.standsOnFloor) local.y = box.min.y;
        else if (local.y < box.min.y + 0.3f) local.y = box.min.y + o.usualHeight;

        Vector3 dir = Vector3.zero;
        dir[bu] = 1f;
        dir = best.transform.TransformDirection(dir);
        if (Vector3.Dot(dir, o.Right) < 0f) dir = -dir;
        // "dir" is where the door's right side must point.
        Quaternion turn = Quaternion.LookRotation(Vector3.Cross(dir, best.transform.up), best.transform.up);
        if (o.sideways) turn *= Quaternion.Euler(0f, 90f, 0f);

        Vector3 to = best.transform.TransformPoint(local);
        if ((to - at).sqrMagnitude < 1e-8f && Quaternion.Angle(turn, o.transform.rotation) < 0.05f) return;
        Undo.RecordObject(o.transform, "Fit into wall");
        o.transform.SetPositionAndRotation(to, turn);
        PrefabUtility.RecordPrefabInstancePropertyModifications(o.transform);
    }

    // ---------- Cutting ----------

    private struct V { public Vector3 p, n; public Vector2 t; }

    private static void Cut(HomeWall wall, List<Hole> holes, int u, int w)
    {
        if (wall.cutPieces != null) Object.DestroyImmediate(wall.cutPieces.gameObject);
        wall.cutPieces = null;
        List<MeshFilter> sources = Sources(wall).ToList();
        List<BoxCollider> solid = wall.GetComponentsInChildren<BoxCollider>(true).ToList();

        foreach (MeshFilter f in sources) if (f.TryGetComponent(out MeshRenderer r)) Enable(r, holes.Count == 0);
        foreach (BoxCollider c in solid) if (c.enabled != (holes.Count == 0)) { c.enabled = holes.Count == 0; Changed(c); }
        if (holes.Count == 0) return;

        Transform pieces = new GameObject(PiecesName).transform;
        pieces.SetParent(wall.transform, false);
        pieces.gameObject.layer = wall.gameObject.layer;
        wall.cutPieces = pieces;

        // The biggest part is the wall itself. It also gets the inside faces of the hole.
        MeshFilter main = sources.OrderByDescending(f => { Vector3 s = BoxIn(wall.transform, f.transform, f.sharedMesh.bounds).size; return (s.x + .01f) * (s.y + .01f) * (s.z + .01f); }).First();
        foreach (MeshFilter f in sources)
        {
            Mesh mesh = CutMesh(wall.transform, f, holes, u, w, f == main);
            if (mesh == null) continue;
            GameObject go = new GameObject(f.name);
            go.transform.SetParent(pieces, false);
            go.layer = f.gameObject.layer;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer to = go.AddComponent<MeshRenderer>(), from = f.GetComponent<MeshRenderer>();
            to.sharedMaterials = from.sharedMaterials;
            to.shadowCastingMode = from.shadowCastingMode;
        }

        foreach (BoxCollider c in solid)
        {
            List<Bounds> boxes = new List<Bounds> { BoxIn(wall.transform, c.transform, new Bounds(c.center, c.size)) };
            foreach (Hole h in holes) boxes = boxes.SelectMany(x => Without(x, h, u)).ToList();
            foreach (Bounds x in boxes)
            {
                BoxCollider part = pieces.gameObject.AddComponent<BoxCollider>();
                part.center = x.center;
                part.size = x.size;
            }
        }
    }

    private static void Enable(Renderer r, bool on) { if (r.enabled == on) return; r.enabled = on; Changed(r); }
    private static void Changed(Object o) { EditorUtility.SetDirty(o); PrefabUtility.RecordPrefabInstancePropertyModifications(o); }

    private static IEnumerable<Bounds> Without(Bounds b, Hole h, int u)
    {
        Vector3 lo = b.min, hi = b.max;
        if (h.u1 <= lo[u] || h.u0 >= hi[u] || h.v1 <= lo.y || h.v0 >= hi.y) { yield return b; yield break; }
        if (h.u0 > lo[u]) { Vector3 m = hi; m[u] = h.u0; yield return Box(lo, m); }
        if (h.u1 < hi[u]) { Vector3 m = lo; m[u] = h.u1; yield return Box(m, hi); }
        lo[u] = Mathf.Max(lo[u], h.u0);
        hi[u] = Mathf.Min(hi[u], h.u1);
        if (h.v0 > lo.y) { Vector3 m = hi; m.y = h.v0; yield return Box(lo, m); }
        if (h.v1 < hi.y) { Vector3 m = lo; m.y = h.v1; yield return Box(m, hi); }
    }

    private static Bounds Box(Vector3 lo, Vector3 hi) { Bounds b = new Bounds(); b.SetMinMax(lo, hi); return b; }

    /// Copies the mesh into the wall's space and removes everything inside the holes.
    private static Mesh CutMesh(Transform wall, MeshFilter source, List<Hole> holes, int u, int w, bool addSides)
    {
        Mesh from = source.sharedMesh;
        Matrix4x4 m = wall.worldToLocalMatrix * source.transform.localToWorldMatrix;
        Matrix4x4 forNormals = m.inverse.transpose;
        bool mirrored = m.determinant < 0f;
        Vector3[] p = from.vertices, n = from.normals;
        Vector2[] t = from.uv;
        List<V> outV = new List<V>();
        List<List<int>> outT = new List<List<int>>();

        for (int sub = 0; sub < from.subMeshCount; sub++)
        {
            List<int> tris = new List<int>();
            outT.Add(tris);
            if (from.GetTopology(sub) != MeshTopology.Triangles) continue;
            int[] idx = from.GetTriangles(sub);
            for (int i = 0; i < idx.Length; i += 3)
            {
                List<V> tri = new List<V>(3);
                for (int k = 0; k < 3; k++)
                {
                    int q = idx[i + (mirrored ? 2 - k : k)];
                    tri.Add(new V { p = m.MultiplyPoint3x4(p[q]), n = n.Length > 0 ? forNormals.MultiplyVector(n[q]).normalized : Vector3.up, t = t.Length > 0 ? t[q] : Vector2.zero });
                }
                List<List<V>> polys = new List<List<V>> { tri };
                foreach (Hole h in holes)
                {
                    List<List<V>> rest = new List<List<V>>();
                    foreach (List<V> poly in polys)
                    {
                        Keep(rest, Clip(poly, u, h.u0, false));
                        Keep(rest, Clip(poly, u, h.u1, true));
                        List<V> between = Clip(Clip(poly, u, h.u0, true), u, h.u1, false);
                        Keep(rest, Clip(between, 1, h.v0, false));
                        Keep(rest, Clip(between, 1, h.v1, true));
                    }
                    polys = rest;
                }
                foreach (List<V> poly in polys)
                {
                    int first = outV.Count;
                    outV.AddRange(poly);
                    for (int k = 2; k < poly.Count; k++) { tris.Add(first); tris.Add(first + k - 1); tris.Add(first + k); }
                }
            }
        }

        if (addSides)
        {
            Bounds b = BoxIn(wall, source.transform, from.bounds);
            foreach (Hole h in holes)
            {
                float u0 = Mathf.Max(h.u0, b.min[u]), u1 = Mathf.Min(h.u1, b.max[u]), v0 = Mathf.Max(h.v0, b.min.y), v1 = Mathf.Min(h.v1, b.max.y);
                if (h.u0 > b.min[u]) Side(outV, outT[0], At(u, w, u0, v0, b.min[w]), At(u, w, u0, v1, b.max[w]), u, w, true, 1f);
                if (h.u1 < b.max[u]) Side(outV, outT[0], At(u, w, u1, v0, b.min[w]), At(u, w, u1, v1, b.max[w]), u, w, true, -1f);
                if (h.v0 > b.min.y) Side(outV, outT[0], At(u, w, u0, v0, b.min[w]), At(u, w, u1, v0, b.max[w]), u, w, false, 1f);
                if (h.v1 < b.max.y) Side(outV, outT[0], At(u, w, u0, v1, b.min[w]), At(u, w, u1, v1, b.max[w]), u, w, false, -1f);
            }
        }
        if (outV.Count == 0) return null;

        Mesh mesh = new Mesh { name = from.name + " (cut)" };
        if (outV.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(outV.Select(x => x.p).ToList());
        mesh.SetNormals(outV.Select(x => x.n).ToList());
        mesh.SetUVs(0, outV.Select(x => x.t).ToList());
        mesh.subMeshCount = outT.Count;
        for (int s = 0; s < outT.Count; s++) mesh.SetTriangles(outT[s], s);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return mesh;
    }

    private static void Keep(List<List<V>> list, List<V> poly) { if (poly.Count >= 3) list.Add(poly); }

    /// Keeps the part of a polygon on one side of a line.
    private static List<V> Clip(List<V> poly, int axis, float at, bool above)
    {
        List<V> result = new List<V>();
        for (int i = 0; i < poly.Count; i++)
        {
            V a = poly[i], b = poly[(i + 1) % poly.Count];
            float da = above ? a.p[axis] - at : at - a.p[axis], db = above ? b.p[axis] - at : at - b.p[axis];
            if (da >= 0f) result.Add(a);
            if ((da > 0f && db < 0f) || (da < 0f && db > 0f))
            {
                float k = da / (da - db);
                result.Add(new V { p = Vector3.Lerp(a.p, b.p, k), n = Vector3.Lerp(a.n, b.n, k).normalized, t = Vector2.Lerp(a.t, b.t, k) });
            }
        }
        // Drop slices without any area, such as a face that only touches the line.
        float area = 0f;
        for (int i = 2; i < result.Count; i++) area += Vector3.Cross(result[i - 1].p - result[0].p, result[i].p - result[0].p).magnitude;
        if (area < 1e-9f) result.Clear();
        return result;
    }

    private static Vector3 At(int u, int w, float a, float v, float c) { Vector3 p = Vector3.zero; p[u] = a; p.y = v; p[w] = c; return p; }

    /// One inside face of the hole. "upright" = left or right side, otherwise top or bottom.
    private static void Side(List<V> v, List<int> t, Vector3 lo, Vector3 hi, int u, int w, bool upright, float facing)
    {
        Vector3 normal = Vector3.zero;
        normal[upright ? u : 1] = facing;
        Vector3 b = lo, d = lo;
        b[upright ? 1 : u] = hi[upright ? 1 : u];
        d[w] = hi[w];
        Vector3 c = b;
        c[w] = hi[w];
        Vector3[] q = { lo, b, c, d };
        if (Vector3.Dot(Vector3.Cross(b - lo, c - lo), normal) < 0f) q = new[] { d, c, b, lo };
        int first = v.Count;
        foreach (Vector3 p in q) v.Add(new V { p = p, n = normal, t = new Vector2(p[w], upright ? p.y : p[u]) });
        t.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
    }
}
