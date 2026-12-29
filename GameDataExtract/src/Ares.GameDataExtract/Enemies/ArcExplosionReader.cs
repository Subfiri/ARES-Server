using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.GameDataExtract.Animations;
using Ares.GameDataExtract.Enemies.Abilities;
using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Enemies;

/// <summary>The explosions of ARC classes (see <see cref="ArcExplosionReader"/>).</summary>
/// <param name="Sets">The explosions of each class that has any, ordered by class path (ordinal).</param>
/// <param name="Skipped">The explosions the reader does not support, by class path (ordinal) and id.</param>
internal sealed record ArcExplosionData(ImmutableArray<ArcExplosionSet> Sets, ImmutableArray<SkippedArcCapability> Skipped);

/// <summary>
/// Reads the explosions of ARC classes: the capabilities whose ability derives from the explode, the shockwave or the
/// stomp ability script. The wind-up
/// comes from the capability's state machine (see <see cref="TurretStateMachineReader"/>) and the timer from the ability.
/// What the blast does is in the ARC's explode service, a component of its class: the damage effect (see
/// <see cref="DamageEffectReader"/>), the sphere it reaches and the parts it breaks. Values no object stores take
/// <see cref="ArcExplosionDefaults"/>. A shockwave and a stomp have all of that in their ability. An explosion with settings that change who it damages or how, and that this reader
/// does not read, is left out and listed with the reason.
/// </summary>
internal sealed class ArcExplosionReader
{
    private const string ExplodeAbility = "UExplodeAbility";
    private const string ShockwaveAbility = "UShockwaveAbility";
    private const string StompAbility = "UGaitStompAbility";
    private const string ExplodeService = "UPioneerConstructableExplodeService";
    private const string SphereTargetType = "UPioneerSphereTargetType";
    private const string Settings = "DefaultPartExplosionSettings";
    private const string FalloffCurve = "DamageFalloffCurve";
    private const string ActivationPattern = "ActivationPattern";

    /// <summary>The falloff of a blast that does not weaken.</summary>
    internal static IReadOnlyList<FloatCurveKey> EvenFalloff { get; } = [new(0, 1, CurveInterpolation.Linear, 0, 0), new(1, 1, CurveInterpolation.Linear, 0, 0)];

    private readonly ItemSources _sources;
    private readonly ArcBlueprints _blueprints;
    private readonly ArcBalancing _balancing;
    private readonly ArcCapabilityReader _capabilities;
    private readonly TurretStateMachineReader _stateMachines;
    private readonly DamageEffectReader _effects;

    /// <summary>A reader over <paramref name="sources"/>.</summary>
    public ArcExplosionReader(ItemSources sources)
    {
        _sources = sources;
        _blueprints = new ArcBlueprints(sources);
        _balancing = new ArcBalancing(sources);
        _capabilities = new ArcCapabilityReader(sources);
        _stateMachines = new TurretStateMachineReader(sources);
        _effects = new DamageEffectReader(sources);
    }

    /// <summary>The explosions of each of <paramref name="arcs"/>, with parts from the damage models <paramref name="models"/> (by class path).</summary>
    /// <exception cref="InvalidDataException">An ARC has no damage model or its data is malformed.</exception>
    public ArcExplosionData Read(IEnumerable<ArchetypeClass> arcs, IReadOnlyDictionary<string, ArcDamageModel> models)
    {
        List<ArcExplosionSet> sets = [];
        List<SkippedArcCapability> skipped = [];
        foreach (ArchetypeClass arc in arcs.OrderBy(arc => arc.Class, StringComparer.Ordinal))
        {
            ArcDamageModel model = models.GetValueOrDefault(arc.Class) ?? throw new InvalidDataException($"{arc.Class} has no damage model");
            List<ArcExplosion> explosions = [];
            foreach (ArcCapability capability in _capabilities.Read(model).Where(Explodes))
            {
                try
                {
                    explosions.Add(Explosion(capability, model));
                }
                catch (UnsupportedCapabilityException unsupported)
                {
                    skipped.Add(new SkippedArcCapability(capability.ArcClass, capability.Id, capability.Name, unsupported.Message));
                }
            }

            if (explosions.Count > 0)
            {
                sets.Add(new ArcExplosionSet(arc.Class, explosions));
            }
        }

        return new ArcExplosionData([.. sets], [.. skipped]);
    }

    private bool Explodes(ArcCapability capability) => capability.AbilityScript is { } script
        && (_sources.Derives(script, ExplodeAbility) || _sources.Derives(script, ShockwaveAbility) || _sources.Derives(script, StompAbility));

    /// <summary>The explosion of <paramref name="capability"/>, whose ability explodes, of the ARC of <paramref name="model"/>.</summary>
    /// <exception cref="UnsupportedCapabilityException">It has settings this reader does not read.</exception>
    /// <exception cref="InvalidDataException">Its data is malformed.</exception>
    internal ArcExplosion Explosion(ArcCapability capability, ArcDamageModel model)
    {
        ExportRef abilityClass = capability.Ability ?? throw new ArgumentException("The capability grants no ability", nameof(capability));
        ExportRef machineClass = capability.StateMachine ?? throw new UnsupportedCapabilityException("it has no Blueprint state machine");
        if (!capability.CountsOnlyItsParts)
        {
            throw new UnsupportedCapabilityException("whether it works depends on parts other than its own");
        }

        (PropertyBag machine, bool isTurret) = _stateMachines.ReadStart(machineClass);
        if (isTurret && machine.Get<PropertyBag?>(TurretStateMachineReader.ActivationPatternData, null) is { } pattern && !ActivatesOnce(pattern))
        {
            throw new UnsupportedCapabilityException($"{machineClass.Path} activates its ability more than once");
        }

        switch (capability.AbilityScript)
        {
            case { } script when _sources.Derives(script, ShockwaveAbility):
                return Shockwave(capability, model, abilityClass, machineClass, machine);
            case { } script when _sources.Derives(script, StompAbility):
                return Stomp(capability, model, abilityClass, machineClass, machine);
        }

        ExportRef service = Service(_blueprints.Export(capability.ArcClass));
        PropertyBag ability = _blueprints.ScriptMembers(ArcBlueprints.ClassDefault(abilityClass));
        if (_blueprints.ScriptHolder(service, Settings) is not ({ } holder, { } package))
        {
            throw new UnsupportedCapabilityException($"{service.Path} has no explosion settings");
        }

        PropertyBag settings = holder.Get<PropertyBag>(Settings);
        if (_blueprints.ScriptMembers(service).Get<object[]>("PartExplosionSettingOverrides", []).Length > 0
            || settings.Get<object[]>("AdditionalEffectApplications", []).Length > 0)
        {
            throw new UnsupportedCapabilityException($"{service.Path} has explosion settings per part or further effects");
        }

        ExportRef effect = Reference(settings, "ExplosionEffect", package);
        BlastArea area = Area(Reference(settings, "TargetType", package));
        GameplayTagQuery? destroyed = settings.Get("bIgnoreSelf", ArcExplosionDefaults.IgnoresSelf)
            || settings.Get<PropertyBag?>("ForceDestroyPartQuery", null) is not { } query ? null : GameplayTagQuery.Of(query);
        return new ArcExplosion(
            capability.Id,
            capability.Name,
            capability.PartIds,
            capability.RequiredIntactness,
            capability.RequireTargetToStart,
            machineClass.Path,
            ArcDamageModelReader.Number(machine, TurretStateMachineReader.WindUpTime, 0),
            ArcDamageModelReader.Number(machine, TurretStateMachineReader.WindDownTime, 0),
            abilityClass.Path,
            ArcDamageModelReader.Number(ability, "ExplosionTimer", ArcExplosionDefaults.TimerSeconds),
            effect.Path,
            _effects.Read(effect),
            area,
            [.. model.Parts.Where(part => destroyed?.Matches(part.Tags) ?? false).Select(part => part.PartId)],
            isTurret ? 0 : ArcDamageModelReader.Number(machine, TurretStateMachineReader.ReadyTime, 0))
        {
            Push = BlastPushReader.Explosion(settings, area.Radius),
        };
    }

    // A shockwave around the ARC, whose ability holds all of it; one that destroys the ARC at its end breaks the parts it names.
    private ArcExplosion Shockwave(ArcCapability capability, ArcDamageModel model, ExportRef abilityClass, ExportRef machineClass, PropertyBag machine)
    {
        ExportRef defaults = ArcBlueprints.ClassDefault(abilityClass);
        if (_blueprints.ScriptHolder(defaults, "Parameters") is not ({ } holder, { } package))
        {
            throw new UnsupportedCapabilityException($"{abilityClass.Path} has no parameters");
        }

        PropertyBag wave = holder.Get<PropertyBag>("Parameters");
        (string[] effects, ArcAttackDamage[] damage) = _effects.ReadAll(abilityClass.Path, wave, package, "HitEffects", () => _balancing.Damage(capability, model));
        GameplayTagQuery? destroyed = wave.Get("bSelfDestructOnEnd", false) && wave.Get<PropertyBag?>("SelfDestructPartQuery", null) is { } query ? GameplayTagQuery.Of(query) : null;
        ExportRef? curve = wave.Get("bHasDamageFalloff", false) ? Reference(wave, "DamageFalloff", package) : null;
        return new ArcExplosion(
            capability.Id,
            capability.Name,
            capability.PartIds,
            capability.RequiredIntactness,
            capability.RequireTargetToStart,
            machineClass.Path,
            ArcDamageModelReader.Number(machine, TurretStateMachineReader.WindUpTime, 0),
            ArcDamageModelReader.Number(machine, TurretStateMachineReader.WindDownTime, 0),
            abilityClass.Path,
            0,
            effects[0],
            damage,
            new BlastArea(abilityClass.Path, ArcDamageModelReader.Number(wave, "EndRadius", 0), curve is { } keys ? CurveKeyReader.ReadUnweighted(keys.Package, keys.Export) : EvenFalloff,
                Occluded: true),
            [.. model.Parts.Where(part => destroyed?.Matches(part.Tags) ?? false).Select(part => part.PartId)],
            ArcDamageModelReader.Number(machine, TurretStateMachineReader.ReadyTime, 0))
        {
            RaisedBy = ArcDamageModelReader.Number(wave, "OcclusionCheckZOffset", 0),
            Push = BlastPushReader.Shockwave(wave, ArcDamageModelReader.Number(wave, "EndRadius", 0)),
        };
    }

    // The stomp of a giant, whose ability holds all of it.
    private ArcExplosion Stomp(ArcCapability capability, ArcDamageModel model, ExportRef abilityClass, ExportRef machineClass, PropertyBag machine)
    {
        ExportRef defaults = ArcBlueprints.ClassDefault(abilityClass);
        if (_blueprints.ScriptHolder(defaults, "StompAttack") is not ({ } holder, { } package))
        {
            throw new UnsupportedCapabilityException($"{abilityClass.Path} has no attack");
        }

        PropertyBag attack = holder.Get<PropertyBag>("StompAttack");
        PropertyBag ability = _blueprints.ScriptMembers(defaults);
        ExportRef effect = Reference(attack, "DamageEffect", package);
        GameplayTagQuery legs = ability.Get<PropertyBag?>("LegsAllowedToStompQuery", null) is { } query
            ? GameplayTagQuery.Of(query)
            : throw new UnsupportedCapabilityException($"{abilityClass.Path} does not say which legs stomp");
        return new ArcExplosion(
            capability.Id,
            capability.Name,
            capability.PartIds,
            capability.RequiredIntactness,
            capability.RequireTargetToStart,
            machineClass.Path,
            ArcDamageModelReader.Number(machine, TurretStateMachineReader.WindUpTime, 0),
            ArcDamageModelReader.Number(machine, TurretStateMachineReader.WindDownTime, 0),
            abilityClass.Path,
            ArcDamageModelReader.Number(ability, "ActionTime", ArcStompDefaults.ActionSeconds),
            effect.Path,
            [_effects.Scale(effect, new ArcAttackDamage(ArcDamageType.Blunt, ArcDamageModelReader.Number(ability, "ShockwaveMaxDamage", ArcStompDefaults.Damage)))],
            Area(Reference(attack, "TargetType", package)),
            [],
            ArcDamageModelReader.Number(machine, TurretStateMachineReader.ReadyTime, 0))
        {
            Push = BlastPush.Even(ArcDamageModelReader.Number(ability, "PlayerKnockbackRange", ArcStompDefaults.PushRadius),
                BlastPushReader.Strength(ability, "MaximumPlayerKnockbackAmount", ArcStompDefaults.HardestPush),
                BlastPushReader.Strength(ability, "MinimumPlayerKnockbackAmount", ArcStompDefaults.WeakestPush)),
            Stomp = new ArcStomp(
                [.. model.Parts.Where(part => legs.Matches(part.Tags)).Select(part => part.PartId)],
                ArcDamageModelReader.Number(ability, "TargetFollowTime", ArcStompDefaults.FollowSeconds),
                ArcDamageModelReader.Number(ability, "RecoveryTime", ArcStompDefaults.RecoverySeconds),
                ability.Get("AttackOriginOffset", ArcStompDefaults.Origin).Z),
        };
    }

    /// <summary>The explode service of the class <paramref name="classExport"/> or of its nearest parent Blueprint class that has one.</summary>
    private ExportRef Service(ExportRef classExport)
    {
        ExportRef? type = classExport;
        while (type is { } current)
        {
            string prefix = current.Path + ":";
            ExportRef[] found =
            [
                .. current.Package.Exports.Select(export => new ExportRef(current.Package, export))
                    .Where(export => export.Path.StartsWith(prefix, StringComparison.Ordinal) && _sources.Packages.ScriptPath(export.Export.Class) is { } path
                        && _sources.Layouts.NameOf(path, "U") is { } script && _sources.Derives(script, ExplodeService)),
            ];
            if (found.Length > 0)
            {
                return found.Length == 1 ? found[0] : throw new InvalidDataException($"{current.Path} has {found.Length} explode services");
            }

            type = current.Export.Super.Kind == PackageObjectKind.PackageImport ? _sources.Packages.Resolve(current.Package, current.Export.Super) : null;
        }

        throw new UnsupportedCapabilityException($"{classExport.Path} has no explode service of its own");
    }

    /// <summary>The sphere the target type <paramref name="targetClass"/> reaches.</summary>
    /// <exception cref="UnsupportedCapabilityException">It is no sphere, or it spares targets in a way this reader does not read.</exception>
    internal BlastArea Area(ExportRef targetClass)
    {
        if (_sources.Layouts.NameOf(_blueprints.ScriptClass(targetClass), "U") is not { } script || !_sources.Derives(script, SphereTargetType))
        {
            throw new UnsupportedCapabilityException($"{targetClass.Path} is no sphere");
        }

        return Area(targetClass, ArcBlueprints.ClassDefault(targetClass));
    }

    /// <summary>The sphere the target type <paramref name="target"/> reaches, an object with values of its own rather than a class.</summary>
    /// <exception cref="UnsupportedCapabilityException">It spares targets in a way this reader does not read.</exception>
    internal BlastArea AreaOf(ExportRef target) => Area(target, target);

    private BlastArea Area(ExportRef named, ExportRef holder)
    {
        PropertyBag values = _blueprints.ScriptMembers(holder);
        if (values.Get("bCheckTeam", ArcExplosionDefaults.ChecksTeam) || values.Get("bAffectedByFacingDirection", false))
        {
            throw new UnsupportedCapabilityException($"{named.Path} spares targets by team or by the way they face");
        }

        return new BlastArea(named.Path, ArcDamageModelReader.Number(values, "Radius", ArcExplosionDefaults.Radius), Falloff(holder, FalloffCurve),
            values.Get("bAffectedByOcclusion", ArcExplosionDefaults.Occluded),
            values.Get("bUseSphericOcclusionSource", ArcExplosionDefaults.SphericOcclusionSource) ? Source(values) : null);
    }

    // The ball a blast starts from as a wide source.
    private static BlastSource Source(PropertyBag values)
    {
        const string Lines = "OcclusionEffectContribution";
        Vector3D margins = values.Get("SphereSourceRadiusTraceMarginFraction", ArcExplosionDefaults.SourceMargins);
        return new BlastSource(ArcDamageModelReader.Number(values, "SphereSourceRadius", ArcExplosionDefaults.SourceRadius), margins.X, margins.Y, margins.Z)
        {
            Lines = values.Contains(Lines) && values.Get<Vector3D>(Lines) is var lines ? new BlastLines(lines.X, lines.Y, lines.Z) : null,
        };
    }

    /// <summary>The falloff curve the member <paramref name="member"/> of a class's defaults names; no keys when it names none.</summary>
    internal IReadOnlyList<FloatCurveKey> Falloff(ExportRef defaults, string member)
    {
        if (_blueprints.ScriptHolder(defaults, member) is not ({ } own, { } package) || own.Get<ObjectReference>(member).Value == 0)
        {
            return [];
        }

        ExportRef curve = Reference(own, member, package);
        return CurveKeyReader.ReadUnweighted(curve.Package, curve.Export);
    }

    /// <summary>Whether an activation pattern activates the ability once, whatever count it holds for the other kinds.</summary>
    private static bool ActivatesOnce(PropertyBag pattern) => pattern.Get<object?>(ActivationPattern, null) switch
    {
        null => ArcWeaponDefaults.PatternKind == ArcActivationPatternKind.Single,
        byte kind => kind == (byte)ArcActivationPatternKind.Single,
        string name => name.EndsWith($"::{nameof(ArcActivationPatternKind.Single)}", StringComparison.Ordinal),
        { } other => throw new InvalidDataException($"{ActivationPattern} holds a {other.GetType().Name}"),
    };

    private ExportRef Reference(PropertyBag values, string member, CookedPackage package) =>
        values.Get<ObjectReference?>(member, null) is { Value: not 0 } reference
            ? _sources.Packages.Reference(package, reference.Value) ?? throw new InvalidDataException($"{package.Name}: {member} cannot be resolved")
            : throw new UnsupportedCapabilityException($"{package.Name} sets no {member}");
}
