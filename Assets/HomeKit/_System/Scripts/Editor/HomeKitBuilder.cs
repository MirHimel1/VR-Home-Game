using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

/// <summary>
/// Turns every model in 1_DropModelsHere into a finished prefab in Assets/Prefabs.
/// The folder decides what the item becomes:
///   .../Movable/        colliders + Rigidbody + VR grab
///   House_Structure/    walls, floors, ceilings, doors, windows (doors cut their own hole)
///   Door_Interactive/   colliders + hinge + HomeDoor
///   anything else       colliders only, never moves
/// Runs by itself when a model is added. Menu: Tools > HomeKit.
/// </summary>
public static class HomeKitBuilder
{
    public const string Root = "Assets/HomeKit";
    public const string Drop = Root + "/1_DropModelsHere";
    public const string Ready = "Assets/Prefabs";
    public const string Catalog = Root + "/0_StartHere/Catalog.json";
    public const string Structure = "House_Structure"; // walls, floors, ceilings, doors and windows live here
    public const string DoorFolder = "Door_Interactive";

    public static readonly string[] SimpleFolders = { "Wall", "Floor", "Ceiling", "Window", "Curtain", DoorFolder };
    public static readonly string[] RoomFolders = { "LivingRoom", "Kitchen", "Bedroom", "Bathroom", "Decoration" };

    private static readonly string[] ModelTypes = { ".fbx", ".obj", ".dae", ".blend", ".glb", ".gltf", ".prefab" };
    private static readonly string[] UselessNames = { "scene", "model", "source", "untitled", "object", "mesh", "export", "final", "asset", "default" };

    // word in the name, longest side in metres, weight in kg (0 = not a movable thing)
    private static readonly (string word, float size, float kg)[] Known =
    {
        ("nightstand", .6f, 0), ("bedside", .6f, 0), ("bed", 2.1f, 0), ("wardrobe", 2.1f, 0), ("closet", 2.1f, 0), ("dresser", 1.2f, 0),
        ("armchair", .95f, 0), ("officechair", 1.15f, 0), ("chair", .95f, 0), ("stool", .7f, 0), ("sofa", 2.1f, 0), ("couch", 2.1f, 0),
        ("coffeetable", 1.1f, 0), ("coffee_table", 1.1f, 0), ("diningtable", 1.6f, 0), ("table", 1.4f, 0), ("desk", 1.4f, 0),
        ("bookshelf", 1.8f, 0), ("shelf", 1.5f, 0), ("tvstand", 1.6f, 0), ("tv", 1.3f, 0), ("television", 1.3f, 0), ("rug", 3f, 0), ("carpet", 3f, 0),
        ("fridge", 1.8f, 0), ("refrigerator", 1.8f, 0), ("stove", .9f, 0), ("oven", .9f, 0), ("counter", 1.2f, 0), ("cabinet", .9f, 0), ("microwave", .5f, 0),
        ("toilet_roll", .11f, .12f), ("toiletroll", .11f, .12f), ("toilet", .8f, 0), ("bathtub", 1.7f, 0), ("shower", 2.1f, 0), ("sink", .85f, 0), ("mirror", .8f, 0),
        ("floorlamp", 1.6f, 0), ("ceilinglight", .5f, 0), ("lamp", .5f, 0), ("curtain", 2.2f, 0), ("window", 1.2f, 0), ("door", 2.1f, 0),
        ("plate", .26f, .5f), ("bowl", .16f, .35f), ("glass", .14f, .25f), ("mug", .12f, .35f), ("cup", .11f, .3f), ("jug", .24f, .9f), ("pitcher", .24f, .9f),
        ("fork", .19f, .05f), ("spoon", .19f, .05f), ("knife", .28f, .15f), ("bottle", .24f, .5f), ("frying", .46f, 1.2f), ("pan", .46f, 1.2f), ("pot", .32f, 1.5f), ("kettle", .24f, 1f),
        ("apple", .08f, .18f), ("banana", .19f, .12f), ("bread", .28f, .5f),
        ("pillow", .65f, .7f), ("cushion", .45f, .5f), ("alarm", .13f, .25f), ("watch", .09f, .1f), ("book", .22f, .4f), ("laptop", .35f, 1.6f),
        ("remote", .18f, .15f), ("phone", .15f, .2f), ("pen", .14f, .02f), ("toothbrush", .19f, .03f), ("soap", .18f, .35f), ("towel", .7f, .4f), ("vase", .3f, .9f),
    };

    // ---------- Menu ----------

    [MenuItem("Tools/HomeKit/Build Prefabs", priority = 0)]
    public static void BuildAll()
    {
        List<string> models = AssetDatabase.FindAssets("t:GameObject", new[] { Drop })
            .Select(AssetDatabase.GUIDToAssetPath).Where(IsModel).Distinct().ToList();
        BuildMany(models);
        Debug.Log($"[HomeKit] Checked {models.Count} model(s) in 1_DropModelsHere.");
    }

    [MenuItem("Tools/HomeKit/Update Catalog", priority = 1)]
    public static void UpdateCatalog() => WriteCatalog();

    public static bool IsModel(string path)
    {
        return path.StartsWith(Drop + "/") && ModelTypes.Contains(Path.GetExtension(path).ToLowerInvariant());
    }

    public static void BuildMany(IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            try { BuildModel(path); }
            catch (System.Exception e) { Debug.LogError($"[HomeKit] Could not build {path}: {e}"); }
        }
        WriteCatalog();
    }

    // ---------- One model -> one prefab ----------

    /// The true longest side in metres of a whole model file, when the importer knows it.
    public static readonly Dictionary<string, float> RealLongest = new Dictionary<string, float>();

    /// Builds one prefab, or several when a Poly Haven file holds a set of separate things.
    public static List<string> BuildModel(string path)
    {
        List<string> made = new List<string>();
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null) return made;
        List<HashSet<string>> sets = path.Contains(PolyHaven.Mark) ? FindSets(asset, PolyHaven.OptionsFor(path)) : new List<HashSet<string>> { null };
        for (int i = 0; i < sets.Count; i++)
        {
            string target = BuildPart(path, asset, sets[i], sets.Count > 1 ? ((char)('A' + i)).ToString() : "");
            if (target != null) made.Add(target);
        }
        return made;
    }

    /// Groups the pieces of a model that stand on or in each other. Pieces that stand apart are separate things.
    private static List<HashSet<string>> FindSets(GameObject asset, PolyHaven.Options wish)
    {
        GameObject copy = Object.Instantiate(asset);
        List<(string path, Bounds b)> pieces = copy.GetComponentsInChildren<MeshRenderer>()
            .Where(x => !LowerLod.IsMatch(x.name)).Select(x => (PathOf(x.transform, copy.transform), x.bounds)).ToList();
        Object.DestroyImmediate(copy);

        List<(HashSet<string> names, Bounds b)> sets = pieces.Select(x => (new HashSet<string> { x.path }, x.b)).ToList();
        for (bool changed = true; changed;)
        {
            changed = false;
            for (int i = 0; i < sets.Count && !changed; i++)
            for (int j = i + 1; j < sets.Count && !changed; j++)
            {
                Bounds a = sets[i].b, c = sets[j].b;
                float big = Mathf.Max(Longest(a), Longest(c)), small = Mathf.Min(Longest(a), Longest(c));
                // Small pieces that nearly touch something bigger belong to it.
                float gap = small < big * 0.35f ? 0.02f : -0.001f;
                bool touch = a.min.x < c.max.x + gap && c.min.x < a.max.x + gap && a.min.z < c.max.z + gap && c.min.z < a.max.z + gap
                             && (!wish.loose || (a.min.y < c.max.y + gap && c.min.y < a.max.y + gap));
                if (!touch) continue;
                a.Encapsulate(c);
                sets[i].names.UnionWith(sets[j].names);
                sets[i] = (sets[i].names, a);
                sets.RemoveAt(j);
                changed = true;
            }
        }
        if (sets.Count > 26 || sets.Count == 0) return new List<HashSet<string>> { new HashSet<string>(pieces.Select(x => x.path)) };
        return sets.OrderBy(x => x.b.center.x).ThenBy(x => x.b.center.z).Take(wish.most).Select(x => x.names).ToList();
    }

    private static readonly Regex LowerLod = new Regex("_LOD[1-9]", RegexOptions.IgnoreCase);
    private static float Longest(Bounds b) => Mathf.Max(b.size.x, b.size.y, b.size.z);

    // Position in the hierarchy, because names inside a model can repeat.
    private static string PathOf(Transform t, Transform root) => t == root ? "" : PathOf(t.parent, root) + "/" + t.GetSiblingIndex();

    private static string BuildPart(string path, GameObject asset, HashSet<string> only, string part)
    {

        string[] parts = path.Substring(Drop.Length + 1).Split('/');
        if (parts.Length < 2)
        {
            Debug.LogWarning($"[HomeKit] {parts[0]} is not in a folder. Put it in Wall, Kitchen/Movable and so on.", asset);
            return null;
        }
        if (parts[0] == Structure && parts.Length > 2) parts = parts.Skip(1).ToArray();
        string category = parts[0];
        HomeItem.Kind kind = category == DoorFolder ? HomeItem.Kind.Interactive
            : parts.Skip(1).Take(parts.Length - 2).Contains("Movable") ? HomeItem.Kind.Movable
            : HomeItem.Kind.Stationary;

        string folder = FolderFor(category, kind);
        string guid = AssetDatabase.AssetPathToGUID(path);
        string itemName = CleanName(path, parts) + (part == "" ? "" : "_" + part);
        if (kind == HomeItem.Kind.Interactive && !itemName.StartsWith("Interactive_")) itemName = "Interactive_" + itemName;

        // Already built once? Then update that same prefab, so rooms that use it change too.
        string target = AssetDatabase.FindAssets("t:Prefab", new[] { Ready }).Select(AssetDatabase.GUIDToAssetPath)
            .FirstOrDefault(p => ItemOf(p) is HomeItem i && i.sourceGuid == guid && (i.sourcePart ?? "") == part);
        if (target != null && Path.GetDirectoryName(target).Replace('\\', '/') != folder)
        {
            MakeFolder(folder);
            string moved = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + Path.GetFileName(target));
            if (AssetDatabase.MoveAsset(target, moved) == "") target = moved;
        }
        if (target == null)
        {
            target = folder + "/" + itemName + ".prefab";
            HomeItem there = ItemOf(target);
            // A placeholder with the same name is replaced. Another real model is not.
            if (there != null && !there.isPlaceholder) target = AssetDatabase.GenerateUniqueAssetPath(target).Replace(" ", "_");
        }

        HomeItem old = ItemOf(target);
        bool keep = old != null && !old.isPlaceholder;

        GameObject root = new GameObject(Path.GetFileNameWithoutExtension(target));
        try
        {
            HomeItem item = root.AddComponent<HomeItem>();
            item.kind = kind;
            item.category = category;
            item.sourceGuid = guid;
            item.sourcePart = part;
            if (keep) { item.realSize = old.realSize; item.weight = old.weight; item.turnModel = old.turnModel; }

            GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.transform.SetParent(root.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.Euler(item.turnModel) * model.transform.localRotation;
            if (kind == HomeItem.Kind.Interactive || only != null) PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            Strip(model);

            if (model.GetComponentsInChildren<SkinnedMeshRenderer>().Length > 0)
                Debug.LogWarning($"[HomeKit] {root.name} has rigged (skinned) meshes. Those get no colliders.", asset);

            if (only != null)
            {
                float whole = Longest(BoundsOf(model));
                foreach (LODGroup g in model.GetComponentsInChildren<LODGroup>(true)) Object.DestroyImmediate(g);
                List<GameObject> drop = model.GetComponentsInChildren<MeshRenderer>(true).Where(x => !only.Contains(PathOf(x.transform, model.transform))).Select(x => x.gameObject).ToList();
                foreach (GameObject g in drop) { Object.DestroyImmediate(g.GetComponent<MeshRenderer>()); Object.DestroyImmediate(g.GetComponent<MeshFilter>()); }
                foreach (GameObject g in drop) if (g != null && g != model && g.GetComponentsInChildren<MeshRenderer>(true).Length == 0) Object.DestroyImmediate(g);
                if (item.realSize <= 0f)
                {
                    // Trust the file, unless its measurements on Poly Haven say something else.
                    float factor = RealLongest.TryGetValue(path, out float real) && whole > 0f ? real / whole : 1f;
                    if (Mathf.Abs(factor - 1f) < 0.1f) factor = 1f;
                    item.realSize = Longest(BoundsOf(root)) * factor;
                }
            }

            FitSize(root, model.transform, item, path);
            Finish(root, item);
            Save(root, target);
        }
        finally { Object.DestroyImmediate(root); }

        Debug.Log($"[HomeKit] {Path.GetFileName(path)} -> {target}", AssetDatabase.LoadAssetAtPath<GameObject>(target));
        return target;
    }

    public static string FolderFor(string category, HomeItem.Kind kind)
    {
        if (kind == HomeItem.Kind.Movable) return $"{Ready}/{category}/Movable";
        if (SimpleFolders.Contains(category)) return $"{Ready}/{Structure}";
        return RoomFolders.Contains(category) ? $"{Ready}/{category}/Stationary" : $"{Ready}/{category}";
    }

    /// Adds everything the item needs. The model must already be a child with the right size.
    public static void Finish(GameObject root, HomeItem item)
    {
        PutOnFloor(root, item.category == "Floor");

        Transform hinge = item.kind == HomeItem.Kind.Interactive ? MakeHinge(root) : null;

        bool seat = item.kind == HomeItem.Kind.Movable && Regex.IsMatch(root.name, "chair|stool", RegexOptions.IgnoreCase);
        AutoBoxColliders boxes = root.AddComponent<AutoBoxColliders>();
        int pieces = Mathf.Max(1, root.GetComponentsInChildren<MeshFilter>().Length);
        boxes.maxBoxesPerPart = Mathf.Clamp(60 / pieces, 2, item.kind == HomeItem.Kind.Movable && !seat ? 10 : 22);
        if (pieces > 6) boxes.ignoreSmallerThan = Longest(BoundsOf(root)) * 0.08f; // screws, knobs, cables
        boxes.fillHollows = item.kind == HomeItem.Kind.Movable;
        boxes.minThickness = item.kind == HomeItem.Kind.Movable ? 0.01f : 0.02f;
        boxes.Generate();
        if (seat) AddFeet(root);

        if (item.kind == HomeItem.Kind.Movable) MakeMovable(root, item);
        else if (item.kind == HomeItem.Kind.Interactive) MakeDoor(root, hinge);
        else { MakeStationary(root, item); MakeOpeners(root); }

        if (item.category == "Wall") root.AddComponent<HomeWall>();
        if (item.category == DoorFolder || item.category == "Window")
        {
            // The hole is a little smaller than the frame, so the frame covers its edge.
            Bounds b = FrameBounds(root);
            WallOpening hole = root.AddComponent<WallOpening>();
            hole.sideways = b.size.z > b.size.x;
            hole.standsOnFloor = item.category == DoorFolder;
            hole.size = new Vector2(Mathf.Max(b.size.x, b.size.z) - 0.04f, b.size.y - 0.02f);
            if (!hole.standsOnFloor) { hole.bottom = 0.02f; hole.size.y -= 0.02f; } // a window's frame also covers the lower edge
            if (item.category == "Window" && root.GetComponentsInChildren<Renderer>().Any(r => r.sharedMaterials.Any(m => m != null && m.renderQueue >= 3000)))
            {
                // One pane over the whole window, so that nothing slips through between small panes.
                BoxCollider pane = root.AddComponent<BoxCollider>();
                pane.center = root.transform.InverseTransformPoint(b.center);
                pane.size = hole.sideways ? new Vector3(0.03f, b.size.y - 0.08f, b.size.z - 0.08f) : new Vector3(b.size.x - 0.08f, b.size.y - 0.08f, 0.03f);
            }
        }
    }

    /// Thin legs can get lost in the boxes. This puts one small box under each corner, so a chair never sinks or tips over.
    private static void AddFeet(GameObject root)
    {
        List<Vector3> points = new List<Vector3>();
        foreach (MeshFilter f in root.GetComponentsInChildren<MeshFilter>())
        {
            if (f.sharedMesh == null) continue;
            Matrix4x4 m = root.transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
            foreach (Vector3 v in f.sharedMesh.vertices) points.Add(m.MultiplyPoint3x4(v));
        }
        if (points.Count == 0) return;
        float low = points.Min(p => p.y);
        List<Vector3> ground = points.Where(p => p.y < low + 0.03f).ToList();
        Vector3 mid = new Vector3((ground.Min(p => p.x) + ground.Max(p => p.x)) / 2f, 0f, (ground.Min(p => p.z) + ground.Max(p => p.z)) / 2f);
        foreach (IGrouping<int, Vector3> corner in ground.GroupBy(p => (p.x > mid.x ? 1 : 0) + (p.z > mid.z ? 2 : 0)))
        {
            Bounds b = new Bounds(corner.First(), Vector3.zero);
            foreach (Vector3 p in corner) b.Encapsulate(p);
            BoxCollider foot = root.AddComponent<BoxCollider>();
            foot.center = new Vector3(b.center.x, low + 0.05f, b.center.z);
            foot.size = new Vector3(Mathf.Max(b.size.x, 0.025f), 0.1f, Mathf.Max(b.size.z, 0.025f));
        }
    }

    public static void Save(GameObject root, string path)
    {
        MakeFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
        PrefabUtility.SaveAsPrefabAsset(root, path);
    }

    // ---------- Kinds ----------

    private static void MakeStationary(GameObject root, HomeItem item)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic);

        // Floors and rugs can be teleported to.
        string n = root.name.ToLowerInvariant();
        if (item.category == "Floor" || n.Contains("rug") || n.Contains("carpet"))
        {
            TeleportationArea area = root.AddComponent<TeleportationArea>();
            area.interactionLayers = InteractionLayerMask.GetMask("Teleport");
        }
    }

    private static void MakeMovable(GameObject root, HomeItem item)
    {
        float kg = item.weight;
        if (kg <= 0f) kg = Lookup(root.name).kg;
        if (kg <= 0f) kg = Mathf.Clamp(root.GetComponentsInChildren<BoxCollider>().Sum(BoxVolume) * 250f, 0.05f, 6f);

        Rigidbody body = root.AddComponent<Rigidbody>();
        body.mass = kg;
        body.useGravity = true;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        XRGrabInteractable grab = root.AddComponent<XRGrabInteractable>();
        grab.movementType = XRBaseInteractable.MovementType.VelocityTracking; // does not pass through walls
        grab.useDynamicAttach = true;
        grab.throwOnDetach = true;
        grab.throwVelocityScale = 1.5f;
        grab.farAttachMode = InteractableFarAttachMode.Far; // stays where it is, does not fly to the hand
    }

    private static readonly Regex Opens = new Regex(@"^(Drawer\d+_\d+|.+Drawer\d+|.+Door(L|R|\d*))$");

    /// Doors and drawers that are parts of their own open in the game: fridges, wardrobes, dressers, ovens.
    /// They are found by their name (FridgeDoor, FridgeDoor01, CabinetDoorL, BedDrawer02) and turn around their own pivot.
    private static void MakeOpeners(GameObject root)
    {
        foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>())
        {
            Transform t = r.transform;
            if (!Opens.IsMatch(t.name) || t.parent == null) continue;
            Bounds b = r.bounds;
            Vector3 pivot = t.position, up = Vector3.up, front = Vector3.forward, axis = up;
            bool slides = t.name.Contains("Drawer");
            float side = Mathf.Abs(pivot.x - b.center.x) / Mathf.Max(0.001f, b.size.x), angle = 100f;
            if (!slides && side < 0.3f)
            {
                if (pivot.y - b.min.y < b.size.y * 0.15f) { axis = Vector3.right; angle = 88f; } // an oven door folds down
                else slides = true; // the lower drawer of a fridge
            }
            else if (!slides && Vector3.Cross(new Vector3(b.center.x - pivot.x, 0f, 0f), front).y < 0f) angle = -100f;
            if (slides)
            {
                Vector3 to = pivot - b.center;
                front = Mathf.Abs(to.x) / Mathf.Max(0.001f, b.size.x) > Mathf.Abs(to.z) / Mathf.Max(0.001f, b.size.z) && Mathf.Abs(to.x) > b.size.x * 0.4f ? new Vector3(Mathf.Sign(to.x), 0f, 0f) : Vector3.forward;
                axis = front * Mathf.Min(0.42f, (front.x != 0f ? b.size.x : b.size.z) * 0.75f);
            }

            List<Transform> parts = new List<Transform> { t };
            foreach (Transform o in t.parent) if (o != t && o.name.Contains("Glass") && Vector3.Distance(o.position, pivot) < 0.002f) parts.Add(o);
            foreach (Transform p in parts.SelectMany(p => p.GetComponentsInChildren<Transform>(true))) GameObjectUtility.SetStaticEditorFlags(p.gameObject, 0);

            Rigidbody body = t.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;
            XRSimpleInteractable touch = t.gameObject.AddComponent<XRSimpleInteractable>();
            touch.colliders.Clear();
            touch.colliders.AddRange(t.GetComponentsInChildren<Collider>());
            HomeOpener opener = t.gameObject.AddComponent<HomeOpener>();
            opener.parts = parts.ToArray();
            opener.slides = slides;
            opener.way = slides ? t.parent.InverseTransformVector(axis) : t.parent.InverseTransformDirection(axis);
            opener.openAngle = angle;
            opener.interactable = touch;
        }
    }

    private static float BoxVolume(BoxCollider c)
    {
        Vector3 s = Vector3.Scale(c.size, c.transform.lossyScale);
        return Mathf.Abs(s.x * s.y * s.z);
    }

    private static readonly Regex FrameWords = new Regex("frame|jamb|casing|trim|border|surround|wall", RegexOptions.IgnoreCase);
    private static readonly Regex PanelWords = new Regex("panel|leaf|wing|slab|swing|door", RegexOptions.IgnoreCase);
    private static readonly Regex HandleWords = new Regex("handle|knob|lock|lever", RegexOptions.IgnoreCase);

    /// Finds the swinging part of the door and puts it under a hinge.
    private static Transform MakeHinge(GameObject root)
    {
        List<Renderer> all = root.GetComponentsInChildren<Renderer>().ToList();
        if (all.Count == 0) return null;

        List<Renderer> moving = all.Where(r => !FrameWords.IsMatch(r.name)).ToList();
        if (moving.Count == 0) moving = all.ToList();
        Renderer panel = moving.Where(r => PanelWords.IsMatch(r.name) && !HandleWords.IsMatch(r.name)).OrderByDescending(Face).FirstOrDefault()
                         ?? moving.OrderByDescending(Face).First();
        if (all.Count == 1)
            Debug.LogWarning($"[HomeKit] {root.name} is one single mesh, so its frame swings too. Separate the panel from the frame in Maya for a better door.");

        // Anything that sits on the panel (handles, glass) swings with it.
        Bounds near = panel.bounds;
        near.Expand(0.25f);
        moving = moving.Where(r => r == panel || (near.Contains(r.bounds.center) && r.bounds.size.y <= panel.bounds.size.y * 1.05f)).ToList();

        Bounds p = panel.bounds;
        bool alongX = p.size.x >= p.size.z;
        Renderer handle = all.FirstOrDefault(r => HandleWords.IsMatch(r.name));
        float side = -1f; // hinge on the left unless the handle is there
        if (handle != null)
        {
            float offset = alongX ? handle.bounds.center.x - p.center.x : handle.bounds.center.z - p.center.z;
            if (offset < 0f) side = 1f;
        }

        Transform hinge = new GameObject("Hinge").transform;
        hinge.SetParent(root.transform, false);
        hinge.position = alongX
            ? new Vector3(p.center.x + side * p.extents.x, p.min.y, p.center.z)
            : new Vector3(p.center.x, p.min.y, p.center.z + side * p.extents.z);
        foreach (Renderer r in moving)
            if (!moving.Any(o => o != r && r.transform.IsChildOf(o.transform))) r.transform.SetParent(hinge, true);
        return hinge;
    }

    private static void MakeDoor(GameObject root, Transform hinge)
    {
        if (hinge == null) return;
        Rigidbody body = hinge.gameObject.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;

        XRSimpleInteractable touch = hinge.gameObject.AddComponent<XRSimpleInteractable>();
        touch.colliders.Clear();
        touch.colliders.AddRange(hinge.GetComponentsInChildren<Collider>());

        HomeDoor door = root.AddComponent<HomeDoor>();
        door.hinge = hinge;
        door.interactable = touch;
    }

    // ---------- Size and position ----------

    private static void FitSize(GameObject root, Transform model, HomeItem item, string path)
    {
        Bounds b = BoundsOf(root);
        float now = Mathf.Max(b.size.x, b.size.y, b.size.z);
        if (now <= 1e-6f) { Debug.LogWarning($"[HomeKit] {path} has no visible mesh."); return; }

        float factor = 1f;
        // A door called "Glass_Door" is a door, not a drinking glass.
        float wanted = Lookup(item.category == DoorFolder ? "door" : item.category == "Window" ? "window" : root.name).size;
        bool structure = item.category == "Wall" || item.category == "Floor" || item.category == "Ceiling";

        if (item.realSize > 0f) factor = item.realSize / now;
        else if (wanted > 0f && !structure)
        {
            // Already believable? Then trust the model. Otherwise use the usual real-life size.
            float ratio = now / wanted;
            if (ratio < 0.6f || ratio > 1.7f) factor = wanted / now;
        }
        else
        {
            // Unknown item: only fix wrong units (mm, cm, inches saved as metres, and so on).
            float min = item.kind == HomeItem.Kind.Movable ? 0.03f : structure ? 0.9f : 0.2f;
            float max = item.kind == HomeItem.Kind.Movable ? 0.9f : structure ? 12f : 4f;
            while (now * factor > max) factor *= 0.1f;
            while (now * factor < min) factor *= 10f;
        }
        model.localScale *= factor;
        if (Mathf.Abs(factor - 1f) > 0.01f)
            Debug.Log($"[HomeKit] {root.name}: resized from {now:0.###} m to {now * factor:0.###} m. Wrong? Set Real Size on the prefab and press Rebuild.");
    }

    /// Pivot at the bottom centre. Floors use the top, so their surface is at height 0.
    private static void PutOnFloor(GameObject root, bool top)
    {
        Bounds b = BoundsOf(root), f = FrameBounds(root);
        Vector3 shift = root.transform.position - new Vector3(f.center.x, top ? b.max.y : b.min.y, f.center.z);
        foreach (Transform child in root.transform) child.position += shift;
    }

    /// The frame of a door, so that a long handle does not push the door out of the middle of the wall.
    /// Everything that is not a door or window: the whole item.
    private static Bounds FrameBounds(GameObject root)
    {
        Bounds all = BoundsOf(root);
        HomeItem item = root.GetComponent<HomeItem>();
        if (item == null || item.kind != HomeItem.Kind.Interactive && item.category != "Window") return all;
        Renderer[] frame = root.GetComponentsInChildren<Renderer>().Where(r => FrameWords.IsMatch(r.name)).ToArray();
        if (frame.Length == 0) return all;
        Bounds b = frame[0].bounds;
        foreach (Renderer r in frame) b.Encapsulate(r.bounds);
        return b;
    }

    public static Bounds BoundsOf(GameObject go)
    {
        Bounds b = new Bounds(go.transform.position, Vector3.zero);
        bool any = false;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    /// Width x height. The panel has the biggest face, even when handles or hinges stick out further.
    private static float Face(Renderer r) => Mathf.Max(r.bounds.size.x, r.bounds.size.z) * r.bounds.size.y;

    private static float Volume(Renderer r)
    {
        Vector3 s = r.bounds.size;
        return (s.x + .01f) * (s.y + .01f) * (s.z + .01f);
    }

    // ---------- Small helpers ----------

    private static (string word, float size, float kg) Lookup(string name)
    {
        string n = "_" + Regex.Replace(name.ToLowerInvariant(), "[^a-z]+", "_") + "_";
        // Short words must match a whole word, so that "pen" is not found inside "open".
        return Known.OrderByDescending(k => k.word.Length)
            .FirstOrDefault(k => k.word.Length <= 4 ? Regex.IsMatch(n, "_" + k.word + "s?_") : n.Contains(k.word));
    }

    private static string CleanName(string path, string[] parts)
    {
        string n = Path.GetFileNameWithoutExtension(path);
        if (UselessNames.Contains(n.ToLowerInvariant()))
        {
            string better = parts.Take(parts.Length - 1).Skip(1)
                .LastOrDefault(f => f != "Movable" && f != "Stationary" && !UselessNames.Contains(f.ToLowerInvariant()));
            if (better != null) n = better;
        }
        n = Regex.Replace(n, "([a-z])([A-Z])", "$1_$2");
        string[] words = Regex.Split(n, "[^A-Za-z0-9]+").Where(w => w.Length > 0).ToArray();
        return words.Length == 0 ? "Item" : string.Join("_", words.Select(w => char.ToUpperInvariant(w[0]) + w.Substring(1)));
    }

    /// Removes things that downloaded files sometimes bring along.
    private static void Strip(GameObject model)
    {
        foreach (Joint j in model.GetComponentsInChildren<Joint>(true)) Object.DestroyImmediate(j);
        foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (Rigidbody r in model.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(r);
        foreach (Camera c in model.GetComponentsInChildren<Camera>(true)) c.gameObject.SetActive(false);
        foreach (Light l in model.GetComponentsInChildren<Light>(true)) if (l.type == LightType.Directional) l.gameObject.SetActive(false);
    }

    public static HomeItem ItemOf(string prefabPath)
    {
        GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        return go != null ? go.GetComponent<HomeItem>() : null;
    }

    public static void MakeFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        MakeFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    // ---------- Catalog ----------

    [System.Serializable] private class Entry
    {
        public string name, category, kind, path;
        public float width, height, depth, weightKg;
        public bool isPlaceholder;
    }
    [System.Serializable] private class CatalogFile
    {
        public string about = "Every item you can place. Sizes are in metres. The pivot is the bottom centre, except Floor (top centre). Made by HomeKit, do not edit.";
        public List<Entry> items = new List<Entry>();
    }

    public static void WriteCatalog()
    {
        if (!AssetDatabase.IsValidFolder(Ready)) return;
        CatalogFile file = new CatalogFile();
        foreach (string path in AssetDatabase.FindAssets("t:Prefab", new[] { Ready }).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p))
        {
            HomeItem item = ItemOf(path);
            if (item == null) continue;
            GameObject copy = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
            Bounds b = BoundsOf(copy);
            Rigidbody body = copy.GetComponent<Rigidbody>();
            file.items.Add(new Entry
            {
                name = Path.GetFileNameWithoutExtension(path), category = item.category, kind = item.kind.ToString(), path = path,
                width = b.size.x, height = b.size.y, depth = b.size.z,
                weightKg = body != null ? body.mass : 0f, isPlaceholder = item.isPlaceholder
            });
            Object.DestroyImmediate(copy);
        }
        // JsonUtility writes 0.35 as 0.3499999940395355, so shorten the decimals.
        string json = Regex.Replace(JsonUtility.ToJson(file, true), @"-?\d+\.\d{4,}", m =>
            System.Math.Round(double.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture), 3).ToString(System.Globalization.CultureInfo.InvariantCulture));
        string full = Path.GetFullPath(Catalog);
        if (File.Exists(full) && File.ReadAllText(full) == json) return;
        Directory.CreateDirectory(Path.GetDirectoryName(full));
        File.WriteAllText(full, json);
        AssetDatabase.ImportAsset(Catalog);
    }
}

/// Builds new models as soon as they are dropped in, and keeps the catalog up to date.
public class HomeKitWatcher : AssetPostprocessor
{
    private static readonly HashSet<string> Waiting = new HashSet<string>();
    private static bool catalogWaiting;
    public static bool Paused; // while a big import does its own building

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (Paused) return;
        foreach (string p in imported.Concat(moved)) if (HomeKitBuilder.IsModel(p)) Waiting.Add(p);
        if (deleted.Concat(moved).Concat(movedFrom).Any(p => p.StartsWith(HomeKitBuilder.Ready))) catalogWaiting = true;
        if (Waiting.Count > 0 || catalogWaiting)
        {
            EditorApplication.delayCall -= Run;
            EditorApplication.delayCall += Run;
        }
    }

    private static void Run()
    {
        string[] now = Waiting.ToArray();
        Waiting.Clear();
        catalogWaiting = false;
        if (now.Length > 0) HomeKitBuilder.BuildMany(now);
        else HomeKitBuilder.WriteCatalog();
    }
}

/// Adds the Rebuild button to HomeItem.
[CustomEditor(typeof(HomeItem)), CanEditMultipleObjects]
public class HomeItemEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        HomeItem item = (HomeItem)target;
        if (item.isPlaceholder)
        {
            EditorGUILayout.HelpBox($"Stand-in shape. Drop a real model named \"{item.name}\" into its folder in 1_DropModelsHere to replace it everywhere.", MessageType.Info);
            return;
        }
        if (!EditorUtility.IsPersistent(item))
        {
            EditorGUILayout.HelpBox("To change size, direction or weight, select the prefab in Assets/Prefabs.", MessageType.Info);
            return;
        }
        if (!GUILayout.Button("Rebuild", GUILayout.Height(28))) return;
        AssetDatabase.SaveAssets();
        HomeKitBuilder.BuildMany(targets.Cast<HomeItem>().Select(i => AssetDatabase.GUIDToAssetPath(i.sourceGuid)).Where(p => p != "").ToArray());
    }
}
