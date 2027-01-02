using System.Collections.Immutable;
using Ares.GameDataExtract.Animations;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Enemies.Abilities;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.Replication;

namespace Ares.GameDataExtract.Items;

/// <summary>
/// Reads the throwables of the catalogue (<see cref="ThrowableDefinition"/>): every item class below
/// <c>UThrowableItem</c> with a Blueprint <c>GASThrowActorClass</c>, along with its launch parameters and any
/// resolvable blast, push, or server trigger delay on the thrown actor blueprint.
/// </summary>
/// <param name="sources">The game's assets.</param>
/// <param name="classes">The item classes.</param>
internal sealed class ThrowableReader(ItemSources sources, ItemClasses classes)
{
    private const string BaseItemScript = "UItemBase";
    private const string ItemScript = "UThrowableItem";
    private const string ThrowActorMember = "GASThrowActorClass";
    private const string LaunchCurveMember = "LaunchVelocityChargeCurve";
    private const string TargetType = "Server_TargetType";
    private const string OwnDamage = "Server_AttributeInitEffect";
    private const string Effect = "Server_ModifierEffect";
    private const string MoreEffects = "Server_ModifierEffects";
    private const string ActivationMember = "Server_ActivationTriggerName";
    private const string TriggersMember = "ServerTriggers";
    private const string NoTrigger = "None";
    private const string SpawnComponent = "SpawnWorldItemComponent";
    private const string SpawnedItem = "Server_WorldItemToSpawn";
    private const string ShrapnelScriptClass = "/Script/Angelscript.ShrapnelGrenadeWorldItem";

    // UItemBase / UThrowableItem class defaults when the blueprint omits a property.
    internal const double DefaultChargeTimerDuration = 5;
    internal const double DefaultThrowingDuration = 1;
    internal const double DefaultMaxLaunchVelocity = 800;
    internal const double DefaultLowestLaunchVelocityFactor = 0.05;
    internal const bool DefaultSpawnOnThrow = true;

    private readonly ArcBlueprints _blueprints = new(sources);
    private readonly ArcExplosionReader _explosions = new(sources);
    private readonly DamageEffectReader _effects = new(sources);
    private readonly ComponentReader _components = new(sources.Packages);

    /// <summary>Every throwable of the catalogue with a Blueprint throw actor class, ordered by technical name (ordinal).</summary>
    /// <param name="items">The catalogue.</param>
    /// <returns>The throwables.</returns>
    /// <exception cref="InvalidDataException">A throwable does not decode as expected.</exception>
    public ImmutableArray<ThrowableDefinition> Read(IEnumerable<ItemAsset> items) =>
    [
        .. items
            .Where(item => sources.Derives(item.Class.ScriptClass, ItemScript))
            .OrderBy(item => item.Row.TechnicalName, StringComparer.Ordinal)
            .Select(item => (Item: item, Actor: Class(item.Class.DefaultObject, ThrowActorMember)))
            .Where(entry => entry.Actor is not null)
            .Select(entry => Definition(entry.Item, entry.Actor!.Value)),
    ];

    private ThrowableDefinition Definition(ItemAsset item, ExportRef actor)
    {
        PropertyBag values = classes.Defaults(item.Class);
        bool remoteTrigger = sources.Flag(values, ItemScript, "bRemoteTrigger", false);
        (string? triggerType, double? fuseSeconds) = Trigger(actor);
        (double? maxHealth, bool? friendlyFire) = Health(actor);
        double? disarmHoldDuration = DisarmHoldDuration(actor);
        IReadOnlyList<FloatCurveKey> launchCurve = Curve(item.Class, LaunchCurveMember);
        ThrowableDefinition read = new(
            item.Row.TechnicalName,
            item.Class.Path,
            item.Row.AssetId,
            actor.Path,
            remoteTrigger,
            sources.Number(values, ItemScript, "ThrowingDuration", DefaultThrowingDuration),
            sources.Number(values, ItemScript, "MaxLaunchVelocity", DefaultMaxLaunchVelocity),
            sources.Number(values, ItemScript, "LowestLaunchVelocityFactor", DefaultLowestLaunchVelocityFactor),
            sources.Flag(values, ItemScript, "bSpawnOnThrow", DefaultSpawnOnThrow),
            triggerType,
            fuseSeconds,
            Blast(actor),
            Push(actor),
            sources.Number(values, BaseItemScript, "ChargeTimerDuration", DefaultChargeTimerDuration),
            launchCurve.Count > 0 ? launchCurve : null,
            maxHealth,
            friendlyFire,
            disarmHoldDuration)
        {
            Leaves = Missiles(actor) is null && Template(actor, SpawnComponent) is { } spawns ? Class(spawns, SpawnedItem)?.Path : null,
            Missiles = Missiles(actor),
            Noise = Noise(actor),
        };
        return _blueprints.ScriptClass(actor) == ShrapnelScriptClass ? Shrapnel(read, actor)
            : read.Missiles is { Sharing: null } ? SendsOne(read, actor)
            : read;
    }

    // One that sends a single missile does so a while after the throw, or after it found an ARC.
    private ThrowableDefinition SendsOne(ThrowableDefinition read, ExportRef actor)
    {
        const string Script = "UTargetingWorldItemComponent";
        WorldItemSteps steps = Steps(actor);
        string launch = _blueprints.ScriptMembers(Template(actor, SpawnComponent)!.Value).Get(ActivationMember, "OnSpawn");
        if (steps.FromThrow(launch) is { } seconds)
        {
            return read with { TriggerType = TriggerTypeName(0), FuseSeconds = seconds };
        }

        if (Template(actor, "TargetingWorldItemComponent") is not { } looks || _blueprints.Template(actor, SphereComponentMembers.ClassPath) is not { } sphere)
        {
            throw new InvalidDataException($"{actor.Path}: nothing sends its missile");
        }

        PropertyBag values = _blueprints.ScriptMembers(looks);
        if (values.Get<string?>("ServerOutput_TargetFoundManualTrigger", null) is not { } found || steps.Between(found, launch) is not { } until
            || steps.UntilGone(found) is not { } gone || steps.GivesUp() is not var (starts, ends)
            || sources.Flag(values, Script, "bServer_RemoveTargetOnEndOverlap", true))
        {
            throw new InvalidDataException($"{actor.Path} looks for its target in another way");
        }

        double radius = _components.Shape(sphere.Package, sphere.Export, CollisionComponentKind.Sphere).Radius;
        MissileSeeking seeking = new(radius, until, Math.Round(gone - until, 6), starts, Math.Round(ends - starts, 6));
        return read with { FuseSeconds = null, Missiles = read.Missiles! with { Seeking = seeking } };
    }

    private WorldItemSteps Steps(ExportRef actor) =>
        new(_blueprints.ScriptMembers(ArcBlueprints.ClassDefault(actor)).Get<object[]>(TriggersMember, []).Cast<PropertyBag>());

    // The Shrapnel Grenade has its fuse and its damage in the class itself, not in components.
    private ThrowableDefinition Shrapnel(ThrowableDefinition read, ExportRef actor)
    {
        const string Script = "AShrapnelGrenadeWorldItem";
        ExportRef defaults = ArcBlueprints.ClassDefault(actor);
        PropertyBag values = _blueprints.ScriptMembers(defaults);
        ExportRef area = Class(defaults, "TargetType") ?? throw new InvalidDataException($"{actor.Path} has no target type");
        ExportRef? force = _blueprints.Component(actor, "RadialForceComponent");
        return read with
        {
            TriggerType = TriggerTypeName(0),
            FuseSeconds = sources.Number(values, Script, "TotalTimeUntilDetonation", 3),
            Blast = new JumpMineBlast(_explosions.Area(area), true, [], new ArcAttackDamage(ArcDamageType.Explosive, sources.Number(values, Script, "DamageToActors", 40))),
            PlayerDamageFactor = sources.Number(values, Script, "PlayerDamageMultiplier", 1.5),
            Push = force is { } component ? PushOf(actor, component) : null,
        };
    }

    // The missiles of the two throwables that send some: one spawns them itself, the other through the component that shares them out.
    private ThrowableMissiles? Missiles(ExportRef actor)
    {
        const string ScatterScript = "UWolfpackScatterWorldItemComponent";
        ExportRef? scatter = Template(actor, "WolfpackScatterWorldItemComponent");
        ExportRef? spawns = Template(actor, SpawnComponent);
        if ((scatter is { } several ? Class(several, "ScatterActorClass") : spawns is { } one ? Class(one, SpawnedItem) : null) is not { } missile
            || Template(missile, "MissileMovementComponent") is not { } movement || Blast(missile) is not { } blast)
        {
            return null;
        }

        PropertyBag flight = _blueprints.ScriptMembers(movement);
        double targetDelay = Template(missile, "WolfpackHomingWorldItemComponent") is { } homing
            ? sources.Number(_blueprints.ScriptMembers(homing), "UWolfpackHomingWorldItemComponent", "TargetDelay", 0.5)
            : 0;
        PropertyBag? values = scatter is { } shared ? _blueprints.ScriptMembers(shared) : null;
        return new ThrowableMissiles(missile.Path, Whole("ScatterAmount", 15, 1), Whole("ScatterInitialVelocity", 500, 0),
            Flies("AccelerationMagnitude", 10000), targetDelay, blast)
        {
            Push = Push(missile),
            ImpactForce = ImpactForce(missile),
            Noise = Noise(missile),
            Sharing = values is not null
                ? new MissileSharing(sources.Number(values, ScatterScript, "SearchRadius", 5000), Whole("MissilesToBigEnemy", 4, 0), Whole("ThreatLevelBigTreashold", 40, 0))
                : null,
            Flight = new MissileFlight(Flies("MaxSpeedVal", 2000), Flies("CorrectionMagnitude", 5000), Flies("ReachedTargetDistance", 150), Flies("ModifiedGravity", 1)),
        };

        // A member of what moves a missile.
        double Flies(string member, double fallback) => sources.Number(flight, "UMissileMovementComponent", member, fallback);

        // A member of the component, or the last value for a throwable without one.
        int Whole(string member, int fallback, int without) => values?.Get(member, fallback) ?? without;
    }

    private IReadOnlyList<FloatCurveKey> Curve(ItemClass type, string member)
    {
        if (sources.Holder(type.DefaultObject, member) is not ({ } own, { } package) || own.Get<ObjectReference>(member).Value == 0)
        {
            return [];
        }

        ExportRef curve = sources.Packages.Reference(package, own.Get<ObjectReference>(member).Value)
            ?? throw new InvalidDataException($"{type.Path}: the {member} curve cannot be resolved");
        return CurveKeyReader.ReadUnweighted(curve.Package, curve.Export);
    }

    private (string? TriggerType, double? FuseSeconds) Trigger(ExportRef actor)
    {
        PropertyBag cdo = _blueprints.ScriptMembers(ArcBlueprints.ClassDefault(actor));
        PropertyBag[] steps = [.. cdo.Get<object[]>(TriggersMember, []).Cast<PropertyBag>()];
        string? bestType = null;
        double? bestDelay = null;
        foreach (PropertyBag step in steps)
        {
            double seconds = step.Get<object?>("WithDelay") is { } raw ? Convert.ToDouble(raw, null) : 0;
            string? type = TriggerTypeName(step.Get<object?>("TriggerType"));
            if (seconds > 0 && (bestDelay is null || seconds < bestDelay))
            {
                bestDelay = seconds;
                bestType = type;
            }
            else if (bestDelay is null && bestType is null && !string.IsNullOrEmpty(type))
            {
                bestType = type;
            }
        }

        if (bestType is null && bestDelay is null
            && cdo.Contains("TotalTimeUntilDetonation")
            && cdo.Get<object?>("TotalTimeUntilDetonation") is { } rawFuse
            && Convert.ToDouble(rawFuse, null) is > 0 and var shrapnelFuse)
        {
            return ("Start", shrapnelFuse);
        }

        return (bestType, bestDelay);
    }

    private static string? TriggerTypeName(object? raw) => raw switch
    {
        null => null,
        _ => Convert.ToInt32(raw, null) switch
        {
            0 => "Start",
            1 => "Impact",
            2 => "Manual",
            3 => "GameplayTag",
            4 => "End",
            5 => "NUM_TYPES",
            var other => other.ToString(System.Globalization.CultureInfo.InvariantCulture),
        },
    };

    private JumpMineBlast? Blast(ExportRef actor)
    {
        const string Script = "UDamageWorldItemComponent";
        if (Template(actor, "DamageWorldItemComponent") is not { } component)
        {
            return null;
        }

        PropertyBag values = _blueprints.ScriptMembers(component);
        if (values.Get<string?>(ActivationMember, null) == NoTrigger || Class(component, TargetType) is not { } area)
        {
            return null;
        }

        return new JumpMineBlast(
            _explosions.Area(area),
            sources.Flag(values, Script, "bServer_CanDamageInstigator", false),
            [.. Classes(component, Effect).Concat(Classes(component, MoreEffects)).Select(effect => effect.Path)],
            Class(component, OwnDamage) is { } given ? Damage(given) : null);
    }

    private ArcAttackDamage? Damage(ExportRef given)
    {
        try
        {
            return _effects.Given(given) is { Amount: > 0 } damage ? damage : null;
        }
        catch (UnsupportedCapabilityException)
        {
            return null;
        }
        catch (InvalidDataException ex) when (ex.Message.Contains("does not derive from a known gameplay effect class", StringComparison.Ordinal))
        {
            return null;
        }
    }

    // What ARCs hear as it goes off; nothing for one that waits for a step the item does not have.
    private string? Noise(ExportRef actor)
    {
        if (Template(actor, "NoiseWorldItemComponent") is not { } component)
        {
            return null;
        }

        PropertyBag values = _blueprints.ScriptMembers(component);
        WorldItemSteps steps = Steps(actor);
        bool never = !steps.IsEmpty && values.Get<string?>(ActivationMember, null) is { } waits && !steps.Has(waits);
        return !never && values.Get<PropertyBag?>("Sound", null)?.Get("TagName", NoTrigger) is { } tag && tag != NoTrigger ? tag : null;
    }

    private JumpMinePush? Push(ExportRef actor) => Template(actor, "RadialForceWorldItemComponent") is { } component ? PushOf(actor, component) : null;

    private JumpMinePush PushOf(ExportRef actor, ExportRef component)
    {
        const string Script = "URadialForceWorldItemComponent";
        PropertyBag values = _blueprints.ScriptMembers(component);
        return new JumpMinePush(Magnitude(actor, values, Script, "ForceMagnitude"), Magnitude(actor, values, Script, "RadiusMagnitude"), sources.Byte(values, Script, "FalloffType", 1) != 0);
    }

    // How hard the actor pushes what it hits itself.
    private ForceMagnitude? ImpactForce(ExportRef actor) => Template(actor, "ImpactForceWorldItemComponent") is { } component
        ? Magnitude(actor, _blueprints.ScriptMembers(component), "UImpactForceWorldItemComponent", "ImpactForceMagnitude")
        : null;

    private ForceMagnitude Magnitude(ExportRef actor, PropertyBag values, string script, string member)
    {
        ForceMagnitude magnitude = (ForceMagnitude)sources.Byte(values, script, member, (byte)ForceMagnitude.VerySmall);
        return Enum.IsDefined(magnitude) ? magnitude : throw new InvalidDataException($"{actor.Path}: {member} holds the unknown class {magnitude}");
    }

    private (double? MaxHealth, bool? FriendlyFire) Health(ExportRef actor)
    {
        const string Script = "UHealthWorldItemComponent";
        if (Template(actor, "HealthWorldItemComponent") is not { } component)
        {
            return (null, null);
        }

        PropertyBag values = _blueprints.ScriptMembers(component);
        if (!values.Contains("MaxHealth"))
        {
            return (null, null);
        }

        return (sources.Number(values, Script, "MaxHealth"), sources.Flag(values, Script, "bFriendlyFire", false));
    }

    private double? DisarmHoldDuration(ExportRef actor)
    {
        const string Script = "UStandardInteractionComponent";
        if (_blueprints.Template(actor, ClassPaths.StandardInteractionComponent) is not { } component)
        {
            return null;
        }

        PropertyBag values = _blueprints.ScriptMembers(component);
        return values.Contains("HoldDuration") ? sources.Number(values, Script, "HoldDuration") : null;
    }

    private ExportRef? Template(ExportRef actor, string script) => _blueprints.Template(actor, $"/Script/Angelscript.{script}");

    private ExportRef? Class(ExportRef target, string member) => Classes(target, member).Cast<ExportRef?>().FirstOrDefault();

    private IEnumerable<ExportRef> Classes(ExportRef target, string member) =>
        _blueprints.ScriptHolder(target, member) is not ({ } own, { } package) ? []
            : (own.Get<object?>(member) as object?[] ?? [own.Get<object?>(member)]).OfType<ObjectReference>()
                .Where(reference => reference.Value != 0 && !IsScript(package, reference.Value))
                .Select(reference => sources.Packages.Reference(package, reference.Value) ?? throw new InvalidDataException($"{target.Path}: {member} cannot be resolved"));

    private static bool IsScript(CookedPackage package, int reference) =>
        package.IsImportReference(reference) && package.Header.Imports[-reference - 1].Kind == PackageObjectKind.ScriptImport;
}
