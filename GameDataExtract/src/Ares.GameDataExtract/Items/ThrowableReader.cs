using System.Collections.Immutable;
using Ares.GameDataExtract.Animations;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Enemies.Abilities;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;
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

    // UItemBase / UThrowableItem class defaults when the blueprint omits a property.
    internal const double DefaultChargeTimerDuration = 5;
    internal const double DefaultThrowingDuration = 1;
    internal const double DefaultMaxLaunchVelocity = 800;
    internal const double DefaultLowestLaunchVelocityFactor = 0.05;
    internal const bool DefaultSpawnOnThrow = true;

    private readonly ArcBlueprints _blueprints = new(sources);
    private readonly ArcExplosionReader _explosions = new(sources);
    private readonly DamageEffectReader _effects = new(sources);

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
        return new ThrowableDefinition(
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
            disarmHoldDuration);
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
        if (Template(actor, "DamageWorldItemComponent") is { } component)
        {
            PropertyBag values = _blueprints.ScriptMembers(component);
            if (values.Get<string>(ActivationMember) == NoTrigger || Class(component, TargetType) is not { } area)
            {
                return null;
            }

            return new JumpMineBlast(
                _explosions.Area(area),
                sources.Flag(values, Script, "bServer_CanDamageInstigator", false),
                [.. Classes(component, Effect).Concat(Classes(component, MoreEffects)).Select(effect => effect.Path)],
                Class(component, OwnDamage) is { } given ? Damage(given) : null);
        }

        // AShrapnelGrenadeWorldItem stores its detonation target area and fuse directly on the actor CDO
        // (DamageToActors may remain at the C++ default when not overridden by the blueprint).
        ExportRef cdoRef = ArcBlueprints.ClassDefault(actor);
        PropertyBag cdo = _blueprints.ScriptMembers(cdoRef);
        if (Class(cdoRef, "TargetType") is { } shrapnelArea
            && (cdo.Contains("DamageToActors") || cdo.Contains("TotalTimeUntilDetonation")))
        {
            double shrapnelDamage = cdo.Contains("DamageToActors") && cdo.Get<object?>("DamageToActors") is { } rawDamage
                ? Convert.ToDouble(rawDamage, null)
                : 60;
            if (shrapnelDamage > 0)
            {
                return new JumpMineBlast(
                    _explosions.Area(shrapnelArea),
                    true,
                    [],
                    new ArcAttackDamage(ArcDamageType.Explosive, shrapnelDamage));
            }
        }

        return null;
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

    private JumpMinePush? Push(ExportRef actor)
    {
        const string Script = "URadialForceWorldItemComponent";
        if (Template(actor, "RadialForceWorldItemComponent") is not { } component)
        {
            return null;
        }

        PropertyBag values = _blueprints.ScriptMembers(component);
        return new JumpMinePush(Magnitude("ForceMagnitude"), Magnitude("RadiusMagnitude"), sources.Byte(values, Script, "FalloffType", 1) != 0);

        ForceMagnitude Magnitude(string member)
        {
            ForceMagnitude magnitude = (ForceMagnitude)sources.Byte(values, Script, member, (byte)ForceMagnitude.VerySmall);
            return Enum.IsDefined(magnitude) ? magnitude : throw new InvalidDataException($"{actor.Path}: {member} holds the unknown class {magnitude}");
        }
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
