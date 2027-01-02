using System.Text.Json.Serialization;
using Ares.Structs.Core.Assets;
using Ares.Structs.Game.Physics;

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
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HomingClusterSpec? Cluster = null)
{
    /// <summary>How much more of its damage raiders take than anything else (<c>PlayerDamageMultiplier</c>); null for no difference.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? PlayerDamageFactor { get; init; }

    /// <summary>Class path of what it leaves where it goes off, such as a fire (<c>Server_WorldItemToSpawn</c>); null for nothing.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Leaves { get; init; }

    /// <summary>The missiles it sends; null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ThrowableMissiles? Missiles { get; init; }

    /// <summary>The noise it makes as it goes off, by the tag ARCs hear it with (<c>Sound</c>); null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Noise { get; init; }
}

/// <summary>The missiles a throwable sends. Each flies at its target by itself; a Comet Igniter's has none.</summary>
/// <param name="ActorClass">Class path of a missile.</param>
/// <param name="Count">How many it sends at once.</param>
/// <param name="LaunchSpeed">How fast each leaves, in centimetres per second.</param>
/// <param name="Acceleration">What a missile's way to its target speeds it up by, in centimetres per second squared (<c>AccelerationMagnitude</c>).</param>
/// <param name="TargetDelay">Seconds until a missile gets its target (<c>TargetDelay</c>). Before, it does no harm.</param>
/// <param name="Blast">What a missile applies to those around it where it hits.</param>
public sealed record ThrowableMissiles(string ActorClass, int Count, double LaunchSpeed, double Acceleration, double TargetDelay, JumpMineBlast Blast)
{
    /// <summary>How a missile pushes those around it; null for one that pushes none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JumpMinePush? Push { get; init; }

    /// <summary>How hard a missile pushes what it hits, and only that (<c>UImpactForceWorldItemComponent</c>); null for one that does not.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ForceMagnitude? ImpactForce { get; init; }

    /// <summary>The noise a missile makes as it hits, by the tag ARCs hear it with; null for none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Noise { get; init; }

    /// <summary>How it shares its missiles out among several ARCs; null for a throwable that sends just one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MissileSharing? Sharing { get; init; }

    /// <summary>How a missile flies; null in game data older than this.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MissileFlight? Flight { get; init; }

    /// <summary>How it looks for the ARC its missile goes for; null for a throwable that does not wait for one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MissileSeeking? Seeking { get; init; }
}

/// <summary>How a throwable's missile flies (<c>UMissileMovementComponent</c>).</summary>
/// <param name="MaxSpeed">The fastest it flies, in centimetres per second (<c>MaxSpeedVal</c>).</param>
/// <param name="Correction">How fast it takes back what does not lead to its target, in centimetres per second squared (<c>CorrectionMagnitude</c>).</param>
/// <param name="ReachedDistance">How near its target it no longer turns back for it, in centimetres (<c>ReachedTargetDistance</c>).</param>
/// <param name="GravityScale">The share of gravity that pulls it down while it has no target (<c>ModifiedGravity</c>).</param>
public sealed record MissileFlight(double MaxSpeed, double Correction, double ReachedDistance, double GravityScale);

/// <summary>How a throwable looks for an ARC, from the throw on (<c>UTargetingWorldItemComponent</c> and the actor's timed steps).</summary>
/// <param name="Radius">How near one has to come, in centimetres.</param>
/// <param name="LaunchSeconds">Seconds from when it found one until its missile leaves.</param>
/// <param name="StaysSeconds">Seconds it is still there after that.</param>
/// <param name="GiveUpSeconds">Seconds from the throw until it gives up when it found none.</param>
/// <param name="GoneSeconds">Seconds it is still there after that.</param>
public sealed record MissileSeeking(double Radius, double LaunchSeconds, double StaysSeconds, double GiveUpSeconds, double GoneSeconds);

/// <summary>How a throwable shares its missiles out (<c>UWolfpackScatterWorldItemComponent</c>).</summary>
/// <param name="Radius">How far away an ARC gets one, in centimetres (<c>SearchRadius</c>).</param>
/// <param name="AtBig">How many a big ARC gets at once (<c>MissilesToBigEnemy</c>).</param>
/// <param name="BigThreat">The threat from which an ARC counts as big (<c>ThreatLevelBigTreashold</c>).</param>
public sealed record MissileSharing(double Radius, int AtBig, int BigThreat);
