using System.Collections.Generic;
using System.Linq;

/// <summary>
/// What the World Generator knows about the prefabs: which ones suit which place.
/// These lists are the only place to change if a piece of furniture should be used differently.
/// </summary>
public static class WorldItems
{
    private static string[] L(string s) => s.Split(new[] { ' ', '\n', '\r' }, System.StringSplitOptions.RemoveEmptyEntries);

    // Style. Anything that is not named here suits every style.
    public static readonly HashSet<string> Modern = new HashSet<string>(L(@"Bed_Modern Bed_Upholstered Bed_Single Bed_Bunk Modern_Arm_Chair_01 Mid_Century_Lounge_Chair Modern_Coffee_Table_01 Modern_Coffee_Table_02
        Coffee_Table_01 Modern_Wooden_Cabinet Sofa_01 Sofa_02 Sofa_03 Modern_Ceiling_Lamp_01 Metal_Office_Desk Green_Chair_01 Steel_Frame_Shelves_01 Steel_Frame_Shelves_02 Wardrobe Industrial_Coffee_Table Dining_Table Shelf_01
        Interactive_Door_White Window_Sliding Window_White Hanging_Industrial_Lamp Caged_Hanging_Light Drawer_Cabinet"));
    public static readonly HashSet<string> Old = new HashSet<string>(L(@"Gothic_Bed_01 Bed_Victorian Old_Bed_Frame Vintage_Day_Bed Classic_Nightstand_01 Gothic_Commode_01 Vintage_Wooden_Drawer_01 Gothic_Cabinet_01 Vintage_Cabinet_01
        Painted_Wooden_Cabinet Painted_Wooden_Cabinet_02 Painted_Wooden_Nightstand Gothic_Coffee_Table Arm_Chair_01 Rockingchair_01 Gallinera_Chair Wooden_Chair_01 Classic_Console_01 Vintage_Grandfather_Clock_01 Wooden_Bookshelf_Worn
        Chandelier_01 Chandelier_02 Chandelier_03 Lantern_Chandelier_01 Interactive_Door_Dark_Oak Interactive_Door_Mahogany Window_Wooden Painted_Wooden_Table Fancy_Picture_Frame_01 Fancy_Picture_Frame_02 Coffee_Table_Round_01"));

    // Bedrooms
    public static readonly string[] Beds = L("Bed_Upholstered Bed_Modern Bed_Victorian Gothic_Bed_01 Bed_Single");
    public static readonly string[] SmallBeds = L("Bed_Single Old_Bed_Frame Gothic_Bed_01 Bed_Bunk");
    public static readonly string[] KidsBeds = L("Bed_Bunk Bed_Single");
    public static readonly string[] Nightstands = L("Classic_Nightstand_01 Painted_Wooden_Nightstand Side_Table_01");
    public static readonly string[] Wardrobes = L("Wardrobe Drawer_Cabinet Painted_Wooden_Cabinet_02 Gothic_Cabinet_01 Vintage_Cabinet_01");
    public static readonly string[] Dressers = L("Gothic_Commode_01 Vintage_Wooden_Drawer_01 Wooden_Table_03 Classic_Console_01 Drawer_Cabinet");
    public static readonly string[] BedroomExtras = L("Vintage_Day_Bed Painted_Wooden_Bench Vintage_Grandfather_Clock_01 Painted_Wooden_Shelves Wooden_Bookshelf_Worn Side_Table_Tall_01 Treasure_Chest");

    // Sitting
    public static readonly string[] Armchairs = L("Modern_Arm_Chair_01 Mid_Century_Lounge_Chair Arm_Chair_01 Rockingchair_01 Gallinera_Chair");
    public static readonly string[] Sofas = L("Sofa_03 Sofa_02 Sofa_01");
    public static readonly string[] CoffeeTables = L("Modern_Coffee_Table_01 Modern_Coffee_Table_02 Coffee_Table_01 Gothic_Coffee_Table Coffee_Table_Round_01 Industrial_Coffee_Table");
    public static readonly string[] TvStands = L("Modern_Wooden_Cabinet Classic_Console_01 Wooden_Table_01");
    public static readonly string[] LivingWalls = L("Wooden_Bookshelf_Worn Wooden_Display_Shelves_01 Vintage_Cabinet_01 Classic_Console_01 Vintage_Grandfather_Clock_01 Shelf_01 Side_Table_Tall_01 Gothic_Cabinet_01 Small_Wooden_Table_01 Vintage_Wooden_Drawer_01");
    public static readonly string[] Heaters = L("Scandinavian_Masonry_Heater Barrel_Stove");

    // Dining and kitchen
    public static readonly string[] DiningTables = L("Dining_Table Painted_Wooden_Table Round_Wooden_Table_01 Round_Wooden_Table_02");
    public static readonly string[] DiningChairs = L("Dining_Chair_02 Painted_Wooden_Chair_01 Painted_Wooden_Chair_02");
    public static readonly string[] DiningWalls = L("Vintage_Cabinet_01 Painted_Wooden_Cabinet Classic_Console_01 Wooden_Table_03 Gothic_Cabinet_01 Side_Table_Tall_01");
    public static readonly string[] KitchenWalls = L("Painted_Wooden_Cabinet Painted_Wooden_Cabinet_02 Kitchen/Wooden_Table_02 Coffee_Cart_01");
    public static readonly string[] BarStools = L("Metal_Stool_01 Bar_Chair_Round_01 Metal_Stool_03");
    public static readonly string[] Bins = L("Metal_Trash_Can_A Metal_Trash_Can_B");

    // Other rooms
    public static readonly string[] Desks = L("Metal_Office_Desk Wooden_Table_03 School_Desk_01");
    public static readonly string[] OfficeWalls = L("Steel_Frame_Shelves_01 Shelf_01 Steel_Frame_Shelves_02 Sofa_01 Steel_Frame_Shelves_03 Projector_Screen Standing_Chalkboard_01 Wooden_Bookshelf_Worn");
    public static readonly string[] StorageWalls = L("Worn_Metal_Rack Steel_Frame_Shelves_01 Steel_Frame_Shelves_03 Worn_Metal_Rack Wooden_Table_01 Steel_Frame_Shelves_02 Barrel_Stove Metal_Trash_Can_B Old_Bed_Frame");
    public static readonly string[] AsianWalls = L("Chinese_Cabinet Chinese_Commode Chinese_Console_Table Chinese_Screen_Panels");
    public static readonly string[] HallWalls = L("Classic_Console_01 Painted_Wooden_Bench Small_Wooden_Table_01 Side_Table_Tall_01 Chinese_Console_Table");
    public static readonly string[] FloorPlants = L("Potted_Plant_01 Potted_Plant_02");
    public static readonly string[] StorageFloor = L("Wooden_Crate_01 Wooden_Crate_02 Cardboard_Box_01 Vintage_Suitcase_A Vintage_Suitcase_B Plastic_Container Trashbag Wooden_Bucket_01 Barber_Shop_Chair_01");
    public static readonly string[] KidsFloor = L("Football_A Football_B Dirty_Football American_Football");

    // Terrace
    public static readonly string[] TerraceChairs = L("Painted_Wooden_Chair_01 Painted_Wooden_Chair_02 Plastic_Monobloc_Chair_01");
    public static readonly string[] TerraceEdge = L("Planter_Box_01 Planter_Box_02 Planter_Box_03 Potted_Plant_02 Potted_Plant_01");
    public static readonly string[] Statues = L("Gothic_Statue Bronze_Whale_Statue Bronze_Ray_Statue");

    // On the walls
    public static readonly string[] Pictures = L("Hanging_Picture_Frame_01 Hanging_Picture_Frame_02 Hanging_Picture_Frame_03 Fancy_Picture_Frame_01 Fancy_Picture_Frame_02");
    public static readonly string[] HallArt = L("Vintage_Telephone_Wall_Clock Wall_Clock Industrial_Wall_Lamp Industrial_Wall_Sconce Industrial_Caged_Sconce_A Hanging_Picture_Frame_01 Fancy_Picture_Frame_01");

    // Things that sit on a surface, in the order they are tried.
    public static readonly string[] OnNightstand = L("Alarm_Clock_01 Digital_Wrist_Watch Lantern_01 Round_Spectacles Pocket_Watch Mantel_Clock_01 Standing_Picture_Frame_02");
    public static readonly string[] OnDresser = L(@"Standing_Picture_Frame_01 Standing_Picture_Frame_02 Ceramic_Vase_01 Ceramic_Vase_02 Ceramic_Vase_03 Ceramic_Vase_04 Antique_Ceramic_Vase_01 Brass_Vase_02 Brass_Vase_03 Brass_Vase_04
        Horse_Statue_01 Carved_Wooden_Elephant Fishermans_Hat Vintage_Pocket_Watch Potted_Plant_04 Lambis_Shell Marble_Bust_01 Mantel_Clock_01 Brass_Candleholders_B Brass_Candleholders_C Lion_Head Horse_Head Bull_Head Concrete_Cat_Statue");
    public static readonly string[] OnCoffeeTable = L(@"Tea_Set_01_E Chess_Set Sungka_Board_02 Office_Notepads_E Magnifying_Glass_01 Cigarette_Case_A Vintage_Lighter Potted_Plant_04 Brass_Vase_03 Postcard_Set_01_A Postcard_Set_01_C Camera_01 Wooden_Bowl_01 Binoculars Brass_Candleholders_C");
    public static readonly string[] OnTvStand = L("Boombox Brass_Vase_03 Gaming_Console Gamepad Portable_Cassette_Player_A Ceramic_Vase_03 Standing_Picture_Frame_01 Cassette_Player");
    public static readonly string[] OnShelf = L(@"Book_Encyclopedia_Set_01_A Book_Encyclopedia_Set_01_B Book_Encyclopedia_Set_01_C Book_Encyclopedia_Set_01_D Book_Encyclopedia_Set_01_E Book_Encyclopedia_Set_01_F Book_Encyclopedia_Set_01_G
        Ceramic_Vase_02 Horse_Statue_01 Vintage_Binocular Camera_01 Book_Encyclopedia_Set_01_H Standing_Picture_Frame_01 Brass_Vase_04 Carved_Wooden_Elephant Vintage_Video_Camera Potted_Plant_04 Lantern_01 Cassette_Player Lambis_Shell Megaphone_01 Ceramic_Vase_04 Filmstrip_Projector_8mm_A");
    public static readonly string[] OnOfficeShelf = L(@"Binder_Notebook_A Binder_Notebook_B Book_Encyclopedia_Set_01_A Book_Encyclopedia_Set_01_B Book_Encyclopedia_Set_01_C Book_Encyclopedia_Set_01_D Office_Notepads_A Office_Notepads_B Office_Notepads_C Office_Notepads_H
        Cardboard_Box_01 Vintage_Radio_Transceiver Filmstrip_Projector_8mm_B Boombox Clipboard Portable_Cassette_Player_B Book_Encyclopedia_Set_01_E Book_Encyclopedia_Set_01_F Lightbulb_Led");
    public static readonly string[] OnDesk = L("Classic_Laptop Stationery_Supplies_A Stationery_Supplies_B Office_Notepads_D Stationery_Supplies_C Vintage_Stapler Office_Notepads_F Clipboard Stationery_Supplies_E Office_Notepads_G Stationery_Supplies_H");
    public static readonly string[] OnKidsShelf = L("Football_B Baseball_01 Gamepad Gaming_Console Camera_01 Megaphone_01 Vintage_Binocular Rubber_Boots_A Ukulele_01 Book_Encyclopedia_Set_01_A Book_Encyclopedia_Set_01_B Carved_Wooden_Elephant Rubber_Duck_Toy");
    public static readonly string[] OnCounter = L(@"Vintage_Electric_Kettle Wooden_Cutting_Board Yellow_Onion Sweet_Potato Jug_01 Long_Life_Food_A Long_Life_Food_B Wooden_Spoon Plastic_Thermos Wine_Bottles_01_A Ceramic_Pot Brass_Pot_01 Long_Life_Food_C Ginger_01 Metal_Jug Tea_Set_01_H Croissant Wine_Bottles_01_C");
    public static readonly string[] OnKitchenTable = L("Wicker_Basket_02 Apple_01 Lemon Lime_01 Bananas_B Pears_Asian_01 Avocado_01 Kiwi_01 Pomegranate_01 Wooden_Bowl_02 Hamburger_Buns_A Bananas_A Wicker_Basket_01 Lychee_01 Carved_Wooden_Plate");
    public static readonly string[] InCupboard = L("Tea_Set_01_F Tea_Set_01_G Ceramic_Pot Wine_Bottles_01_B Wine_Bottles_01_D Russian_Food_Cans_01_A Russian_Food_Cans_01_B Brass_Pot_01 Brass_Pan_01 Brass_Pot_02 Cheese_Box_01 Modified_Thermos Tea_Set_01_H Metal_Jug Long_Life_Food_D Brass_Vase_01");
    public static readonly string[] Cakes = L("Carrot_Cake Strawberry_Chocolate_Cake Brass_Vase_02 Wicker_Basket_02 Tea_Set_01_H Ceramic_Vase_02");
    public static readonly string[] Drinks = L("Brass_Goblets_A Brass_Goblets_B Brass_Goblets_C Tea_Set_01_A Tea_Set_01_C");
    public static readonly string[] OnBathShelf = L("SoapBottle ToiletRoll ToiletRoll Medical_Tape Medical_Box Multi_Cleaner_Bottle Bleach_Bottle All_Purpose_Cleaner");
    public static readonly string[] OnStorageShelf = L(@"Cardboard_Box_01 Plastic_Crate_01 Plastic_Crate_02 Multi_Cleaner_5_Litre Drain_Cleaner Can_Rusted Cleaner_Tin_01 Plastic_Crate_03 Leather_Cleaner_Can Pastic_Torch_6v Small_Plastic_Torch Rubber_Boots_B Rubber_Boots_C Watering_Can_Metal_01 Planter_Pot_Clay
        Cardboard_Box_01 Vintage_Radio_Transceiver Portable_Searchlight Lantern_01 Lightbulb_01 Wicker_Basket_01 Plastic_Bottle_Gallon Signal_Flashlight Russian_Food_Cans_01_C Rubber_Boots_D");
    public static readonly string[] OnAsian = L("Ceramic_Vase_01 Katana_Stand_01 Lambis_Shell Brass_Vase_04 Brass_Vase_03 Potted_Plant_04 Brass_Diya_Lantern Antique_Ceramic_Vase_01 Wooden_Lantern_01 Ceramic_Vase_04");
    public static readonly string[] OnTerrace = L("Vintage_Oil_Lamp Plastic_Bottle_Gallon Vintage_Flashlight Tea_Set_01_H Wooden_Lantern_01 Wicker_Basket_02 Portable_Searchlight Bronze_Shark_Statue");
    public static readonly string[] OnHall = L("Brass_Vase_02 Binoculars Brass_Diya_Lantern Lambis_Shell Marble_Bust_01 Concrete_Cat_Statue Antique_Ceramic_Vase_01 Chess_Set Standing_Picture_Frame_01 Potted_Plant_04");

    // Doors and windows
    public static readonly string[] FrontDoors = L("Interactive_Door_Front_Bars Interactive_Door_Front_Diamonds Interactive_Door_Front_Squares Interactive_Door_Front_Tall_Glass");
    public static readonly string[] RoomDoors = L("Interactive_Door_White Interactive_Door_Dark_Oak Interactive_Door_Mahogany");
    public const string GlassDoor = "Interactive_Door_Glass_Strip", BathDoor = "Interactive_Door_White", TerraceDoor = "Interactive_Door_Front_Tall_Glass";
    public static readonly string[] Windows = L("Window_White Window_Wooden");
    public const string WideWindow = "Window_Sliding";

    public static IEnumerable<string> All => typeof(WorldItems).GetFields().SelectMany(f => f.GetValue(null) is IEnumerable<string> many ? many : f.GetValue(null) is string one ? new[] { one } : new string[0]);
}
