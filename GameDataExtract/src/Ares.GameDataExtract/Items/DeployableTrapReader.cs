using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Globalization;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.GameDataExtract.World;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.Items;

/// <summary>
/// Reads the 10 remaining deployable traps of the catalogue (<see cref="DeployableTrapDefinition"/>), reusing
/// <see cref="DeployableItemReader"/> for placement/use properties and the <see cref="JumpMineReader"/> component
/// reading pattern for triggers, health, blast, push, and spawned world items.
/// Only real Unreal properties stored on the assets/archetypes are emitted; absent components or properties stay null.
/// </summary>
/// <param name="sources">The game's assets.</param>
/// <param name="classes">The item classes.</param>
/// <param name="rules">The game's assets, for the health of a trap that keeps it as a device does.</param>
internal sealed class DeployableTrapReader(ItemSources sources, ItemClasses classes, MapRuleSources rules)
{
    private const string TargetType = "Server_TargetType";
    private const string OwnDamage = "Server_AttributeInitEffect";
    private const string Effect = "Server_ModifierEffect";
    private const string MoreEffects = "Server_ModifierEffects";
    private const string SpawnedItem = "Server_WorldItemToSpawn";
    private const string ActivationMember = "Server_ActivationTriggerName";
    private const string TriggersMember = "ServerTriggers";
    private const string NoTrigger = "None";
    private const string Interaction = "StandardInteractionComponent";
    private const string FlagPlacementClass = "/Script/Angelscript.FlagDeployablePlacementStrategy";

    /// <summary>The 10 remaining deployable traps extracted by this reader.</summary>
    internal static FrozenSet<string> TargetTechnicalNames { get; } = FrozenSet.ToFrozenSet(
    [
        "DA_Item_LaserTrap_DoTGrenade",
        "DA_Item_LaserTrap_SmokeGrenade",
        "DA_Item_LaserTrap_StaminaDoT",
        "DA_Item_LaserTrap_ThrowableDecoy",
        "DA_Item_TimedMine_Explosive",
        "DA_Item_Deployable_RemoteFlareTrap",
        "DA_Item_EmitterTrap_TeslaCoil",
        "DA_Item_RemoteTrap_FireworkBox",
        "DA_Item_WhiteFlag",
        "DA_Item_Deployable_SoundTrap",
    ],
    StringComparer.Ordinal);

    private readonly DeployableItemReader _deployables = new(sources, classes);
    private readonly ArcBlueprints _blueprints = new(sources);
    private readonly ArcExplosionReader _explosions = new(sources);
    private readonly DamageEffectReader _effects = new(sources);
    private readonly ComponentReader _components = new(sources.Packages);

    /// <summary>Every targeted deployable trap present in the catalogue, ordered by technical name (ordinal).</summary>
    /// <param name="items">The catalogue.</param>
    /// <returns>The deployable traps.</returns>
    /// <exception cref="InvalidDataException">A trap does not decode as expected.</exception>
    public ImmutableArray<DeployableTrapDefinition> Read(IEnumerable<ItemAsset> items) =>
    [
        .. _deployables.Items(items)
            .Where(entry => TargetTechnicalNames.Contains(entry.Item.Row.TechnicalName))
            .Select(entry => Definition(entry.Item, entry.Actor)),
    ];

    private DeployableTrapDefinition Definition(ItemAsset item, ExportRef actor)
    {
        DeployableUse use = _deployables.Use(item);
        DeployPlacementRules placement = _deployables.Placement(_deployables.Values(_deployables.Strategy(item)), new DeployPlacementRules(use.Range, AlignToSurface: PlacesFlags(item)));
        ExportRef? sphere = _blueprints.Template(actor, SphereComponentMembers.ClassPath);
        double? watchRadius = sphere is { } sphereRef ? _components.Shape(sphereRef.Package, sphereRef.Export, CollisionComponentKind.Sphere).Radius : null;

        PropertyBag? health = Component(actor, "HealthWorldItemComponent");
        const string HealthScript = "UHealthWorldItemComponent";
        double? maxHealth = health is not null ? sources.Number(health, HealthScript, "MaxHealth") : DeviceHealth(actor);
        bool? friendlyFire = health is not null ? sources.Flag(health, HealthScript, "bFriendlyFire", false) : null;

        ExportRef cdo = ArcBlueprints.ClassDefault(actor);
        PropertyBag cdoValues = _blueprints.ScriptMembers(cdo);

        return new DeployableTrapDefinition(
            item.Row.TechnicalName,
            item.Class.Path,
            item.Row.AssetId,
            actor.Path,
            use.HoldDuration,
            use.Cooldown,
            use.ConsumedOnUse,
            use.WalkOnPrimaryUse,
            use.BlockSprintDuringPrimaryUse,
            placement,
            Triggers(actor),
            watchRadius,
            maxHealth,
            friendlyFire,
            Blast(actor),
            Push(actor),
            Leaves(actor),
            OptionalDouble(cdoValues, "ArmingTime"),
            OptionalDouble(cdoValues, "EffectApplicationInterval"),
            OptionalBool(cdoValues, "bShouldTargetOwner"),
            OptionalDouble(cdoValues, "SelfDamagePerZap"),
            Class(cdo, "ZapEffect")?.Path,
            Class(cdo, "SelfDamageTargetType")?.Path)
        {
            RemoteTrigger = use.RemoteTrigger,
            UsableWhenPutDown = use.UsableWhenPutDown,
            Disarm = Disarm(actor),
        };
    }

    private static double? OptionalDouble(PropertyBag values, string member) =>
        values.Contains(member) && values.Get<object?>(member) is { } raw ? Convert.ToDouble(raw, CultureInfo.InvariantCulture) : null;

    private static bool? OptionalBool(PropertyBag values, string member) =>
        values.Contains(member) ? values.Get<bool>(member) : null;

    // How it is taken back; null for one that nobody can.
    private TrapDisarm? Disarm(ExportRef actor)
    {
        if ((Template(actor, Interaction) ?? _blueprints.Component(actor, Interaction)) is not { } interaction)
        {
            return null;
        }

        Vector3D prompt = _components.Scenes.WorldTransform(interaction.Package, interaction.Export).Translation;
        return new TrapDisarm(BunkerInteractionReader.Read(rules, interaction), DecimalRounding.Round(prompt, 2));
    }

    // The script class of the placement of flags stands them up from any surface.
    private bool PlacesFlags(ItemAsset item) => rules.NativeClassOf(_deployables.Strategy(item).Package, _deployables.Strategy(item).Export.Super, item.Class.Path) == FlagPlacementClass;

    // The health of a trap whose actor takes damage as a device does; null for any other.
    private double? DeviceHealth(ExportRef actor) => _blueprints.Component(actor, IceBlockerClasses.HealthComponent) is { } component
        ? rules.Members(component, IceBlockerClasses.MaxHealth).Get(IceBlockerClasses.MaxHealth, IceBlockerClasses.DefaultMaxHealth)
        : null;

    private ImmutableArray<DeployableTrapTriggerStep> Triggers(ExportRef actor)
    {
        PropertyBag[] steps = [.. _blueprints.ScriptMembers(ArcBlueprints.ClassDefault(actor)).Get<object[]>(TriggersMember, []).Cast<PropertyBag>()];
        return
        [
            .. steps.Select(step => new DeployableTrapTriggerStep(
                step.Contains("OptionalName") ? step.Get<string>("OptionalName") : null,
                TriggerTypeName(step.Get<object?>("TriggerType")),
                step.Get<object?>("WithDelay") is { } raw ? Convert.ToDouble(raw, CultureInfo.InvariantCulture) : null)),
        ];
    }

    private static string? TriggerTypeName(object? raw) => raw switch
    {
        null => null,
        _ => Convert.ToInt32(raw, CultureInfo.InvariantCulture) switch
        {
            0 => "Start",
            1 => "Impact",
            2 => "Manual",
            3 => "GameplayTag",
            4 => "End",
            5 => "NUM_TYPES",
            var other => other.ToString(CultureInfo.InvariantCulture),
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
        string activation = values.Contains(ActivationMember) ? values.Get<string>(ActivationMember) : "OnDamage";
        if (string.IsNullOrEmpty(activation))
        {
            activation = "OnDamage";
        }

        if (activation == NoTrigger || Class(component, TargetType) is not { } area)
        {
            return null;
        }

        return new JumpMineBlast(
            _explosions.Area(area),
            sources.Flag(values, Script, "bServer_CanDamageInstigator", false),
            [.. Classes(component, Effect).Concat(Classes(component, MoreEffects)).Select(effect => effect.Path)],
            Class(component, OwnDamage) is { } given ? Damage(given) : null);
    }

    private ArcAttackDamage? Damage(ExportRef given) =>
        _effects.Given(given) is { Amount: > 0 } damage ? damage : null;

    private JumpMinePush? Push(ExportRef actor)
    {
        const string Script = "URadialForceWorldItemComponent";
        return Component(actor, "RadialForceWorldItemComponent") is { } values
            ? new JumpMinePush(Magnitude("ForceMagnitude"), Magnitude("RadiusMagnitude"), sources.Byte(values, Script, "FalloffType", 1) != 0)
            : null;

        ForceMagnitude Magnitude(string member)
        {
            ForceMagnitude magnitude = (ForceMagnitude)sources.Byte(values, Script, member, (byte)ForceMagnitude.VerySmall);
            return Enum.IsDefined(magnitude) ? magnitude : throw new InvalidDataException($"{actor.Path}: {member} holds the unknown class {magnitude}");
        }
    }

    private string? Leaves(ExportRef actor) =>
        Template(actor, "SpawnWorldItemComponent") is { } component ? Class(component, SpawnedItem)?.Path : null;

    private PropertyBag? Component(ExportRef actor, string script) => Template(actor, script) is { } component ? _blueprints.ScriptMembers(component) : null;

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
