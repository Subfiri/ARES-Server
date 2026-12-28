using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Scripts;
using Ares.GameDataExtract.World;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Tests;

/// <summary>The regular doors of a map, read from made-up cells whose doors use made-up Blueprints.</summary>
public sealed class DoorReaderTests
{
    private const string Cell = "/Game/Map/_Generated_/Cell";
    private const string OtherCell = "/Game/Map/_Generated_/Other";
    private const string LayeredCell = "/Game/Map/_Generated_/Layered";
    private const string Layer = "DataLayer_A";
    private const string Window = "/Game/Doors/BP_Window";
    private const string Harvester = "/Game/Doors/BP_Harvester";
    private const string Other = "/Game/Doors/BP_Other";
    private const string Puzzle = "/Game/Pioneer/Interactables/Doors/BP_InteractiveDoor_RootCellar_Carry_01";
    private const string OtherClass = "/Script/Angelscript.SimpleDoorActor";
    private const string GeneratedClass = "/Script/Engine.BlueprintGeneratedClass";
    private const string World = "Map";
    private const string Area = "Area_1";

    private static readonly string[] s_blueprints = [Window, Harvester, Other, Puzzle];
    private static readonly string[] s_classes = [DoorClasses.ActorClass, DoorClasses.HarvesterDoorClass, OtherClass];
    private static readonly string[] s_scripts = [.. s_classes, .. s_classes.Select(path => path.Replace(".", ".Default__", StringComparison.Ordinal)), GeneratedClass, DoorClasses.InteractionClass];

    private static readonly string[] s_buttons = [.. DoorClasses.InteractionComponents, DoorClasses.BreachInteractionComponent, DoorClasses.UnlockInteractionComponent];

    private static readonly StructSchema s_door = Schema(DoorClasses.ActorClass);

    [Fact]
    public void A_door_is_told_by_its_script_class_and_not_by_its_name()
    {
        ImmutableArray<DoorPlacement> doors = Read([], Level(Cell,
            ("StaticMeshActor_1", Window, Block((DoorStartFlagMembers.StartAsOpened, [1]))),
            ("BP_Window_C_1", Other, Block())));

        DoorPlacement door = Assert.Single(doors);
        Assert.Equal((Cell, "StaticMeshActor_1", true, false, true), (door.Cell, door.Actor, door.StartAsOpened, door.StartAsLocked, door.StartAsPowered));
        Assert.Null(door.ExploitPreventionArea);
    }

    [Theory]
    [InlineData($"{DoorClasses.PuzzleActorPrefix}01_C_", Window)]
    [InlineData("Door_", Puzzle)]
    public void A_door_of_a_puzzle_is_listed_only_when_a_device_powers_it(string name, string blueprint)
    {
        CookedPackage[] levels =
        [
            Level(Cell, ($"{name}1", blueprint, Block()), ($"{name}2", blueprint, Block()), ("Window_1", Window, Block())),
            Level(OtherCell, ($"{name}1", blueprint, Block())),
        ];

        ImmutableArray<DoorPlacement> doors = Read([], levels, Block(), new PoweredDoor(Cell, $"{name}1", OpensWithPower: true));

        Assert.Equal([(Cell, $"{name}1"), (Cell, "Window_1")], doors.Select(door => (door.Cell, door.Actor)));
        Assert.Equal((Cell, "Window_1"), Assert.Single(Read([], levels, Block()).Select(door => (door.Cell, door.Actor))));
    }

    [Fact]
    public void A_door_has_the_places_of_its_buttons()
    {
        DoorPlacement door = Assert.Single(Read([], Level(Cell, ("Door_1", Window, Block()))));

        Assert.Equal(new DoorButtonPlaces(Exterior: new Vector3D(100, 20, 30), Interior: new Vector3D(200, 20, 30), Breach: new Vector3D(300, 20, 30),
            Unlock: new Vector3D(400, 20, 30)), door.ButtonPlaces);
        Assert.Null(door.Held);
    }

    [Fact]
    public void A_door_of_a_Harvester_is_held_open_and_has_only_its_two_buttons()
    {
        byte[] block = Block(Schema(DoorClasses.HarvesterDoorClass), (HeldDoorMembers.OpenDuration, BitConverter.GetBytes(5.0)));

        DoorPlacement door = Assert.Single(Read([], Level(Cell, ("Door_1", Harvester, block))));

        DoorHold hold = new(InteractionMovementParameters.DoorButtonAlignmentSeconds, HeldDoorMembers.DefaultHoldSeconds);
        Assert.Equal(new HeldDoor(hold, hold, 5), door.Held);
        Assert.Equal(new DoorButtonPlaces(Exterior: new Vector3D(100, 20, 30), Interior: new Vector3D(200, 20, 30)), door.ButtonPlaces);
    }

    [Fact]
    public void A_door_may_name_the_area_of_another_cell()
    {
        ExploitPreventionAreaPlacement area = new(OtherCell, Area);

        ImmutableArray<DoorPlacement> doors = Read([area],
            Level(Cell, ("Far_1", Window, Block((DoorUnlockMembers.LockedRoomExploitPreventionArea, AreaPath(OtherCell))))),
            Level(OtherCell, ("Near_1", Window, Block((DoorUnlockMembers.LockedRoomExploitPreventionArea, AreaPath(OtherCell))))));

        Assert.Equal([(Cell, Area, OtherCell), (OtherCell, Area, null)], doors.Select(door => (door.Cell, door.ExploitPreventionArea, door.ExploitPreventionAreaCell)));
    }

    [Fact]
    public void A_door_has_the_data_layer_of_its_cell()
    {
        ImmutableArray<DoorPlacement> doors = Read([], Level(Cell, ("Always_1", Window, Block())), Level(LayeredCell, ("Layered_1", Window, Block())));

        Assert.Equal([("Always_1", null), ("Layered_1", Layer)], doors.OrderBy(door => door.Actor, StringComparer.Ordinal).Select(door => (door.Actor, door.DataLayer)));
    }

    [Fact]
    public void A_door_whose_area_is_not_on_the_map_does_not_read()
    {
        CookedPackage level = Level(Cell, ("Far_1", Window, Block((DoorUnlockMembers.LockedRoomExploitPreventionArea, AreaPath(OtherCell)))));

        Assert.Contains("does not place", Assert.Throws<InvalidDataException>(() => Read([new ExploitPreventionAreaPlacement(Cell, Area)], level)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Unlock_items_of_the_blueprint_are_read_from_its_own_package()
    {
        // The item reference is to the third export of the Blueprint's package: in the level that is the door itself.
        ImmutableArray<DoorPlacement> doors = Read([], Level(Cell, ("Cellar_1", Window, Block((DoorStartFlagMembers.StartAsLocked, [1])))),
            Block((DoorUnlockMembers.UnlockRequiredItems, Items((3, 2)))));

        Assert.Equal([new DoorUnlockItem($"{Window}.BP_Key_C", 2, true)], Assert.Single(doors).UnlockItems);
    }

    [Fact]
    public void An_unlock_item_without_a_class_leaves_the_door_without_a_usable_unlock_button()
    {
        ImmutableArray<DoorPlacement> doors = Read([], Level(Cell,
            ("Door_1", Window, Block((DoorStartFlagMembers.StartAsLocked, [1]), (DoorUnlockMembers.UnlockRequiredItems, Items((0, 1)))))));

        Assert.True(Assert.Single(doors).StartAsLocked);
        Assert.Empty(doors[0].UnlockItems);
    }

    private static ImmutableArray<DoorPlacement> Read(ImmutableArray<ExploitPreventionAreaPlacement> areas, params CookedPackage[] levels) => Read(areas, levels, Block());

    private static ImmutableArray<DoorPlacement> Read(ImmutableArray<ExploitPreventionAreaPlacement> areas, CookedPackage level, byte[] defaults) => Read(areas, [level], defaults);

    private static ImmutableArray<DoorPlacement> Read(ImmutableArray<ExploitPreventionAreaPlacement> areas, CookedPackage[] levels, byte[] defaults, params PoweredDoor[] powered)
    {
        Dictionary<string, CookedPackage> packages = new(StringComparer.Ordinal)
        {
            [Window] = Blueprint(Window, DoorClasses.ActorClass, defaults),
            [Harvester] = Blueprint(Harvester, DoorClasses.HarvesterDoorClass, Block()),
            [Other] = Blueprint(Other, OtherClass, Block()),
            [Puzzle] = Blueprint(Puzzle, DoorClasses.ActorClass, Block()),
        };
        Dictionary<PackageObjectIndex, string> scripts = s_scripts.ToDictionary(PackageObjectIndex.FromScriptPath);
        PackageCache cache = new(packages.GetValueOrDefault, scripts.GetValueOrDefault);
        DoorReader reader = new(new MapRuleSources(cache, ScriptLayouts.Current), new ComponentReader(cache));
        foreach (CookedPackage level in levels)
        {
            reader.ReadLevel(new MapCell(level.Name, level.Name == LayeredCell ? [Layer] : []), level);
        }

        return reader.Build(areas, powered);
    }

    /// <summary>A Blueprint of <paramref name="script"/> that declares no member, its defaults and an item class.</summary>
    private static CookedPackage Blueprint(string path, string script, byte[] defaults)
    {
        string name = path[(path.LastIndexOf('/') + 1)..];
        byte[] type = [.. PropertyBlocks.Header(), 0, 0, 0, 0, .. BitConverter.GetBytes(-1), .. BitConverter.GetBytes(0), .. BitConverter.GetBytes(0), .. new byte[8]];
        PackageObjectIndex generated = PackageObjectIndex.FromScriptPath(GeneratedClass);
        return CookedPackage.Parse(SyntheticArchives.Package(path,
            [
                ($"{name}_C", PackageObjectIndex.Null, generated, 1, type),
                ($"Default__{name}_C", PackageObjectIndex.Null, PackageObjectIndex.FromExport(0), 2, defaults),
                ("BP_Key_C", PackageObjectIndex.Null, generated, 3, type),
            ],
            imports: [PackageObjectIndex.FromScriptPath(script)],
            templates: new Dictionary<int, PackageObjectIndex> { [1] = PackageObjectIndex.FromScriptPath(script.Replace(".", ".Default__", StringComparison.Ordinal)) },
            supers: new Dictionary<int, PackageObjectIndex> { [0] = PackageObjectIndex.FromScriptPath(script) }));
    }

    /// <summary>A button component that stores only where it is.</summary>
    private static byte[] Button(double x)
    {
        // The members of the button's script class and of the one it derives from come before the scene component's.
        const int ScriptMembers = 30 + 35;
        return [.. PropertyBlocks.Header(ScriptMembers + SceneComponentMembers.RelativeLocation), .. PropertyBlocks.Vector(x, 20, 30), .. new byte[ComponentNativeData.HeadSize]];
    }

    /// <summary>A level placing <paramref name="doors"/>, each with its four buttons, 100 cm apart.</summary>
    private static CookedPackage Level(string package, params (string Name, string Blueprint, byte[] Block)[] doors)
    {
        List<(string, PackageObjectIndex, PackageObjectIndex, ulong, byte[])> exports =
        [
            (World, PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath("/Script/Engine.World"), 0, []),
            ("PersistentLevel", PackageObjectIndex.FromExport(0), PackageObjectIndex.FromScriptPath(MapWorldClasses.Level), 0, []),
        ];
        Dictionary<int, PackageObjectIndex> templates = [];
        foreach ((string name, string blueprint, byte[] block) in doors)
        {
            int actor = exports.Count;
            templates[actor] = Import(blueprint, 1);
            exports.Add((name, PackageObjectIndex.FromExport(1), Import(blueprint, 0), 0, block));
            exports.AddRange(s_buttons.Select((component, index) =>
                (component, PackageObjectIndex.FromExport(actor), PackageObjectIndex.FromScriptPath(DoorClasses.InteractionClass), 0UL, Button(100 * (index + 1)))));
        }

        return CookedPackage.Parse(SyntheticArchives.Package(package, exports, importedPackages: s_blueprints, importedHashes: [1, 2],
            extraNames: [Cell, OtherCell], templates: templates));
    }

    private static PackageObjectIndex Import(string blueprint, int hash) =>
        new(((ulong)PackageObjectKind.PackageImport << 62) | ((ulong)Array.IndexOf(s_blueprints, blueprint) << 32) | (uint)hash);

    private static StructSchema Schema(string script) => ScriptLayouts.Current.Schemas(new Dictionary<string, StructSchema>(StringComparer.Ordinal)).ForPath(script)!;

    /// <summary>A door block storing <paramref name="members"/>.</summary>
    private static byte[] Block(params (string Member, byte[] Value)[] members) => Block(s_door, members);

    private static byte[] Block(StructSchema door, params (string Member, byte[] Value)[] members)
    {
        (int Index, byte[] Value)[] stored = [.. members.Select(member => (SchemaPrefix.IndexOf(door, member.Member), member.Value)).OrderBy(member => member.Item1)];
        return [.. PropertyBlocks.Header([.. stored.Select(member => member.Index)]), .. stored.SelectMany(member => member.Value), 0, 0, 0, 0];
    }

    private static byte[] Items(params (int Reference, int Amount)[] items) =>
    [
        .. BitConverter.GetBytes(items.Length),
        .. items.SelectMany(item => (byte[])[.. PropertyBlocks.Header(0, 1, 2), .. BitConverter.GetBytes(item.Reference), .. BitConverter.GetBytes(item.Amount), 1]),
    ];

    /// <summary>A soft path to <see cref="Area"/>, in a level that places one door: its name map holds the names of its seven exports, then the cells.</summary>
    private static byte[] AreaPath(string cell) => [.. PropertyBlocks.Name(cell == Cell ? 8 : 9), .. PropertyBlocks.Name(1), .. PropertyBlocks.String($"PersistentLevel.{Area}")];
}
