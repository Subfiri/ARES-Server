namespace Ares.Structs.Game.Inventory;

/// <summary>
/// Verified game-file constants for the deployable zipline item
/// (<c>/Game/Pioneer/Items/Deployables/Zipline/BP_Item_Zipline</c>,
/// <c>/Game/Pioneer/Items/Deployables/ZipLine/DA_Item_Zipline</c>,
/// <c>/Game/Pioneer/Items/Deployables/ZipLine/DA_Persistence_Zipline</c>, and
/// <c>/Game/Pioneer/Items/Deployables/ZipLine/BP_ItemActor_Zipline</c>).
/// </summary>
public static class DeployableZiplineDefaults
{
    /// <summary>Blueprint package path of the deployable zipline item.</summary>
    public const string ItemPackage = "/Game/Pioneer/Items/Deployables/Zipline/BP_Item_Zipline";

    /// <summary>Blueprint package path of the placed zipline actor.</summary>
    public const string ActorPackage = "/Game/Pioneer/Items/Deployables/Zipline/BP_Actor_Zipline";

    /// <summary>Blueprint package path of the placed zipline anchor actor.</summary>
    public const string AnchorPackage = "/Game/Pioneer/Items/Deployables/Zipline/BP_Anchor_Zipline";

    /// <summary>Blueprint package path of the held item actor.</summary>
    public const string ItemActorPackage = "/Game/Pioneer/Items/Deployables/Zipline/BP_ItemActor_Zipline";

    /// <summary>Maximum distance in centimetres from the player to place an anchor (<c>MaxDistanceFromPlayerToPlace</c>).</summary>
    public const double DeployRange = 6000;

    /// <summary>Minimum zipline span in centimetres (<c>ZiplinesDistanceLimit.Min</c>).</summary>
    public const double MinLength = 500;

    /// <summary>Maximum zipline span in centimetres (<c>ZiplinesDistanceLimit.Max</c>).</summary>
    public const double MaxLength = 6000;

    /// <summary>Charge timer duration in seconds (<c>ChargeTimerDuration</c>).</summary>
    public const double ChargeTimerDuration = 3;

    /// <summary>Item weight in kilograms (<c>DA_Item_Zipline.Weight</c>).</summary>
    public const double Weight = 0.4;

    /// <summary>Maximum stack size (<c>DA_Item_Zipline.MaxStackCount</c>).</summary>
    public const int MaxStackCount = 3;

    /// <summary>Whether using the item consumes a stack entry (<c>DA_Item_Zipline.bConsumedOnUse</c>).</summary>
    public const bool ConsumedOnUse = true;

    /// <summary>Time in seconds to equip the zipline item (<c>DA_Item_Zipline.EquipTime</c>).</summary>
    public const double EquipTime = 0.25;

    /// <summary>Time in seconds to unequip to other items (<c>DA_Item_Zipline.UnequipTimeToItems</c>).</summary>
    public const double UnequipTimeToItems = 0.3;

    /// <summary>Time in seconds to re-equip from another item (<c>DA_Item_Zipline.ReEquipTimeFromItem</c>).</summary>
    public const double ReEquipTimeFromItem = 0.25;

    /// <summary>Persistence asset identifier tag (<c>DA_Persistence_Zipline.Identifier</c>).</summary>
    public const string PersistenceIdentifier = "Online.Item.Gadget.Deployable.Zipline";

    /// <summary>Persistence numeric asset id (<c>DA_Persistence_Zipline.AssetId</c>).</summary>
    public const int AssetId = 793992947;

    /// <summary>Held item equip scale-in enabled (<c>Default__BP_ItemActor_Zipline_C.bScaleOnEquip</c>).</summary>
    public const bool ScaleOnEquip = true;

    /// <summary>Held item initial equip scale (<c>Default__BP_ItemActor_Zipline_C.StartScale</c>).</summary>
    public const double StartScale = 0.3;

    /// <summary>Held item equip scale duration in seconds (<c>Default__BP_ItemActor_Zipline_C.ScaleTimeHorizon</c>).</summary>
    public const double ScaleTimeHorizon = 0.5;
}
