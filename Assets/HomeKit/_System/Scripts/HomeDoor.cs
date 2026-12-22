using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Makes a door open and close.
/// Point at the door (or touch it) and press the trigger or the grip. Press again to close.
/// The HomeKit builder adds this to everything in the Door_Interactive folder.
/// </summary>
[DisallowMultipleComponent]
public class HomeDoor : MonoBehaviour
{
    [Tooltip("The part that swings. Its pivot is the hinge.")]
    public Transform hinge;

    [Tooltip("What the player points at.")]
    public XRSimpleInteractable interactable;

    [Range(10f, 170f)] public float openAngle = 90f;

    [Tooltip("Degrees per second.")]
    [Min(10f)] public float speed = 160f;

    [Tooltip("The door swings away from the player, so it never hits them.")]
    public bool openAwayFromPlayer = true;

    [Tooltip("Swing the other way. Only used when Open Away From Player is off.")]
    public bool reverse;

    public bool startOpen;

    [Tooltip("Tint while the player points at the door.")]
    public Color glow = new Color(1f, 0.6f, 0.15f);

    public bool IsOpen { get; private set; }

    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    private Quaternion closedRotation;
    private float angle, target;
    private bool glowing;
    private MaterialPropertyBlock block;
    private Renderer[] renderers;

    private void Awake()
    {
        if (hinge == null) { enabled = false; return; }
        closedRotation = hinge.localRotation;
        renderers = hinge.GetComponentsInChildren<Renderer>();
        block = new MaterialPropertyBlock();
        if (startOpen)
        {
            IsOpen = true;
            angle = target = reverse ? -openAngle : openAngle;
            hinge.localRotation = closedRotation * Quaternion.Euler(0f, angle, 0f);
        }
    }

    private void OnEnable()
    {
        if (interactable != null) interactable.selectEntered.AddListener(OnGrip);
    }

    private void OnDisable()
    {
        if (interactable != null) interactable.selectEntered.RemoveListener(OnGrip);
    }

    private void OnGrip(SelectEnterEventArgs args) => Toggle(args.interactorObject.transform.position);

    /// Opens a closed door, closes an open one. "from" is where the player is.
    public void Toggle(Vector3 from)
    {
        IsOpen = !IsOpen;
        if (!IsOpen) { target = 0f; return; }

        bool negative = reverse;
        if (openAwayFromPlayer)
        {
            // The door panel lies along the hinge's local X, on one side of the hinge.
            Vector3 player = transform.InverseTransformPoint(from) - transform.InverseTransformPoint(hinge.position);
            Vector3 panel = transform.InverseTransformPoint(PanelCentre()) - transform.InverseTransformPoint(hinge.position);
            if (Mathf.Abs(angle) < 1f) negative = player.z * panel.x < 0f;
            else negative = angle < 0f;
        }
        target = negative ? -openAngle : openAngle;
    }

    private void Update()
    {
        bool pointed = interactable != null && interactable.isHovered;
        if (pointed)
        {
            foreach (IXRHoverInteractor hand in interactable.interactorsHovering)
                if (hand is XRBaseInputInteractor input && input.activateInput.ReadWasPerformedThisFrame())
                {
                    Toggle(input.transform.position);
                    break;
                }
        }
        if (pointed != glowing) SetGlow(pointed);

        if (Mathf.Approximately(angle, target)) return;
        angle = Mathf.MoveTowards(angle, target, speed * Time.deltaTime);
        hinge.localRotation = closedRotation * Quaternion.Euler(0f, angle, 0f);
    }

    private Vector3 PanelCentre()
    {
        if (renderers == null || renderers.Length == 0) return hinge.position;
        Bounds b = renderers[0].bounds;
        foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
        return b.center;
    }

    private void SetGlow(bool on)
    {
        glowing = on;
        foreach (Renderer r in renderers)
        {
            if (r == null) continue;
            if (!on) { r.SetPropertyBlock(null); continue; }
            Material m = r.sharedMaterial;
            Color normal = m != null && m.HasProperty(BaseColor) ? m.GetColor(BaseColor) : Color.white;
            block.Clear();
            Color tint = Color.Lerp(normal, glow, 0.6f);
            tint.a = normal.a; // glass stays see-through
            block.SetColor(BaseColor, tint);
            r.SetPropertyBlock(block);
        }
    }

#if UNITY_EDITOR
    // Orange outline and label in the editor only, so doors are easy to spot.
    private void OnDrawGizmos()
    {
        if (hinge == null) return;
        bool any = false;
        Bounds b = new Bounds(transform.position, Vector3.zero);
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        Gizmos.color = new Color(1f, 0.55f, 0.1f);
        Gizmos.DrawWireCube(b.center, b.size * 1.03f);
        UnityEditor.Handles.Label(b.center + Vector3.up * (b.extents.y + 0.15f), "INTERACTIVE DOOR");
    }
#endif
}
