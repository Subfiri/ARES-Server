using System.Text.Json.Serialization;
using Ares.Structs.Core.Assets;

namespace Ares.Structs.Game.Inventory;

/// <summary>
/// A throwable item (an item class below <c>UThrowableItem</c>) and the launch, trigger, and actor blueprint properties
/// extracted from game data.
/// </summary>
/// <param name="TechnicalName">Name of the item data asset (<see cref="ItemDefinition.TechnicalName"/>).</param>
/// <param name="ItemClass">Class path of the item, as <see cref="ItemDefinition.ItemClass"/> names it.</param>
/// <param name="AssetId">The item's menu asset id (<see cref="ItemDefinition.AssetId"/>).</param>
/// <param name="ThrowActorClass">Class path of the actor thrown (<c>GASThrowActorClass</c>).</param>
/// <param name="RemoteTrigger">Whether the player detonates it manually (<c>bRemoteTrigger</c>).</param>
/// <param name="ThrowingDuration">Duration of the throw animation in seconds (<c>ThrowingDuration</c>).</param>
/// <param name="MaxLaunchVelocity">Maximum launch speed in centimetres per second (<c>MaxLaunchVelocity</c>).</param>
/// <param name="LowestLaunchVelocityFactor">Lowest share of <paramref name="MaxLaunchVelocity"/> on an uncharged throw (<c>LowestLaunchVelocityFactor</c>).</param>
/// <param name="SpawnOnThrow">Whether the actor spawns on throw (<c>bSpawnOnThrow</c>).</param>
/// <param name="TriggerType">The <c>EWorldItemTriggerTypes</c> name of the actor's destroying/earliest server trigger, if present.</param>
/// <param name="FuseSeconds">Delay in seconds from that server trigger, if present and not remote-triggered.</param>
/// <param name="Blast">The blast of the thrown actor (<c>UDamageWorldItemComponent</c>), if present and resolvable.</param>
/// <param name="Push">The push of the thrown actor (<c>URadialForceWorldItemComponent</c>), if present.</param>
/// <param name="ChargeTimerDuration">Duration in seconds to reach full charge (<c>UItemBase.ChargeTimerDuration</c>; defaults to 5).</param>
/// <param name="LaunchVelocityChargeCurve">Curve mapping charge progress to launch velocity scale (<c>LaunchVelocityChargeCurve</c>), if present.</param>
/// <param name="MaxHealth">Maximum health of the thrown world item (<c>UHealthWorldItemComponent.MaxHealth</c>), if present.</param>
/// <param name="FriendlyFire">Whether friendly fire can damage the thrown world item (<c>UHealthWorldItemComponent.bFriendlyFire</c>), if present.</param>
/// <param name="DisarmHoldDuration">Seconds required to disarm the thrown world item (<c>UStandardInteractionComponent.HoldDuration</c>), if present.</param>
/// <param name="Cluster">Homing cluster rocket parameters for scatter-missile throwables (Seeker Grenade / Wolfpack), if present.</param>
public sealed record ThrowableDefinition(
    string TechnicalName,
    string ItemClass,
    long AssetId,
    string ThrowActorClass,
    bool RemoteTrigger,
    double ThrowingDuration,
    double MaxLaunchVelocity,
    double LowestLaunchVelocityFactor,
    bool SpawnOnThrow,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TriggerType = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? FuseSeconds = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JumpMineBlast? Blast = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JumpMinePush? Push = null,
    double ChargeTimerDuration = 5,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<FloatCurveKey>? LaunchVelocityChargeCurve = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? MaxHealth = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? FriendlyFire = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? DisarmHoldDuration = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HomingClusterSpec? Cluster = null);
