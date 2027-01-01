using Ares.Common.GameData;
using Ares.GameDataExtract.Animations;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;

namespace Ares.GameDataExtract.Enemies;

/// <summary>
/// Reads how the giants walk: the settings their gait component and their movement component name, and the setup of their legs
/// their style names. Values no object stores are the defaults of <see cref="ArcGait"/>'s records.
/// </summary>
internal sealed class ArcGaitReader
{
    private const string GaitClass = "/Script/Angelscript.ProceduralGaitControlService";
    private const string MovementClass = "/Script/Angelscript.GroundPhysicsMovementComponent";
    private const string FeelerClass = "/Script/Angelscript.GaitGroundContactHelperComponent";
    private const string SpeedPrefix = "EAIMovementSpeed::";

    // What the stomp is called among the moves of a giant.
    private const string StompMove = "StompAttack";

    private readonly ItemSources _sources;
    private readonly ArcBlueprints _blueprints;
    private readonly ArcGaitStanceReader _stances;
    private readonly ArcGaitLimbReader _limbs;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public ArcGaitReader(ItemSources sources)
    {
        _sources = sources;
        _blueprints = new ArcBlueprints(sources);
        _stances = new ArcGaitStanceReader(sources);
        _limbs = new ArcGaitLimbReader(sources);
    }

    /// <summary>How an ARC walks.</summary>
    /// <param name="classExport">The ARC's class.</param>
    /// <returns>It, or null for an ARC without the components.</returns>
    /// <exception cref="InvalidDataException">A component names no settings, or they do not decode.</exception>
    public ArcGait? Read(ExportRef classExport)
    {
        if (_blueprints.Template(classExport, GaitClass) is not { } gait || _blueprints.Template(classExport, MovementClass) is not { } movement)
        {
            return null;
        }

        ExportRef settings = Reference(movement, "Settings");
        ExportRef gaitSettings = Reference(gait, "GaitSetting");
        Stored heights = Members(settings, "UGroundPhysicsMovementSettingsDataAsset");
        Stored walk = Members(gaitSettings, "UProceduralGaitSettings");
        ExportRef[] modules = References(settings, "CustomModules");
        return new ArcGait(
            new ArcGaitHeights(heights.Number("MinComfortableGroundHeight"), heights.Number("MaxComfortableGroundHeight"), heights.Number("MaxReachableHeight"), heights.Number("PanicGroundHeight", -1)),
            Speeds(heights.Values),
            new ArcGaitRhythm(walk.Number("StandardGaitPhaseTime"), Curve(gaitSettings, "AngularVelocityToGaitSpeedMultiplier"), Curve(gaitSettings, "LinearVelocityToGaitSpeedMultiplier"),
                walk.Flag("bAutoPhaseLegGroups"), walk.Flag("bAutoScaleLegPhases"), walk.Number("GaitTimeChangeSpeedSharpness", 1)),
            new ArcGaitBob(walk.Number("MaxSpeedDefinition"), walk.Values.Get<Vector3D>("BodyMotionMinimumLinearAnimationVelocity"),
                walk.Values.Get<Vector3D>("BodyMotionMaximumLinearAnimationVelocity"), Motion(Reference(gaitSettings, "BodyMotion")), Motion(Reference(gaitSettings, "BodyMotionVelocityAdjustment"))),
            [.. References(gaitSettings, "LegGroupSettings").Select(Steps)],
            _limbs.Read(classExport),
            _stances.Read(Reference(gait, "GaitLocomotionStateMachine_Server")))
        {
            Ground = Ground(Members(Reference(settings, "TraceModule"), "UGaitGroundInfoModule")),
            Suspension = Suspension(Members(Reference(settings, "SuspensionModule"), "UGaitSuspensionModule")),
            Momentum = Momentum(Members(Reference(settings, "MomentumModule"), "UGaitMomentumModule")),
            Orientation = Orientation(Reference(settings, "StabilityModule")),
            Animation = Animation(Module(modules, "UGaitAnimationModule")),
            Avoidance = Avoidance(Module(modules, "UGaitCollisionAvoidanceModule")),
            Stomp = Stomp(classExport),
            Feelers = Feelers(classExport),
        };
    }

    // The move of its stomp, one of those its style names. Its body moves in shares of a height.
    private ArcGaitStomp? Stomp(ExportRef classExport)
    {
        ExportRef setup = _blueprints.Template(_blueprints.StyleClass(classExport), ArcGaitLimbReader.SetupClass) ?? throw new InvalidDataException($"{classExport.Path} has no setup of its legs");
        PropertyBag? move = _blueprints.ScriptMembers(Reference(setup, "AnimationRepository")).Get<object[]>("GeneratedData", []).Cast<PropertyBag>()
            .SingleOrDefault(static move => move.Get<PropertyBag>("Settings").Get("Identifier", "") == StompMove);
        if (move is null)
        {
            return null;
        }

        double height = ArcDamageModelReader.Number(move.Get<PropertyBag>("Settings"), "RefPoseBodyHeight", 50);
        return new ArcGaitStomp(
            new ArcGaitMotion(new ArcGaitCurves(Scaled("BodyTX"), Scaled("BodyTY"), Scaled("BodyTZ")), new ArcGaitCurves(Own("BodyRoll"), Own("BodyPitch"), Own("BodyYaw"))),
            Own("FootTrajectoryTowardness"),
            Own("FootTrajectoryUp"),
            Own("DesiredXYDistanceFromActionPoint"));

        FloatCurveKey[] Own(string member) => move.Get<PropertyBag>(member).Get<PropertyBag>("EditorCurveData").Get<object[]>("Keys") is { Length: > 0 } keys
            ? [.. keys.Cast<FloatCurveKey>()]
            : throw new InvalidDataException($"{classExport.Path}: {member} of its stomp has no keys");

        FloatCurveKey[] Scaled(string member) =>
        [
            .. Own(member).Select(key => key with { Value = (float)(key.Value * height), ArriveTangent = (float)(key.ArriveTangent * height), LeaveTangent = (float)(key.LeaveTangent * height) }),
        ];
    }

    // The speeds the settings store, over those of the class.
    private static ArcGaitSpeeds Speeds(PropertyBag settings)
    {
        Dictionary<string, double> stored = settings.Get<KeyValuePair<object, object>[]>("SpeedMatrix", [])
            .ToDictionary(speed => ((string)speed.Key).Replace(SpeedPrefix, "", StringComparison.Ordinal), speed => (double)speed.Value, StringComparer.Ordinal);
        ArcGaitSpeeds speeds = ArcGaitSpeeds.Default;
        return new ArcGaitSpeeds(
            stored.GetValueOrDefault("VerySlow", speeds.VerySlow),
            stored.GetValueOrDefault("Slow", speeds.Slow),
            stored.GetValueOrDefault("Normal", speeds.Normal),
            stored.GetValueOrDefault("Fast", speeds.Fast),
            stored.GetValueOrDefault("VeryFast", speeds.VeryFast));
    }

    private static ArcGaitGround Ground(Stored module)
    {
        ArcGaitGround ground = new();
        (double steep, double wall) = module.Pair("GroundContactNormalDotToImportanceFactor", ground.SteepCosine, ground.WallShare);
        (double front, double back) = module.Pair("GroundContactForwardDotToImportanceFactor", ground.FrontShare, ground.BackShare);
        return new ArcGaitGround
        {
            PlaceShare = module.Number("GroundPositionAdjustmentValue", ground.PlaceShare),
            SlopeShare = module.Number("GroundAngleAdjustmentValue", ground.SlopeShare),
            Radius = module.Number("CenterSphereRadius", ground.Radius),
            CellSize = module.Number("VoxelSize", ground.CellSize),
            Ahead = module.Number("VoxelCheckMotionLookaheadDistance", ground.Ahead),
            Around = module.Number("VoxelCheckBaseRadius", ground.Around),
            AroundAhead = module.Number("VoxelCheckForwardRadius", ground.AroundAhead),
            Above = module.Number("VoxelHeightDiffIgnoreTreshold", ground.Above),
            SteepCosine = steep,
            WallShare = wall,
            FrontShare = front,
            BackShare = back,
            SoftTop = module.Number("SoftEdgeTop", ground.SoftTop),
            SoftBottom = module.Number("SoftEdgeBottom", ground.SoftBottom),
            Margin = module.Number("SupportPolygonThickness", ground.Margin),
        };
    }

    private static ArcGaitSuspension Suspension(Stored module)
    {
        ArcGaitSuspension suspension = new();
        return new ArcGaitSuspension
        {
            MostUp = module.Number("MaxPushUpGravityFraction", suspension.MostUp),
            Braking = module.Number("UpwardPushBrakingStrength", suspension.Braking),
            MostDown = module.Number("MaxDragdownGravityFraction", suspension.MostDown),
            Favourite = module.Number("FavoriteHeightFraction", suspension.Favourite),
            FavouriteSeconds = module.Number("FavoriteTimeToReachFavoriteHeight", suspension.FavouriteSeconds),
            FavouriteStrength = module.Number("FavoriteHeightPushStrength", suspension.FavouriteStrength),
            Stillness = module.Number("StillStiffness", suspension.Stillness),
            RiseSpeed = module.Number("MaximumSuspensionVelocityUp", suspension.RiseSpeed),
            RiseShare = module.Number("HorizontalVelocityMaxSuspensionUpBonusFraction", suspension.RiseShare),
            Stunned = module.Number("EfficiencyWhenBodyStunned", suspension.Stunned),
        };
    }

    private static ArcGaitMomentum Momentum(Stored module)
    {
        ArcGaitMomentum momentum = new();
        return new ArcGaitMomentum
        {
            Seconds = module.Number("AccelerationTime", momentum.Seconds),
            Braking = module.Number("DecelerationAmount", momentum.Braking),
            LowShare = module.Number("UncomfortablyCloseToGroundSpeedMultiplier", momentum.LowShare),
            UncomfortableShare = module.Number("UncomfortableSpeedMultiplier", momentum.UncomfortableShare),
            CurveShare = module.Number("LowestCurveAdjustmentSpeedMultiplier", momentum.CurveShare),
            Stunned = module.Number("EfficiencyWhenBodyStunned", momentum.Stunned),
        };
    }

    private static ArcGaitAnimation Animation(Stored module)
    {
        ArcGaitAnimation animation = new();
        return new ArcGaitAnimation
        {
            WantedShare = module.Number("CurrentVsDesiredVelocityBias", animation.WantedShare),
            Memory = module.Number("GaitAnimationInfluenceMemoryRate", animation.Memory),
            HeightStrength = module.Number("AbsoluteHeightDriveStrength", animation.HeightStrength),
            Stunned = module.Number("EfficiencyWhenBodyStunned", animation.Stunned),
        };
    }

    private static ArcGaitAvoidance Avoidance(Stored module)
    {
        ArcGaitAvoidance avoidance = new();
        return new ArcGaitAvoidance
        {
            Growth = module.Number("CollisionAvoidanceFactorGrowthPerFrame", avoidance.Growth),
            Aside = module.Number("CollisionAvoidanceFactorMaxForceXY", avoidance.Aside),
            Up = module.Number("CollisionAvoidanceFactorMaxForceZ", avoidance.Up),
            AsideSpeed = module.Number("MaximumAvoidanceVelocityXY", avoidance.AsideSpeed),
            UpSpeed = module.Number("MaximumAvoidanceVelocityZ", avoidance.UpSpeed),
        };
    }

    private ArcGaitOrientation Orientation(ExportRef target)
    {
        Stored module = Members(target, "UGaitOrientationModule");
        ArcGaitOrientation turning = new();
        (double leanFrom, double leanTo) = module.Pair("FilteredLeanIntoSpeedChangeTreshold", turning.LeanFrom, turning.LeanTo);
        (double leastLean, double mostLean) = module.Pair("LeanIntoSpeedChangeAngles", turning.LeastLean, turning.MostLean);
        return new ArcGaitOrientation
        {
            FacingShare = module.Number("AcceptableFacingFactor", turning.FacingShare),
            FacingLag = module.Number("FacingLockLag", turning.FacingLag),
            MostPitch = module.Number("MaximumFacingPitchToUse", turning.MostPitch),
            LagCosine = module.Number("CosFacingLockMinAngle", turning.LagCosine),
            Settle = module.Number("AcceptableSettle", turning.Settle),
            MostSpeed = module.Number("MaximumOrientationVelocity", turning.MostSpeed),
            Pitch = Curve(target, "PitchGroundAlignmentCurve"),
            Roll = Curve(target, "RollGroundAlignmentCurve"),
            SlopeShare = module.Number("SlopeAlignmentInfluence", turning.SlopeShare),
            LeastStrength = module.Number("CatCoefficient", turning.LeastStrength),
            LowShare = module.Number("CloseToGroundStrength", turning.LowShare),
            WantedShare = module.Number("CurrentVsDesiredVelocityBias", turning.WantedShare),
            LeanFrom = leanFrom,
            LeanTo = leanTo,
            LeastLean = leastLean,
            MostLean = mostLean,
            Alignment = module.Number("DotForSpeedChangeAlignment", turning.Alignment),
            LeastChange = module.Number("MomentaryRelevantSpeedChangeTreshold", turning.LeastChange),
            Steady = Filter(module, "IrrelevantChangeFilterSettings", turning.Steady),
            Fresh = Filter(module, "RelevantChangeNewDirectionAndOrBiggerFilterSettings", turning.Fresh),
            Same = Filter(module, "RelevantChangeFilterSettings", turning.Same),
            Stunned = module.Number("EfficiencyWhenBodyStunned", turning.Stunned),
        };
    }

    private static ArcGaitFilter Filter(Stored module, string member, ArcGaitFilter otherwise) => module.Struct(member, "FGaitOrientationFilterSetting") is { } stored
        ? new ArcGaitFilter(stored.Number("FilterDecay", otherwise.Keep), stored.Number("InputScale", otherwise.Take))
        : otherwise;

    private ArcGaitSteps Steps(ExportRef target)
    {
        Stored group = Members(target, "UProceduralGaitLegSetting");
        ArcGaitSteps steps = new(group.Number("GaitNormalizedLiftTime", 0), group.Number("GaitNormalizedPlantTime", 0.5), group.Number("StepStaggerNormalizedAmount", 0),
            Curves(Reference(target, "StepTrajectory"), AnimationFormats.TranslateRotateCurveTranslation), Curve(target, "NormalizedDistanceToHeightMapping"),
            Curve(target, "NormalizedDistanceToTowardnessMapping"), Curve(target, "NormalizedDistanceToOutwardnessMapping"));
        (double standing, double running) = group.Pair("LegReachCenter", steps.ReachStanding, steps.ReachRunning);
        (double bendIn, double bendOut) = group.Pair("PlantTraceBendiness", steps.BendIn, steps.BendOut);
        PropertyBag? speeds = group.Values.Get<PropertyBag?>("ReachAdjustmentBodyVelocityBlendrange", null);
        return steps with
        {
            ReachStanding = standing,
            ReachRunning = running,
            ReachFrom = speeds is null ? steps.ReachFrom : ArcDamageModelReader.Number(speeds, "Min", 0),
            ReachTo = speeds is null ? steps.ReachTo : ArcDamageModelReader.Number(speeds, "Max", 0),
            Width = group.Number("DefaultStanceWidthMultiplier", steps.Width),
            Bias = group.Number("GaitPlantPredictionBias", steps.Bias),
            Speed = group.Number("MaxLegSpeed", steps.Speed),
            AdjustSpeed = group.Number("MaxPlantTargetAdjustSpeed", steps.AdjustSpeed),
            CareSquared = group.Number("MinDistanceToCareAboutStepSquare", steps.CareSquared),
            AdjustCareSquared = group.Number("MinDistanceToCareAboutStepAdjustSquare", steps.AdjustCareSquared),
            ExtraLift = group.Number("MaxLiftExtraHeightMultiplier", steps.ExtraLift),
            LiftSamples = group.Values.Get("LiftObstacleMaxSampleCount", steps.LiftSamples),
            LiftSpacing = group.Number("LiftObstacleMinSampleSpacing", steps.LiftSpacing),
            LiftPadding = group.Number("LiftObstacleClearancePadding", steps.LiftPadding),
            PoleLength = group.Number("PoleVectorLength", steps.PoleLength),
            PathDistance = group.Number("ScaleInfluenceDistanceBase", steps.PathDistance),
            PathScale = group.Number("ScaleInfluenceTargetMagnitude", steps.PathScale),
            BendIn = bendIn,
            BendOut = bendOut,
            ApproachLength = group.Number("ApproachTraceLengthScale", steps.ApproachLength),
            Spread = group.Number("MinFootSpreadFromBody", steps.Spread),
        };
    }

    // The balls its style feels the ground with; a mirrored one goes to the other side as well.
    private ArcGaitFeeler[] Feelers(ExportRef classExport)
    {
        if (_blueprints.Template(_blueprints.StyleClass(classExport), FeelerClass) is not { } component)
        {
            return [];
        }

        return
        [
            .. from feeler in _blueprints.ScriptMembers(component).Get<object[]>("GroundContactCheckerDefinitions", []).Cast<PropertyBag>()
               let start = feeler.Get("LocalStart", default(Vector3D))
               let end = feeler.Get("LocalEnd", default(Vector3D))
               let radius = ArcDamageModelReader.Number(feeler, "Radius", 50)
               from side in feeler.Get("bGeneratedMirroredVersionToo", false) ? new[] { 1, -1 } : [1]
               select new ArcGaitFeeler(start with { Y = start.Y * side }, end with { Y = end.Y * side }, radius),
        ];
    }

    private static ArcGaitMotion Motion(ExportRef curve) =>
        new(Curves(curve, AnimationFormats.TranslateRotateCurveTranslation), Curves(curve, AnimationFormats.TranslateRotateCurveRotation));

    private static ArcGaitCurves Curves(ExportRef curve, int first)
    {
        return new ArcGaitCurves(Keys(0), Keys(1), Keys(2));

        IReadOnlyList<FloatCurveKey> Keys(int axis) => CurveKeyReader.ReadSplit(curve.Package, curve.Export, AnimationFormats.TranslateRotateCurveTrailer, first + axis);
    }

    // The keys of a curve an object stores, or of the asset it names instead.
    private IReadOnlyList<FloatCurveKey> Curve(ExportRef target, string member)
    {
        (PropertyBag values, CookedPackage package) = _blueprints.ScriptHolder(target, member) ?? throw new InvalidDataException($"{target.Path} has no {member}");
        PropertyBag curve = values.Get<PropertyBag>(member);
        if (_sources.Packages.Reference(package, curve.Get("ExternalCurve", new ObjectReference(0)).Value) is { } asset)
        {
            return CurveKeyReader.ReadSplit(asset.Package, asset.Export, sizeof(int), 0);
        }

        object[] keys = curve.Get<PropertyBag?>("EditorCurveData", null)?.Get<object[]>("Keys", []) ?? [];
        return keys.Length > 0 ? [.. keys.Cast<FloatCurveKey>()] : throw new InvalidDataException($"{target.Path}: {member} has no keys");
    }

    private Stored Members(ExportRef target, string script) => _sources.Layouts.NameOf(_sources.Packages.ScriptPath(target.Export.Class) ?? "", "U") == script
        ? new Stored(_sources, _blueprints.ScriptMembers(target), script)
        : throw new InvalidDataException($"{target.Path} is no {script}");

    private Stored Module(ExportRef[] modules, string script) =>
        modules.Where(module => _sources.Layouts.NameOf(_sources.Packages.ScriptPath(module.Export.Class) ?? "", "U") == script).ToArray() is [var found]
            ? Members(found, script)
            : throw new InvalidDataException($"The settings of a gait do not name one {script}");

    private ExportRef Reference(ExportRef target, string member) => _blueprints.ScriptHolder(target, member) is ({ } values, { } package)
        && _sources.Packages.Reference(package, values.Get<ObjectReference>(member).Value) is { } export
        ? export
        : throw new InvalidDataException($"{target.Path} names no {member}");

    private ExportRef[] References(ExportRef target, string member) => _blueprints.ScriptHolder(target, member) is ({ } values, { } package)
        ?
        [
            .. values.Get<object[]>(member).Cast<ObjectReference>()
                .Select(reference => _sources.Packages.Reference(package, reference.Value) ?? throw new InvalidDataException($"{target.Path}: {member} names nothing")),
        ]
        : throw new InvalidDataException($"{target.Path} has no {member}");

    /// <summary>What an object stores, and the script class whose members it has.</summary>
    private readonly record struct Stored(ItemSources Sources, PropertyBag Values, string Script)
    {
        public double Number(string member) => Sources.Number(Values, Script, member);

        public double Number(string member, double otherwise) => Sources.Number(Values, Script, member, otherwise);

        public bool Flag(string member) => Sources.Flag(Values, Script, member, false);

        public Stored? Struct(string member, string script) => Sources.Struct(Values, Script, member) is { } values ? new Stored(Sources, values, script) : null;

        public (double First, double Second) Pair(string member, double first, double second) => Sources.Pair(Values, Script, member, (first, second));
    }
}
