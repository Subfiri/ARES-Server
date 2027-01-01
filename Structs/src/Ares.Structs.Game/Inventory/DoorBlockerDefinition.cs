namespace Ares.Structs.Game.Inventory;

/// <summary>An item raiders bar a closed door with (an item class below <c>UDoorBlockerItem</c>).</summary>
/// <param name="TechnicalName">Name of the item data asset (<see cref="ItemDefinition.TechnicalName"/>).</param>
/// <param name="ItemClass">Class path of the item, as <see cref="ItemDefinition.ItemClass"/> names it.</param>
/// <param name="ActorClass">Class path of what then hangs on the door (<c>DeployedDoorblockerClass</c>).</param>
/// <param name="Range">Farthest the door may be from the camera along the aim, in centimetres (<c>Range</c>).</param>
/// <param name="HoldDuration">Seconds the use button is held (<c>DeploymentTime</c>); 0 when the door is barred at once.</param>
/// <param name="ConsumedOnUse">Whether one put up is taken from the stack (<c>bConsumedOnUse</c>).</param>
/// <param name="WalkOnPrimaryUse">Whether the raider can only walk during the hold (<c>bWalkOnPrimaryUse</c>).</param>
/// <param name="BlockSprintDuringPrimaryUse">Whether the raider cannot sprint during the hold (<c>bBlockSprintDuringPrimaryUse</c>).</param>
public sealed record DoorBlockerDefinition(
    string TechnicalName,
    string ItemClass,
    string ActorClass,
    double Range,
    double HoldDuration,
    bool ConsumedOnUse,
    bool WalkOnPrimaryUse,
    bool BlockSprintDuringPrimaryUse);
