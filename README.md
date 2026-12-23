# VR Home Game

A VR house you can walk through, made in Unity. Pick up and throw objects, open doors, and build your own rooms by dragging in ready-made prefabs.

## Open it

1. Install **Unity 6000.4.7f1 (Unity 6)** with Unity Hub.
2. Download or clone this repository and add the folder in Unity Hub.
3. The first start takes a while, because Unity imports all models.
4. Open `Assets/Scenes/Demo Room` and press **Play**. You start in the master bedroom.

Works with a PC VR headset, or with mouse and keyboard for testing.

## What is inside

| Folder | What it is |
|---|---|
| `Assets/Prefabs` | Ready furniture, doors, windows, walls and lights. Drag and drop. |
| `Assets/Scenes/Demo Room` | A furnished house that shows how everything fits together |
| `Assets/HomeKit` | The tools behind it. Start with `0_StartHere/README.txt` |

- Drop a door or window on a wall and the wall cuts its own hole.
- Drop a light on the floor and it moves up to its usual height.
- Put a new model in `Assets/HomeKit/1_DropModelsHere` and it becomes a finished prefab.

## Credits

Most furniture and small items: [Poly Haven](https://polyhaven.com) (CC0).
Doors, windows and modern beds: several artists on Sketchfab (CC BY 4.0), listed in [CREDITS.txt](Assets/HomeKit/0_StartHere/CREDITS.txt).
VR template and interaction samples: Unity Technologies.
Modern furniture: DevDen ArchViz Vol 1 - Scotland by DevDen and Furniture Mega Pack - Free by dlgames (Unity Asset Store license).

**Keep this repository private.** The Asset Store license does not allow sharing those model files publicly.
