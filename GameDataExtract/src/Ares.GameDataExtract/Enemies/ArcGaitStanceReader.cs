using Ares.Common.GameData;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;

namespace Ares.GameDataExtract.Enemies;

/// <summary>
/// Reads the states of how a giant stands, from the graph of its gait's Blueprint state machine: what each state changes and
/// which transitions leave it. A transition without a script of its own waits for the ARC to die.
/// </summary>
internal sealed class ArcGaitStanceReader
{
    private const string Script = "/Script/Angelscript.";
    private const string StanceClass = Script + "GaitStanceAdjustmentStateInstance";
    private const string StepClass = Script + "GaitForceOneStepStateInstance";
    private const string CommandsClass = Script + "GaitExecuteAnimationCommandsStateInstance";
    private const string SpeedClass = Script + "GaitSpeedTransitionInstance";
    private const string CommandClass = Script + "HasPendingGaitAnimationCommand";
    private const string DelayClass = Script + "SM_GameTime_DelayedTransition";

    private readonly ItemSources _sources;
    private readonly ArcBlueprints _blueprints;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public ArcGaitStanceReader(ItemSources sources)
    {
        _sources = sources;
        _blueprints = new ArcBlueprints(sources);
    }

    /// <summary>The states of a state machine.</summary>
    /// <param name="machineClass">The state machine's class.</param>
    /// <returns>The states.</returns>
    /// <exception cref="InvalidDataException">The graph does not start in one state, or a state or transition does something unknown.</exception>
    public ArcGaitStances Read(ExportRef machineClass)
    {
        PropertyBag graph = _blueprints.OwnScriptMembers(ArcBlueprints.ClassDefault(machineClass));
        PropertyBag[] nodes = [.. graph.Names.Select(name => graph.Get<object>(name)).OfType<PropertyBag>()];
        PropertyBag[] states = [.. nodes.Where(node => node.Declares(StateMachineStructs.IsRootNode))];
        PropertyBag[] transitions = [.. nodes.Where(node => node.Declares(StateMachineStructs.FromGuid))];
        int[] first = [.. Enumerable.Range(0, states.Length).Where(state => states[state].Get(StateMachineStructs.IsRootNode, false))];
        return first.Length == 1
            ? new ArcGaitStances(first[0], [.. states.Select(State)])
            : throw new InvalidDataException($"{machineClass.Path} starts in {first.Length} states, expected one");

        ArcGaitStance State(PropertyBag state)
        {
            uint[] id = state.Get<uint[]>(StateMachineStructs.Guid);
            ExportRef[] scripts = [.. Templates(machineClass, state)];
            PropertyBag? step = Values(scripts, StepClass).SingleOrDefault();
            ExportRef[] unknown = [.. scripts.Where(script => ScriptOf(script) is not (StanceClass or StepClass or CommandsClass))];
            if (unknown.Length > 0)
            {
                throw new InvalidDataException($"{unknown[0].Path} is a state of an unknown kind");
            }

            return new ArcGaitStance(state.Get("NodeName", ""), [.. Values(scripts, StanceClass).Select(Change)],
                [.. transitions.Where(transition => transition.Get<uint[]>(StateMachineStructs.FromGuid).SequenceEqual(id)).Select(End)])
            {
                StepHeight = step is null ? null : ArcDamageModelReader.Number(step, "ForceNextStepMinimumHeight", 100),
                StepsAgain = step?.Get("bForceAnotherStepIfCurrentlyLifted", false) ?? false,
            };
        }

        ArcGaitStanceEnd End(PropertyBag transition)
        {
            uint[] to = transition.Get<uint[]>(StateMachineStructs.ToGuid);
            (ArcGaitStanceCause cause, double value) = Cause([.. Templates(machineClass, transition)]);
            return new ArcGaitStanceEnd(Array.FindIndex(states, state => state.Get<uint[]>(StateMachineStructs.Guid).SequenceEqual(to)), cause, value);
        }
    }

    private (ArcGaitStanceCause Cause, double Value) Cause(ExportRef[] scripts)
    {
        if (scripts is not [var script])
        {
            return scripts.Length == 0 ? (ArcGaitStanceCause.Death, 0) : throw new InvalidDataException($"{scripts[0].Path} is a transition with several scripts");
        }

        PropertyBag values = _blueprints.ScriptMembers(script);
        return ScriptOf(script) switch
        {
            SpeedClass => (values.Get("bTakeTransitionWhenSpeedIsHigher", false) ? ArcGaitStanceCause.Faster : ArcGaitStanceCause.Slower, ArcDamageModelReader.Number(values, "SpeedTreshold", 100)),
            CommandClass => (values.Get("bTrueWhenHasPendingGaitAnimationCommand", true) ? ArcGaitStanceCause.Move : ArcGaitStanceCause.NoMove, 0),
            DelayClass => (ArcGaitStanceCause.Later, ArcDamageModelReader.Number(values, "TimeToWait", 1)),
            _ => throw new InvalidDataException($"{script.Path} is a transition of an unknown kind"),
        };
    }

    private static ArcGaitStanceChange Change(PropertyBag values)
    {
        if (values.Get("bResetToDefaultOnExit", false))
        {
            throw new InvalidDataException("A state undoes what it changes when it ends, which is not known");
        }

        return new ArcGaitStanceChange((ArcGaitStanceLegs)values.Get<byte>("StanceAdjustEffect", 0), ArcDamageModelReader.Number(values, "StanceWidthAdjustment", 1),
            ArcDamageModelReader.Number(values, "CareAboutStepThresholdAdjustment", 1), values.Get("bChangeHeightSettings", true)
                ? new ArcGaitStanceHeights(ArcDamageModelReader.Number(values, "MinComfortableGroundHeightAdjustment", 1), ArcDamageModelReader.Number(values, "MaxComfortableGroundHeightAdjustment", 1),
                    values.Get("bSetMinComfortToAlmostMax", false))
                : null);
    }

    // The templates of a node's scripts: its own, and those stacked on it.
    private static IEnumerable<ExportRef> Templates(ExportRef machineClass, PropertyBag node) =>
        from name in node.Get<object[]>("StackTemplateNames", []).Cast<string>().Prepend(node.Get(StateMachineStructs.TemplateName, CookedPackage.NoneName))
        where name != CookedPackage.NoneName
        select new ExportRef(machineClass.Package, machineClass.Package.ChildrenOf(machineClass.Export.Index).SingleOrDefault(export => export.Name == name)
            ?? throw new InvalidDataException($"{machineClass.Path} has no template {name}"));

    private IEnumerable<PropertyBag> Values(ExportRef[] scripts, string script) => scripts.Where(template => ScriptOf(template) == script).Select(_blueprints.ScriptMembers);

    private string? ScriptOf(ExportRef template) => _sources.Packages.ScriptPath(template.Export.Class);
}
