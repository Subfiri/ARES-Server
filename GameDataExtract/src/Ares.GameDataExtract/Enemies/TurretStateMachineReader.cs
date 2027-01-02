using Ares.GameDataExtract.Enemies.Abilities;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;

namespace Ares.GameDataExtract.Enemies;

/// <summary>A state machine that winds up before it activates its ability, and down after.</summary>
/// <param name="Values">Its values.</param>
/// <param name="IsTurret">Whether it is a turret, which activates its ability in a pattern; else it activates it once.</param>
internal sealed record TimedStateMachine(PropertyBag Values, bool IsTurret);

/// <summary>The timing of a turret's firing.</summary>
/// <param name="WindUpSeconds">Time it prepares before it fires.</param>
/// <param name="WindDownSeconds">Time it stays on after firing.</param>
/// <param name="Locks">Whether it locks its aim before it fires.</param>
/// <param name="Pattern">How the activations of one firing are spaced; null for the struct's defaults.</param>
internal sealed record TurretTiming(double WindUpSeconds, double WindDownSeconds, bool Locks, PropertyBag? Pattern);

/// <summary>
/// Reads the turret settings of a capability's state machine. The capability's Blueprint state machine is a graph of
/// referenced state machines (Blueprints deriving from the capability state machine script), each with a template that
/// holds its own values. The turret runs the one the graph starts in; a graph may hold others that nothing leads to. A
/// class whose graph refers to none and that says itself how long it winds down is the turret.
/// </summary>
internal sealed class TurretStateMachineReader
{
    /// <summary>Time the turret tracks its target before it fires, in seconds.</summary>
    public const string WindUpTime = "WindUpTime";

    /// <summary>Time the turret stays on after firing, in seconds.</summary>
    public const string WindDownTime = "WindDownTime";

    /// <summary>Whether the turret locks its aim before it fires.</summary>
    public const string LockBeforeActivation = "LockBeforeActivation";

    /// <summary>How the activations of one firing are spaced.</summary>
    public const string ActivationPatternData = "ActivationPatternData";

    /// <summary>Time a state machine that is no turret waits between its wind-up and its activation, in seconds.</summary>
    public const string ReadyTime = "ReadyTime";

    /// <summary>Time the turret of the other kind tracks its target before it is ready, in seconds.</summary>
    public const string PreparingTime = "PreparingTime";

    /// <summary>Time the turret of the other kind stays on after firing, in seconds.</summary>
    public const string CoolingDownTime = "CoolingDownTime";

    /// <summary>How the turret of the other kind changes its aim once it is ready.</summary>
    public const string ReadyTrackingMode = "ReadyTrackingMode";

    private const string CapabilityStateMachine = "UCapabilityStateMachine";
    private const string ChangesTracking = "bSetTrackingInitial";

    /// <summary>The members a turret state machine declares; one that lacks any of them runs a firing cycle of its own.</summary>
    private static readonly string[] s_members = [WindUpTime, WindDownTime, LockBeforeActivation, ActivationPatternData];

    /// <summary>The members every state machine that winds up and down declares.</summary>
    private static readonly string[] s_timedMembers = [WindUpTime, WindDownTime];

    /// <summary>The members of a turret that prepares, gets ready and cools down instead.</summary>
    private static readonly string[] s_preparedMembers = [PreparingTime, ReadyTime, CoolingDownTime];

    private readonly ItemSources _sources;
    private readonly ArcBlueprints _blueprints;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public TurretStateMachineReader(ItemSources sources)
    {
        _sources = sources;
        _blueprints = new ArcBlueprints(sources);
    }

    /// <summary>
    /// The values of the state machine <paramref name="machineClass"/> starts in: its template's over those of its class.
    /// A Blueprint member neither stores is zero; an activation pattern member neither stores has the struct's default.
    /// </summary>
    /// <exception cref="UnsupportedCapabilityException">The class does not start in one turret state machine.</exception>
    /// <exception cref="InvalidDataException">The state machine's data is malformed.</exception>
    public PropertyBag Read(ExportRef machineClass) => Start(machineClass, s_members).Values;

    /// <summary>
    /// The state machine <paramref name="machineClass"/> starts in, turret or not, with the values <see cref="Read"/> gives.
    /// </summary>
    /// <exception cref="UnsupportedCapabilityException">The class does not start in one state machine that winds up and down.</exception>
    /// <exception cref="InvalidDataException">The state machine's data is malformed.</exception>
    public TimedStateMachine ReadStart(ExportRef machineClass) => Start(machineClass, s_timedMembers);

    /// <summary>
    /// The state machine <paramref name="machineClass"/> starts in, as <see cref="ReadStart"/> gives it, or the class's own when
    /// it is the game's plain one, which winds up and down in no time.
    /// </summary>
    /// <exception cref="UnsupportedCapabilityException">The class does not start in one state machine that winds up and down, and is none itself.</exception>
    /// <exception cref="InvalidDataException">The state machine's data is malformed.</exception>
    public TimedStateMachine ReadStartOrPlain(ExportRef machineClass) => Start(machineClass, s_timedMembers, orPlain: true);

    /// <summary>
    /// The timing of the turret state machine <paramref name="machineClass"/> starts in: one that winds up and down, or one
    /// that prepares, gets ready and cools down.
    /// </summary>
    /// <exception cref="UnsupportedCapabilityException">The class starts in neither, or in one that changes how it aims once ready.</exception>
    /// <exception cref="InvalidDataException">The state machine's data is malformed.</exception>
    public TurretTiming ReadTiming(ExportRef machineClass)
    {
        (PropertyBag values, bool isTurret) = Start(machineClass, []);
        PropertyBag? pattern = values.Get<PropertyBag?>(ActivationPatternData, null);
        if (isTurret)
        {
            return new TurretTiming(Seconds(WindUpTime), Seconds(WindDownTime), values.Get(LockBeforeActivation, false), pattern);
        }

        _ = Start(machineClass, s_preparedMembers);
        return values.Get<PropertyBag?>(ReadyTrackingMode, null)?.Get(ChangesTracking, false) == true
            ? throw new UnsupportedCapabilityException($"the state machine of {machineClass.Path} changes how it aims once it is ready")
            : new TurretTiming(Seconds(PreparingTime) + Seconds(ReadyTime), Seconds(CoolingDownTime), false, pattern);

        double Seconds(string member) => ArcDamageModelReader.Number(values, member, 0);
    }

    // The state machine a class starts in, which must declare all of some members.
    private TimedStateMachine Start(ExportRef machineClass, string[] required, bool orPlain = false)
    {
        ExportRef? starting = StartingTemplate(machineClass, orPlain);
        ExportRef template = starting ?? ArcBlueprints.ClassDefault(machineClass);
        if ((starting is null ? machineClass : _sources.Packages.Resolve(template.Package, template.Export.Class)) is not { } type
            || _sources.Layouts.NameOf(_blueprints.ScriptClass(type), "U") is not { } script || !_sources.Derives(script, CapabilityStateMachine))
        {
            throw new UnsupportedCapabilityException($"{machineClass.Path} starts in {template.Export.Name}, which is no capability state machine");
        }

        StructSchema schema = _sources.ChainOf(template);
        HashSet<string?> declared = [.. Enumerable.Range(0, schema.ChainLength).Select(i => schema.At(i).Field?.Name)];
        return required.FirstOrDefault(member => !declared.Contains(member)) is { } missing
            ? throw new UnsupportedCapabilityException($"{type.Path}, which {machineClass.Path} starts in, has no {missing}")
            : new TimedStateMachine(_blueprints.ScriptMembers(template), s_members.All(declared.Contains));
    }

    /// <summary>
    /// The values of every state machine that winds up and down <paramref name="machineClass"/> refers to, for a graph that
    /// chooses between several, each as <see cref="Read"/> gives them. One that is no turret activates its ability once.
    /// </summary>
    /// <exception cref="UnsupportedCapabilityException">The class refers to no such state machine.</exception>
    public IReadOnlyList<TimedStateMachine> ReadAll(ExportRef machineClass)
    {
        TimedStateMachine[] machines =
        [
            .. machineClass.Package.ChildrenOf(machineClass.Export.Index).Select(export => new ExportRef(machineClass.Package, export))
                .Select(Timed).OfType<TimedStateMachine>(),
        ];
        return machines.Length > 0 ? machines : throw new UnsupportedCapabilityException($"{machineClass.Path} refers to no state machine that winds up and down");
    }

    private TimedStateMachine? Timed(ExportRef template)
    {
        if (_sources.Packages.Resolve(template.Package, template.Export.Class) is not { } type || !type.Package.Name.StartsWith("/Game/", StringComparison.Ordinal)
            || _sources.Layouts.NameOf(_blueprints.ScriptClass(type), "U") is not { } script || !_sources.Derives(script, CapabilityStateMachine))
        {
            return null;
        }

        StructSchema schema = _sources.ChainOf(template);
        HashSet<string?> declared = [.. Enumerable.Range(0, schema.ChainLength).Select(i => schema.At(i).Field?.Name)];
        return s_timedMembers.All(declared.Contains)
            ? new TimedStateMachine(_blueprints.ScriptMembers(template), s_members.All(declared.Contains))
            : null;
    }

    /// <summary>
    /// The template of the one referenced state machine the graph of <paramref name="machineClass"/> starts in; null for a
    /// class that refers to none, whose graph has the states of a turret itself, or with <paramref name="orPlain"/> those of
    /// any state machine that winds down, even in no time.
    /// </summary>
    private ExportRef? StartingTemplate(ExportRef machineClass, bool orPlain)
    {
        PropertyBag graph = _blueprints.OwnScriptMembers(ArcBlueprints.ClassDefault(machineClass));
        PropertyBag[] machines =
        [
            .. graph.Names.Select(name => graph.Get<object>(name)).OfType<PropertyBag>().Where(node => node.Contains(StateMachineStructs.ReferencedTemplateName)),
        ];
        PropertyBag[] starting = [.. machines.Where(node => node.Get(StateMachineStructs.IsRootNode, false))];
        if (machines.Length == 0 && (graph.Names.Contains(WindDownTime) || (orPlain && graph.Declares(WindDownTime))))
        {
            return null;
        }

        if (starting.Length != 1)
        {
            throw new UnsupportedCapabilityException($"{machineClass.Path} starts in {starting.Length} referenced state machines, expected one");
        }

        string name = starting[0].Get<string>(StateMachineStructs.ReferencedTemplateName);
        if (name == CookedPackage.NoneName)
        {
            // A reference that changes nothing has no template: it runs with the values of its class.
            return _sources.Packages.Reference(machineClass.Package, starting[0].Get<ObjectReference>(StateMachineStructs.ReferencedClass).Value) is { } referenced
                ? ArcBlueprints.ClassDefault(referenced)
                : throw new InvalidDataException($"{machineClass.Path} starts in a state machine without a template or a class");
        }

        ZenExport template = machineClass.Package.ChildrenOf(machineClass.Export.Index).SingleOrDefault(export => export.Name == name)
            ?? throw new InvalidDataException($"{machineClass.Path} has no state machine template {name}");
        return new ExportRef(machineClass.Package, template);
    }
}
