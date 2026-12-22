using UnityEngine;

/// <summary>
/// A wall that opens a hole by itself for every door or window placed in it.
/// The cutting happens while you edit the scene (see WallCutter) and is saved with the scene.
/// </summary>
[DisallowMultipleComponent]
public class HomeWall : MonoBehaviour
{
    // What is cut out right now, so that a wall is only rebuilt when something changed.
    [HideInInspector] public string cutNow = "";
    [HideInInspector] public Transform cutPieces;
}
