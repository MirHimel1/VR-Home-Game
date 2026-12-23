using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Plays the VR scene like a normal first-person PC game, when there is no headset.
/// SimulatorStarter adds this by itself. It uses the same hand, teleport and doors as VR.
/// In the Unity editor both VR hands show, and V switches between PC view (with an aiming dot) and VR view (without).
/// In the exported game there are no hands and no V key, only the dot in the middle.
/// Things you grab stay where they are and follow where you look. The mouse wheel moves them nearer or farther.
/// </summary>
[DefaultExecutionOrder(-31000)]
public class PcControls : MonoBehaviour
{
    public float eyeHeight = 1.65f;
    public float walkSpeed = 2.5f;
    public float runSpeed = 4.5f;
    public float mouseSpeed = 0.12f;
    public float throwSpeed = 7f;

    [Header("Moving things from a distance")]
    [Tooltip("Metres per mouse wheel notch.")]
    public float scrollStep = 0.3f;
    public float nearest = 0.7f;
    public float farthest = 9f;

    [Header("View")]
    [Tooltip("Key that switches between PC view and VR view while playing.")]
    public UnityEngine.InputSystem.Key switchViewKey = UnityEngine.InputSystem.Key.V;

    [Tooltip("Start in VR view (no aiming dot), because this is a VR game.")]
    public bool startInVrView = true;

    public bool VrView { get; private set; }

    private const float ArrowLookSpeed = 90f;

    private Camera cam;
    private CharacterController body;
    private Transform hand, leftHand;
    private NearFarInteractor grabber;
    private XRRayInteractor teleporter;
    private readonly Button grabKey = new Button(), teleportKey = new Button(), unused = new Button();

    private Vector3 held; // the grabbed point, as seen from the eye
    private float pitch, fall;
    private bool captured, waitForRelease;
    private int closeTeleportIn = -1;

    private void Awake()
    {
        // These wait for real VR devices, and would hide or move the hands.
        foreach (XRInputModalityManager m in GetComponentsInChildren<XRInputModalityManager>(true)) m.enabled = false;
        foreach (TrackedPoseDriver d in GetComponentsInChildren<TrackedPoseDriver>(true)) d.enabled = false;
        foreach (MonoBehaviour b in GetComponentsInChildren<MonoBehaviour>(true))
            if (b != null && b.GetType().Name == "ControllerInputActionManager") b.enabled = false;

        cam = GetComponent<XROrigin>().Camera;
        cam.fieldOfView = 70f;
        body = GetComponent<CharacterController>();

        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Right Controller") hand = t;
            else if (t.name == "Left Controller") leftHand = t;
            else if (t.parent != null && t.parent.name == "Locomotion" && t.name != "Teleportation") t.gameObject.SetActive(false);
        }
        hand.gameObject.SetActive(true);

        grabber = hand.GetComponentInChildren<NearFarInteractor>(true);
        grabber.selectInput.bypass = grabKey;
        grabber.activateInput.bypass = unused; // the click already opens doors
        grabber.gameObject.SetActive(true);
        grabber.selectEntered.AddListener(e =>
        {
            IgnoreBody(e.interactableObject, true);
            held = cam.transform.InverseTransformPoint(grabber.GetAttachTransform(e.interactableObject).position);
        });
        grabber.selectExited.AddListener(e => StartCoroutine(StopIgnoring(e.interactableObject)));

        foreach (XRRayInteractor r in hand.GetComponentsInChildren<XRRayInteractor>(true))
            if (r.name.Contains("Teleport")) teleporter = r;
        teleporter.selectInput.bypass = teleportKey;
        teleporter.gameObject.SetActive(false);

        // The left hand is only there to be seen, so its buttons do nothing.
        foreach (XRBaseInputInteractor i in leftHand.GetComponentsInChildren<XRBaseInputInteractor>(true))
        {
            i.selectInput.bypass = unused;
            i.activateInput.bypass = unused;
            if (i is XRRayInteractor) i.gameObject.SetActive(false);
        }

        PlaceHead();
        SetVrView(startInVrView && Application.isEditor);
        if (!Application.isEditor) leftHand.gameObject.SetActive(false);
    }

    /// The exported game shows no hand. It is still there and does the work. Only the teleport arc stays, to see where you land.
    private void LateUpdate()
    {
        if (Application.isEditor) return;
        hand.GetComponentsInChildren(true, handParts);
        foreach (Renderer part in handParts) if (!part.transform.IsChildOf(teleporter.transform)) part.forceRenderingOff = true;
    }

    private readonly System.Collections.Generic.List<Renderer> handParts = new System.Collections.Generic.List<Renderer>();

    private void Start() => Capture(true);

    /// The only difference is the small aiming dot, which PC view shows.
    public void SetVrView(bool on) => VrView = on;

    private void Update()
    {
        Mouse mouse = Mouse.current;
        Keyboard keys = Keyboard.current;
        if (mouse == null || keys == null) return;

        if (keys.escapeKey.wasPressedThisFrame) Capture(false);
        if (Application.isEditor && keys[switchViewKey].wasPressedThisFrame) SetVrView(!VrView);
        if (!captured && mouse.leftButton.wasPressedThisFrame)
        {
            Capture(true);
            waitForRelease = true; // this click only starts the game
        }

        Look(mouse, keys);
        Walk(keys);
        PlaceHead();
        MoveHeld(mouse);
        PlaceHand();
        Use(mouse);
    }

    private void Capture(bool on)
    {
        captured = on;
        Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !on;
    }

    private void Look(Mouse mouse, Keyboard keys)
    {
        Vector2 look = captured && Time.timeSinceLevelLoad > 0.3f ? mouse.delta.ReadValue() * mouseSpeed : Vector2.zero;
        float step = ArrowLookSpeed * Time.deltaTime;
        look.x += (Down(keys.rightArrowKey) - Down(keys.leftArrowKey)) * step;
        look.y += (Down(keys.upArrowKey) - Down(keys.downArrowKey)) * step;

        if (keys.eKey.wasPressedThisFrame) look.x += 90f;
        if (keys.qKey.wasPressedThisFrame) look.x -= 90f;

        transform.Rotate(0f, look.x, 0f, Space.World);
        pitch = Mathf.Clamp(pitch - look.y, -85f, 85f);
    }

    private void Walk(Keyboard keys)
    {
        Vector3 way = transform.forward * (Down(keys.wKey) - Down(keys.sKey)) + transform.right * (Down(keys.dKey) - Down(keys.aKey));
        way = Vector3.ClampMagnitude(way, 1f) * (keys.leftShiftKey.isPressed ? runSpeed : walkSpeed);

        fall = body.isGrounded ? -1f : fall - 9.81f * Time.deltaTime;
        body.height = eyeHeight;
        body.center = new Vector3(0f, eyeHeight / 2f + body.skinWidth, 0f);
        body.Move((way + Vector3.up * fall) * Time.deltaTime);
    }

    private static float Down(UnityEngine.InputSystem.Controls.KeyControl key) => key.isPressed ? 1f : 0f;

    private void PlaceHead()
    {
        cam.transform.SetPositionAndRotation(transform.position + Vector3.up * eyeHeight, transform.rotation * Quaternion.Euler(pitch, 0f, 0f));
    }

    private bool Carrying => grabber.hasSelection && grabber.interactablesSelected[0] is XRGrabInteractable;

    /// Holds the thing at the distance where it was grabbed, instead of pulling it into the hand.
    private void MoveHeld(Mouse mouse)
    {
        if (!Carrying) return;
        float notches = Mathf.Clamp(mouse.scroll.ReadValue().y / 120f, -3f, 3f);
        if (captured && notches != 0f)
            held *= Mathf.Clamp(held.magnitude + notches * scrollStep, nearest, farthest) / Mathf.Max(held.magnitude, 0.01f);
        grabber.interactionAttachController.MoveTo(cam.transform.TransformPoint(held));
    }

    /// The hand sits at the lower right and points at whatever is in the middle of the screen.
    private void PlaceHand()
    {
        Transform eye = cam.transform;
        Vector3 at = eye.TransformPoint(new Vector3(0.2f, -0.18f, 0.4f));
        Vector3 aim = eye.position + eye.forward * 8f;
        if (Carrying) aim = eye.TransformPoint(held); // the hand keeps pointing at what it holds
        else if (!teleportKey.IsDown
            && Physics.Raycast(eye.position + eye.forward * 0.25f, eye.forward, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
            aim = eye.position + eye.forward * Mathf.Max(hit.distance + 0.25f, 0.8f);
        hand.SetPositionAndRotation(at, Quaternion.LookRotation(aim - at, eye.up));

        Vector3 leftAt = eye.TransformPoint(new Vector3(-0.2f, -0.18f, 0.4f));
        leftHand.SetPositionAndRotation(leftAt, Quaternion.LookRotation(eye.forward, eye.up));
    }

    private void Use(Mouse mouse)
    {
        bool left = captured && mouse.leftButton.isPressed;
        bool right = captured && mouse.rightButton.isPressed;
        if (!mouse.leftButton.isPressed) waitForRelease = false;

        // Right click while carrying something throws it.
        if (grabber.hasSelection && right && !waitForRelease)
        {
            StartCoroutine(Throw(grabber.interactablesSelected[0]));
            waitForRelease = true;
        }
        grabKey.Set(left && !waitForRelease && !teleportKey.IsDown);

        // Hold right click to aim the teleport, let go to jump there.
        bool aiming = teleportKey.IsDown ? right : right && !waitForRelease && !grabber.hasSelection && !left && mouse.rightButton.wasPressedThisFrame;
        if (aiming && !teleportKey.IsDown)
        {
            grabber.gameObject.SetActive(false);
            teleporter.gameObject.SetActive(true);
            closeTeleportIn = -1;
        }
        else if (!aiming && teleportKey.IsDown) closeTeleportIn = 2; // gives the toolkit time to finish the jump
        teleportKey.Set(aiming);

        if (closeTeleportIn >= 0 && closeTeleportIn-- == 0)
        {
            teleporter.gameObject.SetActive(false);
            grabber.gameObject.SetActive(true);
        }
    }

    private IEnumerator Throw(IXRSelectInteractable item)
    {
        Rigidbody thing = item.transform.GetComponent<Rigidbody>();
        Vector3 way = (cam.transform.forward + Vector3.up * 0.15f).normalized;
        while (item != null && item.isSelected) yield return null;
        yield return new WaitForFixedUpdate(); // after the toolkit has let go of it
        if (thing != null) thing.linearVelocity = way * throwSpeed;
    }

    // What you carry should not push you around.
    private void IgnoreBody(IXRSelectInteractable item, bool ignore)
    {
        if (item == null || !(item is XRGrabInteractable grab) || grab == null) return;
        foreach (Collider c in grab.colliders) if (c != null) Physics.IgnoreCollision(body, c, ignore);
    }

    private IEnumerator StopIgnoring(IXRSelectInteractable item)
    {
        yield return new WaitForSeconds(0.6f);
        if (item is XRGrabInteractable grab && grab != null && !grab.isSelected) IgnoreBody(item, false);
    }

    // Only the aiming dot, and only in PC view.
    private void OnGUI()
    {
        if (VrView || Event.current.type != EventType.Repaint) return;
        bool canUse = grabber.hasHover && !grabber.hasSelection;
        float size = (canUse ? 12f : 6f) * Mathf.Max(1f, Screen.height / 720f);
        Color colour = canUse ? new Color(1f, 0.6f, 0.15f) : new Color(1f, 1f, 1f, 0.85f);
        GUI.DrawTexture(new Rect((Screen.width - size) / 2f, (Screen.height - size) / 2f, size, size), Texture2D.whiteTexture, UnityEngine.ScaleMode.StretchToFill, true, 0f, colour, 0f, size / 2f);
    }

    /// A button that this script presses for the VR hand.
    private class Button : IXRInputButtonReader
    {
        public bool IsDown { get; private set; }
        private int pressedAt = -1, releasedAt = -1;

        public void Set(bool down)
        {
            if (down == IsDown) return;
            IsDown = down;
            if (down) pressedAt = Time.frameCount; else releasedAt = Time.frameCount;
        }

        public bool ReadIsPerformed() => IsDown;
        public bool ReadWasPerformedThisFrame() => pressedAt == Time.frameCount;
        public bool ReadWasCompletedThisFrame() => releasedAt == Time.frameCount;
        public float ReadValue() => IsDown ? 1f : 0f;
        public bool TryReadValue(out float value) { value = ReadValue(); return IsDown; }
    }
}
