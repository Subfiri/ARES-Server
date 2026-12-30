using System.Text.Json;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Registry;
using Ares.GameDataExtract.Scripts;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Inventory;

namespace Ares.GameDataExtract.Tests;

/// <summary>Tests for <see cref="HeavyDroneStateMachineReader"/> covering Vaporizer <c>CSM_HeavyDrone*</c> graphs.</summary>
public sealed class HeavyDroneStateMachineReaderTests
{
    private const string MachineScript = "/Script/Angelscript.CapabilityStateMachine";
    private const string GeneratedClass = "/Script/SMSystem.SMBlueprintGeneratedClass";
    private const string GraphMachine = "/Script/SMSystem.SMStateMachine";
    private const string LaserChasePackage = "/Game/SM_LaserChase";
    private const string GraphPackage = "/Game/CSM_HeavyDrone_LaserChase";
    private const string None = "None";

    /// <summary>Chain index of a graph node's referenced template name, and of the root flag.</summary>
    private const int TemplateNameMember = 8;
    private const int RootMember = 12;

    private static readonly string[] s_chaseMembers =
    [
        TurretStateMachineReader.WindUpTime,
        TurretStateMachineReader.WindDownTime,
        TurretStateMachineReader.LockBeforeActivation,
    ];

    private static readonly string[] s_typeNames = ["DoubleProperty", "BoolProperty", "StructProperty", None];

    private static readonly string[] s_expectedRootFields = ["stateMachineClass", "nodes", "transitions"];

    private static readonly string[] s_expectedNodeFields =
    [
        "memberName",
        "nodeName",
        "guid",
        "kind",
        "isRoot",
        "templateName",
        "timing",
    ];

    private static readonly string[] s_expectedTimingFields =
    [
        "windUpSeconds",
        "windDownSeconds",
        "preparingSeconds",
        "readySeconds",
        "coolingDownSeconds",
        "lockBeforeActivation",
        "hasActivationPattern",
    ];

    private static readonly string[] s_expectedTransitionFields =
    [
        "memberName",
        "guid",
        "fromGuid",
        "toGuid",
        "templateName",
    ];

    [Fact]
    public void Vaporizer_canonical_state_machine_paths_include_all_three_lasers()
    {
        Assert.Equal(3, HeavyDroneStateMachineReader.VaporizerStateMachinePaths.Length);
        Assert.Contains(HeavyDroneStateMachineReader.VaporizerStateMachinePaths, static p => p.Contains("CSM_HeavyDrone_LaserChase", StringComparison.Ordinal));
        Assert.Contains(HeavyDroneStateMachineReader.VaporizerStateMachinePaths, static p => p.Contains("CSM_HeavyDroneLaser_FocusedBeam", StringComparison.Ordinal));
        Assert.Contains(HeavyDroneStateMachineReader.VaporizerStateMachinePaths, static p => p.Contains("CSM_HeavyDroneLaser_DeadEye", StringComparison.Ordinal));
    }

    [Fact]
    public void Reads_referenced_state_machine_and_serializes_all_fields_without_omissions()
    {
        (HeavyDroneStateMachineReader reader, ExportRef graph) = CreateReader(templateName: "Chase_Reference", includeTemplate: true);

        HeavyDroneStateMachineData data = reader.Read(graph);

        HeavyDroneStateNode node = Assert.Single(data.Nodes);
        Assert.Equal(HeavyDroneStateNodeKind.StateMachine, node.Kind);
        Assert.True(node.IsRoot);
        Assert.Equal("Chase_Reference", node.TemplateName);
        Assert.NotNull(node.Timing);
        Assert.Equal(1.5, node.Timing.WindUpSeconds);
        Assert.Equal(0.5, node.Timing.WindDownSeconds);
        Assert.False(node.Timing.LockBeforeActivation);
        Assert.Null(node.Timing.PreparingSeconds);
        Assert.Null(node.Timing.ReadySeconds);
        Assert.Null(node.Timing.CoolingDownSeconds);

        string json = HeavyDroneStateMachineReader.Serialize(data);
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;

        AssertHasExactProperties(root, s_expectedRootFields);
        foreach (JsonElement serializedNode in root.GetProperty("nodes").EnumerateArray())
        {
            AssertHasExactProperties(serializedNode, s_expectedNodeFields);
            JsonElement timing = serializedNode.GetProperty("timing");
            Assert.Equal(JsonValueKind.Object, timing.ValueKind);
            AssertHasExactProperties(timing, s_expectedTimingFields);
        }
    }

    [Fact]
    public void Serialized_node_without_template_and_transitions_still_emit_all_fields()
    {
        HeavyDroneStateMachineData data = new(
            HeavyDroneStateMachineReader.VaporizerStateMachinePaths[0],
            [
                new HeavyDroneStateNode("IdleNode", "Idle", "00000000-0000-0000-0000-000000000001", HeavyDroneStateNodeKind.State, true, null, null),
                new HeavyDroneStateNode("Decision", "Decide", "00000000-0000-0000-0000-000000000002", HeavyDroneStateNodeKind.Conduit, false, null, null),
            ],
            [
                new HeavyDroneStateTransition(
                    "IdleToDecision",
                    "00000000-0000-0000-0000-000000000010",
                    "00000000-0000-0000-0000-000000000001",
                    "00000000-0000-0000-0000-000000000002",
                    null),
            ]);

        string json = HeavyDroneStateMachineReader.Serialize(data);
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;

        AssertHasExactProperties(root, s_expectedRootFields);
        foreach (JsonElement serializedNode in root.GetProperty("nodes").EnumerateArray())
        {
            AssertHasExactProperties(serializedNode, s_expectedNodeFields);
        }

        foreach (JsonElement serializedTransition in root.GetProperty("transitions").EnumerateArray())
        {
            AssertHasExactProperties(serializedTransition, s_expectedTransitionFields);
        }
    }

    [Fact]
    public void Missing_referenced_template_throws_InvalidDataException()
    {
        (HeavyDroneStateMachineReader reader, ExportRef graph) = CreateReader(templateName: "Missing_Reference", includeTemplate: false);

        InvalidDataException error = Assert.Throws<InvalidDataException>(() => reader.Read(graph));

        Assert.Contains("Missing_Reference", error.Message, StringComparison.Ordinal);
    }

    private static void AssertHasExactProperties(JsonElement element, IEnumerable<string> expected)
    {
        string[] expectedNames = [.. expected];
        HashSet<string> actual = [.. element.EnumerateObject().Select(static p => p.Name)];
        foreach (string name in expectedNames)
        {
            Assert.True(actual.Contains(name), $"Missing serialized field '{name}' in {element.GetRawText()}");
        }

        Assert.Equal(expectedNames.Length, actual.Count);
    }

    private static (HeavyDroneStateMachineReader Reader, ExportRef Graph) CreateReader(string templateName, bool includeTemplate)
    {
        CookedPackage chase = Machine(LaserChasePackage, "SM_LaserChase", s_chaseMembers,
            [.. PropertyBlocks.Header(1, s_chaseMembers.Length + PatternMember()), .. BitConverter.GetBytes(0.5), .. Pattern(4, 1.25), 0, 0, 0, 0]);
        CookedPackage graph = Graph(templateName, includeTemplate);
        Dictionary<PackageObjectIndex, string> scripts = new[] { MachineScript, GeneratedClass, GraphMachine }.ToDictionary(PackageObjectIndex.FromScriptPath);
        PackageCache packages = new(path => path == LaserChasePackage ? chase : null, scripts.GetValueOrDefault);
        ItemSources sources = new(packages, AssetRegistry.Parse(SyntheticLootScripts.EmptyRegistry()), ScriptLayouts.Current);
        return (new HeavyDroneStateMachineReader(sources), new ExportRef(graph, graph.Exports[0]));
    }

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

    private static CookedPackage Graph(string templateName, bool includeTemplate)
    {
        const string ActualTemplate = "Chase_Reference";
        string[] exports = includeTemplate
            ? ["CSM_HeavyDrone_LaserChase_C", "Default__CSM_HeavyDrone_LaserChase_C", ActualTemplate]
            : ["CSM_HeavyDrone_LaserChase_C", "Default__CSM_HeavyDrone_LaserChase_C"];
        string[] members = ["ChaseNode"];
        string[] names = includeTemplate
            ? [GraphPackage, .. exports, .. s_typeNames, .. members]
            : [GraphPackage, .. exports, templateName, .. s_typeNames, .. members];
        byte[] declared = [.. members.SelectMany(member => (byte[])[.. Member(names, "StructProperty", member, 1), .. BitConverter.GetBytes(-2)])];
        byte[] template =
        [
            .. PropertyBlocks.Header(0, s_chaseMembers.Length + PatternMember()), .. BitConverter.GetBytes(1.5), .. PropertyBlocks.Header(0), 0, 0, 0, 0, 0,
        ];

        List<(string Name, PackageObjectIndex Outer, PackageObjectIndex Class, uint Hash, byte[] Bytes)> exportList =
        [
            (exports[0], PackageObjectIndex.Null, PackageObjectIndex.FromScriptPath(GeneratedClass), 0, Class(members.Length, declared)),
            (exports[1], PackageObjectIndex.Null, PackageObjectIndex.FromExport(0), 0,
                [.. PropertyBlocks.Header(0), .. PropertyBlocks.Header(TemplateNameMember, RootMember), .. PropertyBlocks.Name(Array.IndexOf(names, templateName)), 1, 0, 0, 0, 0]),
        ];

        Dictionary<int, PackageObjectIndex> templates = [];
        if (!includeTemplate)
        {
            return CookedPackage.Parse(SyntheticArchives.Package(GraphPackage,
                [.. exportList],
                importedPackages: [LaserChasePackage],
                importedHashes: [1, 2],
                imports: [PackageObjectIndex.FromScriptPath(MachineScript), PackageObjectIndex.FromScriptPath(GraphMachine)],
                extraNames: [templateName, .. s_typeNames, .. members],
                templates: templates,
                supers: new Dictionary<int, PackageObjectIndex> { [0] = PackageObjectIndex.FromScriptPath(MachineScript) }));
        }

        exportList.Add((ActualTemplate, PackageObjectIndex.FromExport(0), Import(0, 0), 0, template));
        templates[2] = Import(0, 1);

        return CookedPackage.Parse(SyntheticArchives.Package(GraphPackage,
            [.. exportList],
            importedPackages: [LaserChasePackage],
            importedHashes: [1, 2],
            imports: [PackageObjectIndex.FromScriptPath(MachineScript), PackageObjectIndex.FromScriptPath(GraphMachine)],
            extraNames: [.. s_typeNames, .. members],
            templates: templates,
            supers: new Dictionary<int, PackageObjectIndex> { [0] = PackageObjectIndex.FromScriptPath(MachineScript) }));
    }

    private static PackageObjectIndex Import(int package, int hash) => new(((ulong)PackageObjectKind.PackageImport << 62) | ((ulong)package << 32) | (uint)hash);

    private static byte[] Pattern(byte kind, double timeBetween) => [.. PropertyBlocks.Header(0, 2), kind, .. BitConverter.GetBytes(timeBetween)];

    private static int PatternMember()
    {
        StructSchema schema = ScriptLayouts.Current.Schemas(ItemAssetSchemas.Natives).ForPath(MachineScript)!;
        return Enumerable.Range(0, schema.ChainLength).First(i => schema.At(i).Field?.Name == TurretStateMachineReader.ActivationPatternData);
    }

    private static byte[] Class(int count, byte[] members) =>
        [.. PropertyBlocks.Header(), 0, 0, 0, 0, .. BitConverter.GetBytes(-1), .. BitConverter.GetBytes(0), .. BitConverter.GetBytes(count), .. members, .. new byte[8]];

    private static byte[] Member(string[] names, string type, string name, int size) =>
    [
        .. PropertyBlocks.Name(Array.IndexOf(names, type)), .. PropertyBlocks.Name(Array.IndexOf(names, name)), .. BitConverter.GetBytes(0), .. BitConverter.GetBytes(1),
        .. BitConverter.GetBytes(size), .. BitConverter.GetBytes(0UL), 0, 0, .. PropertyBlocks.Name(Array.IndexOf(names, None)), 0,
    ];
}
