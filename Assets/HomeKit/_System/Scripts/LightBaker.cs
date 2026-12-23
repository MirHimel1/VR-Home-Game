using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Light Baker. Select it in the scene and press "Bake all lights".
/// It only remembers how the lights were before; all the work happens in the editor.
/// </summary>
[DisallowMultipleComponent]
public class LightBaker : MonoBehaviour
{
    public enum Quality { QuickTest, Good, Best }

    /// How a light was before it was baked.
    [Serializable]
    public class Before
    {
        public Light light;
        public int mode;
        public LightShadows shadows;
        public float radius, angle, bounce;
    }

    [HideInInspector] public Quality quality = Quality.Good;
    [HideInInspector] public bool baked;
    [HideInInspector] public string lastBake = "";
    [HideInInspector] public List<Before> lights = new List<Before>();
    [HideInInspector] public GameObject probes;
}
