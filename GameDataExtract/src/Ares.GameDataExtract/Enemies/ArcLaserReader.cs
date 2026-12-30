using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.GameDataExtract.Characters;
using Ares.GameDataExtract.Enemies.Abilities;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Enemies;

/// <summary>The lasers of ARC classes (see <see cref="ArcLaserReader"/>).</summary>
/// <param name="Sets">The lasers of each class that has any, ordered by class path (ordinal).</param>
/// <param name="Skipped">The lasers the reader does not support, by class path (ordinal) and id.</param>
internal sealed record ArcLaserData(ImmutableArray<ArcLaserSet> Sets, ImmutableArray<SkippedArcCapability> Skipped);

/// <summary>
/// Reads the lasers of ARC classes: the capabilities whose ability is the laser ability script itself or the multi-target
/// laser ability (<c>UMultiTargetLaserAbility</c>). Other derived laser scripts are skipped. The times and the way the
/// beam moves come from the capability's state machine: one that chases its target, one that sweeps along a pattern, or a
/// turret that fires single beams. The rest comes from the ability, its damage effect (see <see cref="DamageEffectReader"/>)
/// and the actor of its scorched ground. Values no object stores take <see cref="ArcLaserDefaults"/>; unset multi-target
/// fields remain <see langword="null"/>.
/// </summary>
internal sealed class ArcLaserReader
{
    private const string LaserAbility = "ULaserAbility";
    private const string MultiTargetLaserAbility = "UMultiTargetLaserAbility";
    private const string LocationSwipe = "UCapabilitySwipeLocation";
    private const string DispersionTargeting = "UDispersionTargetingSetting";
    private const string Parameters = "Parameters";
    private const string HitEffects = "LaserHitEffects";
    private const string ScorchEffect = "ScorchEffect";
    private const string SwipePattern = "SwipePattern";
    private const string MaxChaseSpeed = "MaxChaseSpeed";
    private const string TargetingSetting = "TargetingSetting";

    // The value of ECapabilitySwipePatternRotation that turns a swipe the way the laser's part faces, which is at its target.
    private const byte OwnerRotation = 1;

    private readonly ItemSources _sources;
    private readonly ArcBlueprints _blueprints;
    private readonly ArcCapabilityReader _capabilities;
    private readonly TurretStateMachineReader _stateMachines;
    private readonly DamageEffectReader _damage;
    private readonly GameplayEffectReader _effects;
    private readonly TraceProjectileReader _weapons;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public ArcLaserReader(ItemSources sources)
    {
        _sources = sources;
        _blueprints = new ArcBlueprints(sources);
        _capabilities = new ArcCapabilityReader(sources);
        _stateMachines = new TurretStateMachineReader(sources);
        _damage = new DamageEffectReader(sources);
        _effects = new GameplayEffectReader(sources);
        _weapons = new TraceProjectileReader(sources);
    }

    /// <summary>The lasers of each of <paramref name="arcs"/>, with parts from the damage models <paramref name="models"/> (by class path).</summary>
    /// <exception cref="InvalidDataException">An ARC has no damage model or its data is malformed.</exception>
    public ArcLaserData Read(IEnumerable<ArchetypeClass> arcs, IReadOnlyDictionary<string, ArcDamageModel> models)
    {
        List<ArcLaserSet> sets = [];
        List<SkippedArcCapability> skipped = [];
        foreach (ArchetypeClass arc in arcs.OrderBy(arc => arc.Class, StringComparer.Ordinal))
        {
            ArcDamageModel model = models.GetValueOrDefault(arc.Class) ?? throw new InvalidDataException($"{arc.Class} has no damage model");
            List<ArcLaser> lasers = [];
            foreach (ArcCapability capability in _capabilities.Read(model).Where(capability => capability.AbilityScript is { } script && _sources.Derives(script, LaserAbility)))
            {
                try
                {
                    lasers.Add(Laser(capability, model));
                }
                catch (UnsupportedCapabilityException unsupported)
                {
                    skipped.Add(new SkippedArcCapability(capability.ArcClass, capability.Id, capability.Name, unsupported.Message));
                }
            }

            if (lasers.Count > 0)
            {
                sets.Add(new ArcLaserSet(arc.Class, lasers));
            }
        }

        return new ArcLaserData([.. sets], [.. skipped]);
    }

    /// <summary>The laser of <paramref name="capability"/>, whose ability is a laser, of the ARC of <paramref name="model"/>.</summary>
    /// <exception cref="UnsupportedCapabilityException">It has settings this reader does not read.</exception>
    /// <exception cref="InvalidDataException">Its data is malformed.</exception>
    private ArcLaser Laser(ArcCapability capability, ArcDamageModel model)
    {
        ExportRef abilityClass = capability.Ability ?? throw new ArgumentException("The capability grants no ability", nameof(capability));
        ExportRef machineClass = capability.StateMachine ?? throw new UnsupportedCapabilityException("it has no Blueprint state machine");
        if (capability.AbilityScript is not (LaserAbility or MultiTargetLaserAbility))
        {
            throw new UnsupportedCapabilityException($"its ability is a {capability.AbilityScript}");
        }

        if (!capability.CountsOnlyItsParts)
        {
            throw new UnsupportedCapabilityException("whether it works depends on parts other than its own");
        }

        bool isMultiTarget = capability.AbilityScript == MultiTargetLaserAbility;
        ExportRef defaults = ArcBlueprints.ClassDefault(abilityClass);
        PropertyBag ability = _blueprints.ScriptMembers(defaults);
        PropertyBag parameters = ability.Get<PropertyBag>(Parameters);
        CookedPackage package = _blueprints.ScriptHolder(defaults, Parameters)?.Package ?? defaults.Package;
        PropertyBag machine = _stateMachines.ReadStart(machineClass).Values;
        bool hasPattern = machine.Contains(TurretStateMachineReader.ActivationPatternData);
        ArcActivationPattern pattern = TraceProjectileReader.Pattern(machine.Get<PropertyBag?>(TurretStateMachineReader.ActivationPatternData, null));
        bool burst = pattern.Kind == ArcActivationPatternKind.Burst;
        bool procedural = pattern.Kind == ArcActivationPatternKind.Procedural;
        bool multi = burst || procedural;
        if (!multi && pattern.Kind != ArcActivationPatternKind.Duration && !(isMultiTarget && !hasPattern))
        {
            throw new UnsupportedCapabilityException($"{machineClass.Path} fires in the pattern {pattern.Kind}");
        }

        double beamSeconds = multi || (isMultiTarget && !hasPattern)
            ? ArcDamageModelReader.Number(ability, "Duration", ArcLaserDefaults.Seconds)
            : pattern.TimeBetweenActivations;
        IReadOnlyList<ArcLaserSwipeLeg>? swipe = machine.Contains(SwipePattern) ? Swipe(machineClass, machine) : null;
        ExportRef effect = Reference(package, parameters.Get<object[]>(HitEffects, []) is [ObjectReference only] ? only : throw new UnsupportedCapabilityException($"{abilityClass.Path} has no single damage effect"));
        GameplayEffectDefinition dealt = _effects.Read(effect);
        (ExportRef Mesh, IReadOnlyList<SkeletalSocket> Sockets) style = _weapons.Style(_blueprints.Export(capability.ArcClass));
        return new ArcLaser(
            capability.Id,
            capability.Name,
            capability.PartIds,
            capability.RequiredIntactness,
            machineClass.Path,
            ArcDamageModelReader.Number(machine, TurretStateMachineReader.WindUpTime, 0),
            ArcDamageModelReader.Number(machine, TurretStateMachineReader.WindDownTime, 0),
            multi ? pattern.NumberOfActivations : 1,
            multi ? pattern.TimeBetweenActivations : 0,
            beamSeconds,
            abilityClass.Path,
            ArcDamageModelReader.Number(parameters, "LaserRadius", ArcLaserDefaults.Radius),
            ArcDamageModelReader.Number(parameters, "LaserExtensionPastTarget", ArcLaserDefaults.Beyond),
            ShootPast(machineClass, machine),
            !parameters.Get("bIgnoreAbilityOwner", ArcLaserDefaults.IgnoresOwner),
            ability.Get("bHitOnlyOnce", ArcLaserDefaults.OncePerBeam),
            effect.Path,
            _damage.Read(effect),
            dealt.Period,
            dealt.ExecutePeriodicOnApplication,
            [.. capability.PartIds.Select(part => TraceProjectileReader.Muzzle(model, part, parameters.Get<string>("MuzzleSocketName"), style))])
        {
            Chase = machine.Contains(MaxChaseSpeed) ? Chase(machine) : null,
            Swipe = swipe,
            Scorch = Scorch(package, parameters),
            MultiTarget = isMultiTarget ? MultiTarget(ability) : null,
            Pattern = procedural ? pattern : null,
        };
    }

    private static ArcLaserMultiTarget MultiTarget(PropertyBag ability) => new(
        ability.Contains("MaxNumTargets") ? ability.Get<int>("MaxNumTargets") : null,
        OptionalNumber(ability, "TargetConeAngleDegrees"),
        OptionalNumber(ability, "TimeBetweenWindups"),
        OptionalNumber(ability, "TimeBetweenLastWindupAndFirstActivation"),
        OptionalNumber(ability, "TimeBetweenShots"),
        ability.Contains("bTrackTargetDuringWindup") ? ability.Get<bool>("bTrackTargetDuringWindup") : null,
        ability.Contains("bTrackTargetDuringActive") ? ability.Get<bool>("bTrackTargetDuringActive") : null,
        ability.Contains("bShouldAllowIntentionalMisses") ? ability.Get<bool>("bShouldAllowIntentionalMisses") : null,
        OptionalNumber(ability, "MinTargetClearShot"))
    {
        NumViableTargetsUtilityCurve = CurveKeys(ability, "NumViableTargetsUtilityCurve"),
    };

    private static IReadOnlyList<FloatCurveKey>? CurveKeys(PropertyBag bag, string name) =>
        bag.Get<PropertyBag?>(name, null)?.Get<PropertyBag?>("EditorCurveData", null)?.Get<object[]>("Keys", []) is { Length: > 0 } keys
            ? [.. keys.Cast<FloatCurveKey>()]
            : null;

    private static double? OptionalNumber(PropertyBag bag, string name) =>
        bag.Contains(name) ? ArcDamageModelReader.Number(bag, name, 0) : null;

    private static ArcLaserChase Chase(PropertyBag machine)
    {
        (double nearSpeed, double nearDistance) = Speed("MinChaseSpeed");
        (double farSpeed, double farDistance) = Speed(MaxChaseSpeed);
        return new ArcLaserChase(nearSpeed, nearDistance, farSpeed, farDistance, ArcDamageModelReader.Number(machine, "MaxCapabilityTraceLength", 0));

        (double Speed, double Distance) Speed(string member) => machine.Get<PropertyBag?>(member, null) is { } speed
            ? (ArcDamageModelReader.Number(speed, "Speed", ArcLaserDefaults.ChaseSpeed), ArcDamageModelReader.Number(speed, "Distance", ArcLaserDefaults.ChaseDistance))
            : (ArcLaserDefaults.ChaseSpeed, ArcLaserDefaults.ChaseDistance);
    }

    // The legs of the pattern a turret sweeps along: straight ones towards or away from the ARC, on the ground.
    private ArcLaserSwipeLeg[] Swipe(ExportRef machineClass, PropertyBag machine)
    {
        ExportRef pattern = Reference(machineClass.Package, machine.Get<ObjectReference>(SwipePattern));
        PropertyBag values = _blueprints.ScriptMembers(pattern);
        if (values.Get("bOwnerPartIsTarget", false) || values.Get("bAdjustSwipeToTargetMovement", false))
        {
            throw new UnsupportedCapabilityException($"{pattern.Path} does not sweep over the place its target was at");
        }

        return [.. values.Get<object[]>("Swipes", []).Cast<ObjectReference>().Select(reference => Leg(Reference(pattern.Package, reference)))];
    }

    private ArcLaserSwipeLeg Leg(ExportRef swipe)
    {
        PropertyBag values = _blueprints.ScriptMembers(swipe);
        if (Script(swipe) != LocationSwipe || values.Get("bOwnerIsTarget", false)
            || values.Get<object?>("PatternRotation", null) is not OwnerRotation)
        {
            throw new UnsupportedCapabilityException($"{swipe.Path} does not sweep towards the target");
        }

        Vector3D from = values.Get<Vector3D>("StartOffset");
        Vector3D to = values.Get<Vector3D>("EndOffset");
        return from.Y == 0 && to.Y == 0 && from.Z == 0 && to.Z == 0
            ? new ArcLaserSwipeLeg(from.X, to.X, ArcDamageModelReader.Number(values, "Duration", 0))
            : throw new UnsupportedCapabilityException($"{swipe.Path} sweeps sideways or in the air");
    }

    private double ShootPast(ExportRef machineClass, PropertyBag machine)
    {
        if (!machine.Contains(TargetingSetting) || machine.Get<ObjectReference>(TargetingSetting) is not { Value: not 0 } reference)
        {
            return 0;
        }

        ExportRef setting = Reference(machineClass.Package, reference);
        return Script(setting) == DispersionTargeting
            ? ArcDamageModelReader.Number(_blueprints.ScriptMembers(setting), "ShootPastTargetAmount", 0)
            : throw new UnsupportedCapabilityException($"{setting.Path} is a targeting setting that is not known");
    }

    private ArcLaserScorch? Scorch(CookedPackage package, PropertyBag parameters)
    {
        if (parameters.Get<PropertyBag?>(ScorchEffect, null) is not { } scorch || scorch.Get<ObjectReference?>(ScorchEffect, null) is not { Value: not 0 } effect
            || scorch.Get<ObjectReference?>("SphereDamageActorClass", null) is not { Value: not 0 } actor)
        {
            return null;
        }

        ExportRef actorClass = Reference(package, actor);
        PropertyBag sphere = _blueprints.ScriptMembers(ArcBlueprints.ClassDefault(actorClass));
        return new ArcLaserScorch(
            actorClass.Path,
            Reference(package, effect).Path,
            ArcDamageModelReader.Number(sphere, "Radius", ArcLaserDefaults.ScorchRadius),
            ArcDamageModelReader.Number(sphere, "Duration", ArcLaserDefaults.ScorchSeconds),
            ArcDamageModelReader.Number(parameters, "MaxScorchAllowedSlopeAngle", ArcLaserDefaults.MaxSlope));
    }

    // The script class of an object that is no Blueprint's.
    private string? Script(ExportRef target) => _sources.Packages.ScriptPath(target.Export.Class) is { } path ? _sources.Layouts.NameOf(path, "U") : null;

    private ExportRef Reference(CookedPackage package, ObjectReference reference) =>
        _sources.Packages.Reference(package, reference.Value) ?? throw new InvalidDataException($"{package.Name} refers to an object that is not there");
}
