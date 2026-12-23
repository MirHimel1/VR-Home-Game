using UnityEngine;

/// <summary>
/// The label that HomeKit puts on every finished prefab.
/// You normally never add this yourself: the builder does it.
/// </summary>
[DisallowMultipleComponent]
public class HomeItem : MonoBehaviour
{
    public enum Kind { Stationary, Movable, Interactive }

    [Tooltip("Decided by the folder the model was dropped in.")]
    public Kind kind;

    [Tooltip("The folder this item belongs to, for example Kitchen.")]
    public string category;

    [Tooltip("True while this is only a simple stand-in shape.")]
    public bool isPlaceholder;

    [Header("Change these on the prefab, then press Rebuild")]
    [Tooltip("Longest side in metres. 0 = the builder decides.")]
    [Min(0f)] public float realSize;

    [Tooltip("Turn the model if it faces the wrong way or lies on its side.")]
    public Vector3 turnModel;

    [Tooltip("Weight in kg, only for movable items. 0 = the builder decides.")]
    [Min(0f)] public float weight;

    [HideInInspector] public string sourceGuid;
    [HideInInspector] public string sourcePart; // A, B, C when one file holds several things

    private const float LostBelow = -10f;
    private Vector3 startPosition;
    private Quaternion startRotation;
    private Rigidbody body;

    private void Start()
    {
        startPosition = transform.position;
        startRotation = transform.rotation;
        body = GetComponent<Rigidbody>();
        if (kind != Kind.Movable || body == null) enabled = false;
    }

    // A movable item that falls out of the world comes back to where it started.
    private void Update()
    {
        if (transform.position.y > LostBelow) return;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        transform.SetPositionAndRotation(startPosition, startRotation);
    }
}
