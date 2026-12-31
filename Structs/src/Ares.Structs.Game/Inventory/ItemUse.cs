using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.Inventory;

/// <summary>Why an item's use ended (<c>EItemEndUseReason</c>).</summary>
public enum ItemEndUseReason
{
    /// <summary>The use ran to its end.</summary>
    Finished = 0,

    /// <summary>The use was cut short.</summary>
    Cancelled = 1,
}

/// <summary>Which use of an item ran last (<c>ELastItemUseState</c>).</summary>
public enum LastItemUseState
{
    /// <summary>No use yet.</summary>
    None = 0,

    /// <summary>The primary use.</summary>
    PrimaryUse = 1,

    /// <summary>The secondary use.</summary>
    SecondaryUse = 2,
}

/// <summary>How an item's use is shared with the client: its item object's use state and the item data's use defaults.</summary>
public static class ItemUseProtocol
{
    /// <summary>The weapon input's field with the character the item in hand would be used on (<c>ItemUseTarget</c>).</summary>
    public const int InputTargetField = 26;

    /// <summary>
    /// Why a use ends when its control is released (<c>UItemDataAsset.InputReleasedEndUseReason</c>), for item data that
    /// sets none.
    /// </summary>
    public const ItemEndUseReason InputReleasedEndUseReason = ItemEndUseReason.Finished;

    /// <summary>
    /// The class whose replicated members a healing item's class has: the healing item scripts (<c>UDualUseItem</c>,
    /// <c>UHealingDualUseItem</c>, <c>UShieldRepairItem</c>, <c>UDefibItem</c> and their integrated versions) add none to
    /// <c>UItemBase</c>, so their exports carry its checksum.
    /// </summary>
    public const string HealingItemReplicatedClass = ClassPaths.ItemBase;

    /// <summary>
    /// The effect parameter of the inventory's call that plays an item's effect on its own
    /// (<c>MulticastPlaySeperateItemEffect</c>, as a completed healing item use plays its <c>FinishUseEffect</c>).
    /// </summary>
    public const string ItemEffectParameter = ClassPaths.InventoryComponent + "." + FunctionNames.MulticastPlaySeperateItemEffect + "." + PropertyNames.Effect;

    /// <summary>
    /// The native class the effect data assets (<c>UEffectDataAsset</c>) derive from, which the replication schemas know;
    /// the script classes between them have no schema.
    /// </summary>
    public const string EffectDataAssetNativeClass = ClassPaths.EmbarkStreamingDataAsset;
}
