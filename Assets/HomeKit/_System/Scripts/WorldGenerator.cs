using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The World Generator. Select it in the scene and press "Open World Generator".
/// It only keeps the settings and the last drawing; all the work happens in the editor.
/// </summary>
[DisallowMultipleComponent]
public class WorldGenerator : MonoBehaviour
{
    public enum Kind { Bedroom, KidsRoom, LivingRoom, DiningRoom, Kitchen, Washroom, Office, AsianRoom, Storage, Hall, Terrace }
    public enum Style { Mixed = 0, Modern = 1, Old = 2, MediumModern = 3, ExtremeModern = 4 }
    public enum Mood { Morning, Day, Evening, Night }
    public enum LightTheme { Natural, WarmGold, SoftWhite, CoolWhite, CandleOrange, SunsetRed, RosePink, Purple, OceanBlue, MintGreen, MyOwnColor }

    /// Something attached to a room: a washroom or a terrace.
    [Serializable] public class Extra { public bool terrace; public float width = 2.6f, depth = 2.2f; }

    [Serializable]
    public class Room
    {
        public string name;
        public Kind kind;
        public float width = 4f, depth = 4f;
        public bool locked;
        public int furniture; // changes when the furniture of this room is redone
        public List<Extra> extras = new List<Extra>();
    }

    // ---------- The drawing. Positions are in tenths of a metre. ----------

    [Serializable]
    public class Space
    {
        public string name;
        public Kind kind;
        public int x0, z0, x1, z1;
        public int parent = -1, room = -1, extra = -1;
        public bool open;                    // joined to its parent without a wall
        public bool doorUpright;             // the wall with the door runs along Z
        public int doorLine, doorAt;
        public int W => x1 - x0;
        public int D => z1 - z0;
        public Space Copy() => (Space)MemberwiseClone();
    }

    [Serializable] public class Wall { public bool upright; public int line, from, to, a, b; } // a = left or below, b = right or above, -1 = outside
    [Serializable] public class Door { public bool upright; public int line, at, inside, other; }
    [Serializable] public class Opening { public bool upright, wide; public int line, at, space; }

    [Serializable]
    public class Plan
    {
        public List<Space> spaces = new List<Space>();
        public List<Wall> walls = new List<Wall>();
        public List<Door> doors = new List<Door>();
        public List<Opening> windows = new List<Opening>();
    }

    [HideInInspector] public List<Room> rooms = new List<Room>();
    [HideInInspector] public int houseNumber = 1;
    [HideInInspector] public Style style = Style.Mixed;
    [HideInInspector] public Mood mood = Mood.Evening;
    [HideInInspector] public LightTheme lightTheme = LightTheme.Natural;
    [HideInInspector] public Color lightColor = new Color(1f, 0.8f, 0.55f); // only used with MyOwnColor
    [HideInInspector] public float clutter = 0.6f;
    [HideInInspector] public bool furniture = true, smallThings = true, lights = true;
    [HideInInspector] public Plan plan = new Plan();
    [HideInInspector] public Plan builtPlan = new Plan();
    [HideInInspector] public Vector3 builtOffset;
    [HideInInspector] public GameObject house;

    /// The one color of every lamp in the house. Natural is a soft warm white.
    public Color ThemeColor
    {
        get
        {
            switch (lightTheme)
            {
                case LightTheme.WarmGold: return new Color(1f, 0.74f, 0.42f);
                case LightTheme.SoftWhite: return new Color(1f, 0.93f, 0.84f);
                case LightTheme.CoolWhite: return new Color(0.8f, 0.9f, 1f);
                case LightTheme.CandleOrange: return new Color(1f, 0.55f, 0.24f);
                case LightTheme.SunsetRed: return new Color(1f, 0.36f, 0.26f);
                case LightTheme.RosePink: return new Color(1f, 0.45f, 0.7f);
                case LightTheme.Purple: return new Color(0.68f, 0.42f, 1f);
                case LightTheme.OceanBlue: return new Color(0.32f, 0.6f, 1f);
                case LightTheme.MintGreen: return new Color(0.42f, 1f, 0.72f);
                case LightTheme.MyOwnColor: return lightColor;
                default: return new Color(1f, 0.83f, 0.64f);
            }
        }
    }

    private void OnDrawGizmos()
    {
        if (house != null || plan == null) return;
        Gizmos.color = new Color(1f, 0.75f, 0.2f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(Vector3.up * 0.5f, Vector3.one);
    }
}
