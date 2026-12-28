namespace Ares.Structs.Game.Inventory;

/// <summary>
/// A deployable barricade kit a raider puts down (<c>DA_Item_DeployableBarricade</c>).
/// Constants come directly from the cooked assets under <c>/Game/Pioneer/Items/Deployables/DeployableBarricade/</c>.
/// Undecoded physical dimensions (<see cref="Thickness"/> and <see cref="Height"/>) remain <see langword="null"/>.
/// </summary>
/// <param name="TechnicalName">Name of the item data asset (<see cref="ItemDefinition.TechnicalName"/>).</param>
/// <param name="ItemClass">Class path of the item (<c>BP_Item_DeployableBarricade_C</c>).</param>
/// <param name="ActorClass">Class path of the placed barricade actor (<c>DeployableActorClass</c>).</param>
/// <param name="HoldDuration">Seconds the barricade takes to deploy (<c>DeploymentTime</c> when <c>bUseDeploymentTime</c> is true).</param>
/// <param name="Cooldown">Seconds between two barricades (<c>CooldownAfterDeploy</c>); 0 when absent in the asset.</param>
/// <param name="ConsumedOnUse">Whether a barricade put down is taken from the stack (<c>bConsumedOnUse</c>).</param>
/// <param name="WalkOnPrimaryUse">Whether the raider can only walk during the hold (<c>bWalkOnPrimaryUse</c>).</param>
/// <param name="BlockSprintDuringPrimaryUse">Whether the raider cannot sprint during the hold.</param>
/// <param name="Placement">Where it can be put down.</param>
/// <param name="Health">Damage that breaks it (<c>HealthWorldItemComponent.MaxHealth</c>).</param>
/// <param name="Width">Horizontal width along its local Y axis, in centimetres (<c>BlockingTraces</c> span -120..120).</param>
/// <param name="Thickness">Physical thickness along its local X axis, in centimetres; <see langword="null"/> until <c>BodySetup</c> is decoded.</param>
/// <param name="Height">Physical height along its local Z axis, in centimetres; <see langword="null"/> until <c>BodySetup</c> is decoded.</param>
/// <param name="FriendlyFire">Whether the squad of its owner can break it (<c>HealthWorldItemComponent.bFriendlyFire</c>).</param>
/// <param name="MinimumLedgeDistance">Minimum allowed distance from a ledge, in centimetres (<c>MinimumAllowedDistanceFromLedge</c>).</param>
/// <param name="FoldHoldDuration">Seconds to hold the interaction to fold/pick up a placed barricade (<c>FoldInteraction.HoldDuration</c>).</param>
/// <param name="DamagedHealthThreshold">Health fraction threshold where damaged mesh activates (<c>DamagedMeshWorldItemComponent.DamagedMeshThresholds[0].HealthPercentageThreshold</c>).</param>
public sealed record BarricadeDefinition(
    string TechnicalName,
    string ItemClass,
    string ActorClass,
    double HoldDuration,
    double Cooldown,
    bool ConsumedOnUse,
    bool WalkOnPrimaryUse,
    bool BlockSprintDuringPrimaryUse,
    DeployPlacementRules Placement,
    double Health,
    double Width,
    double? Thickness = null,
    double? Height = null,
    bool FriendlyFire = true,
    double MinimumLedgeDistance = 0,
    double FoldHoldDuration = 0,
    double DamagedHealthThreshold = 0.5);

/// <summary>Known identifiers and game-file-sourced defaults for the deployable barricade.</summary>
public static class BarricadeDefaults
{
    /// <summary>Technical name of the Barricade Kit item.</summary>
    public const string TechnicalName = "DA_Item_DeployableBarricade";

    /// <summary>Item class path of the Barricade Kit.</summary>
    public const string ItemClass = "/Game/Pioneer/Items/Deployables/DeployableBarricade/BP_Item_DeployableBarricade.BP_Item_DeployableBarricade_C";

    /// <summary>Actor class path of the placed barricade.</summary>
    public const string ActorClass = "/Game/Pioneer/Items/Deployables/DeployableBarricade/BP_WItem_DeployableBarricade.BP_WItem_DeployableBarricade_C";

    /// <summary>Placement reach, in centimetres (<c>Default__BP_Item_DeployableBarricade_C.DeployRange</c>).</summary>
    public const double DeployRange = 500;

    /// <summary>Deployment duration, in seconds (<c>Default__BP_Item_DeployableBarricade_C.DeploymentTime</c>, <c>bUseDeploymentTime: true</c>).</summary>
    public const double DeploymentTime = 1;

    /// <summary>Whether the raider can only walk while deploying (<c>Default__BP_Item_DeployableBarricade_C.bWalkOnPrimaryUse</c>).</summary>
    public const bool WalkOnPrimaryUse = true;

    /// <summary>Whether deploying consumes one item (<c>DA_Item_DeployableBarricade.bConsumedOnUse</c>).</summary>
    public const bool ConsumedOnUse = true;

    /// <summary>Downward ground trace distance, in centimetres (<c>Default__BP_DeployablePlacement_DeployableBarricade_C.GroundTraceDistance</c>).</summary>
    public const double GroundTraceDistance = 350;

    /// <summary>Minimum allowed distance from a ledge, in centimetres (<c>Default__BP_DeployablePlacement_DeployableBarricade_C.MinimumAllowedDistanceFromLedge</c>).</summary>
    public const double MinimumLedgeDistance = 100;

    /// <summary>Horizontal span, in centimetres (<c>Default__BP_DeployablePlacement_DeployableBarricade_C.BlockingTraces</c> Y range -120..120).</summary>
    public const double Width = 240;

    /// <summary>Health before breaking (<c>BP_WItem_DeployableBarricade.HealthWorldItemComponent_GEN_VARIABLE.MaxHealth</c>).</summary>
    public const double Health = 500;

    /// <summary>Whether the owner's squad can damage the barricade (<c>BP_WItem_DeployableBarricade.HealthWorldItemComponent_GEN_VARIABLE.bFriendlyFire</c>).</summary>
    public const bool FriendlyFire = true;

    /// <summary>Seconds to hold the fold interaction (<c>BP_WItem_DeployableBarricade.FoldInteraction.HoldDuration</c>).</summary>
    public const double FoldHoldDuration = 5;

    /// <summary>Health fraction where the damaged mesh swaps in (<c>BP_WItem_DeployableBarricade.DamagedMeshWorldItemComponent_GEN_VARIABLE.DamagedMeshThresholds[0].HealthPercentageThreshold</c>).</summary>
    public const double DamagedHealthThreshold = 0.5;

    /// <summary>Default definition matching the Barricade Kit game assets. Leaves undecoded <c>Thickness</c> and <c>Height</c> as <see langword="null"/>.</summary>
    public static BarricadeDefinition Create() => new(
        TechnicalName,
        ItemClass,
        ActorClass,
        DeploymentTime,
        Cooldown: 0,
        ConsumedOnUse,
        WalkOnPrimaryUse,
        BlockSprintDuringPrimaryUse: true,
        new DeployPlacementRules(DeployRange, GroundTrace: GroundTraceDistance),
        Health,
        Width,
        Thickness: null,
        Height: null,
        FriendlyFire,
        MinimumLedgeDistance,
        FoldHoldDuration,
        DamagedHealthThreshold);
}
