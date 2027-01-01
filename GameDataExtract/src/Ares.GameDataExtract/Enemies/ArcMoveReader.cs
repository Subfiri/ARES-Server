using Ares.Common.GameData;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Enemies;

namespace Ares.GameDataExtract.Enemies;

/// <summary>
/// Reads what the giants do by themselves: where their trees have them go while they are calm or on alert, and the moves and attacks
/// they choose from in combat with their scores.
/// </summary>
internal sealed class ArcMoveReader
{
    private const string Scripts = "/Script/Angelscript.";
    private const string Shared = "/Game/Pioneer/Enemies/MintType/Shared/Behavior/";
    private const string Matriarch = "/Game/Pioneer/Enemies/MintType/Spearmint/Behavior/";
    private const string UtilityClass = "/Script/EmbarkAI.BTComposite_Utility";
    private const string ParallelClass = "/Script/AIModule.BTComposite_SimpleParallel";

    private const string ConstantClass = "/Script/EmbarkAI.BTDecorator_UtilityConstant";
    private const string ForceSuccessClass = "/Script/AIModule.BTDecorator_ForceSuccess";

    // What keeps the dome of an ARC from going up.
    private const string ShieldBlockedTag = "Ability.Block.Shield";

    // The state an attack is over in when its task stores no other one.
    private const byte CoolingDown = 4;

    // How an ARC turns to its target when a task stores nothing else: within so many degrees, for so many seconds, and for how long at most.
    private const double DefaultTurnWithin = 10;
    private const double DefaultTurnHold = 0.5;
    private const double DefaultTurnTimeout = 5;

    // The legs an ARC needs for a turn that asks for some, when no number is stored.
    private const int DefaultTurnLegs = 2;

    // How long an ARC stands after it stopped, in seconds, and the speed it counts as standing below, when none are stored.
    private const double DefaultRest = 1;
    private const double DefaultRestSpeed = 50;

    // The senses a score may ask for.
    private const byte Any = 0;
    private const byte Harm = 2;
    private const byte Sight = 5;
    private const byte Touch = 6;

    // What a score could go by instead of what is read of it: where its target is going, a height without its sign, and the
    // damage to some parts.
    private static readonly Dictionary<string, string[]> s_unused = new(StringComparer.Ordinal)
    {
        ["BT_TargetDistanceUtility"] = ["bPredictTargetVelocity"],
        ["BT_TargetHeightUtility"] = ["bUseAbs"],
        ["BT_RecentDamageTakenUtility"] = ["bCheckSpecificParts"],
    };

    // The trees and tables of each giant, by the name of its class.
    private static readonly Dictionary<string, Sources> s_arcs = new(StringComparer.Ordinal)
    {
        ["C_Peppermint_C"] = new Sources(Shared + "BT_MintType_Combat", Shared + "DA_MintType_Combat_Utility"),
        ["C_Spearmint_C"] = new Sources(Matriarch + "BT_Spearmint_Combat_PhaseOne", Matriarch + "DA_Spearmint_PROTO_Combat_Utility"),
    };

    // What a table holds by name: the scores of which the least counts, those it is multiplied by, and the query for the place.
    private static readonly StructSchema s_entry = new("BTUtilityCalculationComposition",
    [
        new PropertyField("Calculations", PropertyType.ArrayOf(PropertyType.Object)),
        new PropertyField("Multipliers", PropertyType.ArrayOf(PropertyType.Object)),
        new PropertyField("PositionQuery", PropertyType.Object),
        new PropertyField("Options", PropertyType.StructOf(new StructSchema("BTUtilityCalculationOptions", [new PropertyField("Mode", PropertyType.ByteEnum)]))),
    ]);

    private static readonly StructSchema s_table = new("BTUtilityCalculationData",
        [new PropertyField("Compositions", PropertyType.MapOf(PropertyType.Name, PropertyType.StructOf(s_entry)))]);

    // The keys of the time since it entered combat when none are stored.
    private static readonly FloatCurveKey[] s_combat = [Key(1.5f, 0), Key(2.5f, 1)];

    // The same for how high the target is, for how clear the line to it is, and for how many others fight it.
    private static readonly FloatCurveKey[] s_upAngle = [Key(0, 1), Key(30, 0.8f), Key(90, 0)];
    private static readonly FloatCurveKey[] s_clearShot = [Key(0, 0), Key(0.4f, 0.5f), Key(0.9f, 1)];
    private static readonly FloatCurveKey[] s_crowd = [Key(0, 1), Key(10, 0)];

    // How several distances become one, and the parts that are its front feet.
    private const byte Average = 2;
    private static readonly string[] s_frontFeet = ["Part.Decorator.ID.Foot", "Part.Decorator.Group.Relative.Front"];

    private readonly ItemSources _sources;
    private readonly ArcBlueprints _blueprints;
    private readonly ArcPlacesReader _places;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public ArcMoveReader(ItemSources sources) => (_sources, _blueprints, _places) = (sources, new ArcBlueprints(sources), new ArcPlacesReader(sources));

    /// <summary>Where an ARC goes by itself.</summary>
    /// <param name="classExport">The ARC's class.</param>
    /// <param name="speeds">What the speeds it is told to go at mean.</param>
    /// <param name="capabilities">What it can attack with.</param>
    /// <returns>It, or null for an ARC that does not choose that this way.</returns>
    /// <exception cref="InvalidDataException">A tree or table does not decode, or holds something that is not known.</exception>
    public ArcMoves? Read(ExportRef classExport, ArcGaitSpeeds speeds, IReadOnlyList<ArcCapability> capabilities) => s_arcs.TryGetValue(classExport.Export.Name, out Sources? from)
        ? new ArcMoves(Trip(Load(Shared + "BT_MintType_Idle"), speeds), Trip(Load(Shared + "BT_MintType_Alert"), speeds), [.. Combat(Load(from.Tree), from.Table, speeds, capabilities).OrderBy(move => move.Name, StringComparer.Ordinal)])
        : null;

    // The one place a tree goes to.
    private ArcTrip Trip(CookedPackage tree, ArcGaitSpeeds speeds)
    {
        ExportRef query = Only("RunPositionQuery");
        ExportRef move = Only("MoveToLocation");
        ObjectReference asked = _blueprints.ScriptMembers(query).Get<ObjectReference>("PositionQueryClass");
        PropertyBag stop = _blueprints.ScriptMembers(Only("StopMovement"));
        ExportRef speed = Only("OverrideMovementSpeed", "BTService_");
        return new ArcTrip(Speed(speed, speeds), Arrives(move), _places.Read(Follow(query, asked)))
        {
            Rest = stop.Get("HoldTime", DefaultRest),
            RestSpeed = stop.Get("LinearVelocityThreshold", DefaultRestSpeed),
        };

        ExportRef Only(string name, string kind = "BTTask_") => new(tree, tree.Exports.Single(export => _sources.Packages.ScriptPath(export.Class) == Scripts + kind + name));
    }

    // The children of a tree that go to a place or attack, with the scores they are chosen by.
    private IEnumerable<ArcMove> Combat(CookedPackage tree, string table, ArcGaitSpeeds speeds, IReadOnlyList<ArcCapability> capabilities)
    {
        CookedPackage scores = Load(table);
        ZenExport main = scores.Exports.Single(export => export.Name == table[(table.LastIndexOf('/') + 1)..]);
        Dictionary<string, PropertyBag> entries = PropertyReader.ReadExport(scores, main, s_table, sizeof(int)).Get<KeyValuePair<object, object>[]>("Compositions")
            .ToDictionary(entry => (string)entry.Key, entry => (PropertyBag)entry.Value, StringComparer.Ordinal);
        ExportRef choice = new(tree, tree.Exports.Single(export => _sources.Packages.ScriptPath(export.Class) == UtilityClass));
        foreach (PropertyBag child in Composite(choice).Get<object[]>("Children").Cast<PropertyBag>())
        {
            string? name = Decorators(choice, child).Where(decorator => IsScript(decorator, "BTDecorator_UtilityCalculation"))
                .Select(decorator => _blueprints.ScriptMembers(decorator).Get<string>("UtilityName")).FirstOrDefault();
            Leaf[] leaves = [.. Leaves(choice, child, [])];
            if (Constant(choice, child) is { } least && Turn(leaves) is { } turns)
            {
                // What it does when nothing else is worth more.
                yield return new ArcMove("Turn", [new ArcMoveScore(ArcMoveMeasure.Always, [Key(0, least)])], []) { Turn = turns };
                continue;
            }

            if (name is null || !entries.TryGetValue(name, out PropertyBag? entry))
            {
                continue;
            }

            ArcTrip? trip = entry.Get("PositionQuery", new ObjectReference(0)) is { Value: not 0 } query ? Way(leaves, _places.Read(Follow(new ExportRef(scores, main), query)), speeds) : null;
            (ArcMoveAttack Attack, Leaf Leaf)? attack = Attack(leaves, Used(scores, entry), capabilities);
            Leaf task = (trip is null ? attack?.Leaf : GoingTo(leaves)) ?? throw new InvalidDataException($"{tree.Name}: {name} neither goes anywhere nor attacks");
            yield return new ArcMove(name, Scores(scores, entry, "Calculations"), Scores(scores, entry, "Multipliers"))
            {
                Turn = Turn(leaves[..Array.IndexOf(leaves, task)]),
                Trip = trip,
                Attack = attack?.Attack,
                KeepsShieldDown = leaves.SelectMany(static leaf => leaf.Services).Where(service => IsScript(service, "BTService_AddGameplayTag"))
                    .Any(service => _blueprints.ScriptMembers(service).Get<string[]>("TagsToAdd", []).Contains(ShieldBlockedTag)),
            };
        }
    }

    // The tasks below a child of a tree in order, with the services that run along with them, the nearest first.
    private IEnumerable<Leaf> Leaves(ExportRef parent, PropertyBag child, IReadOnlyList<ExportRef> above)
    {
        ExportRef[] decorators = [.. Decorators(parent, child)];
        bool anyway = decorators.Any(decorator => _sources.Packages.ScriptPath(decorator.Export.Class) == ForceSuccessClass);
        int legs = decorators.Where(decorator => IsScript(decorator, "BTDecorator_GaitLegsRemaining"))
            .Select(decorator => _blueprints.ScriptMembers(decorator).Get("RequiredAmountOfLegs", DefaultTurnLegs)).FirstOrDefault();
        if (child.Get("ChildTask", new ObjectReference(0)) is { Value: not 0 } task)
        {
            ExportRef found = Follow(parent, task);
            return _sources.Packages.ScriptPath(found.Export.Class) is { } path && path.StartsWith(Scripts, StringComparison.Ordinal)
                ? [new Leaf(found, path[Scripts.Length..], anyway, legs, [.. Services(found, _blueprints.ScriptMembers(found)), .. above])]
                : [];
        }

        if (child.Get("ChildComposite", new ObjectReference(0)) is not { Value: not 0 } composite)
        {
            return [];
        }

        ExportRef next = Follow(parent, composite);
        PropertyBag values = Composite(next);
        ExportRef[] services = [.. Services(next, values), .. above];
        return values.Get<object[]>("Children", []).Cast<PropertyBag>().SelectMany(inner => Leaves(next, inner, services));
    }

    private static Leaf? GoingTo(IEnumerable<Leaf> leaves) => leaves.FirstOrDefault(static leaf => leaf.Script == "BTTask_MoveToLocation");

    private ArcTrip Way(IEnumerable<Leaf> leaves, ArcPlaces places, ArcGaitSpeeds speeds)
    {
        Leaf move = GoingTo(leaves) ?? throw new InvalidDataException("A move with a place goes nowhere");
        ExportRef speed = move.Services.Cast<ExportRef?>().FirstOrDefault(service => IsScript(service!.Value, "BTService_OverrideMovementSpeed"))
            ?? throw new InvalidDataException($"{move.Node.Path} goes at no speed");
        return new ArcTrip(Speed(speed, speeds), Arrives(move.Node), places);
    }

    // The attack of a child: the one its scores ask for, or the only one it has.
    private (ArcMoveAttack Attack, Leaf Leaf)? Attack(Leaf[] leaves, string? used, IReadOnlyList<ArcCapability> capabilities)
    {
        foreach (Leaf leaf in leaves.Where(static leaf => leaf.Script == "BTTask_UseCapabilityGroup"))
        {
            PropertyBag values = _blueprints.ScriptMembers(leaf.Node);
            string[] groups = values.Get<string[]>("CustomCapabilityGroups", []);
            if ((used is not null && !groups.Contains(used)) || capabilities.FirstOrDefault(candidate => candidate.Groups.Any(groups.Contains)) is not { } capability)
            {
                continue;
            }

            return (new ArcMoveAttack(capability.Id)
            {
                UntilCooling = values.Get("bFinishOnSpecifiedCapabilityState", false) && values.Get("FinishCapabilityState", CoolingDown) == CoolingDown,
            }, leaf);
        }

        return null;
    }

    // The last of these tasks that turns the ARC to its target.
    private ArcMoveTurn? Turn(IEnumerable<Leaf> leaves)
    {
        if (leaves.LastOrDefault(static leaf => leaf.Script == "BTTask_Rotate") is not { } turn)
        {
            return null;
        }

        PropertyBag values = _blueprints.ScriptMembers(turn.Node);
        return new ArcMoveTurn(values.Get("AngleThreshold", DefaultTurnWithin), values.Get("HoldTime", DefaultTurnHold), values.Get("TimeoutSeconds", DefaultTurnTimeout), turn.Anyway) { LeastLegs = turn.LeastLegs };
    }

    // The score of a child that is always the same; null for one that is chosen by others.
    private float? Constant(ExportRef parent, PropertyBag child) => Decorators(parent, child)
        .Where(decorator => _sources.Packages.ScriptPath(decorator.Export.Class) == ConstantClass)
        .Select(decorator => (float?)PropertyReader.ReadPrefix(decorator.Package, CookedPackage.StartOf(decorator.Export), ArcBehaviorStructs.UtilityConstant, out _).Get<float>("UtilityValue"))
        .FirstOrDefault();

    // The group of capabilities the scores of an entry ask to be usable.
    private string? Used(CookedPackage package, PropertyBag entry) => entry.Get<object[]>("Calculations", []).Cast<ObjectReference>()
        .Select(reference => _sources.Packages.Reference(package, reference.Value)).OfType<ExportRef>().Where(score => IsScript(score, "BT_CapabilityUtility"))
        .Select(score => _blueprints.ScriptMembers(score).Get<PropertyBag>("CapabilityGroupTag").Get<string>("TagName")).FirstOrDefault();

    private IEnumerable<ExportRef> Decorators(ExportRef parent, PropertyBag child) => child.Get<object[]>("Decorators", []).Cast<ObjectReference>().Select(reference => Follow(parent, reference));

    private IEnumerable<ExportRef> Services(ExportRef node, PropertyBag values) => values.Get<object[]>("Services", []).Cast<ObjectReference>().Select(service => Follow(node, service));

    private bool IsScript(ExportRef node, string name) => _sources.Packages.ScriptPath(node.Export.Class) == Scripts + name;

    private PropertyBag Composite(ExportRef composite)
    {
        StructSchema schema = _sources.Packages.ScriptPath(composite.Export.Class) is UtilityClass or ParallelClass ? ArcBehaviorStructs.CompositeWithMode : ArcBehaviorStructs.Composite;
        return PropertyReader.ReadPrefix(composite.Package, CookedPackage.StartOf(composite.Export), schema, out _);
    }

    private double Speed(ExportRef service, ArcGaitSpeeds speeds) => _blueprints.ScriptMembers(service).Get<byte>("MovementSpeed", 0) switch
    {
        1 => speeds.VerySlow,
        2 => speeds.Slow,
        3 => speeds.Normal,
        4 => speeds.Fast,
        5 => speeds.VeryFast,
        var speed => throw new InvalidDataException($"{service.Path} asks for speed {speed}, which is not known"),
    };

    private double Arrives(ExportRef move) => _blueprints.ScriptMembers(move).Get<double>("AcceptanceDistance");

    private CookedPackage Load(string path) => _sources.Packages.Load(path) ?? throw new InvalidDataException($"{path} is not in the game archives");

    private ExportRef Follow(ExportRef owner, ObjectReference reference) =>
        _sources.Packages.Reference(owner.Package, reference.Value) ?? throw new InvalidDataException($"{owner.Path} points at nothing");

    private ArcMoveScore[] Scores(CookedPackage package, PropertyBag values, string member) =>
    [
        .. values.Get<object[]>(member, []).Cast<ObjectReference>()
            .Select(reference => _sources.Packages.Reference(package, reference.Value) ?? throw new InvalidDataException($"{package.Name}: a score of {member} is none"))
            .Where(score => !IsScript(score, "BT_CapabilityUtility"))
            .Select(Score),
    ];

    private ArcMoveScore Score(ExportRef score)
    {
        PropertyBag values = _blueprints.ScriptMembers(score);
        string script = (_sources.Packages.ScriptPath(score.Export.Class) ?? "").Replace(Scripts, "", StringComparison.Ordinal);
        if (Array.Find(s_unused.GetValueOrDefault(script, []), flag => values.Get(flag, false)) is { } used)
        {
            throw new InvalidDataException($"{score.Path} sets {used}, which no score does so far");
        }

        return script switch
        {
            "BT_ConstantUtility" => new ArcMoveScore(ArcMoveMeasure.Always, [Key(0, (float)ArcDamageModelReader.Number(values, "Value", 0))]),
            "BT_TargetDistanceUtility" => new ArcMoveScore(Distance(), Curve("DistanceToRewardCurve")),
            "BT_TargetHeightUtility" => new ArcMoveScore(ArcMoveMeasure.Height, Curve("HeightToRewardCurve")),
            "BT_AlertnessStateTimeUtility" => new ArcMoveScore(ArcMoveMeasure.InCombat, Curve("TimeSinceEntered", s_combat)),
            "BT_TargetSenseUtility" => new ArcMoveScore(Sense(), Curve("TimeSinceSensed")),
            "BT_TimeSinceExecuted" => new ArcMoveScore(ArcMoveMeasure.SinceLast, Curve("ExpirationUtility")),
            "BT_AlivePartCountUtility" => new ArcMoveScore(ArcMoveMeasure.LowerLegs, Curve("PartCountToUtilityScore")),
            "BT_RecentDamageTakenUtility" when !values.Get("bNormalizedDamage", true) => new ArcMoveScore(ArcMoveMeasure.Hurt, Curve("DamageCurve")) { Seconds = values.Get("TimeSeconds", 2) },
            "BT_TargetUpAngleUtility" when !values.Get("bUseAbsoluteValue", false) => new ArcMoveScore(ArcMoveMeasure.UpAngle, Curve("UpAngleToRewardCurve", s_upAngle)),
            "BT_AnySensedSinceUtility" when values.Get("SpecificSense", Any) == Any => new ArcMoveScore(ArcMoveMeasure.Sensing, Curve("SensedSinceTime")),
            "BT_ClearShotUtility" => new ArcMoveScore(ArcMoveMeasure.ClearShot, Curve("ClearShotToUtilityCurve", s_clearShot)),
            "BT_UtilityTargetedByOtherAI" => new ArcMoveScore(ArcMoveMeasure.Crowd, Curve("AITargetingTargetCurve", s_crowd)),
            "BT_UtilityLogicalOr" => new ArcMoveScore(ArcMoveMeasure.Best, []) { Others = Scores(score.Package, values, "UtilityCalculations") },
            "BT_HasGameplayTagsUtility" => new ArcMoveScore(ArcMoveMeasure.Guarded,
                [Key(0, (float)ArcDamageModelReader.Number(values, "UtilityNotSatisfied", 0)), Key(1, (float)ArcDamageModelReader.Number(values, "UtilitySatisfied", 1))]),
            _ => throw new InvalidDataException($"{score.Path} is a score that is not known"),
        };

        // From its middle, also seen from above, or from its front feet, the only parts one goes by.
        ArcMoveMeasure Distance() => !values.Get("bDistanceFromSpecificParts", false) ? values.Get("bUse2D", false) ? ArcMoveMeasure.LevelDistance : ArcMoveMeasure.Distance
            : !values.Get("bUse2D", false) && values.Get("PartDistanceAggregation", (byte)0) == Average && PartTags(values).SequenceEqual(s_frontFeet) ? ArcMoveMeasure.FrontFeet
            : throw new InvalidDataException($"{score.Path} goes by the distance from parts that are not known");

        ArcMoveMeasure Sense() => values.Get<object>("SpecificSense", (byte)0) switch
        {
            Any => ArcMoveMeasure.Unsensed,
            Harm => ArcMoveMeasure.Unhurt,
            Sight => ArcMoveMeasure.Unseen,
            Touch => ArcMoveMeasure.Untouched,
            { } sense => throw new InvalidDataException($"{score.Path} asks for a sense that is not known: {sense}"),
        };

        IReadOnlyList<FloatCurveKey> Curve(string member, FloatCurveKey[]? otherwise = null) =>
            values.Get<PropertyBag?>(member, null)?.Get<PropertyBag?>("EditorCurveData", null)?.Get<object[]>("Keys", []) is { Length: > 0 } keys
                ? [.. keys.Cast<FloatCurveKey>()]
                : otherwise ?? throw new InvalidDataException($"{score.Path}: {member} has no keys");
    }

    private static FloatCurveKey Key(float time, float value) => new(time, value, CurveInterpolation.Linear, 0, 0);

    private static IEnumerable<string> PartTags(PropertyBag values) => values.Get<PropertyBag>("PartQuery").Get<object[]>("TagDictionary", []).Cast<PropertyBag>().Select(tag => tag.Get<string>("TagName"));

    // A task of a tree: whether the tree goes on when it fails, the legs the ARC needs for it, and what runs along with it, the nearest first.
    private sealed record Leaf(ExportRef Node, string Script, bool Anyway, int LeastLegs, IReadOnlyList<ExportRef> Services);

    // Where what a giant does in combat comes from.
    private sealed record Sources(string Tree, string Table);
}
