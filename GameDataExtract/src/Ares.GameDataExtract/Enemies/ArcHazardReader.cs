using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.GameDataExtract.Characters;
using Ares.GameDataExtract.Enemies.Abilities;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.Scripts;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Enemies;

/// <summary>The hazards of ARC classes that land (see <see cref="ArcHazardReader"/>).</summary>
/// <param name="Sets">The hazards of each class that has any, ordered by class path (ordinal).</param>
/// <param name="Skipped">The capabilities the reader does not support, by class path (ordinal) and id.</param>
internal sealed record ArcHazardData(ImmutableArray<ArcHazardSet> Sets, ImmutableArray<SkippedArcCapability> Skipped);

/// <summary>
/// Reads what an ARC that lands uses against the people around it: the capabilities whose abilities lay mines in a spiral,
/// throw a pod of seekers, push everybody away, take off or call for other ARCs, its hot hull, and how it lands, docks and is
/// breached. A class is read when it lays mines or docks; the other ARCs' calls and take-offs are not. What the projectile, the mine, the pod and the seeker do comes
/// from their own Blueprints. Values no object stores take <see cref="ArcHazardDefaults"/>.
/// </summary>
internal sealed class ArcHazardReader
{
    private const string MineAbility = "USpiralingMultiProjectileAbility";
    private const string PodAbility = "UHomingMissileProjectileAbility";
    private const string ThumpAbility = "UExtractAbility";
    private const string AlertAbility = "UNetworkAlertAbility";
    private const string TakeoffGroup = "Part.Capability.TakeOff";
    private const string EmergencyGroup = TakeoffGroup + ".Emergency";
    private const string LandGroup = "Part.Capability.Land";
    private const string DockGroup = "Part.Capability.Dock";
    private const string DockingService = "CourierDockingStateService";
    private const string BreachComponent = ArcDockingClass.BreachComponent;
    private const string SpawnedClass = "WorldItemClass";
    private const string TimeoutDelay = "DelayedNoReturn";
    private const string BurstStep = "OnScatter";

    private readonly ItemSources _sources;
    private readonly ArcBlueprints _blueprints;
    private readonly ArcBalancing _balancing;
    private readonly ArcCapabilityReader _capabilities;
    private readonly ArcExplosionReader _explosions;
    private readonly TurretStateMachineReader _stateMachines;
    private readonly TraceProjectileReader _weapons;
    private readonly ShellReader _shells;
    private readonly GameplayEffectReader _effects;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public ArcHazardReader(ItemSources sources)
    {
        _sources = sources;
        _blueprints = new ArcBlueprints(sources);
        _balancing = new ArcBalancing(sources);
        _capabilities = new ArcCapabilityReader(sources);
        _explosions = new ArcExplosionReader(sources);
        _stateMachines = new TurretStateMachineReader(sources);
        _weapons = new TraceProjectileReader(sources);
        _shells = new ShellReader(sources);
        _effects = new GameplayEffectReader(sources);
    }

    /// <summary>The hazards of each of <paramref name="arcs"/>, with parts from the damage models <paramref name="models"/> (by class path).</summary>
    /// <exception cref="InvalidDataException">An ARC has no damage model or its data is malformed.</exception>
    public ArcHazardData Read(IEnumerable<ArchetypeClass> arcs, IReadOnlyDictionary<string, ArcDamageModel> models)
    {
        List<ArcHazardSet> sets = [];
        List<SkippedArcCapability> skipped = [];
        foreach (ArchetypeClass arc in arcs.OrderBy(arc => arc.Class, StringComparer.Ordinal))
        {
            ArcDamageModel model = models.GetValueOrDefault(arc.Class) ?? throw new InvalidDataException($"{arc.Class} has no damage model");
            IReadOnlyList<ArcCapability> capabilities = _capabilities.Read(model);
            ExportRef? docking = _blueprints.Template(_blueprints.Export(arc.Class), Script(DockingService));
            if (docking is null && !capabilities.Any(capability => Is(capability, MineAbility)))
            {
                continue;
            }

            ArcHazardSet set = new(arc.Class) { Hull = Hull(model), Breach = docking is null ? null : Breach(arc.Class) };
            foreach (ArcCapability capability in capabilities)
            {
                try
                {
                    set = With(set, capability, model);
                }
                catch (UnsupportedCapabilityException unsupported)
                {
                    skipped.Add(new SkippedArcCapability(capability.ArcClass, capability.Id, capability.Name, unsupported.Message));
                }
            }

            sets.Add(set);
        }

        return new ArcHazardData([.. sets], [.. skipped]);
    }

    private ArcHazardSet With(ArcHazardSet set, ArcCapability capability, ArcDamageModel model) => capability switch
    {
        _ when Is(capability, MineAbility) => set with { Mines = Mines(capability, _balancing.Damage(capability, model)) },
        _ when Is(capability, PodAbility) => set with { Strike = Strike(capability, names => Muzzles(capability, model, names)) },
        _ when Is(capability, ThumpAbility) => set with { Thump = Thump(capability) },
        _ when Is(capability, AlertAbility) => set with { Alert = Alert(capability) },
        _ when capability.Groups.Any(group => group.StartsWith(TakeoffGroup, StringComparison.Ordinal)) => set with
        {
            Takeoffs = [.. set.Takeoffs, new ArcTakeoff(Timed(capability), Ability(capability).Path, capability.Groups.Contains(EmergencyGroup, StringComparer.Ordinal))],
        },
        _ when capability.Groups.Contains(LandGroup, StringComparer.Ordinal) => set with { Land = Timed(capability) },
        _ when capability.Groups.Contains(DockGroup, StringComparer.Ordinal) => set with { Dock = Timed(capability) },
        _ => set,
    };

    // The hold that breaches an ARC which docks: the effect it leaves on the ARC says for how long.
    private ArcBreach Breach(string arcClass)
    {
        ExportRef arc = _blueprints.Export(arcClass);
        ExportRef template = Template(arc, BreachComponent);
        PropertyBag hold = _blueprints.ScriptMembers(template);
        byte type = _sources.Byte(hold, "UStandardInteractionComponent", ExtractionMembers.InteractionType, (byte)StandardInteractionDefaults.InteractionType);
        return type == (byte)StandardInteractionType.Hold
            ? new ArcBreach(
                new BunkerInteraction(
                    StandardInteractionType.Hold,
                    Required(arc, hold, ExtractionMembers.HoldDuration),
                    Number(hold, ExtractionMembers.AlignmentTime, InteractionMovementParameters.DefaultAlignmentSeconds),
                    Named(template, ExtractionMembers.AnimationContainer).Package.Name),
                hold.Get(ScriptTypeSchemas.RelativeLocation, default(Vector3D)),
                _effects.Read(Named(template, "EnemyCompletedInteractionGameplayEffect")).Duration ?? throw new InvalidDataException($"{arcClass} stays breached forever"))
            : throw new InvalidDataException($"{template.Path} is no hold but of type {type}");
    }

    private bool Is(ArcCapability capability, string script) => capability.AbilityScript is { } own && _sources.Derives(own, script);

    private static ExportRef Ability(ArcCapability capability) => capability.Ability ?? throw new UnsupportedCapabilityException("it grants no ability");

    private ArcTimedCapability Timed(ArcCapability capability)
    {
        ExportRef machineClass = capability.StateMachine ?? throw new UnsupportedCapabilityException("it has no Blueprint state machine");
        if (!capability.CountsOnlyItsParts)
        {
            throw new UnsupportedCapabilityException("whether it works depends on parts other than its own");
        }

        TimedStateMachine machine = _stateMachines.ReadStartOrPlain(machineClass);
        return machine.IsTurret
            ? throw new UnsupportedCapabilityException($"{machineClass.Path} starts in a turret")
            : new ArcTimedCapability(
                capability.Id,
                capability.Name,
                capability.PartIds,
                capability.RequiredIntactness,
                machineClass.Path,
                Number(machine.Values, TurretStateMachineReader.WindUpTime, 0),
                Number(machine.Values, TurretStateMachineReader.ReadyTime, 0),
                Number(machine.Values, TurretStateMachineReader.WindDownTime, 0));
    }

    /// <summary>The mines <paramref name="capability"/> lays.</summary>
    /// <param name="capability">The capability.</param>
    /// <param name="damage">The damage its part deals.</param>
    /// <exception cref="UnsupportedCapabilityException">It has settings this reader does not read.</exception>
    /// <exception cref="InvalidDataException">Its data is malformed.</exception>
    private ArcMineLayer Mines(ArcCapability capability, ArcAttackDamage damage)
    {
        ExportRef abilityClass = Ability(capability);
        ExportRef defaults = ArcBlueprints.ClassDefault(abilityClass);
        PropertyBag ability = _blueprints.ScriptMembers(defaults);
        ExportRef projectile = Named(defaults, "ProjectileClass");
        ExportRef mine = Named(ArcBlueprints.ClassDefault(projectile), SpawnedClass);
        ExportRef effect = _blueprints.ScriptHolder(defaults, "ImpactEffects") is ({ } impacts, { } from)
            ? _shells.Provided(abilityClass, impacts, from)
            : throw new UnsupportedCapabilityException($"{abilityClass.Path} gives its mines no effect to apply");
        if (!ability.Get("bRandomizeMuzzleSpeed", false))
        {
            throw new UnsupportedCapabilityException($"{abilityClass.Path} throws its mines at one speed");
        }

        return new ArcMineLayer(
            Timed(capability),
            abilityClass.Path,
            projectile.Path,
            mine.Path,
            Required(abilityClass, ability, "ActivationDelay"),
            ability.Get<int?>("NumProjectilesTotal", null) ?? throw new UnsupportedCapabilityException($"{abilityClass.Path} does not say how many mines it lays"),
            Number(ability, "ShotDelay", ArcHazardDefaults.ShotSeconds),
            Required(abilityClass, ability, "TotalAngleDegrees"),
            Required(abilityClass, ability, "MinFirePitch"),
            Number(ability, "MaxFirePitch", ArcHazardDefaults.MaxPitch),
            Required(abilityClass, ability, "ScatterVarianceDegrees"),
            Required(abilityClass, ability, "MinMuzzleSpeed"),
            Required(abilityClass, ability, "MaxMuzzleSpeed"),
            Mine(mine, effect, damage));
    }

    private ArcMine Mine(ExportRef mine, ExportRef effect, ArcAttackDamage damage)
    {
        PropertyBag motion = Component(mine, "MotionDetectionWorldItemComponent");
        ShellBlast blast = _shells.Blast(mine);
        PropertyBag timeout = Component(mine, "DelayWorldItemComponent").Get<KeyValuePair<object, object>[]>("Delays", [])
            .Where(static delay => delay.Key is TimeoutDelay).Select(static delay => delay.Value).OfType<PropertyBag>().FirstOrDefault()
            ?? throw new UnsupportedCapabilityException($"{mine.Path} cannot be told to go off");
        PropertyBag push = Component(mine, "RadialForceWorldItemComponent");
        ExportRef dealt = blast.Effect ?? effect;
        return new ArcMine(
            Required(mine, Component(mine, "HealthWorldItemComponent"), "MaxHealth"),
            Required(mine, motion, "RadiusToCheck"),
            Required(mine, motion, "MinBuildUpSpeed"),
            Number(motion, "MaxBuildUpSpeed", ArcHazardDefaults.MaxBuildUpSpeed),
            Required(mine, motion, "MinBuildUpRate"),
            Number(motion, "MaxBuildUpRate", ArcHazardDefaults.MaxBuildUpRate),
            Number(motion, "BuildUpExponent", ArcHazardDefaults.BuildUpExponent),
            Required(mine, motion, "MinProximityMultiplier"),
            Number(motion, "MaxProximityMultiplier", ArcHazardDefaults.NearFactor),
            Number(motion, "DecayRate", ArcHazardDefaults.DecayRate),
            Required(mine, motion, "DetectionStateLowThreshold"),
            Number(motion, "DetectionStateHighThreshold", ArcHazardDefaults.HighThreshold),
            Required(mine, motion, "PointOfNoReturnDuration"),
            Required(mine, timeout, "MinimumDelay"),
            Required(mine, timeout, "MaximumDelay"),
            blast.Area,
            dealt.Path,
            _shells.Damage(mine, dealt, damage, blast.Carried),
            new JumpMinePush(
                BlastPushReader.Strength(push, "ForceMagnitude", ForceMagnitude.VerySmall),
                BlastPushReader.Strength(push, "RadiusMagnitude", ForceMagnitude.VerySmall),
                _sources.Byte(push, "URadialForceWorldItemComponent", "FalloffType", 1) != 0));
    }

    /// <summary>The pod <paramref name="capability"/> throws and the seekers it bursts into.</summary>
    /// <param name="capability">The capability.</param>
    /// <param name="muzzles">The places it throws from, by the names of their sockets.</param>
    /// <exception cref="UnsupportedCapabilityException">It has settings this reader does not read.</exception>
    /// <exception cref="InvalidDataException">Its data is malformed.</exception>
    private ArcTrailStrike Strike(ArcCapability capability, Func<IReadOnlyList<string>, IReadOnlyList<ArcMuzzle>> muzzles)
    {
        ExportRef abilityClass = Ability(capability);
        ExportRef defaults = ArcBlueprints.ClassDefault(abilityClass);
        PropertyBag ability = _blueprints.ScriptMembers(defaults);
        ExportRef pod = Named(defaults, SpawnedClass);
        ExportRef scattering = Template(pod, "AIScatterWorldItemComponent");
        PropertyBag scatter = _blueprints.ScriptMembers(scattering);
        ExportRef seeker = Named(scattering, "ScatterActorClass");
        PropertyBag aside = scatter.Get<PropertyBag?>("AdditionalScattersRandom2DDistanceFromTarget", null)
            ?? throw new UnsupportedCapabilityException($"{pod.Path} sends all its seekers at its target");
        WorldItemSteps steps = new(_blueprints.ScriptMembers(ArcBlueprints.ClassDefault(pod)).Get<object[]>("ServerTriggers", []).Cast<PropertyBag>());
        return new ArcTrailStrike(
            Timed(capability),
            abilityClass.Path,
            pod.Path,
            seeker.Path,
            Required(abilityClass, ability, "AngularTiltTowardsTarget"),
            Required(abilityClass, ability, "MuzzleSpeed"),
            Number(ability, "SpawnLocationOutOffset", ArcWeaponDefaults.SpawnLocationOutOffset),
            muzzles([.. ability.Get<object[]>("MuzzleSocketOverrides", []).Cast<string>()]),
            steps.FromThrow(BurstStep) ?? throw new UnsupportedCapabilityException($"{pod.Path} does not burst by itself"),
            scatter.Get<int?>("ScatterAmount", null) ?? throw new UnsupportedCapabilityException($"{pod.Path} does not say how many seekers it holds"),
            Required(pod, scatter, "ScatterInitialVelocity"),
            Required(pod, scatter, "MinDistanceToTarget"),
            Number(scatter, "MaxDistanceToTarget", ArcHazardDefaults.MaxTargetDistance),
            Required(pod, scatter, "MaxScatterDirectionDegreesFromTargetDir"),
            Required(pod, scatter, "TimeSinceAnySenseRequired"),
            Required(pod, aside, "Min"),
            Required(pod, aside, "Max"),
            Seeker(seeker));
    }

    private ArcTrailSeeker Seeker(ExportRef seeker)
    {
        ExportRef defaults = ArcBlueprints.ClassDefault(seeker);
        PropertyBag trail = _blueprints.ScriptMembers(defaults);
        PropertyBag flight = Component(seeker, "SeekingPhysicsMovementWorldItemComponent");
        PropertyBag damage = trail.Get<PropertyBag?>("DamageTweakables", null) ?? throw new UnsupportedCapabilityException($"{seeker.Path} deals no damage");
        ArcDamageType type = (ArcDamageType)_sources.Byte(trail, "ATrailblazerWorldItem", "DamageType", 0);
        ExportRef[] effects = _blueprints.ScriptHolder(defaults, "AdditionalGameplayEffectsOnDamage") is ({ } holder, { } package)
            ? [.. holder.Get<object[]>("AdditionalGameplayEffectsOnDamage").Cast<ObjectReference>().Select(reference => _shells.Resolve(package, reference, "AdditionalGameplayEffectsOnDamage"))]
            : [];
        return new ArcTrailSeeker(
            Required(seeker, flight, "TargetTrackingSpeed"),
            Required(seeker, flight, "MaxSpeed"),
            Required(seeker, flight, "TargetVelocityPredictionTime"),
            Required(seeker, flight, "AvoidanceStrength"),
            Required(seeker, trail, "MaxTravelDistanceBetweenPoints"),
            Required(seeker, trail, "TimeBetweenPoints"),
            Required(seeker, trail, "MinimumDistanceBetweenPoints"),
            trail.Get("MaximumTrailPoints", ArcHazardDefaults.MaxTrailPoints),
            Number(trail, "TimeUntilIgnition", ArcHazardDefaults.IgnitionSeconds),
            Required(seeker, trail, "IgnitionTrailSpeed"),
            trail.Get("bIgniteBackwards", false),
            Required(seeker, trail, "ExplosionRadius"),
            Required(seeker, damage, "ActorDamagePerHit"),
            Required(seeker, damage, "ArcDamagePerHit"),
            Enum.IsDefined(type) ? type : throw new InvalidDataException($"{seeker.Path} deals damage of the unknown type {type}"),
            Number(damage, "AdditionalEndOfTrailSphereDamageMultipler", ArcHazardDefaults.EndFactor),
            trail.Get("bAdditionalExplosionAtEndOfTrail", false)
                ? new BlastArea(seeker.Path, Number(trail, "EndOfTrailExplosionRadius", ArcHazardDefaults.EndRadius), _explosions.Falloff(defaults, "EndOfTrailDamageFalloffCurve"), Occluded: true)
                : null,
            [.. effects.Select(effect => effect.Path)],
            effects.Where(_effects.Knows).Select(_effects.Read).Where(static effect => effect.GrantedTags.Any(IsStun)).Select(static effect => effect.Duration ?? 0).DefaultIfEmpty(0).Max());
    }

    private static bool IsStun(string tag) => tag.Contains("Electrified", StringComparison.Ordinal);

    private ArcThump Thump(ArcCapability capability)
    {
        ExportRef abilityClass = Ability(capability);
        PropertyBag ability = _blueprints.ScriptMembers(ArcBlueprints.ClassDefault(abilityClass));
        return new ArcThump(
            Timed(capability),
            abilityClass.Path,
            BlastPush.Even(
                Required(abilityClass, ability, "PlayerKnockbackRange"),
                BlastPushReader.Strength(ability, "MaximumPlayerKnockbackAmount", ForceMagnitude.Medium),
                BlastPushReader.Strength(ability, "MinimumPlayerKnockbackAmount", ForceMagnitude.Small)));
    }

    private ArcAlertCall Alert(ArcCapability capability)
    {
        ExportRef abilityClass = Ability(capability);
        return new ArcAlertCall(Timed(capability), abilityClass.Path,
            Number(_blueprints.ScriptMembers(ArcBlueprints.ClassDefault(abilityClass)), "NetworkAlertRange", ArcHazardDefaults.AlertRange));
    }

    // The hull of an ARC with a service for it. Who stands on it is found by another service, which names the parts that count.
    private ArcHotHull? Hull(ArcDamageModel model)
    {
        ExportRef arc = _blueprints.Export(model.ArcClass);
        if (_blueprints.Template(arc, Script("HeatedHullService")) is not { } service || _blueprints.Template(arc, Script("ProximityDetectionService")) is not { } finder)
        {
            return null;
        }

        PropertyBag hull = _blueprints.ScriptMembers(service);
        PropertyBag reach = _blueprints.ScriptMembers(finder);
        GameplayTagQuery[] standing = [.. reach.Get<object[]>("LimitToStandingOnParts", []).Cast<PropertyBag>().Select(limit => GameplayTagQuery.Of(limit.Get<PropertyBag>("Query")))];
        return new ArcHotHull(
            Required(arc, hull, "BuildUpTime"),
            Required(arc, hull, "ActiveTime"),
            Required(arc, hull, "CooldownTime"),
            Number(hull, "TickFrequency", ArcHazardDefaults.HullTickSeconds),
            Named(service, "BurningGameplayEffect").Path,
            [.. model.Parts.Where(part => Array.Exists(standing, query => query.Matches(part.Tags))).Select(part => part.PartId)],
            Required(arc, reach, "DistanceToCheck"),
            reach.Get("DQMCenterOffset", default(Vector3D)).Z);
    }

    private ArcMuzzle[] Muzzles(ArcCapability capability, ArcDamageModel model, IReadOnlyList<string> sockets)
    {
        if (capability.PartIds is not [var part] || sockets.Count == 0)
        {
            throw new UnsupportedCapabilityException($"it has {capability.PartIds.Count} parts and {sockets.Count} muzzles, expected one part with muzzles");
        }

        (ExportRef Mesh, IReadOnlyList<SkeletalSocket> Sockets) style = _weapons.Style(_blueprints.Export(capability.ArcClass));
        return [.. sockets.Select(socket => TraceProjectileReader.Muzzle(model, part, socket, style))];
    }

    private ExportRef Named(ExportRef target, string member) => _blueprints.ScriptHolder(target, member) is ({ } holder, { } package)
        ? _shells.Resolve(package, holder.Get<ObjectReference>(member), member)
        : throw new UnsupportedCapabilityException($"{target.Path} names no {member}");

    private PropertyBag Component(ExportRef item, string script) => _blueprints.ScriptMembers(Template(item, script));

    private ExportRef Template(ExportRef item, string script) =>
        _blueprints.Template(item, Script(script)) ?? throw new UnsupportedCapabilityException($"{item.Path} has no {script}");

    private static string Script(string name) => $"/Script/Angelscript.{name}";

    private static double Number(PropertyBag values, string member, double otherwise) => ArcDamageModelReader.Number(values, member, otherwise);

    private static double Required(ExportRef owner, PropertyBag values, string member) => values.Get<object?>(member, null) switch
    {
        null => throw new UnsupportedCapabilityException($"{owner.Path} sets no {member}"),
        int whole => whole,
        _ => Number(values, member, 0),
    };
}
