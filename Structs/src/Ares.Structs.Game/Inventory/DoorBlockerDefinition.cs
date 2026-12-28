using System.Text.Json.Serialization;

namespace Ares.Structs.Game.Inventory;

/// <summary>
/// A door blocker item (an item class below <c>UDoorBlockerItem</c>) that a raider deploys onto a door.
/// Holds only properties actually stored on the item data asset and its class default object; absent or
/// undecoded script-default properties stay <see langword="null"/>.
/// </summary>
/// <param name="TechnicalName">Name of the item data asset (<see cref="ItemDefinition.TechnicalName"/>).</param>
/// <param name="ItemClass">Class path of the item, as <see cref="ItemDefinition.ItemClass"/> names it.</param>
/// <param name="AssetId">Menu asset id of the item (<see cref="ItemDefinition.AssetId"/>).</param>
/// <param name="ConsumedOnUse">Whether deploying consumes one item from the stack (<c>bConsumedOnUse</c>).</param>
/// <param name="EquipTime">Seconds to equip the item (<c>EquipTime</c>).</param>
/// <param name="UnequipTime">Seconds to put the item away (<c>UnequipTimeToItems</c>).</param>
/// <param name="ReEquipTime">Seconds to re-equip the item (<c>ReEquipTimeFromItem</c>).</param>
/// <param name="MaxStackCount">Maximum stack count (<c>MaxStackCount</c>).</param>
/// <param name="Weight">Weight of one item (<c>Weight</c>).</param>
/// <param name="DeployedActorClass">Class path of the deployed door blocker actor (<c>DeployedDoorblockerClass</c>), when set.</param>
/// <param name="PreviewActorClass">Class path of the client placement preview actor (<c>PreviewPlacementDoorblockerClass_Client</c>), when set.</param>
/// <param name="ItemActorClass">Class path of the held/world item actor (<c>ItemActorClass</c>), when set.</param>
/// <param name="DeploymentEffect">Asset path of the deployment progress effect (<c>DeploymentEffect</c>), when set.</param>
/// <param name="CompleteSound">Asset path of the completion sound cue (<c>CompleteSound</c>), when set.</param>
/// <param name="Range">Placement range in centimetres (<c>Range</c>), when stored on the Blueprint CDO.</param>
/// <param name="UseDeploymentTime">Whether the item uses a deployment hold duration (<c>bUseDeploymentTime</c>), when stored on the Blueprint CDO.</param>
/// <param name="DeploymentTime">Deployment hold duration in seconds (<c>DeploymentTime</c>), when stored on the Blueprint CDO.</param>
/// <param name="CompleteSoundDistance">Audible distance of the completion sound (<c>CompleteSoundDistance</c>), when stored on the Blueprint CDO.</param>
public sealed record DoorBlockerDefinition(
    string TechnicalName,
    string ItemClass,
    long AssetId,
    bool ConsumedOnUse,
    double EquipTime,
    double UnequipTime,
    double ReEquipTime,
    int MaxStackCount,
    double Weight,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DeployedActorClass = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PreviewActorClass = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ItemActorClass = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DeploymentEffect = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CompleteSound = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Range = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? UseDeploymentTime = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? DeploymentTime = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? CompleteSoundDistance = null);
