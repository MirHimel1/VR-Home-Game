using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Kind = WorldGenerator.Kind;

/// <summary>
/// The window of the World Generator: the drawing on the left, the list of rooms on the right.
/// </summary>
public class WorldGeneratorWindow : EditorWindow
{
    private static readonly WorldGenerator.Style[] Styles = { WorldGenerator.Style.Mixed, WorldGenerator.Style.MediumModern, WorldGenerator.Style.Modern, WorldGenerator.Style.ExtremeModern, WorldGenerator.Style.Old };
    private static readonly string[] StyleNames = { "Mix of everything", "Medium modern", "Modern", "Extreme modern", "Old" };

    private const float Side = 372f;

    private static readonly (Kind kind, string label, float w, float d, float least)[] Kinds =
    {
        (Kind.Bedroom, "Bedroom", 4.6f, 4.2f, 2.8f), (Kind.LivingRoom, "Living Room", 6f, 5f, 3.2f), (Kind.DiningRoom, "Dining Room", 4.6f, 4f, 2.8f),
        (Kind.Kitchen, "Kitchen", 4.6f, 4f, 2.4f), (Kind.Washroom, "Washroom", 2.6f, 2.2f, 1.8f), (Kind.KidsRoom, "Kids Room", 4.4f, 4f, 2.8f),
        (Kind.Office, "Office", 4f, 3.6f, 2.6f), (Kind.AsianRoom, "Asian Room", 4.6f, 4.4f, 3.2f), (Kind.Storage, "Storage", 3f, 2.8f, 1.8f)
    };
    private const float SmallestSide = 1.6f, BiggestSide = 100f;

    private WorldGenerator g;
    private Vector2 scroll;
    private readonly List<int> before = new List<int>();
    private bool impossible;
    private int hover = -1;
    private bool roofHidden;

    public static void Open(WorldGenerator target)
    {
        WorldGeneratorWindow w = GetWindow<WorldGeneratorWindow>("World Generator");
        w.minSize = new Vector2(860f, 560f);
        w.g = target;
        w.Show();
        w.Focus();
    }

    [MenuItem("Tools/HomeKit/World Generator", priority = 10)]
    private static void OpenFromMenu()
    {
        WorldGenerator found = FindObjectOfType<WorldGenerator>();
        if (found == null)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(HomeKitBuilder.Root + "/World_Generator.prefab");
            if (prefab == null) return;
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(go, "Add World Generator");
            found = go.GetComponent<WorldGenerator>();
        }
        Selection.activeGameObject = found.gameObject;
        Open(found);
    }

    private void OnEnable()
    {
        wantsMouseMove = true;
        Undo.undoRedoPerformed += AfterUndo;
    }

    private void OnDisable() { Undo.undoRedoPerformed -= AfterUndo; }

    private void AfterUndo()
    {
        if (g != null) WorldBuilder.SetLightColor(g); // the lamps follow the settings
        Repaint();
    }

    // ---------- Changing the house ----------

    private void Change(string what, Action change)
    {
        Undo.RecordObject(g, what);
        change();
        Redraw();
        PrefabUtility.RecordPrefabInstancePropertyModifications(g);
        EditorUtility.SetDirty(g);
    }

    private void Redraw()
    {
        WorldGenerator.Plan p = WorldLayout.Make(g, g.plan);
        impossible = p == null;
        if (p != null) g.plan = p;
        Repaint();
    }

    public static WorldGenerator.Room NewRoom(WorldGenerator g, Kind kind)
    {
        (Kind kind, string label, float w, float d, float least) k = Kinds.First(q => q.kind == kind);
        int n = 1;
        string name = k.label;
        while (g.rooms.Any(r => r.name == name)) name = k.label + " " + ++n;
        return new WorldGenerator.Room { name = name, kind = kind, width = k.w, depth = k.d };
    }

    /// The home a new generator starts with.
    public static void FirstHome(WorldGenerator g)
    {
        g.rooms.Clear();
        g.rooms.Add(NewRoom(g, Kind.Bedroom));
        g.rooms[0].extras.Add(new WorldGenerator.Extra());
        g.rooms.Add(NewRoom(g, Kind.LivingRoom));
        g.rooms.Add(NewRoom(g, Kind.Kitchen));
        g.houseNumber = 7;
        g.plan = WorldLayout.Make(g, null) ?? new WorldGenerator.Plan();
    }

    private void Random()
    {
        before.Add(g.houseNumber);
        Change("Random house", () => { int old = g.houseNumber; while (g.houseNumber == old) g.houseNumber = UnityEngine.Random.Range(1, 1000000); });
    }

    private void RemoveRoom(int i)
    {
        Change("Remove room", () =>
        {
            g.rooms.RemoveAt(i);
            foreach (WorldGenerator.Space s in g.plan.spaces.Concat(g.builtPlan.spaces)) if (s.room == i) s.room = 100000; else if (s.room > i && s.room < 100000) s.room--;
        });
    }

    // ---------- Drawing the window ----------

    private void OnGUI()
    {
        if (g == null) g = FindObjectOfType<WorldGenerator>();
        if (g == null)
        {
            EditorGUILayout.HelpBox("There is no World Generator in this scene. Open the Starter Scene, or drag Assets/HomeKit/World_Generator into the scene.", MessageType.Info);
            return;
        }
        WorldBuilder.Find(g);
        if (g.rooms.Count > 0 && g.plan.spaces.Count == 0 && !impossible && Event.current.type == EventType.Layout) Redraw();

        Rect left = new Rect(0f, 0f, position.width - Side, position.height), right = new Rect(position.width - Side, 0f, Side, position.height);
        Preview(left);
        GUILayout.BeginArea(right);
        Settings();
        GUILayout.EndArea();
        if (Event.current.type == EventType.MouseMove) Repaint();
    }

    private void Settings()
    {
        EditorGUIUtility.labelWidth = 52f;
        GUILayout.Space(8f);
        GUILayout.Label("  Add a room", EditorStyles.boldLabel);
        for (int row = 0; row < 3; row++)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Space(8f);
            for (int k = row * 3; k < row * 3 + 3; k++)
                if (GUILayout.Button(Kinds[k].label, GUILayout.Height(24f))) { Kind kind = Kinds[k].kind; Change("Add room", () => g.rooms.Add(NewRoom(g, kind))); scroll.y = 100000f; }
            GUILayout.Space(8f);
            GUILayout.EndHorizontal();
        }
        GUILayout.Space(6f);

        scroll = GUILayout.BeginScrollView(scroll);
        if (g.rooms.Count == 0) EditorGUILayout.HelpBox("The list is empty. Add a room above.", MessageType.Info);
        for (int i = 0; i < g.rooms.Count; i++) if (RoomCard(i)) break;
        GUILayout.EndScrollView();

        Line();
        EditorGUIUtility.labelWidth = 70f;
        GUILayout.BeginHorizontal();
        GUILayout.Space(8f);
        GUILayout.BeginVertical();
        EditorGUI.BeginChangeCheck();
        WorldGenerator.Style style = Styles[EditorGUILayout.Popup("Style", Mathf.Max(0, Array.IndexOf(Styles, g.style)), StyleNames)];
        float clutter = EditorGUILayout.Slider(new GUIContent("Clutter", "0 = tidy, 1 = lived in"), g.clutter, 0f, 1f);
        if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(g, "Style"); g.style = style; g.clutter = clutter; EditorUtility.SetDirty(g); }
        EditorGUI.BeginChangeCheck();
        WorldGenerator.Mood mood = (WorldGenerator.Mood)EditorGUILayout.EnumPopup("Time of day", g.mood);
        if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(g, "Time of day"); g.mood = mood; EditorUtility.SetDirty(g); WorldBuilder.SetMood(g); }
        LightColor();
        if (LightBaking.IsBaked(g.gameObject.scene)) GUILayout.Label("The lights are baked. Changing the house makes them live again.", EditorStyles.miniLabel);
        GUILayout.BeginHorizontal();
        EditorGUI.BeginChangeCheck();
        bool furniture = GUILayout.Toggle(g.furniture, "Furniture"), small = GUILayout.Toggle(g.smallThings, "Small things"), lights = GUILayout.Toggle(g.lights, "Lights");
        if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(g, "Settings"); g.furniture = furniture; g.smallThings = small; g.lights = lights; EditorUtility.SetDirty(g); }
        GUILayout.EndHorizontal();
        GUILayout.EndVertical();
        GUILayout.Space(8f);
        GUILayout.EndHorizontal();
        GUILayout.Space(4f);

        GUILayout.BeginHorizontal();
        GUILayout.Space(8f);
        using (new EditorGUI.DisabledScope(g.rooms.Count == 0 || impossible))
        {
            Color old = GUI.backgroundColor;
            GUI.backgroundColor = new Color(1f, 0.78f, 0.25f);
            if (GUILayout.Button(g.house == null ? "Generate" : "Generate again", new GUIStyle(GUI.skin.button) { fontSize = 15, fontStyle = FontStyle.Bold }, GUILayout.Height(40f))) EditorApplication.delayCall += Generate;
            GUI.backgroundColor = old;
        }
        GUILayout.Space(8f);
        GUILayout.EndHorizontal();
        if (g.house != null)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Space(8f);
            Transform roof = g.house.transform.Find("Ceilings");
            if (roof != null && GUILayout.Button(roof.gameObject.activeSelf ? "Hide ceilings (to look inside)" : "Show ceilings again", GUILayout.Height(24f)))
            {
                Undo.RecordObject(roof.gameObject, "Ceilings");
                roof.gameObject.SetActive(!roof.gameObject.activeSelf);
            }
            GUILayout.Space(8f);
            GUILayout.EndHorizontal();
        }
        GUILayout.Space(8f);
    }

    /// The color of the lamps. Changes a finished house right away.
    private void LightColor()
    {
        GUILayout.BeginHorizontal();
        EditorGUI.BeginChangeCheck();
        WorldGenerator.LightTheme theme = (WorldGenerator.LightTheme)EditorGUILayout.EnumPopup(new GUIContent("Light color", "Every lamp in the house gets this one color. Natural is a soft warm white."), g.lightTheme);
        bool picked = EditorGUI.EndChangeCheck();
        EditorGUI.BeginChangeCheck();
        Color color = EditorGUILayout.ColorField(new GUIContent("", "Click to pick any color."), g.ThemeColor, true, false, false, GUILayout.Width(64f));
        bool mixed = EditorGUI.EndChangeCheck();
        GUILayout.EndHorizontal();
        if (!picked && !mixed) return;
        Undo.RecordObject(g, "Light color");
        if (mixed) { g.lightColor = color; g.lightTheme = WorldGenerator.LightTheme.MyOwnColor; }
        else
        {
            if (theme == WorldGenerator.LightTheme.MyOwnColor) g.lightColor = g.ThemeColor; // start from the color you see
            g.lightTheme = theme;
        }
        EditorUtility.SetDirty(g);
        WorldBuilder.SetLightColor(g);
    }

    private void Generate()
    {
        if (g == null) return;
        if (g.house != null && !EditorUtility.DisplayDialog("World Generator", "This replaces the house that is in the scene now. Changes you made to it are lost, and Ctrl+Z cannot bring them back.\n\nTo keep it, press Cancel and save the scene under another name first.", "Replace it", "Cancel")) return;
        WorldBuilder.Generate(g);
        Selection.activeGameObject = g.gameObject;
        Repaint();
    }

    private static void Line()
    {
        GUILayout.Space(3f);
        EditorGUI.DrawRect(GUILayoutUtility.GetRect(10f, 1f, GUILayout.ExpandWidth(true)), new Color(0f, 0f, 0f, 0.35f));
        GUILayout.Space(5f);
    }

    /// One room in the list. Returns true when the list changed.
    private bool RoomCard(int i)
    {
        WorldGenerator.Room r = g.rooms[i];
        (Kind kind, string label, float w, float d, float least) kind = Kinds.First(k => k.kind == r.kind);
        Rect card = EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        if (hover == i && Event.current.type == EventType.Repaint) EditorGUI.DrawRect(new Rect(card.x, card.y, 3f, card.height), new Color(1f, 0.75f, 0.2f));

        GUILayout.BeginHorizontal();
        EditorGUI.BeginChangeCheck();
        string name = EditorGUILayout.DelayedTextField(r.name);
        if (EditorGUI.EndChangeCheck() && name.Trim() != "") Change("Rename room", () => r.name = name.Trim());
        bool locked = GUILayout.Toggle(r.locked, new GUIContent(r.locked ? "Locked" : "Lock", "A locked room keeps its place when you press Random."), GUI.skin.button, GUILayout.Width(58f));
        if (locked != r.locked) { Undo.RecordObject(g, "Lock room"); r.locked = locked; EditorUtility.SetDirty(g); }
        if (GUILayout.Button(new GUIContent("Copy", "Add the same room again."), GUILayout.Width(44f)))
        {
            Change("Copy room", () =>
            {
                WorldGenerator.Room c = NewRoom(g, r.kind);
                c.width = r.width; c.depth = r.depth;
                c.extras = r.extras.Select(e => new WorldGenerator.Extra { terrace = e.terrace, width = e.width, depth = e.depth }).ToList();
                g.rooms.Add(c);
            });
            GUIUtility.ExitGUI();
        }
        if (GUILayout.Button(new GUIContent("X", "Remove this room."), GUILayout.Width(24f))) { RemoveRoom(i); GUIUtility.ExitGUI(); }
        GUILayout.EndHorizontal();

        Size(ref r.width, ref r.depth, null);
        for (int k = 0; k < r.extras.Count; k++)
        {
            WorldGenerator.Extra e = r.extras[k];
            if (Size(ref e.width, ref e.depth, e.terrace ? "Terrace" : "Washroom")) { Change("Remove", () => r.extras.RemoveAt(k)); GUIUtility.ExitGUI(); }
        }
        if (r.kind != Kind.Washroom && r.kind != Kind.Storage)
        {
            GUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(r.extras.Count(e => !e.terrace) >= 3))
                if (GUILayout.Button("+ Washroom", EditorStyles.miniButton)) Change("Add washroom", () => r.extras.Add(new WorldGenerator.Extra()));
            using (new EditorGUI.DisabledScope(r.extras.Count(e => e.terrace) >= 2))
                if (GUILayout.Button("+ Terrace", EditorStyles.miniButton)) Change("Add terrace", () => r.extras.Add(new WorldGenerator.Extra { terrace = true, width = 5f, depth = 3.4f }));
            if (g.house != null && g.builtPlan.spaces.Any(s => s.room == i) && GUILayout.Button(new GUIContent("New furniture", "Furnish only this room again. The rest of the house stays as it is."), EditorStyles.miniButton))
                EditorApplication.delayCall += () => { if (g != null && EditorUtility.DisplayDialog("New furniture", $"This replaces everything in \"{g.rooms[i].name}\". The rest of the house stays as it is. Ctrl+Z cannot bring it back.", "Replace it", "Cancel")) WorldBuilder.Refurnish(g, i); };
            GUILayout.EndHorizontal();
        }
        if (Mathf.Min(r.width, r.depth) < kind.least - 0.01f) EditorGUILayout.HelpBox($"Small for a {kind.label.ToLower()}. From {kind.least:0.#} m a side, everything fits.", MessageType.Warning);
        if (r.extras.Any(e => !e.terrace && Mathf.Min(e.width, e.depth) < 1.79f)) EditorGUILayout.HelpBox("Small for a washroom. From 1.8 m a side, everything fits.", MessageType.Warning);
        EditorGUILayout.EndVertical();
        return false;
    }

    /// Width and depth on one line. With a label it is an attached room and gets a remove button.
    private bool Size(ref float width, ref float depth, string label)
    {
        bool remove = false;
        GUILayout.BeginHorizontal();
        if (label != null) GUILayout.Label("   + " + label, GUILayout.Width(92f));
        EditorGUIUtility.labelWidth = 40f;
        EditorGUI.BeginChangeCheck();
        float w = EditorGUILayout.DelayedFloatField("Width", width), d = EditorGUILayout.DelayedFloatField("Depth", depth);
        GUILayout.Label("m", GUILayout.Width(16f));
        if (label != null) remove = GUILayout.Button("X", GUILayout.Width(24f));
        GUILayout.EndHorizontal();
        if (EditorGUI.EndChangeCheck() && !remove)
        {
            Undo.RecordObject(g, "Room size");
            width = Mathf.Round(Mathf.Clamp(w, SmallestSide, BiggestSide) * 10f) / 10f;
            depth = Mathf.Round(Mathf.Clamp(d, SmallestSide, BiggestSide) * 10f) / 10f;
            Redraw();
            EditorUtility.SetDirty(g);
        }
        return remove;
    }

    // ---------- The drawing ----------

    private void Preview(Rect area)
    {
        EditorGUI.DrawRect(area, new Color(0.115f, 0.135f, 0.165f));
        Rect bar = new Rect(area.x, area.yMax - 52f, area.width, 52f);
        Rect view = new Rect(area.x + 34f, area.y + 34f, area.width - 68f, area.height - 68f - 52f);
        DrawPlan(g, view, Event.current.mousePosition, ref hover);
        if (Event.current.type == EventType.MouseDown && area.Contains(Event.current.mousePosition) && !bar.Contains(Event.current.mousePosition)) GUI.FocusControl(null);

        GUIStyle note = new GUIStyle(EditorStyles.label) { normal = { textColor = new Color(0.72f, 0.77f, 0.83f) }, wordWrap = true };
        if (g.rooms.Count > 0 && g.plan.spaces.Count > 0)
        {
            float w = (g.plan.spaces.Max(s => s.x1) - g.plan.spaces.Min(s => s.x0)) / 10f, d = (g.plan.spaces.Max(s => s.z1) - g.plan.spaces.Min(s => s.z0)) / 10f;
            GUI.Label(new Rect(area.x + 12f, area.y + 8f, area.width - 24f, 20f), $"{w:0.#} × {d:0.#} m, {g.plan.spaces.Where(s => s.kind != Kind.Terrace).Sum(s => s.W * s.D) / 100f:0} m² inside", note);
        }
        string message = impossible ? "These rooms cannot be put together. Make a room bigger, or remove something that is attached to it." : WorldBuilder.Notes.Count > 0 && g.house != null ? string.Join("     ", WorldBuilder.Notes.Take(4)) : "";
        if (message != "") GUI.Label(new Rect(area.x + 12f, bar.y - 34f, area.width - 24f, 32f), message, new GUIStyle(note) { normal = { textColor = new Color(1f, 0.72f, 0.35f) } });

        using (new EditorGUI.DisabledScope(g.rooms.Count == 0))
        {
            float mid = area.center.x;
            if (GUI.Button(new Rect(mid - 80f, bar.y + 6f, 160f, 36f), "Random", new GUIStyle(GUI.skin.button) { fontSize = 15, fontStyle = FontStyle.Bold })) Random();
            using (new EditorGUI.DisabledScope(before.Count == 0))
                if (GUI.Button(new Rect(mid - 170f, bar.y + 6f, 82f, 36f), "Previous")) { int n = before[before.Count - 1]; before.RemoveAt(before.Count - 1); Change("Previous house", () => g.houseNumber = n); }
            GUI.Label(new Rect(mid + 92f, bar.y + 14f, 92f, 20f), "House number", note);
            EditorGUI.BeginChangeCheck();
            int number = EditorGUI.DelayedIntField(new Rect(mid + 184f, bar.y + 14f, 70f, 20f), g.houseNumber);
            if (EditorGUI.EndChangeCheck()) { before.Add(g.houseNumber); Change("House number", () => g.houseNumber = Mathf.Max(1, number)); }
        }
    }

    private static Color Tint(Kind k)
    {
        switch (k)
        {
            case Kind.Bedroom: return new Color(0.45f, 0.62f, 0.95f);
            case Kind.KidsRoom: return new Color(0.65f, 0.55f, 0.95f);
            case Kind.LivingRoom: return new Color(0.98f, 0.72f, 0.36f);
            case Kind.DiningRoom: return new Color(0.93f, 0.55f, 0.42f);
            case Kind.Kitchen: return new Color(0.95f, 0.85f, 0.4f);
            case Kind.Washroom: return new Color(0.35f, 0.83f, 0.85f);
            case Kind.Office: return new Color(0.6f, 0.75f, 0.65f);
            case Kind.AsianRoom: return new Color(0.9f, 0.42f, 0.5f);
            case Kind.Terrace: return new Color(0.45f, 0.8f, 0.45f);
            default: return new Color(0.7f, 0.7f, 0.72f);
        }
    }

    public static void DrawPlan(WorldGenerator g, Rect view, Vector2 mouse, ref int over)
    {
        WorldGenerator.Plan p = g.plan;
        if (Event.current.type != EventType.Repaint || p.spaces.Count == 0 || g.rooms.Count == 0) return;
        float x0 = p.spaces.Min(s => s.x0), x1 = p.spaces.Max(s => s.x1), z0 = p.spaces.Min(s => s.z0), z1 = p.spaces.Max(s => s.z1);
        float scale = Mathf.Min(view.width / (x1 - x0), view.height / (z1 - z0), 11f);
        Vector2 middle = view.center;
        Vector3 At(float x, float z) => new Vector3(middle.x + (x - (x0 + x1) / 2f) * scale, middle.y - (z - (z0 + z1) / 2f) * scale);
        Vector3 On(bool upright, float line, float along) => upright ? At(line, along) : At(along, line);
        Color wall = new Color(0.93f, 0.95f, 0.98f), back = new Color(0.115f, 0.135f, 0.165f);
        float thick = Mathf.Clamp(scale * 1.1f, 1.6f, 5f);

        // One square metre per box
        if (scale > 1.1f)
        {
            Handles.color = new Color(1f, 1f, 1f, 0.035f);
            for (float x = Mathf.Floor(x0 / 10f) * 10f - 30f; x <= x1 + 30f; x += 10f) Handles.DrawLine(At(x, z0 - 30f), At(x, z1 + 30f));
            for (float z = Mathf.Floor(z0 / 10f) * 10f - 30f; z <= z1 + 30f; z += 10f) Handles.DrawLine(At(x0 - 30f, z), At(x1 + 30f, z));
        }

        over = -1;
        foreach (WorldGenerator.Space s in p.spaces)
        {
            Vector3 a = At(s.x0, s.z1), b = At(s.x1, s.z0);
            Rect box = Rect.MinMaxRect(a.x, a.y, b.x, b.y);
            bool here = box.Contains(mouse);
            if (here) over = s.room;
            Color c = Tint(s.kind);
            c.a = s.kind == Kind.Hall ? 0.07f : here ? 0.3f : 0.17f;
            EditorGUI.DrawRect(box, c);
            if (s.kind != Kind.Terrace) continue;
            Handles.color = new Color(0.55f, 0.85f, 0.55f, 0.8f);
            Vector3 c1 = At(s.x1, s.z1), c2 = At(s.x0, s.z0);
            foreach ((Vector3 from, Vector3 to) in new[] { (a, c1), (c1, b), (b, c2), (c2, a) }) Handles.DrawAAPolyLine(1.6f, from, to);
        }

        Handles.color = wall;
        foreach (WorldGenerator.Wall w in p.walls)
        {
            float more = thick / scale / 2f;
            Handles.DrawAAPolyLine(thick, On(w.upright, w.line, w.from - more), On(w.upright, w.line, w.to + more));
        }
        foreach (WorldGenerator.Opening w in p.windows)
        {
            float half = w.wide ? 9f : 6f, off = Mathf.Max(0.7f, 1.6f / scale);
            Handles.color = back;
            Handles.DrawAAPolyLine(thick + 2f, On(w.upright, w.line, w.at - half), On(w.upright, w.line, w.at + half));
            Handles.color = new Color(0.45f, 0.8f, 1f);
            Handles.DrawAAPolyLine(1.8f, On(w.upright, w.line - off, w.at - half), On(w.upright, w.line - off, w.at + half));
            Handles.DrawAAPolyLine(1.8f, On(w.upright, w.line + off, w.at - half), On(w.upright, w.line + off, w.at + half));
        }
        foreach (WorldGenerator.Door d in p.doors)
        {
            WorldGenerator.Space s = p.spaces[d.inside];
            float into = (d.upright ? s.x0 >= d.line : s.z0 >= d.line) ? 1f : -1f;
            Handles.color = back;
            Handles.DrawAAPolyLine(thick + 2f, On(d.upright, d.line, d.at - 5f), On(d.upright, d.line, d.at + 5f));
            Handles.color = d.other < 0 ? new Color(1f, 0.55f, 0.3f) : new Color(1f, 0.8f, 0.35f);
            Vector3[] arc = new Vector3[13];
            for (int k = 0; k < arc.Length; k++)
            {
                float t = k / 12f * Mathf.PI / 2f;
                arc[k] = On(d.upright, d.line + into * Mathf.Sin(t) * 10f, d.at - 5f + Mathf.Cos(t) * 10f);
            }
            Handles.DrawAAPolyLine(1.2f, arc);
            Handles.DrawAAPolyLine(2.2f, On(d.upright, d.line, d.at - 5f), arc[12]);
            if (d.other >= 0) continue;
            Vector3 tip = On(d.upright, d.line - into * 3f, d.at), tail = On(d.upright, d.line - into * 12f, d.at); // the way in
            Vector3 dir = (tip - tail).normalized, turn = new Vector3(-dir.y, dir.x);
            Handles.DrawAAPolyLine(2.5f, tail, tip);
            Handles.DrawAAPolyLine(2.5f, tip - dir * 7f + turn * 5f, tip, tip - dir * 7f - turn * 5f);
        }

        GUIStyle label = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter, fontSize = 12, clipping = TextClipping.Overflow, normal = { textColor = Color.white } };
        GUIStyle small = new GUIStyle(label) { fontSize = 10, normal = { textColor = new Color(1f, 1f, 1f, 0.6f) } };
        foreach (WorldGenerator.Space s in p.spaces)
        {
            Vector3 a = At(s.x0, s.z1), b = At(s.x1, s.z0);
            Rect box = Rect.MinMaxRect(a.x + 3f, a.y + 2f, b.x - 3f, b.y - 2f);
            if (s.kind == Kind.Hall && Mathf.Min(box.width, box.height) < 30f || box.width < 40f || box.height < 22f) continue;
            bool two = box.height > 44f, held = s.room >= 0 && s.room < g.rooms.Count && g.rooms[s.room].locked && s.extra < 0;
            float mid = box.center.y;
            string text = s.name + (held ? " (locked)" : "");
            label.fontSize = 12;
            while (label.fontSize > 8 && label.CalcSize(new GUIContent(text)).x > box.width) label.fontSize--;
            GUI.Label(new Rect(box.x, mid - (two ? 24f : 11f), box.width, 24f), text, label);
            if (two && s.kind != Kind.Hall) GUI.Label(new Rect(box.x, mid - 2f, box.width, 18f), $"{s.W / 10f:0.#} × {s.D / 10f:0.#}", small);
        }
    }
}

/// <summary> What you see when the World Generator is selected: one button. </summary>
[CustomEditor(typeof(WorldGenerator))]
public class WorldGeneratorInspector : Editor
{
    public override void OnInspectorGUI()
    {
        WorldGenerator g = (WorldGenerator)target;
        if (!EditorUtility.IsPersistent(g)) WorldBuilder.Find(g);
        GUILayout.Space(6f);
        using (new EditorGUI.DisabledScope(EditorUtility.IsPersistent(g)))
            if (GUILayout.Button("Open World Generator", new GUIStyle(GUI.skin.button) { fontSize = 14, fontStyle = FontStyle.Bold }, GUILayout.Height(38f))) WorldGeneratorWindow.Open(g);
        GUILayout.Space(6f);
        if (EditorUtility.IsPersistent(g)) EditorGUILayout.HelpBox("Drag this into a scene first.", MessageType.Info);
        else if (g.house != null) EditorGUILayout.HelpBox("The house is in the scene. Everything in it is a normal prefab: move it, turn it, delete it or add more from Assets/Prefabs.", MessageType.Info);
    }
}
