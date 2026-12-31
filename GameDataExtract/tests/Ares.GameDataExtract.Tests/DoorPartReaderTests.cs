using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Scripts;
using Ares.GameDataExtract.World;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Scripts;
using Ares.Structs.Game.World;
using M = Ares.Structs.Game.World.DoorAnimationMembers;

namespace Ares.GameDataExtract.Tests;

/// <summary>What moves when a door opens and where it ends up, read from a made-up door with one leaf.</summary>
public sealed class DoorPartReaderTests
{
    private const string AnimationClass = "/Script/Angelscript.SimpleAnimationSequenceComponent";
    private const string ActorClass = "/Script/Engine.Actor";
    private const string Leaf = "DoorLeft";
    private const string Handle = "Handle";
    private const string Frame = "Frame";
    private const byte Adds = 1;
    private const byte MirrorsZ = 4;

    // The exports of the level, in order; the name map holds the level's own name before theirs.
    private static readonly string[] s_exports =
        ["World", "PersistentLevel", "Door_1", DoorClasses.ExteriorInteractionComponent, DoorClasses.InteriorInteractionComponent, "Mesh", Leaf, Handle, Frame, M.Component, "Curve", "Size"];

    private static readonly string[] s_scripts =
        [ActorClass, DoorClasses.InteractionClass, SceneComponentMembers.ClassPath, AnimationClass, AnimationClass.Replace(".", ".Default__", StringComparison.Ordinal)];

    /// <summary>The curves end 50 cm along X and turned by 90°; the handle is 10 cm along the leaf's X, and the leaf at Y 100.</summary>
    [Theory]
    [InlineData(M.ByPicker, M.Replaces, 0, 0, 10)]
    [InlineData(M.ByPicker, Adds, 0, 100, 110)]
    [InlineData(M.ByPicker, Adds, MirrorsZ, 100, 90)]
    [InlineData(M.ByName, Adds, 0, 100, 110)]
    public void A_leaf_and_what_hangs_on_it_end_where_the_curves_of_the_animation_end(byte identifiedBy, byte mode, byte mirrored, double leafY, double handleY)
    {
        CookedPackage level = Level(Track(identifiedBy, mode, mirrored));

        AssertAt(new Vector3D(1050, leafY, 0), Read(level, Leaf));
        AssertAt(new Vector3D(1050, handleY, 0), Read(level, Handle));
        Assert.Null(Read(level, Frame));
        return;

        static void AssertAt(Vector3D place, PlacedDoorPart? part)
        {
            PlacedDoorPart leaf = Assert.NotNull(part);
            Assert.Equal(("Door_1", DoorPartKind.ClosedLeaf), (leaf.Door, leaf.Kind));
            Assert.Equal(place.X, leaf.Moved.Translation.X, 6);
            Assert.Equal(place.Y, leaf.Moved.Translation.Y, 6);
            Assert.Equal(place.Z, leaf.Moved.Translation.Z, 6);
        }
    }

    /// <summary>The level places the barrier of a metro station raised.</summary>
    [Fact]
    public void A_barrier_is_placed_open_and_its_own_animation_shuts_it()
    {
        CookedPackage level = Level(Track(M.ByPicker, Adds, mirrored: 0), M.BarrierComponent);

        PlacedDoorPart leaf = Assert.NotNull(Read(level, Leaf));
        Assert.Equal(DoorPartKind.OpenLeaf, leaf.Kind);
        Assert.Equal(1050, leaf.Moved.Translation.X, 6);
        Assert.Null(Read(level, Frame));
    }

    /// <summary>The curves start at nothing and replace the place the level has the part at, which may be that of either end.</summary>
    [Fact]
    public void A_bridge_lies_flat_where_its_animation_starts_wherever_the_level_places_it()
    {
        CookedPackage level = Level(Track(M.ByPicker, M.Replaces, mirrored: 0), MovableBridgeClasses.Animation, MovableBridgeClasses.Bridges[0]);

        PlacedDoorPart deck = Assert.NotNull(Read(level, Leaf));
        Assert.Equal(("Door_1", DoorPartKind.FlatBridge), (deck.Door, deck.Kind));
        Assert.Equal(new Vector3D(1000, 0, 0), deck.Placed.Translation);
        Assert.Equal(1050, deck.Moved.Translation.X, 6);
        Assert.Null(Read(level, Frame));
    }

    /// <summary>The curves of a lift start at nothing and add to the place the level has the part at.</summary>
    [Fact]
    public void A_lift_is_down_where_the_level_places_it_and_up_where_its_animation_ends()
    {
        CookedPackage level = Level(Track(M.ByPicker, Adds, mirrored: 0), MovableLiftClasses.Animation, MovableLiftClasses.Lifts[0]);

        PlacedDoorPart platform = Assert.NotNull(Read(level, Leaf));
        Assert.Equal(("Door_1", DoorPartKind.LoweredLift), (platform.Door, platform.Kind));
        Assert.Equal((new Vector3D(1000, 100, 0), new Vector3D(1050, 100, 0)), (platform.Placed.Translation, platform.Moved.Translation));
        Assert.Null(Read(level, Frame));
    }

    [Fact]
    public void The_core_that_raiders_raise_goes_up_like_a_lift()
    {
        PlacedDoorPart core = Assert.NotNull(Read(Level(Track(M.ByPicker, Adds, mirrored: 0), FrigateDeviceMembers.RisingAnimation, FrigateDeviceMembers.RisingCoreBlueprints[0]), Leaf));
        Assert.Equal(("Door_1", DoorPartKind.LoweredLift, null), (core.Door, core.Kind, core.MovedAs));
        Assert.Equal((new Vector3D(1000, 100, 0), new Vector3D(1050, 100, 0)), (core.Placed.Translation, core.Moved.Translation));
    }

    /// <summary>All of the door new players are robbed at goes, and all of what blocks the way behind it.</summary>
    [Fact]
    public void The_door_of_the_ambush_and_its_blocker_go_as_a_whole()
    {
        CookedPackage door = Level(Track(M.ByPicker, Adds, mirrored: 0), blueprint: OnboardingClasses.AmbushDoor);
        CookedPackage blocker = Level(Track(M.ByPicker, Adds, mirrored: 0), blueprint: OnboardingClasses.BlockerBlueprint);

        Assert.Equal(DoorPartKind.ClosedLeaf, Assert.NotNull(Read(door, Leaf)).Kind);
        foreach (PlacedDoorPart part in (PlacedDoorPart[])[Assert.NotNull(Read(door, Frame)), Assert.NotNull(Read(blocker, Leaf)), Assert.NotNull(Read(blocker, Frame))])
        {
            Assert.Equal(("Door_1", DoorPartKind.Breakable, part.Placed), (part.Door, part.Kind, part.Moved));
        }
    }

    /// <summary>The boxes of an ice wall stay where they are; which of them is in the way changes.</summary>
    [Fact]
    public void An_ice_wall_has_boxes_for_when_it_is_whole_and_for_when_it_is_damaged()
    {
        CookedPackage level = Level(Track(M.ByPicker, Adds, mirrored: 0), blueprint: IceBlockerClasses.Blueprints[0], renamed: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Leaf] = IceBlockerClasses.WholeBox,
            [Handle] = IceBlockerClasses.PanelBox,
            [Frame] = IceBlockerClasses.HalfBox,
        });

        foreach ((string box, DoorPartKind kind) in ((string, DoorPartKind)[])[(Leaf, DoorPartKind.WholeIceWall), (Handle, DoorPartKind.WholeIceWall), (Frame, DoorPartKind.HalfIceWall)])
        {
            PlacedDoorPart part = Assert.NotNull(Read(level, box));
            Assert.Equal(("Door_1", kind), (part.Door, part.Kind));
            Assert.Equal(part.Placed, part.Moved);
        }

        Assert.Null(Read(level, "Mesh"));
    }

    /// <summary>The lids of the Frigate's hatches are leaves; each pair of its relay moves on its own, so it goes by a name of its own.</summary>
    [Fact]
    public void The_lids_of_the_Frigates_hatches_and_of_its_relay_open_with_their_animations()
    {
        byte[] track = Track(M.ByPicker, Adds, mirrored: 0);
        AssertLid("Door_1", Level(track, FrigateDeviceMembers.HatchAnimation, FrigateDeviceMembers.HatchBlueprints[0]));
        AssertLid(FrigateDeviceMembers.RelayPart("Door_1", 2), Level(track, FrigateDeviceMembers.RelayPairAnimation(2), FrigateDeviceMembers.RelayBlueprints[0]));
        return;

        static void AssertLid(string name, CookedPackage level)
        {
            PlacedDoorPart lid = Assert.NotNull(Read(level, Leaf));
            Assert.Equal((name, DoorPartKind.ClosedLeaf), (lid.Door, lid.Kind));
            Assert.Equal((new Vector3D(1000, 100, 0), new Vector3D(1050, 100, 0)), (lid.Placed.Translation, lid.Moved.Translation));
            Assert.Null(Read(level, Frame));
        }
    }

    /// <summary>Its curves replace the place the level has it at, so a panel is shut where they start.</summary>
    [Fact]
    public void A_panel_of_the_Frigate_opens_from_where_its_animation_starts()
    {
        CookedPackage level = Level(Track(M.ByPicker, M.Replaces, mirrored: 0), FrigateDeviceMembers.PanelAnimation, FrigateDeviceMembers.PanelBlueprints[0]);

        PlacedDoorPart panel = Assert.NotNull(Read(level, Leaf));
        Assert.Equal(("Door_1", DoorPartKind.ClosedLeaf), (panel.Door, panel.Kind));
        Assert.Equal(new Vector3D(1000, 0, 0), panel.Placed.Translation);
        Assert.Equal(1050, panel.Moved.Translation.X, 6);
        Assert.Null(Read(level, Frame));
    }

    /// <summary>A map places a few as well, which nothing destroys.</summary>
    [Fact]
    public void Only_what_one_sees_of_a_weak_point_goes_and_only_aboard_the_Frigate()
    {
        CookedPackage level = Level(Track(M.ByPicker, Adds, mirrored: 0), blueprint: FrigateDeviceMembers.WeakPointBlueprints[0]);

        PlacedDoorPart mesh = Assert.NotNull(Read(level, FrigateDeviceMembers.WeakPointMesh, aboard: true));
        Assert.Equal(("Door_1", DoorPartKind.Breakable, mesh.Placed), (mesh.Door, mesh.Kind, mesh.Moved));
        Assert.Null(Read(level, Frame, aboard: true));
        Assert.Null(Read(level, FrigateDeviceMembers.WeakPointMesh));
    }

    /// <summary>The scale curves end at 2, 1 and 0.5.</summary>
    [Fact]
    public void A_leaf_that_changes_its_size_takes_what_hangs_on_it_along()
    {
        CookedPackage level = Level(Track(M.ByPicker, Adds, mirrored: 0, scales: true));

        Assert.Equal(new Vector3D(2, 1, 0.5), Assert.NotNull(Read(level, Leaf)).Moved.Scale3D);
        Assert.Equal(120, Assert.NotNull(Read(level, Handle)).Moved.Translation.Y, 6);
    }

    [Fact]
    public void A_track_that_names_its_component_in_another_way_does_not_read()
    {
        CookedPackage level = Level(Track(identifiedBy: 1, Adds, mirrored: 0));

        Assert.Throws<InvalidDataException>(() => Read(level, Leaf));
    }

    /// <summary>The last keys of the curves are a second after their first ones.</summary>
    [Fact]
    public void A_door_takes_as_long_to_open_as_the_curves_of_its_animation()
    {
        Assert.Equal(1, Seconds(Level(Track(M.ByPicker, Adds, mirrored: 0))));
        Assert.Null(Seconds(Level(Track(M.ByPicker, Adds, mirrored: 0), "OtherAnimation")));
        return;

        static double? Seconds(CookedPackage level) => DoorPartReader.MoveSeconds(new MapRuleSources(Packages(level), ScriptLayouts.Current), level, level.Exports[Array.IndexOf(s_exports, "Door_1")]);
    }

    private static PlacedDoorPart? Read(CookedPackage level, string component, bool aboard = false)
    {
        PackageCache packages = Packages(level);
        SceneResolver scenes = new ComponentReader(packages).Scenes;
        ZenExport export = level.Exports[Array.IndexOf(s_exports, component)];
        return new DoorPartReader(new MapRuleSources(packages, ScriptLayouts.Current), scenes, aboard).Read(level, export, scenes.WorldTransform(level, export));
    }

    private static PackageCache Packages(CookedPackage level) =>
        new(path => path == level.Name ? level : null, s_scripts.ToDictionary(PackageObjectIndex.FromScriptPath).GetValueOrDefault);

    /// <summary>A level with one door, or an actor of a Blueprint: its mesh at X 1000, on that the leaf and a frame, and on the leaf a handle.</summary>
    private static CookedPackage Level(byte[] track, string animation = M.Component, string? blueprint = null, Dictionary<string, string>? renamed = null)
    {
        IEnumerable<string> names = s_exports.Select(name => name == M.Component ? animation : renamed?.GetValueOrDefault(name) ?? name);
        PackageObjectIndex level = PackageObjectIndex.FromExport(1);
        PackageObjectIndex door = PackageObjectIndex.FromExport(2);
        PackageObjectIndex button = PackageObjectIndex.FromScriptPath(DoorClasses.InteractionClass);
        PackageObjectIndex scene = PackageObjectIndex.FromScriptPath(SceneComponentMembers.ClassPath);
        (PackageObjectIndex Outer, PackageObjectIndex Class, byte[] Block)[] exports =
        [
            (PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath(MapWorldClasses.World), []),
            (PackageObjectIndex.FromExport(0), PackageObjectIndex.FromScriptPath(MapWorldClasses.Level), []),
            (level, blueprint is null ? PackageObjectIndex.FromScriptPath(ActorClass) : SyntheticLevels.Import(0), []),
            (door, button, []),
            (door, button, []),
            (door, scene, Component(null, 1000, 0)),
            (door, scene, Component("Mesh", 0, 100)),
            (door, scene, Component(Leaf, 10, 0)),
            (door, scene, Component("Mesh", 0, 200)),
            (door, PackageObjectIndex.FromScriptPath(AnimationClass), Animation(track)),
            (PackageObjectIndex.Null, PackageObjectIndex.Null, Curves()),
            (PackageObjectIndex.Null, PackageObjectIndex.Null, [.. PropertyBlocks.Header(0, 1, 2), .. Curve(2), .. Curve(1), .. Curve(0.5f), 0, 0, 0, 0]),
        ];
        return CookedPackage.Parse(SyntheticArchives.Package("/Game/Map/Cell", [.. exports.Zip(names, (export, name) => (name, export.Outer, export.Class, 0UL, export.Block))],
            importedPackages: blueprint is null ? [] : [blueprint], importedHashes: [1],
            templates: new Dictionary<int, PackageObjectIndex>
            {
                [Array.IndexOf(s_exports, M.Component)] = PackageObjectIndex.FromScriptPath(AnimationClass.Replace(".", ".Default__", StringComparison.Ordinal)),
            }));
    }

    private static byte[] Component(string? parent, double x, double y) =>
    [
        .. parent is null ? PropertyBlocks.Header(SceneComponentMembers.RelativeLocation)
            : (byte[])[.. PropertyBlocks.Header(SceneComponentMembers.AttachParent, SceneComponentMembers.RelativeLocation), .. Reference(parent)],
        .. PropertyBlocks.Vector(x, y, 0),
        .. new byte[ComponentNativeData.HeadSize],
    ];

    private static byte[] Animation(byte[] track)
    {
        ScriptTypeSchemas schemas = ScriptLayouts.Current.Schemas(new Dictionary<string, StructSchema>(StringComparer.Ordinal)
        {
            [LootContainerBlueprintMembers.ComponentSelectionStruct] = LootContainerBlueprintMembers.ComponentSelection,
        });
        return [.. PropertyBlocks.Header(SchemaPrefix.IndexOf(schemas.ForPath(AnimationClass)!, M.Tracks)), .. BitConverter.GetBytes(1), .. track, 0, 0, 0, 0];
    }

    // A track that moves the leaf along the curves.
    private static byte[] Track(byte identifiedBy, byte mode, byte mirrored, bool scales = false)
    {
        string[] members = [.. ScriptTypes.ByName["FSimpleAnimationSequenceTrack"].Members.Select(member => member.Name)];
        (string Member, byte[] Value)[] stored =
        [
            // What does not count names another component.
            (M.IdentifiedBy, [identifiedBy]),
            (M.NamedComponent, PropertyBlocks.Name(Array.IndexOf(s_exports, identifiedBy == M.ByName ? Leaf : Frame) + 1)),
            (M.Picker, [.. PropertyBlocks.Header(1), .. PropertyBlocks.Name(Array.IndexOf(s_exports, identifiedBy == M.ByName ? Frame : Leaf) + 1)]),
            (M.Curve, Reference("Curve")),
            (M.ScaleCurve, scales ? Reference("Size") : new byte[sizeof(int)]),
            (M.MirroredRotation, [mirrored]),
            (M.Mode, [mode]),
        ];
        return [.. PropertyBlocks.Header([.. stored.Select(member => Array.IndexOf(members, member.Member))]), .. stored.SelectMany(member => member.Value)];
    }

    // Translation X and rotation Z, each with a key at its start and one at its end.
    private static byte[] Curves() => [.. PropertyBlocks.Header(0, 5), .. Curve(50), .. Curve(90), .. new byte[AnimationFormats.TranslateRotateCurveTrailer]];

    private static byte[] Curve(float end) => [.. PropertyBlocks.Header(0), .. BitConverter.GetBytes(2), .. Key(0, 0), .. Key(1, end)];

    private static byte[] Key(float time, float value) => [0, 0, 0, .. AnimationReaderTests.Floats(time, value, 0f, 0f, 0f, 0f)];

    private static byte[] Reference(string export) => BitConverter.GetBytes(Array.IndexOf(s_exports, export) + 1);
}
