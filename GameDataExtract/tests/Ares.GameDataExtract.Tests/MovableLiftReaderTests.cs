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
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Scripts;
using Ares.Structs.Game.World;
using static Ares.GameDataExtract.Tests.PropertyBlocks;
using static Ares.GameDataExtract.Tests.SyntheticLevels;
using M = Ares.Structs.Game.World.DoorAnimationMembers;

namespace Ares.GameDataExtract.Tests;

/// <summary>Lifts with their two buttons, read from made-up level cells.</summary>
public sealed class MovableLiftReaderTests
{
    private const string CellPath = "/Game/Synthetic/Maps/Test/_Generated_/CELL";
    private const string AnimationClass = "/Script/Angelscript.SimpleAnimationSequenceComponent";
    private const string PlatformClass = "/Script/Angelscript.MovablePlatform";
    private const string Mesh = "Mesh";
    private const string Curve = "Curve";
    private const byte Adds = 1;

    // The exports of one lift, in the order Level writes them.
    private const int ExportsPerLift = 6;
    private const int MeshOffset = 1;
    private const int AnimationOffset = 2;
    private const int CurveOffset = 3;

    private static readonly string[] s_scripts =
        [PlatformClass, DoorClasses.InteractionClass, SceneComponentMembers.ClassPath, AnimationClass, AnimationClass.Replace(".", ".Default__", StringComparison.Ordinal)];

    private static readonly BunkerInteraction s_press = new(StandardInteractionType.Press, 0, InteractionMovementParameters.DefaultAlignmentSeconds, null);

    [Fact]
    public void A_level_without_lifts_has_none()
    {
        MovableLiftData lifts = Read(CookedPackage.Parse(SyntheticArchives.Package(CellPath, WorldAndLevel)));

        Assert.Empty(lifts.Lifts);
        Assert.Empty(lifts.Skipped);
    }

    /// <summary>The button on the platform hangs on the mesh that the animation raises by 100 cm; the one at the foot does not.</summary>
    [Fact]
    public void A_lift_has_two_buttons_of_its_own_and_the_one_on_the_platform_goes_along()
    {
        MovableLiftData lifts = Read(Level(new Lift("Lift_1")), "DL_Mast");

        Assert.Empty(lifts.Skipped);
        Assert.Equal(
            new MovableLift(CellPath, "Lift_1", "DL_Mast", MovablePlatformState.Start, 2.5,
                new LiftButton(new Vector3D(10, 20, 530), new Vector3D(10, 20, 630), s_press, true),
                new LiftButton(new Vector3D(40, 50, 60), new Vector3D(40, 50, 60), s_press, true)),
            Assert.Single(lifts.Lifts));
    }

    [Fact]
    public void A_lift_can_start_up_and_with_a_button_that_is_off()
    {
        MovableLift lift = Assert.Single(Read(Level(new Lift("Lift_1") { Start = MovablePlatformState.End, BaseStartsEnabled = false })).Lifts);

        Assert.Null(lift.DataLayer);
        Assert.Equal((MovablePlatformState.End, true, false), (lift.StartState, lift.PlatformButton.StartsEnabled, lift.BaseButton.StartsEnabled));
    }

    [Fact]
    public void A_lift_that_does_not_read_is_left_out_and_the_others_stay()
    {
        MovableLiftData lifts = Read(Level(
            new Lift("Lift_4"),
            new Lift("Lift_3") { Start = MovablePlatformState.MovingToEnd },
            new Lift("Lift_2") { BaseInteraction = StandardInteractionType.Hold },
            new Lift("Lift_1")));

        Assert.Equal(["Lift_1", "Lift_4"], lifts.Lifts.Select(lift => lift.Actor));
        Assert.Equal(2, lifts.Skipped.Length);
        Assert.EndsWith("Lift_2", lifts.Skipped[0].Path, StringComparison.Ordinal);
        Assert.Contains("not a plain press", lifts.Skipped[0].Reason, StringComparison.Ordinal);
        Assert.EndsWith("Lift_3", lifts.Skipped[1].Path, StringComparison.Ordinal);
        Assert.Contains("starts on its way", lifts.Skipped[1].Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Lifts_that_work_in_another_way_are_left_out()
    {
        MovableLiftData lifts = Read(Level([new Lift("Lift_0"), .. MovableLiftClasses.OtherLifts.Select((blueprint, index) => new Lift($"Lift_{index + 1}") { Blueprint = blueprint })]));

        Assert.Equal("Lift_0", Assert.Single(lifts.Lifts).Actor);
        Assert.Equal(MovableLiftClasses.OtherLifts.Count, lifts.Skipped.Length);
        Assert.All(lifts.Skipped, lift => Assert.Contains("not supported", lift.Reason, StringComparison.Ordinal));
    }

    private static MovableLiftData Read(CookedPackage level, string? dataLayer = null)
    {
        PackageObjectIndex platform = PackageObjectIndex.FromScriptPath(PlatformClass);
        CookedPackage blueprint = CookedPackage.Parse(SyntheticArchives.Package(
            MovableLiftClasses.Lifts[0],
            [("BP_MovablePlatform_MastLift_C", PackageObjectIndex.Null, PackageObjectIndex.Null, 1UL, [.. ImportReference(0), .. BitConverter.GetBytes(0), .. BitConverter.GetBytes(0)])],
            imports: [platform],
            supers: new Dictionary<int, PackageObjectIndex> { [0] = platform }));
        PackageCache packages = new(
            path => path == level.Name ? level : path == blueprint.Name ? blueprint : null,
            s_scripts.ToDictionary(PackageObjectIndex.FromScriptPath).GetValueOrDefault);
        MovableLiftReader reader = new(new MapRuleSources(packages, ScriptLayouts.Current), new ComponentReader(packages).Scenes);
        reader.ReadLevel(new MapCell(CellPath, dataLayer is null ? [] : [dataLayer]), level);
        return reader.Build();
    }

    /// <summary>A level with lifts whose mesh is 500 cm up and goes 100 cm higher within 2.5 s.</summary>
    private static CookedPackage Level(params Lift[] lifts)
    {
        PackageObjectIndex scene = PackageObjectIndex.FromScriptPath(SceneComponentMembers.ClassPath);
        PackageObjectIndex animation = PackageObjectIndex.FromScriptPath(AnimationClass);
        PackageObjectIndex interaction = PackageObjectIndex.FromScriptPath(DoorClasses.InteractionClass);
        List<(string Name, PackageObjectIndex Outer, PackageObjectIndex Class, ulong PublicHash, byte[] Payload)> exports = [.. WorldAndLevel];
        Dictionary<int, PackageObjectIndex> templates = [];
        foreach ((int package, Lift lift) in lifts.Index())
        {
            int actor = exports.Count;
            PackageObjectIndex outer = PackageObjectIndex.FromExport(actor);
            templates[actor + AnimationOffset] = PackageObjectIndex.FromScriptPath(AnimationClass.Replace(".", ".Default__", StringComparison.Ordinal));
            exports.AddRange(
            [
                (lift.Actor, PersistentLevel, Import(package, package), 0,
                    lift.Start == MovablePlatformState.Start ? Header() : [.. Header(Member("AMovablePlatform", MovableLiftClasses.StartState)), (byte)lift.Start]),
                (Mesh, outer, scene, 0, [.. Header(SceneComponentMembers.RelativeLocation), .. Vector(0, 0, 500), .. new byte[ComponentNativeData.HeadSize]]),
                (MovableLiftClasses.Animation, outer, animation, 0, Animation(Track(actor + MeshOffset, actor + CurveOffset))),
                (Curve, PackageObjectIndex.Null, PackageObjectIndex.Null, 0, RisingCurve()),
                (MovableLiftClasses.PlatformButton, outer, interaction, 0, Button(actor + MeshOffset, Vector(10, 20, 30), StandardInteractionType.Press, startsEnabled: true)),
                (MovableLiftClasses.BaseButton, outer, interaction, 0, Button(null, Vector(40, 50, 60), lift.BaseInteraction, lift.BaseStartsEnabled)),
            ]);
            Assert.Equal(actor + ExportsPerLift, exports.Count);
        }

        return CookedPackage.Parse(SyntheticArchives.Package(CellPath, exports, importedPackages: [.. lifts.Select(lift => lift.Blueprint)],
            importedHashes: [.. lifts.Select(_ => 1UL)], templates: templates));
    }

    private static int Member(string type, string name)
    {
        int index = ScriptLayouts.Current.ReflectedChain(type, out _).ToList().FindIndex(member => member.Name == name);
        Assert.NotEqual(-1, index);
        return index;
    }

    // A button: its interaction and whether it starts on when they are not the defaults, what it hangs on, and where.
    private static byte[] Button(int? parent, byte[] location, StandardInteractionType interaction, bool startsEnabled)
    {
        const string Type = "UStandardInteractionComponent";
        int scenePart = ScriptLayouts.Current.ReflectedChain(Type, out _).Count + SceneComponentMembers.ScenePart;
        List<(int Member, byte[] Value)> stored = [(scenePart + SceneComponentMembers.RelativeLocation, location)];
        if (parent is { } component)
        {
            stored.Add((scenePart + SceneComponentMembers.AttachParent, ExportReference(component)));
        }

        if (interaction != StandardInteractionDefaults.InteractionType)
        {
            stored.Add((Member(Type, ExtractionMembers.InteractionType), [(byte)interaction]));
        }

        // A bool that is false is marked in the zero mask and stores no value.
        int enabled = Member(Type, MovableLiftClasses.StartsEnabled);
        stored = [.. stored.OrderBy(member => member.Member)];
        byte[] head = startsEnabled
            ? Header([.. stored.Select(member => member.Member)])
            : [.. Fragment(enabled, 1, zeroes: true), .. Header([.. stored.Select(member => member.Member - enabled - 1)]), 1];
        return [.. head, .. stored.SelectMany(member => member.Value), .. new byte[ComponentNativeData.HeadSize]];
    }

    private static byte[] Animation(byte[] track)
    {
        ScriptTypeSchemas schemas = ScriptLayouts.Current.Schemas(new Dictionary<string, StructSchema>(StringComparer.Ordinal)
        {
            [LootContainerBlueprintMembers.ComponentSelectionStruct] = LootContainerBlueprintMembers.ComponentSelection,
        });
        return [.. Header(SchemaPrefix.IndexOf(schemas.ForPath(AnimationClass)!, M.Tracks)), .. BitConverter.GetBytes(1), .. track, 0, 0, 0, 0];
    }

    // The name map holds the level's own name before those of the exports.
    private static byte[] Track(int mesh, int curve)
    {
        string[] members = [.. ScriptTypes.ByName["FSimpleAnimationSequenceTrack"].Members.Select(member => member.Name)];
        (string Member, byte[] Value)[] stored =
        [
            (M.IdentifiedBy, [M.ByPicker]),
            (M.Picker, [.. Header(1), .. Name(mesh + 1)]),
            (M.Curve, ExportReference(curve)),
            (M.Mode, [Adds]),
        ];
        return [.. Header([.. stored.Select(member => Array.IndexOf(members, member.Member))]), .. stored.SelectMany(member => member.Value)];
    }

    // Translation Z with a key at its start and one at its end.
    private static byte[] RisingCurve() =>
        [.. Header(2), .. Header(0), .. BitConverter.GetBytes(2), .. Key(0, 0), .. Key(2.5f, 100), .. new byte[AnimationFormats.TranslateRotateCurveTrailer]];

    private static byte[] Key(float time, float value) => [0, 0, 0, .. AnimationReaderTests.Floats(time, value, 0f, 0f, 0f, 0f)];

    private sealed record Lift(string Actor)
    {
        public string Blueprint { get; init; } = MovableLiftClasses.Lifts[0];

        public MovablePlatformState Start { get; init; } = MovablePlatformState.Start;

        public StandardInteractionType BaseInteraction { get; init; } = StandardInteractionType.Press;

        public bool BaseStartsEnabled { get; init; } = true;
    }
}
