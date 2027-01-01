using System.Text.Json.Serialization;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Structs.Game.Inventory;

/// <summary>
/// A deployable trap item (an item class below <c>UDeployableItem</c>) that a raider places in the world.
/// Holds the placement rules from the item and its placement strategy plus the actor properties actually stored
/// on the deployed Blueprint (nullable when the actor does not have the component or does not set the property).
/// </summary>
/// <param name="TechnicalName">Name of the item data asset (<see cref="ItemDefinition.TechnicalName"/>).</param>
/// <param name="ItemClass">Class path of the item, as <see cref="ItemDefinition.ItemClass"/> names it.</param>
/// <param name="AssetId">Menu asset id of the item (<see cref="ItemDefinition.AssetId"/>).</param>
/// <param name="ActorClass">Class path of the trap actor placed in the world (<c>DeployableActorClass</c>).</param>
/// <param name="HoldDuration">Seconds the use button is held before deployment (<c>DeploymentTime</c>); 0 when immediate.</param>
/// <param name="Cooldown">Seconds between deployments (<c>CooldownAfterDeploy</c>).</param>
/// <param name="ConsumedOnUse">Whether deploying consumes one item from the stack (<c>bConsumedOnUse</c>).</param>
/// <param name="WalkOnPrimaryUse">Whether the raider can only walk during the hold (<c>bWalkOnPrimaryUse</c>).</param>
/// <param name="BlockSprintDuringPrimaryUse">Whether the raider cannot sprint during the hold (<c>bBlockSprintDuringPrimaryUse</c>).</param>
/// <param name="Placement">Where the trap can be placed.</param>
/// <param name="ServerTriggers">The server trigger steps declared on the trap actor (<c>ServerTriggers</c>), in stored order.</param>
/// <param name="WatchRadius">Radius of the actor's sphere component in centimetres, when present.</param>
/// <param name="MaxHealth">Damage that breaks the trap (<c>HealthWorldItemComponent.MaxHealth</c>), when present.</param>
/// <param name="FriendlyFire">Whether the owner's squad can break the trap (<c>HealthWorldItemComponent.bFriendlyFire</c>), when present.</param>
/// <param name="Blast">Damage/effect blast (<c>DamageWorldItemComponent</c>), when present and active.</param>
/// <param name="Push">Radial force push (<c>RadialForceWorldItemComponent</c>), when present.</param>
/// <param name="Leaves">Class path of the world item spawned by <c>SpawnWorldItemComponent.Server_WorldItemToSpawn</c>, when present.</param>
/// <param name="ArmingTime">Seconds after placement before an emitter trap begins pulsing (<c>ArmingTime</c>), when present.</param>
/// <param name="EffectApplicationInterval">Seconds between periodic emitter trap pulses (<c>EffectApplicationInterval</c>), when present.</param>
/// <param name="ShouldTargetOwner">Whether an emitter trap targets its own owner (<c>bShouldTargetOwner</c>), when present.</param>
/// <param name="SelfDamagePerZap">Damage an emitter trap deals to itself on each pulse (<c>SelfDamagePerZap</c>), when present.</param>
/// <param name="ZapEffect">Asset path of the emitter trap's zap effect (<c>ZapEffect</c>), when present.</param>
/// <param name="SelfDamageTargetType">Class path of the emitter trap's self-damage target type (<c>SelfDamageTargetType</c>), when present.</param>
public sealed record DeployableTrapDefinition(
    string TechnicalName,
    string ItemClass,
    long AssetId,
    string ActorClass,
    double HoldDuration,
    double Cooldown,
    bool ConsumedOnUse,
    bool WalkOnPrimaryUse,
    bool BlockSprintDuringPrimaryUse,
    DeployPlacementRules Placement,
    IReadOnlyList<DeployableTrapTriggerStep> ServerTriggers,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? WatchRadius = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? MaxHealth = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? FriendlyFire = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JumpMineBlast? Blast = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JumpMinePush? Push = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Leaves = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? ArmingTime = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? EffectApplicationInterval = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? ShouldTargetOwner = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? SelfDamagePerZap = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ZapEffect = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SelfDamageTargetType = null)
{
    /// <summary>Whether the second use of the item sets off every one of the raider's that stands in the world (<c>bRemoteTrigger</c>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RemoteTrigger { get; init; }

    /// <summary>
    /// Whether the last one put down leaves the item in its slot, with nothing left of it, for its second use
    /// (<c>bSecondaryUsableWhileConsumed</c>).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UsableWhenPutDown { get; init; }

    /// <summary>How it is taken back; null for one that nobody can take back.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TrapDisarm? Disarm { get; init; }
}

/// <summary>How a trap that stands is taken back.</summary>
/// <param name="Interaction">What the raider does.</param>
/// <param name="Prompt">Where its prompt is, relative to the trap, in centimetres.</param>
public sealed record TrapDisarm(BunkerInteraction Interaction, Vector3D Prompt);

/// <summary>One entry in a trap actor's <c>ServerTriggers</c> array.</summary>
/// <param name="OptionalName">The step's <c>OptionalName</c>, when set.</param>
/// <param name="TriggerType">The step's <c>TriggerType</c> name, when set.</param>
/// <param name="WithDelay">The step's <c>WithDelay</c> in seconds, when set.</param>
public sealed record DeployableTrapTriggerStep(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OptionalName = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TriggerType = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? WithDelay = null);
