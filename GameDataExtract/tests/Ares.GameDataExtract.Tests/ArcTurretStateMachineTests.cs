using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Enemies.Abilities;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.Registry;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Inventory;

namespace Ares.GameDataExtract.Tests;

/// <summary>
/// The turret settings of a capability's state machine, whose graph refers to two state machines: a turret, and another
/// Blueprint that may lack a turret's members.
/// </summary>
public sealed class ArcTurretStateMachineTests
{
    private const string MachineScript = "/Script/Angelscript.CapabilityStateMachine";
    private const string GeneratedClass = "/Script/SMSystem.SMBlueprintGeneratedClass";
    private const string GraphMachine = "/Script/SMSystem.SMStateMachine";
    private const string TurretPackage = "/Game/SM_Turret";
    private const string OtherPackage = "/Game/SM_Other";
    private const string GraphPackage = "/Game/CSM_Gun";
    private const string None = "None";
    private const byte DurationPattern = 4;

    /// <summary>Chain index of a graph's referenced template name, and of the flag of the node its state machine starts in.</summary>
    private const int TemplateNameMember = 8;

    private const int RootMember = 12;

    private static readonly string[] s_turretMembers = [TurretStateMachineReader.WindUpTime, TurretStateMachineReader.WindDownTime, TurretStateMachineReader.LockBeforeActivation];
    private static readonly string[] s_typeNames = ["DoubleProperty", "BoolProperty", "StructProperty", None];

    [Fact]
    public void The_state_machine_the_graph_starts_in_gives_the_values_over_its_class_defaults()
    {
        PropertyBag turret = Read(turretStarts: true, otherStarts: false);

        Assert.Equal(1.5, turret.Get<double>(TurretStateMachineReader.WindUpTime));
        Assert.Equal(0.5, turret.Get<double>(TurretStateMachineReader.WindDownTime));
        Assert.False(turret.Contains(TurretStateMachineReader.LockBeforeActivation));

        // The class default stores the pattern kind and the time between activations, the template only the kind.
        PropertyBag pattern = turret.Get<PropertyBag>(TurretStateMachineReader.ActivationPatternData);
        Assert.Equal((byte)0, pattern.Get<byte>("ActivationPattern"));
        Assert.Equal(1.25, pattern.Get<double>("TimeBetweenActivations"));
    }

    [Theory]
    [InlineData(false, false, "starts in 0 referenced state machines")]
    [InlineData(true, true, "starts in 2 referenced state machines")]
    [InlineData(false, true, "has no WindUpTime")]
    public void A_graph_that_does_not_start_in_one_turret_is_not_supported(bool turretStarts, bool otherStarts, string reason)
    {
        UnsupportedCapabilityException error = Assert.Throws<UnsupportedCapabilityException>(() => Read(turretStarts, otherStarts));

        Assert.Contains(reason, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_class_that_refers_to_no_other_and_says_how_long_it_winds_down_is_the_state_machine_itself()
    {
        (TurretStateMachineReader reader, _) = Machines(true, false, []);
        CookedPackage own = Machine("/Game/SM_Own", "SM_Own", [TurretStateMachineReader.WindUpTime, TurretStateMachineReader.WindDownTime],
            [.. PropertyBlocks.Header(1), .. BitConverter.GetBytes(6.0), 0, 0, 0, 0]);

        (PropertyBag values, bool isTurret) = reader.ReadStart(new ExportRef(own, own.Exports[0]));

        Assert.False(isTurret);
        Assert.Equal((0.0, 6.0), (values.Get(TurretStateMachineReader.WindUpTime, 0.0), values.Get<double>(TurretStateMachineReader.WindDownTime)));
    }

    [Fact]
    public void A_graph_that_chooses_gives_every_machine_that_winds_up_and_down_and_which_are_turrets()
    {
        (TurretStateMachineReader reader, ExportRef graph) = Machines(false, false, [TurretStateMachineReader.WindUpTime, TurretStateMachineReader.WindDownTime]);
        Assert.Equal([(1.5, true), (0.0, false)], reader.ReadAll(graph).Select(machine => (machine.Values.Get(TurretStateMachineReader.WindUpTime, 0.0), machine.IsTurret)));

        // One that does neither is left out.
        (reader, graph) = Machines(false, false, []);
        Assert.True(Assert.Single(reader.ReadAll(graph)).IsTurret);
    }

    private static PropertyBag Read(bool turretStarts, bool otherStarts)
    {
        (TurretStateMachineReader reader, ExportRef graph) = Machines(turretStarts, otherStarts, []);
        return reader.Read(graph);
    }

    private static (TurretStateMachineReader Reader, ExportRef Graph) Machines(bool turretStarts, bool otherStarts, string[] otherMembers)
    {
        CookedPackage turret = Machine(TurretPackage, "SM_Turret", s_turretMembers,
            [.. PropertyBlocks.Header(1, s_turretMembers.Length + PatternMember()), .. BitConverter.GetBytes(0.5), .. Pattern(DurationPattern, 1.25), 0, 0, 0, 0]);
        CookedPackage other = Machine(OtherPackage, "SM_Other", otherMembers, [.. PropertyBlocks.Header(), 0, 0, 0, 0]);
        CookedPackage graph = Graph(turretStarts, otherStarts);
        Dictionary<PackageObjectIndex, string> scripts = new[] { MachineScript, GeneratedClass, GraphMachine }.ToDictionary(PackageObjectIndex.FromScriptPath);
        PackageCache packages = new(path => path switch
        {
            TurretPackage => turret,
            OtherPackage => other,
            _ => null,
        }, scripts.GetValueOrDefault);
        ItemSources sources = new(packages, AssetRegistry.Parse(SyntheticLootScripts.EmptyRegistry()), ScriptLayouts.Current);
        return (new TurretStateMachineReader(sources), new ExportRef(graph, graph.Exports[0]));
    }

    /// <summary>A Blueprint state machine declaring <paramref name="members"/>, with class default block <paramref name="defaults"/>.</summary>
    private static CookedPackage Machine(string path, string name, string[] members, byte[] defaults)
    {
        string[] exports = [$"{name}_C", $"Default__{name}_C"];
        string[] names = [path, .. exports, .. s_typeNames, .. members];
        byte[] declared =
        [
            .. members.SelectMany(member => member == TurretStateMachineReader.LockBeforeActivation
                ? [.. Member(names, "BoolProperty", member, 1), .. new byte[6]]
                : Member(names, "DoubleProperty", member, sizeof(double))),
        ];
        return CookedPackage.Parse(SyntheticArchives.Package(path,
            [
                (exports[0], PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath(GeneratedClass), 1, Class(members.Length, declared)),
                (exports[1], PackageObjectIndex.Null, PackageObjectIndex.FromExport(0), 2, defaults),
            ],
            imports: [PackageObjectIndex.FromScriptPath(MachineScript)],
            extraNames: [.. s_typeNames, .. members],
            supers: new Dictionary<int, PackageObjectIndex> { [0] = PackageObjectIndex.FromScriptPath(MachineScript) }));
    }

    /// <summary>The capability's state machine: a graph with a node and a template for each of the two state machines.</summary>
    private static CookedPackage Graph(bool turretStarts, bool otherStarts)
    {
        const string TurretTemplate = "Turret_Reference";
        const string OtherTemplate = "Other_Reference";
        string[] exports = ["CSM_Gun_C", "Default__CSM_Gun_C", TurretTemplate, OtherTemplate];
        string[] members = ["TurretNode", "OtherNode"];
        string[] names = [GraphPackage, .. exports, .. s_typeNames, .. members];
        byte[] declared = [.. members.SelectMany(member => (byte[])[.. Member(names, "StructProperty", member, 1), .. BitConverter.GetBytes(-2)])];
        byte[] template =
        [
            .. PropertyBlocks.Header(0, s_turretMembers.Length + PatternMember()), .. BitConverter.GetBytes(1.5), .. PropertyBlocks.Header(0), 0, 0, 0, 0, 0,
        ];
        return CookedPackage.Parse(SyntheticArchives.Package(GraphPackage,
            [
                (exports[0], PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath(GeneratedClass), 0, Class(members.Length, declared)),
                (exports[1], PackageObjectIndex.Null, PackageObjectIndex.FromExport(0), 0,
                    [.. PropertyBlocks.Header(0, 1), .. Node(TurretTemplate, turretStarts), .. Node(OtherTemplate, otherStarts), 0, 0, 0, 0]),
                (exports[2], PackageObjectIndex.FromExport(0), Import(0, 0), 0, template),
                (exports[3], PackageObjectIndex.FromExport(0), Import(1, 0), 0, [.. PropertyBlocks.Header(), 0, 0, 0, 0]),
            ],
            importedPackages: [TurretPackage, OtherPackage],
            importedHashes: [1, 2],
            imports: [PackageObjectIndex.FromScriptPath(MachineScript), PackageObjectIndex.FromScriptPath(GraphMachine)],
            extraNames: [.. s_typeNames, .. members],
            templates: new Dictionary<int, PackageObjectIndex> { [2] = Import(0, 1), [3] = Import(1, 1) },
            supers: new Dictionary<int, PackageObjectIndex> { [0] = PackageObjectIndex.FromScriptPath(MachineScript) }));

        byte[] Node(string templateName, bool starts) =>
            [.. PropertyBlocks.Header(TemplateNameMember, RootMember), .. PropertyBlocks.Name(Array.IndexOf(names, templateName)), (byte)(starts ? 1 : 0)];
    }

    /// <summary>The import of the export with public export hash number <paramref name="hash"/> of imported package <paramref name="package"/>.</summary>
    private static PackageObjectIndex Import(int package, int hash) => new(((ulong)PackageObjectKind.PackageImport << 62) | ((ulong)package << 32) | (uint)hash);

    /// <summary>An activation pattern block holding its kind and its time between activations.</summary>
    private static byte[] Pattern(byte kind, double timeBetween) => [.. PropertyBlocks.Header(0, 2), kind, .. BitConverter.GetBytes(timeBetween)];

    /// <summary>Chain index of the activation pattern in the capability state machine script.</summary>
    private static int PatternMember()
    {
        StructSchema schema = ScriptLayouts.Current.Schemas(ItemAssetSchemas.Natives).ForPath(MachineScript)!;
        return Enumerable.Range(0, schema.ChainLength).First(i => schema.At(i).Field?.Name == TurretStateMachineReader.ActivationPatternData);
    }

    /// <summary>A class export: its own properties, the super class (the first import), no children, then its members.</summary>
    private static byte[] Class(int count, byte[] members) =>
        [.. PropertyBlocks.Header(), 0, 0, 0, 0, .. BitConverter.GetBytes(-1), .. BitConverter.GetBytes(0), .. BitConverter.GetBytes(count), .. members, .. new byte[8]];

    /// <summary>A declared member up to what its type adds (see <see cref="BlueprintClassReader"/>).</summary>
    private static byte[] Member(string[] names, string type, string name, int size) =>
    [
        .. PropertyBlocks.Name(Array.IndexOf(names, type)), .. PropertyBlocks.Name(Array.IndexOf(names, name)), .. BitConverter.GetBytes(0), .. BitConverter.GetBytes(1),
        .. BitConverter.GetBytes(size), .. BitConverter.GetBytes(0UL), 0, 0, .. PropertyBlocks.Name(Array.IndexOf(names, None)), 0,
    ];
}
