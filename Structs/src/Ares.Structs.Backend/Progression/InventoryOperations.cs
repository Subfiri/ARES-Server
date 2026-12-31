using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Progression;

/// <summary>A batch of menu inventory operations with an idempotency key.</summary>
public sealed record InventoryOperationsRequest(
    [property: JsonPropertyName("operations")] IReadOnlyList<InventoryOperation>? Operations,
    [property: JsonPropertyName("requestId")] string? RequestId);

/// <summary>A menu inventory operation. Other operation types are not decoded here.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "discriminator")]
[JsonDerivedType(typeof(SetItemParents), "setParents")]
[JsonDerivedType(typeof(MoveItemAmount), "moveAmount")]
[JsonDerivedType(typeof(AcceptOffer), "acceptOffer")]
[JsonDerivedType(typeof(ScrapItem), "scrap")]
[JsonDerivedType(typeof(RecycleItem), "recycle")]
[JsonDerivedType(typeof(UpgradeItem), "upgrade")]
[JsonDerivedType(typeof(RepairItem), "repair")]
public abstract record InventoryOperation;

/// <summary>Changes the slots containing an existing item.</summary>
public sealed record SetItemParents(
    [property: JsonPropertyName("itemInstanceId")] string ItemInstanceId,
    [property: JsonPropertyName("parentInstanceIds")] IReadOnlyList<string> ParentInstanceIds) : InventoryOperation;

/// <summary>
/// Moves part of a stack into another stack of the same item. A target id that does not exist yet names a
/// new stack (a split), which a later <see cref="SetItemParents"/> in the same batch places.
/// </summary>
public sealed record MoveItemAmount(
    [property: JsonPropertyName("fromInstanceId")] string FromInstanceId,
    [property: JsonPropertyName("toInstanceId")] string ToInstanceId,
    [property: JsonPropertyName("amount")] long Amount) : InventoryOperation;

/// <summary>
/// Buys an offer <paramref name="Times"/> times. The stacks named in <paramref name="Payment"/> and
/// <paramref name="PaymentByAmounts"/> pay for it; when both are empty, the server chooses them.
/// </summary>
/// <param name="OfferId">The offer bought.</param>
/// <param name="Times">How many times it is bought.</param>
/// <param name="Payment">Stacks that pay for it.</param>
/// <param name="PaymentByAmounts">The amounts the player picked in the item selection window of an <see cref="ItemScrapValueOfferCost"/>.</param>
public sealed record AcceptOffer(
    [property: JsonPropertyName("offerId")] long OfferId,
    [property: JsonPropertyName("times")] long Times,
    [property: JsonPropertyName("payment")] IReadOnlyList<ItemAmountToConsume>? Payment,
    [property: JsonPropertyName("paymentByAmounts")] IReadOnlyList<ItemAmountToConsume>? PaymentByAmounts) : InventoryOperation
{
    /// <summary>
    /// The slot the reward goes into, for a skin bought with an <see cref="AcceptBuildOfferRequest"/>; the operation itself has
    /// no such field.
    /// </summary>
    [JsonIgnore]
    public string? SlotInstanceId { get; init; }
}

/// <summary>
/// Sells an item for the coins of its <see cref="ItemDescription.Scrap"/> package: the whole item, with whatever it
/// holds, or <paramref name="Amount"/> of a stack. Members other than these are rejected, so an operation of another
/// shape is not mistaken for a sale.
/// </summary>
/// <param name="InstanceId">The item sold.</param>
/// <param name="Amount">How many of the stack are sold, or null for the whole item.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ScrapItem(
    [property: JsonPropertyName("instanceId"), JsonRequired] string InstanceId,
    [property: JsonPropertyName("amount"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Amount) : InventoryOperation;

/// <summary>
/// Recycles an item into the items of its <see cref="ItemDescription.Recycle"/> package, each times the recycled amount:
/// the whole item, or <paramref name="Amount"/> of a stack. Members other than these are rejected, so an operation of
/// another shape is not mistaken for recycling.
/// </summary>
/// <param name="InstanceId">The item recycled.</param>
/// <param name="Amount">How many of the stack are recycled, or null for the whole item.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RecycleItem(
    [property: JsonPropertyName("instanceId"), JsonRequired] string InstanceId,
    [property: JsonPropertyName("amount"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] long? Amount) : InventoryOperation;

/// <summary>
/// Upgrades an item into the next item of its chain (<see cref="ItemDescription.Upgrade"/>), keeping its identity.
/// <paramref name="Payment"/> names the stacks that pay for it; when empty, the server chooses them.
/// </summary>
/// <param name="ItemInstanceId">The item upgraded.</param>
/// <param name="Payment">Stacks that pay the upgrade cost.</param>
/// <param name="TargetItemGameAssetId">Item asset to upgrade into, or zero for the next item of the chain.</param>
public sealed record UpgradeItem(
    [property: JsonPropertyName("itemInstanceId")] string ItemInstanceId,
    [property: JsonPropertyName("payment")] UpgradePayment? Payment,
    [property: JsonPropertyName("targetItemGameAssetId")] long TargetItemGameAssetId) : InventoryOperation;

/// <summary>
/// Repairs an item <paramref name="Times"/> times, each at the cost and for the durability of its
/// <see cref="ItemDescription.Repair"/>. <paramref name="Payment"/> names the stacks that pay for it; when empty, the server
/// chooses them.
/// </summary>
/// <param name="ItemInstanceId">The item repaired.</param>
/// <param name="Times">How many repairs.</param>
/// <param name="Payment">Stacks that pay the repair cost.</param>
public sealed record RepairItem(
    [property: JsonPropertyName("itemInstanceId")] string ItemInstanceId,
    [property: JsonPropertyName("times")] long Times,
    [property: JsonPropertyName("payment")] UpgradePayment? Payment) : InventoryOperation;

/// <summary>Stacks chosen to pay an <see cref="UpgradeItem"/> or a <see cref="RepairItem"/>.</summary>
public sealed record UpgradePayment([property: JsonPropertyName("items")] IReadOnlyList<ItemAmountToConsume>? Items);

/// <summary>
/// Request of the direct offer call, outside operation batches, which the workshop's craft and recipe screens use. Its reply
/// is an <see cref="InventoryOperationsResponse"/>.
/// </summary>
/// <param name="OfferId">The offer bought.</param>
/// <param name="ItemsToConsume">Owned stacks to pay with, as the client holds them; when empty, the server chooses them.</param>
/// <param name="Amount">How many times the offer is bought.</param>
/// <param name="RequestId">Optional idempotency key so a retried offer call returns the prior result instead of buying twice.</param>
public sealed record AcceptOfferRequest(
    [property: JsonPropertyName("offerId")] long OfferId,
    [property: JsonPropertyName("itemsToConsume")] IReadOnlyList<InventoryItem>? ItemsToConsume,
    [property: JsonPropertyName("amount")] long Amount,
    [property: JsonPropertyName("requestId")] string? RequestId = null);

/// <summary>
/// Request of the call that buys something into a slot the player chose: a workshop station into a slot of the room, or a skin
/// into the skin slot of an item.
/// </summary>
/// <param name="OfferId">The offer of the station or the skin.</param>
/// <param name="ItemsToConsume">Owned stacks to pay with; when empty, the server chooses them.</param>
/// <param name="SlotInstanceId">The slot it goes to.</param>
public sealed record AcceptBuildOfferRequest(
    [property: JsonPropertyName("offerId")] long OfferId,
    [property: JsonPropertyName("itemsToConsume")] IReadOnlyList<InventoryItem>? ItemsToConsume,
    [property: JsonPropertyName("slotInstanceId")] string? SlotInstanceId);

/// <summary>Reply of that call: every change it made, and the instance id of the station or skin.</summary>
public sealed record AcceptBuildOfferResponse(
    [property: JsonPropertyName("changeset")] Changeset Changeset,
    [property: JsonPropertyName("builtItem")] string BuiltItem);

/// <summary>
/// Request of the direct item upgrade call, outside operation batches. <paramref name="ItemsToConsume"/> names the
/// stacks that pay for it; when empty, the server chooses them.
/// </summary>
/// <param name="InstanceId">The item upgraded.</param>
/// <param name="ETag">The item version the client last saw.</param>
/// <param name="ItemsToConsume">Stacks that pay the upgrade cost.</param>
/// <param name="RequestId">Idempotency key.</param>
/// <param name="TargetItemGameAssetId">Item asset to upgrade into, or zero for the next item of the chain.</param>
public sealed record UpgradeInventoryItemRequest(
    [property: JsonPropertyName("instanceId")] string? InstanceId,
    [property: JsonPropertyName("etag")] string? ETag,
    [property: JsonPropertyName("itemsToConsume")] IReadOnlyList<InventoryItemToConsume>? ItemsToConsume,
    [property: JsonPropertyName("requestId")] string? RequestId,
    [property: JsonPropertyName("targetItemGameAssetId")] long TargetItemGameAssetId);

/// <summary>An amount the direct item upgrade call takes from one owned stack.</summary>
public sealed record InventoryItemToConsume(
    [property: JsonPropertyName("instanceId")] string InstanceId,
    [property: JsonPropertyName("amount")] long Amount);

/// <summary>Reply of the direct item upgrade call: the upgraded item and every change the upgrade made.</summary>
public sealed record UpgradeInventoryItemResponse(
    [property: JsonPropertyName("upgradedItem")] InventoryItem UpgradedItem,
    [property: JsonPropertyName("changeset")] Changeset Changeset);

/// <summary>An amount taken from one owned stack.</summary>
public sealed record ItemAmountToConsume(
    [property: JsonPropertyName("itemInstanceId")] string ItemInstanceId,
    [property: JsonPropertyName("amount")] long Amount);

/// <summary>The server-authoritative changes produced by a batch of operations.</summary>
public sealed record InventoryOperationsResponse([property: JsonPropertyName("changeset")] Changeset Changeset);
