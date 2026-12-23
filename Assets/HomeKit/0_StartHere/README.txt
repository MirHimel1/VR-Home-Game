HOMEKIT - HOW TO USE IT
=======================

MAKE A WHOLE HOUSE BY ITSELF (World Generator)
  1. Open Assets/Scenes/Starter Scene
     Make a copy first: File > Save As, with the name of your project
  2. Click World_Generator in the Hierarchy, then the button
     "Open World Generator" in the Inspector
  3. Add rooms on the right and set their sizes in metres.
     "+ Washroom" and "+ Terrace" attach one to that room.
  4. Press Random until you like the drawing. Lock a room to keep it
     where it is.
  5. Press Generate.
  Everything in the house is a normal prefab: move it, turn it, delete it,
  or add more from Assets/Prefabs.
    Generate again     replaces the whole house, your changes too
    New furniture      replaces only that room
    Light color        one color for all lamps; also works after Generate
    Style              Mix of everything, Medium modern, Modern,
                       Extreme modern or Old. Choose it, then Generate.
    House number       same number and same rooms = same drawing
                       (when no room is locked)
  The generator only uses the prefabs listed in
  _System/Scripts/Editor/WorldItems.cs. Prefabs you add yourself are not
  used by it. Don't rename or delete the ones it uses.


MODERN FURNITURE
  150 modern pieces are in Assets/Prefabs, in the same room folders as
  everything else. The word in the name is the style. Type it in the
  search box of the Project window:
    Medium     calm and warm, wood          Sofa_Medium_Navy
    Modern     clean and light              Sofa_Modern_Grey
    Extreme    black, white, bold shapes    Sofa_Extreme_White_Curved
  Kitchen_Modern_Green and Kitchen_Modern_Sage are whole kitchens in one
  piece. Kitchen_Sink_, Counter_, Wall_Cabinet_ and Stove_ stand side by
  side in a row.
  Doors and drawers of the new fridges, wardrobes, cabinets, dressers and
  ovens open like the house doors: point and press.
  (The two whole kitchens do not open.)
  The models come from two free packs of the Unity Asset Store. They may
  be used in games, but not shared as files. Git skips them on purpose
  (_System/Store). Another computer that gets the project from Git needs
  both packs: log in, press "Add to My Assets", then import them with
  Window > Package Manager > My Assets. See 0_StartHere/CREDITS.txt.


BAKE THE LIGHTS (Light Baker) - always before you export
  On the Oculus itself live lamps are switched off, only the sun works.
  Without baking, the rooms are almost dark there.
  1. Click Light_Baker in the Hierarchy. If your scene has none, drag it in
     from Assets/HomeKit
  2. Choose the quality: Quick test, Good or Best
  3. Press "Bake all lights" and wait. The scene saves itself.
  Moved furniture or lamps? Bake again.
  "Back to live lights" removes the baked light.
  Fire and candles do not flicker any more once they are baked.


EXPORT THE GAME (Project Setup) - Windows only
  1. Open your own scene (not the Starter Scene) and bake the lights
  2. Click Project_Setup in the Hierarchy. If your scene has none, drag
     it in from Assets/HomeKit
  3. Fill in your name, your ID (optional), the game name and the screen.
     Your name, ID and folder are remembered on your own computer.
  4. Press "Choose..." and pick the folder for the game
  5. Press "Export Game" and wait. The first time on a computer takes
     10 minutes or more, because Unity prepares all materials. Later
     exports are much faster.
  Every export is a new folder with its own Export ID, so nothing is
  overwritten and no two exports are the same. The ID is in Game Info.txt.
  Always share the whole folder, not only the .exe.
  Only this scene goes into the game. The simulator and the HomeKit tools
  stay out of it.
  "Mouse and keyboard" is off: the game needs a headset. Turn it on if
  people should also play it on a PC without one.
  "Only change the settings" does everything except the export.


BUILD A HOME (workers)
  1. Tools > HomeKit > New Empty Scene
  2. Open Assets/Prefabs, find the item, drag it into the scene
  3. Press Play
  Don't open _System or 1_DropModelsHere.


ADD A NEW MODEL
  1. Put the file in the matching folder inside 1_DropModelsHere
       a bed     ->  Bedroom/Stationary
       a mug     ->  Kitchen/Movable
       a door    ->  House_Structure/Door_Interactive
       a wall    ->  House_Structure/Wall
  2. The finished prefab appears in the same folder in Assets/Prefabs.
     Walls, floors, ceilings, doors and windows all go to House_Structure.
     If it doesn't, press Tools > HomeKit > Build Prefabs.

  To replace a stand-in shape everywhere, give your file the same name:
  Bed.fbx replaces Bed. Any other name is added as a new item.

  Best format: .fbx. Keep the texture files beside the model.


WHAT THE FOLDER DECIDES
  Stationary          stays still, solid, you can put things on it
  Movable             falls, can be picked up and thrown
  Door_Interactive    opens and closes (HomeDoor script)
  Wall, Floor, Ceiling, Window, Curtain    stay still
  You can teleport onto anything in Floor, and onto rugs.


MODELS FROM POLY HAVEN
  The realistic furniture and objects come from Poly Haven
  (https://polyhaven.com). They are free (CC0): you may use them in
  anything, also commercially.
  To add more: write the model's id (the last part of its web address)
  in _System/PolyHaven_List.txt, then run
    Tools > HomeKit > Poly Haven > 1. Download Models
    Tools > HomeKit > Poly Haven > 2. Import Downloaded Models
  Models you already have are skipped.
  3D assets from Poly Haven, free and CC0 thanks to donations:
  https://polyhaven.com/support-us


IF A MODEL LOOKS WRONG
  Select its prefab in Assets/Prefabs, look at Home Item, change the
  value, press Rebuild:
    Wrong size          Real Size (longest side, in metres)
    Lying on its side   Turn Model (try X = -90 or X = 90)
    Too heavy or light  Weight (kg)
  Door swings together with its frame: the model is one single mesh.
  Separate the panel from the frame in Maya. Good names for the pieces
  are door_frame, door_panel and door_handle.


CONTROLS                 VR HEADSET                   PC (no headset)
  Walk                   left stick                   W A S D (Shift = run)
  Look around            look                         mouse, or arrow keys
  Turn 90 degrees        right stick left / right     Q / E
  Teleport               right stick forward, let go  hold right click, let go
  Open / close door      point, trigger               left click
  Open drawer, fridge    point, trigger               left click
  Pick up, carry         grip                         hold left click
  Move it nearer / away  right stick back / forward   mouse wheel
  Drop                   let go                       let go of left click
  Throw                  swing and let go             right click while carrying
  Free the mouse         -                            Esc (click in the game to go back)
  Switch PC / VR view    -                            V
  PC view shows a small aiming dot. VR view does not. Same controls.
  The hands and the V key are only for the Unity editor. An exported game
  on a PC shows no hands, only the small dot in the middle.
  The PC controls start by themselves when no headset is running.
  To force them, or to use Unity's own VR simulator, select VR_Player
  and change Use Simulator.


DEMO ROOM  (Assets/Scenes/Demo Room)
  A finished house that uses the prefabs. Open it to see how things
  belong together. The player starts in the master bedroom.
  Every room is one group in the Hierarchy.

LIGHTS  (Assets/Prefabs/Lights)
  Drag a light onto the floor and let go. It moves up to its usual
  height by itself. Drop it higher up and it stays where you put it.
  Sun_ / Moon_   one per scene: sets the sky and the whole mood. A new
                 one switches the old one off.
  Ceiling_       main light of a room, makes soft shadows.
  Spot_          a beam: tables, pictures, corners.
  Lamp_ Candle_ Fireplace_   small warm lights, next to a lamp or fire.
  Mood_          colours: TV glow, pink, blue, purple.
  Area_          only works after baking (Window > Rendering > Lighting).
  Room_Reflections   makes metal and mirrors reflect the room.
  Use 1 Ceiling and 1 to 3 small lights per room. More makes VR slow.

WALLS, DOORS AND WINDOWS  (Assets/Prefabs/House_Structure)
  Drag a door onto a wall and let go. It turns the right way, stands on
  the floor, and the wall opens a hole for it. Move the door and the
  hole moves too. Delete the door and the wall closes again.
  Windows work the same way, and keep the height you give them.
  A door may stand anywhere, also where two walls meet.
  Doors to choose from: White, Dark_Oak, Mahogany, Glass_Strip, and the
  front doors Bars, Squares, Diamonds and Tall_Glass.
  Windows to choose from: White (tilt), Sliding and Wooden.
  Their makers must be credited: see 0_StartHere/CREDITS.txt.
  Hole size: Wall Opening > Size on the door or window prefab.

SIZES THAT FIT TOGETHER
  Wall 2 m wide, 3 m high. Floor and Ceiling 2 x 2 m. Ceiling goes at
  height 3. Wall_Corner fills the outside corner of two walls.


FOR CLAUDE OR ANOTHER AI
  Read Catalog.json in this folder: it lists every item with its path,
  size and kind. To build a home, write a blueprint like
  4_Blueprints/Demo_Home.json, then run
  Tools > HomeKit > Build Home From Blueprint.
    x, z       position in metres (x = right, z = forward)
    y          height of the item's bottom (a Floor uses its top)
    rotation   degrees around the vertical axis
    Fronts of the built-in items face +Z. rotation 90 makes them face +X.
    Things on a table: y = the table's height + 0.02
