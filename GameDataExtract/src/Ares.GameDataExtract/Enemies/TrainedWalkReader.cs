using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ares.Common.GameData;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Core.Geometry;

namespace Ares.GameDataExtract.Enemies;

/// <summary>A way of walking an ARC learned, with the weights of its network.</summary>
/// <param name="Walk">The way of walking.</param>
/// <param name="Weights">The content of its weights file (<see cref="ArcTrainedWalk.WeightsFile"/>).</param>
internal sealed record TrainedWalk(ArcTrainedWalk Walk, byte[] Weights);

/// <summary>
/// Reads the ways of walking the ARCs learned: the trained networks in the folders of the ARCs, and from the settings
/// stored with each what it feels, how it sees and how its actions move the joints. A network of another make, or one that feels
/// or does something ARES does not know, is reported and left out.
/// </summary>
internal static partial class TrainedWalkReader
{
    private const string ArcFolder = "/Game/Pioneer/Enemies";
    private const string AssetPrefix = "INF_";
    private const string PointLayerName = "policy/shared_enc/mlp_model/mlp_model.{0}/layers/layers.{1}/layers.{1}.0/Conv";
    private const string DriveKind = "PositionDriveConfig";
    private const string FrictionKind = "MLControlledFrictionCoefficientConfig";

    // The turning speed that counts as one where a network reads how fast to turn, in degrees per second.
    private const double MostTurnSpeed = 360;

    // Settings that are no sense: those of what is read by itself, and those that only counted while it learned.
    private static readonly string[] s_noSenses =
    [
        "AngularFacingRewardConfig", "BTModuleConfig", "GroundContactPenaltyConfig", "MagicForceConfig", FrictionKind, "MLMovementSettingsOverrideConfig", "MLPointCloudSensorConfig",
        "ResetOnFallOverConfig", "StabilizationRewardConfig", "TargetHeightAboveGroundModuleConfig",
    ];

    // The tags of the lower part of a leg.
    private static readonly string[] s_lowerLegTags = ["Part.Decorator.Group.Relative.Lower", "Part.Decorator.ID.Leg"];

    // What a sense of touches could tell besides, and what a sense of points could: no network learned with these.
    private static readonly string[] s_otherTouchTags = ["LocationTag", "LinearVelocityTag", "RotationTag", "AngularVelocityTag"];
    private static readonly string[] s_otherPointValues = ["bObserveTraceDirection", "bObserveTimestamp", "bObserveNoHit", "bObserveActorClass"];

    /// <summary>Reads the ways of walking of an installed game.</summary>
    /// <param name="archive">The game's archives.</param>
    /// <param name="walkers">The ARCs that walk on legs.</param>
    /// <param name="left">Gets the networks that are left out, each with why.</param>
    /// <returns>The ways of walking, ordered by name (ordinal).</returns>
    public static IReadOnlyList<TrainedWalk> Read(GameArchive archive, IReadOnlyList<ArcWalker> walkers, IList<string> left)
    {
        List<TrainedWalk> walks = [];
        foreach (string path in archive.PackagePathsUnder(ArcFolder).Where(path => NameOf(path).StartsWith(AssetPrefix, StringComparison.Ordinal)))
        {
            try
            {
                PackageLocation location = archive.FindPackage(path) ?? throw new InvalidDataException($"The package {path} is missing");
                ZenPackage package = GameArchive.ReadPackage(location);
                walks.AddRange(package.Exports.Where(export => archive.ScriptObjects.PathOf(export.Class) == TrainedModelFile.ModelClass)
                    .Select(export => Read(export.Name, GameArchive.ReadExport(location, export), walkers)));
            }
            catch (InvalidDataException error)
            {
                left.Add($"{NameOf(path)}: {error.Message}");
            }
        }

        return [.. walks.OrderBy(walk => walk.Walk.Name, StringComparer.Ordinal)];
    }

    /// <summary>Reads one way of walking.</summary>
    /// <param name="name">The name of its asset.</param>
    /// <param name="data">The asset's serialized bytes.</param>
    /// <param name="walkers">The ARCs that walk on legs.</param>
    /// <returns>The way of walking.</returns>
    /// <exception cref="InvalidDataException">It belongs to no walking ARC, or its network or settings are not known.</exception>
    public static TrainedWalk Read(string name, byte[] data, IReadOnlyList<ArcWalker> walkers)
    {
        TrainedModelFile model = TrainedModelFile.Read(data);
        try
        {
            using JsonDocument configuration = JsonDocument.Parse(model.Notes.GetValueOrDefault("configuration") ?? throw new InvalidDataException("It has no settings"));
            using JsonDocument game = JsonDocument.Parse(configuration.RootElement.GetProperty("game_config").GetString()!);
            return Read(name, model, game.RootElement, walkers);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException($"Its settings are not known: {error.Message}", error);
        }
    }

    private static TrainedWalk Read(string name, TrainedModelFile model, JsonElement game, IReadOnlyList<ArcWalker> walkers)
    {
        JsonElement common = game.GetProperty("GameConfiguration");
        Dictionary<string, JsonElement> settings = [];
        List<ArcWalkSense> senses = [];
        foreach (JsonProperty module in game.GetProperty("BehaviorConfigurations")[0].GetProperty("ModuleConfigurations").EnumerateArray().SelectMany(module => module.EnumerateObject()))
        {
            string kind = module.Name[(module.Name.LastIndexOf('.') + 1)..];

            // Modules take their actions in this order.
            Require(kind != FrictionKind || !settings.ContainsKey(DriveKind), kind);
            settings[kind] = module.Value.Clone();
            if (Sense(kind, module.Value) is { } sense)
            {
                senses.Add(sense);
            }
        }

        JsonElement bounds = common.GetProperty("ActorBounds");
        double force = Number(common, "ForceMultiplier");
        JsonElement ahead = Settings("MLMovementSettingsOverrideConfig");
        (ArcTrainedGait gait, bool maimed) = GaitOf(name);
        (int[] pointLayers, int[] layers, int features, byte[] weights) = Network(model);
        return new TrainedWalk(new ArcTrainedWalk(
            name,
            ArcOf(common.GetProperty("AgentPawnClass").GetString()!, walkers),
            gait,
            maimed,
            [.. pointLayers],
            [.. layers],
            features,
            2 * Math.Max(Number(bounds, "X"), Math.Max(Number(bounds, "Y"), Number(bounds, "Z"))),
            Number(common, "DecisionFrequency"),
            new ArcWalkAhead(Number(ahead, "MinLookAheadDistance"), Number(ahead, "MaxLookAheadDistance"), Is(ahead, "bOverrideAcceptanceRadius") ? Number(ahead, "AcceptanceRadiusOverride") : null),
            [.. senses],
            Sight(Settings("MLPointCloudSensorConfig")),
            Drives(Settings(DriveKind), settings.TryGetValue("MagicForceConfig", out JsonElement twist) ? twist : null, settings.TryGetValue(FrictionKind, out JsonElement grip) ? grip : null, force)),
            weights);

        JsonElement Settings(string kind) => settings.TryGetValue(kind, out JsonElement found) ? found : throw new InvalidDataException($"Its settings have no {kind}");
    }

    // What a module of the settings lets the ARC feel; null for one that only counted while it learned, or that is no sense.
    private static ArcWalkSense? Sense(string kind, JsonElement module)
    {
        switch (kind)
        {
            case "AMPProprioceptiveConfig":
                JsonElement style = module.GetProperty("AMPProprioceptiveTags");
                JsonElement regular = module.GetProperty("RegularProprioceptiveTags");
                Require(module.GetProperty("RotationRefFrame").ValueEquals("ParentBody") && Is(module, "bUseSmoothAngularVelocityComputation") && Is(module, "bMaskDestroyedLimbs")
                    && Near(Number(module, "LocalAngularVelocityNormalizationFactor"), Math.PI)
                    && Tag(style, "LocationTag") == "ML.Observed.Foot" && Tag(style, "LinearVelocityTag") == "ML.Observed.AMPLinVel" && Tag(style, "RotationTag") == "ML.Observed.Rotation"
                    && Tag(style, "AngularVelocityTag") == "ML.Observed.AngularVelocity" && Tag(style, "ContactStateTag") is null
                    && (Tag(style, "DistanceToGroundTag") ?? Tag(regular, "DistanceToGroundTag")) == "ML.Observed.Foot" && Tag(regular, "ContactStateTag") is null or "ML.Observed.ContactState", kind);
                return new ArcMotionSense(Number(module, "RootLinearVelocityNormalizationFactor"), Number(module, "RootRelativeLinearVelocityNormalizationFactor"),
                    Number(module, "DistanceToGroundNormalizationFactor"), Tag(regular, "ContactStateTag") is not null, Number(module, "DestroyedLimbMaskValue"));
            case "ProprioceptiveConfig":
                Require(!Is(module, "bUseGroupedObservations") && Tag(module, "ContactStateTag") == "ML.Observed.ContactState" && Is(module, "bObserveContactRelRoot") && Is(module, "bObserveContactMask")
                    && s_otherTouchTags.All(tag => Tag(module, tag) is null), kind);
                return new ArcTouchSense();
            case "LogTargetVelocityRewardConfig":
                Require(!Is(module, "bObserveFocusDirection") || Is(module, "bProjectFocusDirectionToGroundPlane"), kind);
                return new ArcPaceSense(Number(module, "MaxSpeed"), Is(module, "bObserveTargetVelocityDirection"), Is(module, "bObserveFocusDirection"));
            case "BehaviorObservationConfig":
                return new ArcBehaviorSense([.. module.GetProperty("ObservedBehaviors").EnumerateArray().Select(behavior => behavior.GetString()!).Order(StringComparer.Ordinal)]);
            case "MLStuckPenaltyConfig":
                return Is(module, "bObserveStuckTime") ? new ArcStuckSense(Number(module, "StuckRadius"), Number(module, "MaxStuckTime"), Number(module, "MinAllowedSpeed")) : null;
            case "MLAngularStuckPenaltyConfig":
                return Is(module, "bObserveStuckTime")
                    ? new ArcTurnStuckSense(Number(module, "StuckThreshold"), Number(module, "MaxStuckTime"), Number(module, "MinAllowedSpeed"), Number(module, "AngleThreshold"))
                    : null;
            case "TargetAngularVelocityRewardConfig":
                return new ArcTurnPaceSense(MostTurnSpeed, Number(module, "AcceptableTargetFacingDeviationDeg"));
            case "SlimSpatialGoalConfig":
                Require(!Is(module, "bObserveLookAheadPoints"), kind);
                return new ArcGoalSense(Number(module, "MaxBodyLengths"), module.GetProperty("FrameCount").GetInt32(), Is(module, "bObserveTargetLocation"), Is(module, "bObserveFocusPoint"));
            case DriveKind:
                return Is(module.GetProperty("DampingSchedule"), "bEnabled") ? new ArcDriveSense() : null;
            case "LastActionConfig":
                return new ArcActionSense();
            default:
                Require(s_noSenses.Contains(kind), kind);
                return null;
        }
    }

    private static ArcWalkSight Sight(JsonElement module)
    {
        Require(Is(module, "bObservePointPositions") && Is(module, "bObservePointNormals")
            && !s_otherPointValues.Any(member => Is(module, member)), "MLPointCloudSensorConfig");
        return new ArcWalkSight(module.GetProperty("NumberOfPoints").GetInt32(), module.GetProperty("MaxRaysPerFrame").GetInt32(), Number(module, "MaxTraceLength"),
            Number(module, "MaxDistanceInBodyLengths"), Number(module, "VelocityLookaheadFactor"), [.. module.GetProperty("Groups").EnumerateArray().Select(Cone)]);

        static ArcWalkCone Cone(JsonElement group)
        {
            JsonElement data = group.GetProperty("Data");
            Require(group.GetProperty("ObserverNameQuery").ValueEquals("Body") && Near(Number(group, "SamplingWeight"), 1) && !Is(group, "bAgentControlsRotation")
                && !Is(data, "bUseRootRotation") && !Is(data, "bEvenSamplesOnPlane"), "MLPointCloudSensorConfig");
            JsonElement turn = data.GetProperty("AngularOffset_LocalSpace");
            JsonElement around = data.GetProperty("PhiRange");
            JsonElement down = data.GetProperty("ThetaRange");
            JsonElement offset = data.GetProperty("LinearOffset_LocalSpace");
            return new ArcWalkCone(new Vector3D(Number(offset, "X"), Number(offset, "Y"), Number(offset, "Z")), new Rotator(Number(turn, "Y"), Number(turn, "Z"), Number(turn, "X")),
                Number(around, "Min"), Number(around, "Max"), Number(down, "Min"), Number(down, "Max"));
        }
    }

    private static ArcWalkDrives Drives(JsonElement module, JsonElement? twist, JsonElement? grip, double force)
    {
        Require(Is(module, "bMultiplyActionByConstraintLimits") && !Is(module, "bUseActionToScaleSpring") && !Is(module, "bConvertDriveToTSS")
            && module.GetProperty("TargetFilter").ValueEquals("MinJerk") && Number(module, "ActionDeltaDeadZone") == 0, "PositionDriveConfig");
        Require(twist is not { } turning || (Is(turning, "bUseAngular") && !Is(turning, "bUseLinear") && !Is(turning, "bUseDeltaCorrection")
            && turning.GetProperty("ModuleVersion").GetInt32() == 1), "MagicForceConfig");
        return new ArcWalkDrives(force * Number(module, "Spring"), force * Number(module, "Damper"), force * Number(module, "MaxForce"), Number(module, "ActionMultiplier"),
            Is(module, "bUseMirroring"), Number(module, "TargetFilterTimeHorizon"), twist is { } body ? Number(body, "AngularForce") : 0)
        {
            Swing1 = Swing1(module.GetProperty("ConstraintLimitOverrideGroups")),
            Grip = grip is { } friction ? Grip(friction) : null,
        };
    }

    // How far the hips swing by their actions where that is not up to their limits: another angle for the one swing of every upper part.
    private static double? Swing1(JsonElement groups)
    {
        if (groups.GetArrayLength() == 0)
        {
            return null;
        }

        Require(groups.GetArrayLength() == 1 && groups[0].GetProperty("ConstraintQuery").ValueEquals("upperleg") && Number(groups[0], "Swing1LimitDegrees") > 0
            && Number(groups[0], "Swing2LimitDegrees") < 0 && Number(groups[0], "TwistLimitDegrees") < 0, "PositionDriveConfig");
        return Number(groups[0], "Swing1LimitDegrees");
    }

    // The friction its actions set: that of the lower part of every leg, each by itself.
    private static ArcWalkGrip Grip(JsonElement module)
    {
        JsonElement groups = module.GetProperty("Groups");
        Require(groups.GetArrayLength() == 1 && groups[0].GetProperty("FrictionCombineMode").ValueEquals("Max") && groups[0].GetProperty("RestitutionOverride").ValueEquals("UsePhysicsMat")
            && !Is(groups[0], "bShareCoefficient") && groups[0].GetProperty("QueryPartTags").GetProperty("GameplayTags").EnumerateArray().Select(tag => tag.GetProperty("TagName").GetString())
                .Order(StringComparer.Ordinal).SequenceEqual(s_lowerLegTags), FrictionKind);
        JsonElement range = groups[0].GetProperty("FrictionCoefficientRange");
        return new ArcWalkGrip(Number(range, "Min"), Number(range, "Max"));
    }

    // The ARC whose folder the class it learned with lies in or below.
    private static string ArcOf(string pawn, IReadOnlyList<ArcWalker> walkers) =>
        walkers.Select(walker => walker.ArcClass).FirstOrDefault(arc => pawn.StartsWith(arc[..(arc.LastIndexOf('/') + 1)], StringComparison.Ordinal))
            ?? throw new InvalidDataException($"It is for {pawn}, which is none of the walking ARCs");

    private static (ArcTrainedGait Gait, bool Maimed) GaitOf(string name)
    {
        bool maimed = name.Contains("_Dismem", StringComparison.Ordinal);
        ArcTrainedGait gait = name.Contains("RotateStop", StringComparison.Ordinal) ? ArcTrainedGait.Stand
            : name.Contains("SiegePose", StringComparison.Ordinal) ? ArcTrainedGait.Siege
            : name.Contains("Sprint", StringComparison.Ordinal) || name.Contains("Gallop", StringComparison.Ordinal) ? ArcTrainedGait.Sprint
            : maimed || name.Contains("Walk", StringComparison.Ordinal) ? ArcTrainedGait.Walk
            : throw new InvalidDataException("Its name does not tell when the ARC walks this way");
        return (gait, maimed);
    }

    /// <summary>
    /// The layers of a network: some that look at each point of the surroundings alone, of which the largest values over all
    /// points go with the features into the others. Every layer but the last gives 0 for what is below 0; the last one gives
    /// the middle of each action, from which the actions are its hyperbolic tangent between -5 and 5.
    /// </summary>
    private static (int[] PointLayers, int[] Layers, int Features, byte[] Weights) Network(TrainedModelFile model)
    {
        int[][] variables = [.. Variable().Matches(model.Graph).Select(match => (int[])[.. match.Groups["shape"].Value.Split(',').Select(size => int.Parse(size, CultureInfo.InvariantCulture))])];
        Match read = Features().Match(model.Graph);
        int pointLayerCount = PointLayer().Matches(model.Graph).Select(match => match.Value).Distinct().Count();
        int layerCount = Layer().Matches(model.Graph).Select(match => match.Value).Distinct().Count();
        if (!read.Success || pointLayerCount == 0 || pointLayerCount % 2 != 0 || layerCount == 0 || !Operations(model.Graph).SequenceEqual(Expected(pointLayerCount, layerCount)))
        {
            throw new InvalidDataException("Its network is of another make");
        }

        int features = int.Parse(read.Groups["count"].Value, CultureInfo.InvariantCulture);
        List<int> pointLayers = [];
        List<int> layers = [];
        MemoryStream weights = new();
        int inputs = ArcTrainedWalk.PointValues;
        for (int layer = 0; layer < pointLayerCount; layer++)
        {
            string name = string.Format(CultureInfo.InvariantCulture, PointLayerName, layer / 2, layer % 2);
            int outputs = variables[2 * layer][1];
            Add(pointLayers, model.Tensor($"{name}.einsum.fix_b", outputs, inputs), model.Tensor($"{name}.bias.reshape.1", outputs));
        }

        // The first of the others is stored in two parts, one for each of what it reads.
        int width = variables[2 * pointLayerCount][1];
        float[] fromPoints = model.Tensor(string.Create(CultureInfo.InvariantCulture, $"policy/trunk/trunk.0/trunk.0.0/Gemm.ab.concat-einsum-k.0..{inputs}.fix_b"), width, inputs);
        float[] fromFeatures = model.Tensor(string.Create(CultureInfo.InvariantCulture, $"policy/trunk/trunk.0/trunk.0.0/Gemm.ab.concat-einsum-slice-k.1.{inputs}..{inputs + features}"), width, features);
        float[] first = new float[width * (inputs + features)];
        for (int row = 0; row < width; row++)
        {
            fromPoints.AsSpan(row * inputs, inputs).CopyTo(first.AsSpan(row * (inputs + features)));
            fromFeatures.AsSpan(row * features, features).CopyTo(first.AsSpan((row * (inputs + features)) + inputs));
        }

        Add(layers, first, model.Tensor("policy/trunk/trunk.0/trunk.0.0/Gemm.beta_c", width));
        for (int layer = 1; layer < layerCount; layer++)
        {
            int outputs = variables[(2 * pointLayerCount) + 3 + (2 * (layer - 1))][0];
            string number = layer.ToString(CultureInfo.InvariantCulture);
            Add(layers, model.Tensor($"policy.trunk.{number}.0.weight.0", outputs, inputs), model.Tensor($"policy/trunk/trunk.{number}/trunk.{number}.0/Gemm.beta_c", outputs));
        }

        int actions = variables[(2 * pointLayerCount) + 3 + (2 * (layerCount - 1))][0];
        Add(layers, model.Tensor("policy.gaussian_head.mean.weight.0", actions, inputs), model.Tensor("policy/gaussian_head/mean/Gemm.beta_c", actions));
        return ([.. pointLayers], [.. layers], features, weights.ToArray());

        void Add(List<int> to, float[] matrix, float[] added)
        {
            weights.Write(MemoryMarshal.AsBytes(matrix));
            weights.Write(MemoryMarshal.AsBytes(added));
            to.Add(added.Length);
            inputs = added.Length;
        }
    }

    private static IEnumerable<string> Operations(string graph) =>
        graph[graph.IndexOf("graph network", StringComparison.Ordinal)..].Split('\n').Skip(1).Select(line => Operation().Match(line)).Where(match => match.Success)
            .Select(match => match.Groups["operation"].Value).Where(operation => operation.Length > 0);

    // The operations of a network with these layers, without the numbers it has in place.
    private static List<string> Expected(int pointLayers, int layers)
    {
        List<string> operations = ["tract_core_external", "tract_core_external", "tract_core_external"];
        for (int layer = 0; layer < pointLayers; layer++)
        {
            operations.AddRange(["transpose", "variable", "matmul", "transpose", "variable", "add", "max"]);
        }

        operations.AddRange(["max_pool", "transpose", "variable", "matmul", "squeeze", "variable", "matmul", "add", "variable", "add", "max"]);
        for (int layer = 1; layer < layers; layer++)
        {
            operations.AddRange(["variable", "matmul", "variable", "add", "max"]);
        }

        operations.AddRange(["variable", "matmul", "variable", "add", "max", "min", "variable", "matmul", "variable", "add", "max", "min", "exp", "mul", "add", "tanh"]);
        return operations;
    }

    private static string NameOf(string path) => path[(path.LastIndexOf('/') + 1)..];

    private static double Number(JsonElement element, string member) => element.GetProperty(member).GetDouble();

    private static bool Is(JsonElement element, string member) => element.TryGetProperty(member, out JsonElement value) && value.GetBoolean();

    private static bool Near(double value, double other) => Math.Abs(value - other) < 1e-6;

    // The name of a tag, or null for none.
    private static string? Tag(JsonElement element, string member) => element.GetProperty(member).GetProperty("TagName").GetString() is { } tag && tag != "None" ? tag : null;

    private static void Require(bool known, string kind)
    {
        if (!known)
        {
            throw new InvalidDataException($"Its {kind} is of a kind ARES does not know");
        }
    }

    [GeneratedRegex("""variable<scalar>\(label = "[^"]*", shape = \[(?<shape>[0-9, ]+)\]\)""")]
    private static partial Regex Variable();

    [GeneratedRegex(@"features = tract_core_external\(shape = \[N, (?<count>[0-9]+)\]")]
    private static partial Regex Features();

    [GeneratedRegex(@"label = ""/policy/shared_enc/mlp_model/mlp_model\.[0-9]+/layers/layers\.[0-9]+/")]
    private static partial Regex PointLayer();

    [GeneratedRegex(@"label = ""/policy/trunk/trunk\.[0-9]+/")]
    private static partial Regex Layer();

    [GeneratedRegex(@"^\s*\S+ = (?:(?<operation>[a-z_]+)(?:<[a-z]+>)?\()?")]
    private static partial Regex Operation();
}
