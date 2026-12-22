using UnityEngine;

/// <summary>
/// Sits on doors and windows. Tells the walls how big the hole must be.
/// </summary>
[DisallowMultipleComponent]
public class WallOpening : MonoBehaviour
{
    [Tooltip("Width and height of the hole in metres.")]
    public Vector2 size = new Vector2(1f, 2.1f);

    [Tooltip("How far above the pivot the hole starts.")]
    public float bottom;

    [Tooltip("Doors stand on the floor. Windows keep the height you give them.")]
    public bool standsOnFloor = true;

    [Tooltip("Height for a window that is dropped on the floor.")]
    public float usualHeight = 0.9f;

    [Tooltip("Tick this if the model's width runs along its Z axis.")]
    public bool sideways;

    public Vector3 Right => sideways ? transform.forward : transform.right;

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.8f, 1f);
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation * Quaternion.Euler(0f, sideways ? 90f : 0f, 0f), transform.lossyScale);
        Gizmos.DrawWireCube(new Vector3(0f, bottom + size.y / 2f, 0f), new Vector3(size.x, size.y, 0.3f));
    }
}
