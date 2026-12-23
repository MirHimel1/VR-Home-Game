using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Opens and closes one door or drawer of a piece of furniture: a fridge, a wardrobe, a dresser...
/// Point at it and press the trigger or the grip (left click without a headset). Press again to close.
/// The HomeKit builder adds this by itself.
/// </summary>
[DisallowMultipleComponent]
public class HomeOpener : MonoBehaviour
{
    [Tooltip("Everything that moves together: the door and its glass.")]
    public Transform[] parts;

    [Tooltip("On: slides out like a drawer. Off: swings like a door.")]
    public bool slides;

    [Tooltip("Slides: how far and where to. Swings: the line it turns around. Measured from the parent of the part.")]
    public Vector3 way = Vector3.up;

    [Range(-170f, 170f)] public float openAngle = 100f;

    [Tooltip("How long it takes to open, in seconds.")]
    [Min(0.05f)] public float seconds = 0.6f;

    public XRSimpleInteractable interactable;

    [Tooltip("Tint while the player points at it.")]
    public Color glow = new Color(1f, 0.6f, 0.15f);

    public bool IsOpen { get; private set; }

    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    private Vector3[] places;
    private Quaternion[] turns;
    private Renderer[] renderers;
    private MaterialPropertyBlock block;
    private float now, target;
    private bool glowing;

    private void Awake()
    {
        if (parts == null || parts.Length == 0) { enabled = false; return; }
        places = System.Array.ConvertAll(parts, p => p.localPosition);
        turns = System.Array.ConvertAll(parts, p => p.localRotation);
        List<Renderer> all = new List<Renderer>();
        foreach (Transform p in parts) all.AddRange(p.GetComponentsInChildren<Renderer>());
        renderers = all.ToArray();
        block = new MaterialPropertyBlock();
    }

    private void OnEnable() { if (interactable != null) interactable.selectEntered.AddListener(OnGrip); }
    private void OnDisable() { if (interactable != null) interactable.selectEntered.RemoveListener(OnGrip); }
    private void OnGrip(SelectEnterEventArgs args) => Toggle();

    public void Toggle()
    {
        IsOpen = !IsOpen;
        target = IsOpen ? 1f : 0f;
    }

    private void Update()
    {
        bool pointed = interactable != null && interactable.isHovered;
        if (pointed)
            foreach (IXRHoverInteractor hand in interactable.interactorsHovering)
                if (hand is XRBaseInputInteractor input && input.activateInput.ReadWasPerformedThisFrame()) { Toggle(); break; }
        if (pointed != glowing) SetGlow(pointed);

        if (Mathf.Approximately(now, target)) return;
        now = Mathf.MoveTowards(now, target, Time.deltaTime / seconds);
        float t = Mathf.SmoothStep(0f, 1f, now);
        for (int i = 0; i < parts.Length; i++)
        {
            if (slides) parts[i].localPosition = places[i] + way * t;
            else parts[i].localRotation = Quaternion.AngleAxis(openAngle * t, way) * turns[i];
        }
    }

    private void SetGlow(bool on)
    {
        glowing = on;
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            if (!on) { r.SetPropertyBlock(null); continue; }
            Material m = r.sharedMaterial;
            Color normal = m != null && m.HasProperty(BaseColor) ? m.GetColor(BaseColor) : Color.white, tint = Color.Lerp(normal, glow, 0.45f);
            tint.a = normal.a; // glass stays see-through
            block.Clear();
            block.SetColor(BaseColor, tint);
            r.SetPropertyBlock(block);
        }
    }
}
