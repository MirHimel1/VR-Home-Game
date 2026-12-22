using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Put this on the PARENT object, then press "Generate Colliders" in the Inspector.
/// Every child that has a mesh gets one or more BoxColliders fitted to its shape.
/// File name must stay AutoBoxColliders.cs. Do NOT put it in an "Editor" folder.
/// </summary>
[DisallowMultipleComponent]
public class AutoBoxColliders : MonoBehaviour
{
    [Tooltip("Rotate a box when that fits the part much better (e.g. a slanted chair back whose transform was frozen in Maya).")]
    public bool tightFit = true;

    [Tooltip("Use several boxes for parts that are not box-shaped (a bed with a headboard, a sofa, a wall with a hole).")]
    public bool splitComplexShapes = true;

    [Tooltip("Treat cups, bowls and other hollow shapes as solid. Steadier for things you pick up. Turn off if something must fit inside.")]
    public bool fillHollows = false;

    [Tooltip("The most boxes one part may be split into.")]
    [Range(2, 40)] public int maxBoxesPerPart = 16;

    [Tooltip("Also process children that are switched off.")]
    public bool includeInactive = false;

    [Tooltip("Leave parts alone if they already have a collider you added yourself.")]
    public bool skipPartsWithCollider = true;

    [Tooltip("Skip parts whose longest side is smaller than this (metres). Good for screws and small details. 0 = keep everything.")]
    [Min(0f)] public float ignoreSmallerThan = 0f;

    [Tooltip("Minimum box thickness (metres), so flat planes still get a usable collider.")]
    [Min(0f)] public float minThickness = 0.01f;

    [Tooltip("Make the generated colliders triggers.")]
    public bool isTrigger = false;

    // What this script created, so Remove never touches your own colliders.
    [SerializeField, HideInInspector] private List<BoxCollider> generatedBoxes = new List<BoxCollider>();
    [SerializeField, HideInInspector] private List<GameObject> generatedHolders = new List<GameObject>();

    private const float TightFitMaxRatio = 0.9f; // rotated box must be at least 10% smaller to be used
    private const int MaxSearchPoints = 1500;

    public int GeneratedCount
    {
        get
        {
            int n = 0;
            foreach (BoxCollider b in generatedBoxes) if (b != null) n++;
            return n;
        }
    }

    public void Generate()
    {
        Clear();

        int tooSmall = 0, alreadyHad = 0;

        foreach (MeshFilter mf in GetComponentsInChildren<MeshFilter>(includeInactive))
        {
            Mesh mesh = mf.sharedMesh;
            if (mesh == null || mesh.vertexCount == 0) continue;

            if (skipPartsWithCollider && mf.GetComponent<Collider>() != null)
            {
                alreadyHad++;
                continue;
            }

            Transform part = mf.transform;
            Vector3 scale = part.lossyScale;
            Vector3 absScale = Abs(scale);
            Bounds bounds = mesh.bounds;

            Vector3 worldSize = Vector3.Scale(bounds.size, absScale);
            if (Mathf.Max(worldSize.x, worldSize.y, worldSize.z) < ignoreSmallerThan)
            {
                tooSmall++;
                continue;
            }

            bool mirrored = scale.x < 0f || scale.y < 0f || scale.z < 0f;

            // A rotated box under a stretched parent would be skewed, so only rotate under uniform scale.
            // At runtime the mesh also needs Read/Write enabled; in edit mode it does not.
            bool canRead = !Application.isPlaying || mesh.isReadable;
            bool canRotate = tightFit && !mirrored && IsUniform(absScale) && canRead;
            Vector3[] verts = canRead ? mesh.vertices : null;

            Quaternion rotation = Quaternion.identity;
            if (canRotate && FindTighterBox(verts, bounds, out Quaternion q, out Bounds b))
            {
                rotation = q;
                bounds = b;
            }

            // One box, or several when the shape is far from a box.
            List<Bounds> boxes = new List<Bounds>();
            if (splitComplexShapes && canRead)
            {
                if (rotation != Quaternion.identity)
                {
                    Quaternion inverse = Quaternion.Inverse(rotation);
                    for (int i = 0; i < verts.Length; i++) verts[i] = inverse * verts[i];
                }
                SplitIntoBoxes(verts, mesh, bounds, absScale, boxes);
            }
            if (boxes.Count == 0) boxes.Add(bounds);

            GameObject target = part.gameObject;
            Vector3 sign = Vector3.one;

            // Rotated and mirrored parts need their own small child object to hold the boxes.
            if (mirrored || rotation != Quaternion.identity)
            {
                target = CreateHolder(part, rotation);
                if (mirrored)
                {
                    // Cancel the negative scale: BoxCollider does not support it.
                    sign = new Vector3(Mathf.Sign(scale.x), Mathf.Sign(scale.y), Mathf.Sign(scale.z));
                    target.transform.localScale = sign;
                }
            }

            foreach (Bounds b2 in boxes)
            {
                BoxCollider box = AddBox(target);
                box.center = Vector3.Scale(b2.center, sign);
                box.size = ApplyMinThickness(b2.size, absScale);
                box.isTrigger = isTrigger;
                generatedBoxes.Add(box);
            }
        }

        MarkDirty();
        Debug.Log($"[AutoBoxColliders] {name}: created {generatedBoxes.Count} box colliders " +
                  $"({generatedHolders.Count} on helper objects). Skipped {alreadyHad} that already had a collider, " +
                  $"{tooSmall} too small.", this);
    }

    public void Clear()
    {
        RecordUndo();
        foreach (GameObject go in generatedHolders) if (go != null) Remove(go);
        foreach (BoxCollider box in generatedBoxes) if (box != null) Remove(box);
        generatedHolders.Clear();
        generatedBoxes.Clear();
        MarkDirty();
    }

    // ---------- Box fitting ----------

    /// Tries many rotations and keeps the one that gives the smallest box.
    private static bool FindTighterBox(Vector3[] verts, Bounds plain, out Quaternion bestRot, out Bounds bestBounds)
    {
        bestRot = Quaternion.identity;
        bestBounds = plain;

        // Small padding so that flat parts do not all score a volume of zero.
        float pad = Mathf.Max(plain.size.x, plain.size.y, plain.size.z) * 0.01f;
        if (pad <= 0f) return false;

        int step = Mathf.Max(1, Mathf.CeilToInt(verts.Length / (float)MaxSearchPoints));
        float best = PaddedVolume(RotatedBounds(verts, bestRot, step).size, pad);

        // Coarse search. A box repeats every 90 degrees, so 0-75 covers every case.
        for (int x = 0; x < 90; x += 15)
        for (int y = 0; y < 90; y += 15)
        for (int z = 0; z < 90; z += 15)
            TryRotation(Quaternion.Euler(x, y, z), verts, step, pad, ref best, ref bestRot);

        // Fine search around the best one found.
        for (float angle = 8f; angle > 0.05f; angle *= 0.5f)
        {
            bool improved = true;
            for (int guard = 0; improved && guard < 20; guard++)
            {
                improved = false;
                Quaternion from = bestRot;
                for (int axis = 0; axis < 3; axis++)
                {
                    Vector3 dir = Vector3.zero;
                    dir[axis] = 1f;
                    improved |= TryRotation(from * Quaternion.AngleAxis(angle, dir), verts, step, pad, ref best, ref bestRot);
                    improved |= TryRotation(from * Quaternion.AngleAxis(-angle, dir), verts, step, pad, ref best, ref bestRot);
                }
            }
        }

        // Final box uses every vertex, so nothing sticks out.
        Bounds full = RotatedBounds(verts, bestRot, 1);
        if (PaddedVolume(full.size, pad) > PaddedVolume(plain.size, pad) * TightFitMaxRatio)
        {
            bestRot = Quaternion.identity;
            return false;
        }

        bestBounds = full;
        return true;
    }

    private static bool TryRotation(Quaternion q, Vector3[] verts, int step, float pad, ref float best, ref Quaternion bestRot)
    {
        float volume = PaddedVolume(RotatedBounds(verts, q, step).size, pad);
        if (volume >= best * 0.99999f) return false;
        best = volume;
        bestRot = q;
        return true;
    }

    private static Bounds RotatedBounds(Vector3[] verts, Quaternion q, int step)
    {
        Quaternion inverse = Quaternion.Inverse(q);
        Vector3 min = inverse * verts[0];
        Vector3 max = min;
        for (int i = step; i < verts.Length; i += step)
        {
            Vector3 p = inverse * verts[i];
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }
        Bounds b = new Bounds();
        b.SetMinMax(min, max);
        return b;
    }

    private static float PaddedVolume(Vector3 s, float pad)
    {
        return (s.x + pad) * (s.y + pad) * (s.z + pad);
    }

    // ---------- Splitting a shape into several boxes ----------

    /// Fills the shape with small cells, then covers the solid cells with as few boxes as possible.
    /// Leaves "result" empty when one box already fits well.
    private void SplitIntoBoxes(Vector3[] p, Mesh mesh, Bounds b, Vector3 absScale, List<Bounds> result)
    {
        const int Res = 24;
        Vector3 world = Vector3.Scale(b.size, absScale);
        float longest = Mathf.Max(world.x, world.y, world.z);
        if (longest <= 1e-6f) return;

        int[] n = new int[3];
        Vector3 cs = Vector3.zero;
        for (int a = 0; a < 3; a++)
        {
            n[a] = Mathf.Clamp(Mathf.RoundToInt(world[a] / longest * Res), 1, Res);
            cs[a] = Mathf.Max(b.size[a] / n[a], 1e-7f);
        }
        int nx = n[0], ny = n[1], nz = n[2], total = nx * ny * nz;
        System.Func<int, int, int, int> id = (x, y, z) => x + nx * (y + ny * z);

        bool[] surface = new bool[total];
        Vector3[] lo = new Vector3[total], hi = new Vector3[total];

        // 1. Mark every cell the surface passes through.
        for (int sub = 0; sub < mesh.subMeshCount; sub++)
        {
            if (mesh.GetTopology(sub) != MeshTopology.Triangles) continue;
            int[] t = mesh.GetTriangles(sub);
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                Vector3 A = ToCells(p[t[i]], b.min, cs), B = ToCells(p[t[i + 1]], b.min, cs), C = ToCells(p[t[i + 2]], b.min, cs);
                Vector3 e1 = B - A, e2 = C - A;
                Vector3 inward = Vector3.Cross(e1, e2);
                inward = inward.sqrMagnitude > 1e-12f ? inward.normalized * -0.02f : Vector3.zero;
                float len = Mathf.Max(e1.magnitude, e2.magnitude, (e2 - e1).magnitude);
                int steps = Mathf.Clamp(Mathf.CeilToInt(len * 2f), 1, Res * 4);
                for (int u = 0; u <= steps; u++)
                for (int v = 0; v <= steps - u; v++)
                {
                    Vector3 q = A + e1 * (u / (float)steps) + e2 * (v / (float)steps);
                    Vector3 c = q + inward;
                    int k = id(Mathf.Clamp((int)c.x, 0, nx - 1), Mathf.Clamp((int)c.y, 0, ny - 1), Mathf.Clamp((int)c.z, 0, nz - 1));
                    if (!surface[k]) { surface[k] = true; lo[k] = q; hi[k] = q; }
                    else { lo[k] = Vector3.Min(lo[k], q); hi[k] = Vector3.Max(hi[k], q); }
                }
            }
        }

        // 2. Everything that cannot be reached from outside is solid.
        bool[] outside = new bool[total];
        Stack<int> open = new Stack<int>();
        for (int z = 0; z < nz; z++) for (int y = 0; y < ny; y++) for (int x = 0; x < nx; x++)
        {
            bool edge = x == 0 || y == 0 || z == 0 || x == nx - 1 || y == ny - 1 || z == nz - 1;
            int k = id(x, y, z);
            if (edge && !surface[k]) { outside[k] = true; open.Push(k); }
        }
        while (open.Count > 0)
        {
            int k = open.Pop();
            int x = k % nx, y = k / nx % ny, z = k / (nx * ny);
            for (int d = 0; d < 6; d++)
            {
                int X = x + (d == 0 ? 1 : d == 1 ? -1 : 0), Y = y + (d == 2 ? 1 : d == 3 ? -1 : 0), Z = z + (d == 4 ? 1 : d == 5 ? -1 : 0);
                if (X < 0 || Y < 0 || Z < 0 || X >= nx || Y >= ny || Z >= nz) continue;
                int m = id(X, Y, Z);
                if (surface[m] || outside[m]) continue;
                outside[m] = true;
                open.Push(m);
            }
        }
        bool[] solid = new bool[total];
        for (int k = 0; k < total; k++) solid[k] = !outside[k];
        if (fillHollows)
        {
            for (int z = 0; z < nz; z++) for (int x = 0; x < nx; x++)
            {
                int low = 0, high = ny - 1;
                while (low < ny && !solid[id(x, low, z)]) low++;
                while (high > low && !solid[id(x, high, z)]) high--;
                for (int y = low; y <= high; y++) solid[id(x, y, z)] = true;
            }
        }
        int solidCount = 0;
        for (int k = 0; k < total; k++) if (solid[k]) solidCount++;
        if (solidCount == 0 || solidCount > total * 0.88f) return;

        // 3. Repeatedly take the box that covers the most cells not covered yet.
        int[] solidSum = Sums(solid, nx, ny, nz);
        bool[] left = (bool[])solid.Clone();
        int stopBelow = Mathf.Max(1, solidCount / 200);
        while (result.Count < maxBoxesPerPart)
        {
            int[] leftSum = Sums(left, nx, ny, nz);
            int bestGain = 0;
            int[] best = null;
            for (int z = 0; z < nz; z++) for (int y = 0; y < ny; y++) for (int x = 0; x < nx; x++)
            {
                if (!left[id(x, y, z)]) continue;
                for (int first = 0; first < 3; first++)
                {
                    int[] r = { x, y, z, x, y, z }; // min xyz, max xyz
                    for (int o = 0; o < 3; o++)
                    {
                        int a = (first + o) % 3;
                        while (r[a] > 0 && SlabSolid(solidSum, r, a, r[a] - 1, nx, ny, nz)) r[a]--;
                        while (r[a + 3] < n[a] - 1 && SlabSolid(solidSum, r, a, r[a + 3] + 1, nx, ny, nz)) r[a + 3]++;
                    }
                    int gain = Count(leftSum, r, nx, ny);
                    if (gain > bestGain) { bestGain = gain; best = r; }
                }
            }
            if (best == null || (bestGain < stopBelow && result.Count > 0)) break;

            for (int z = best[2]; z <= best[5]; z++) for (int y = best[1]; y <= best[4]; y++) for (int x = best[0]; x <= best[3]; x++)
                left[id(x, y, z)] = false;

            // 4. Move each face from the cell edge to where the surface really is.
            Vector3 min = Vector3.zero, max = Vector3.zero;
            for (int a = 0; a < 3; a++)
            {
                min[a] = Face(best, a, false, n, solid, surface, lo, hi);
                max[a] = Face(best, a, true, n, solid, surface, lo, hi);
                if (max[a] < min[a]) { min[a] = best[a]; max[a] = best[a + 3] + 1; }
                min[a] = b.min[a] + min[a] * cs[a];
                max[a] = b.min[a] + max[a] * cs[a];
            }
            Bounds box = new Bounds();
            box.SetMinMax(min, max);
            result.Add(box);
        }
    }

    private static Vector3 ToCells(Vector3 v, Vector3 min, Vector3 cs)
    {
        v -= min;
        return new Vector3(v.x / cs.x, v.y / cs.y, v.z / cs.z);
    }

    /// Middle value of the surface position over the cells on this side that are open to the air.
    private static float Face(int[] r, int axis, bool top, int[] n, bool[] solid, bool[] surface, Vector3[] lo, Vector3[] hi)
    {
        int layer = top ? r[axis + 3] : r[axis];
        int next = top ? layer + 1 : layer - 1;
        int a1 = (axis + 1) % 3, a2 = (axis + 2) % 3;
        List<float> found = new List<float>();
        int[] c = new int[3];
        for (c[a1] = r[a1]; c[a1] <= r[a1 + 3]; c[a1]++)
        for (c[a2] = r[a2]; c[a2] <= r[a2 + 3]; c[a2]++)
        {
            c[axis] = next;
            if (next >= 0 && next < n[axis] && solid[c[0] + n[0] * (c[1] + n[1] * c[2])]) continue;
            c[axis] = layer;
            int k = c[0] + n[0] * (c[1] + n[1] * c[2]);
            if (surface[k]) found.Add(top ? hi[k][axis] : lo[k][axis]);
        }
        if (found.Count == 0) return top ? layer + 1 : layer;
        found.Sort();
        return found[found.Count / 2];
    }

    private static int[] Sums(bool[] g, int nx, int ny, int nz)
    {
        int sx = nx + 1, sy = ny + 1;
        int[] s = new int[sx * sy * (nz + 1)];
        for (int z = 1; z <= nz; z++) for (int y = 1; y <= ny; y++) for (int x = 1; x <= nx; x++)
            s[x + sx * (y + sy * z)] = (g[x - 1 + nx * (y - 1 + ny * (z - 1))] ? 1 : 0)
                + s[x - 1 + sx * (y + sy * z)] + s[x + sx * (y - 1 + sy * z)] + s[x + sx * (y + sy * (z - 1))]
                - s[x - 1 + sx * (y - 1 + sy * z)] - s[x - 1 + sx * (y + sy * (z - 1))] - s[x + sx * (y - 1 + sy * (z - 1))]
                + s[x - 1 + sx * (y - 1 + sy * (z - 1))];
        return s;
    }

    private static int Count(int[] s, int[] r, int nx, int ny)
    {
        int sx = nx + 1, sy = ny + 1;
        int x0 = r[0], y0 = r[1], z0 = r[2], x1 = r[3] + 1, y1 = r[4] + 1, z1 = r[5] + 1;
        return s[x1 + sx * (y1 + sy * z1)] - s[x0 + sx * (y1 + sy * z1)] - s[x1 + sx * (y0 + sy * z1)] - s[x1 + sx * (y1 + sy * z0)]
             + s[x0 + sx * (y0 + sy * z1)] + s[x0 + sx * (y1 + sy * z0)] + s[x1 + sx * (y0 + sy * z0)] - s[x0 + sx * (y0 + sy * z0)];
    }

    private static bool SlabSolid(int[] s, int[] r, int axis, int layer, int nx, int ny, int nz)
    {
        int keepMin = r[axis], keepMax = r[axis + 3];
        r[axis] = layer;
        r[axis + 3] = layer;
        int want = (r[3] - r[0] + 1) * (r[4] - r[1] + 1) * (r[5] - r[2] + 1);
        bool ok = Count(s, r, nx, ny) == want;
        r[axis] = keepMin;
        r[axis + 3] = keepMax;
        return ok;
    }

    private Vector3 ApplyMinThickness(Vector3 size, Vector3 absScale)
    {
        for (int i = 0; i < 3; i++)
            if (absScale[i] > 1e-6f)
                size[i] = Mathf.Max(size[i], minThickness / absScale[i]);
        return size;
    }

    private static Vector3 Abs(Vector3 v)
    {
        return new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
    }

    private static bool IsUniform(Vector3 s)
    {
        float max = Mathf.Max(s.x, s.y, s.z);
        float min = Mathf.Min(s.x, s.y, s.z);
        return max - min <= max * 0.01f;
    }

    // ---------- Create / remove (with Undo in the editor) ----------

    private GameObject CreateHolder(Transform part, Quaternion rotation)
    {
        GameObject go = new GameObject(part.name + "_BoxCollider");
        go.layer = part.gameObject.layer;
        go.isStatic = part.gameObject.isStatic;
        go.transform.SetParent(part, false);
        go.transform.localRotation = rotation;
#if UNITY_EDITOR
        if (!Application.isPlaying) Undo.RegisterCreatedObjectUndo(go, "Generate Colliders");
#endif
        generatedHolders.Add(go);
        return go;
    }

    private static BoxCollider AddBox(GameObject go)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) return Undo.AddComponent<BoxCollider>(go);
#endif
        return go.AddComponent<BoxCollider>();
    }

    private static void Remove(Object obj)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            Undo.DestroyObjectImmediate(obj);
            return;
        }
#endif
        // Immediate, so that Generate can run again in the same frame.
        DestroyImmediate(obj);
    }

    private void RecordUndo()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) Undo.RecordObject(this, "Auto Box Colliders");
#endif
    }

    private void MarkDirty()
    {
#if UNITY_EDITOR
        if (Application.isPlaying) return;
        EditorUtility.SetDirty(this);
        PrefabUtility.RecordPrefabInstancePropertyModifications(this);
#endif
    }
}

#if UNITY_EDITOR
[CustomEditor(typeof(AutoBoxColliders)), CanEditMultipleObjects]
public class AutoBoxCollidersEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();

        if (GUILayout.Button("Generate Colliders", GUILayout.Height(32)))
            foreach (Object t in targets) ((AutoBoxColliders)t).Generate();

        if (GUILayout.Button("Remove Generated Colliders"))
            foreach (Object t in targets) ((AutoBoxColliders)t).Clear();

        if (targets.Length == 1)
            EditorGUILayout.HelpBox($"Generated boxes: {((AutoBoxColliders)target).GeneratedCount}", MessageType.Info);
    }
}
#endif
