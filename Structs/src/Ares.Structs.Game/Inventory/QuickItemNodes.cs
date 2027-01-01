namespace Ares.Structs.Game.Inventory;

/// <summary>
/// The fields of a quick-use item's node in the character state. Fields an item's node type does not have are null and
/// keep their defaults.
/// </summary>
/// <param name="Descriptor">Descriptor of the node.</param>
/// <param name="Pages">Pages the node takes in the character state.</param>
/// <param name="NodeDataField">Field naming its node data (<see cref="QuickItemProtocol.ItemNodeDataId"/>).</param>
/// <param name="AssetField">Field holding the usable-item index.</param>
/// <param name="DurabilityField">Field holding the durability over 0..<see cref="WeaponProtocol.DurabilityMaximum"/>.</param>
/// <param name="ItemInstanceField">Field linking the held item object.</param>
public sealed record QuickItemNodeLayout(int Descriptor, int Pages, int NodeDataField, int AssetField, int DurabilityField, int ItemInstanceField)
{
    /// <summary>Field holding the amount of the item's stack (<c>ItemCount</c>); the item cannot be used at 0 or below.</summary>
    public int? ItemCountField { get; init; }

    /// <summary>Field holding the simulation time the latest use started (<c>UseStartTimestamp</c>, biased like the other times).</summary>
    public int? UseStartTimeField { get; init; }

    /// <summary>Field holding the simulation time the item's remote was last used (<c>LastUseTimeStamp</c>, biased like the other times).</summary>
    public int? RemoteUseTimeField { get; init; }

    /// <summary>Field holding the use bits (<see cref="QuickItemNodes.ItemBeingUsedBit"/>).</summary>
    public int? UseBitsField { get; init; }

    /// <summary>Field naming the latest use (<c>LastUseState</c>, a <see cref="LastItemUseState"/>).</summary>
    public int? LastUseStateField { get; init; }

    /// <summary>Field naming why the latest use ended (<c>LastEndUseReason</c>, an <see cref="ItemEndUseReason"/>).</summary>
    public int? LastEndUseReasonField { get; init; }
}

/// <summary>
/// The node layouts of quick-use items in hand: the Snap Hook's (<see cref="QuickItemProtocol"/>), the Grappling Hook's
/// (<see cref="GrapplingHookNodeFields"/>), a metal detector's (<see cref="MetalDetectorNodeFields"/>), a camera's
/// (<see cref="CameraNodeFields"/>) and the plain item node (<c>UPendulumItemNode</c>) every other quick-use item has.
/// All use node data <see cref="QuickItemProtocol.ItemNodeDataId"/>.
/// </summary>
public static class QuickItemNodes
{
    /// <summary>
    /// Descriptor of the node a plain quick-use item in hand, or being drawn or put away, has in the character state; its
    /// slot is the item's handle in the inventory state.
    /// </summary>
    public const int PlainItemNodeDescriptor = 67;

    /// <summary>Pages a plain item node takes in the character state.</summary>
    public const int PlainItemNodePages = 1;

    /// <summary>Plain item node field naming its node data.</summary>
    public const int PlainItemNodeDataField = 1;

    /// <summary>Plain item node field holding the amount of the item's stack.</summary>
    public const int PlainItemNodeCountField = 3;

    /// <summary>
    /// Plain item node field holding the simulation time the latest use ended (<c>LastUseTimeStamp</c>), or a remote was used; the
    /// server leaves it at its default for everything but a remote.
    /// </summary>
    public const int PlainItemNodeLastUseTimeField = 4;

    /// <summary>Plain item node field holding the simulation time the latest use started.</summary>
    public const int PlainItemNodeUseStartTimeField = 5;

    /// <summary>Plain item node field holding the use bits.</summary>
    public const int PlainItemNodeUseBitsField = 6;

    /// <summary>Plain item node field holding the usable-item index.</summary>
    public const int PlainItemNodeAssetField = 7;

    /// <summary>Plain item node field holding the durability over 0..<see cref="WeaponProtocol.DurabilityMaximum"/>.</summary>
    public const int PlainItemNodeDurabilityField = 8;

    /// <summary>Plain item node field naming the latest use.</summary>
    public const int PlainItemNodeLastUseStateField = 9;

    /// <summary>Plain item node field naming why the latest use ended.</summary>
    public const int PlainItemNodeLastEndUseReasonField = 10;

    /// <summary>Plain item node field linking the held item object.</summary>
    public const int PlainItemNodeItemInstanceField = 11;

    /// <summary>Use bit set while the item's primary use runs (<c>bItemIsBeingUsed</c>).</summary>
    public const int ItemBeingUsedBit = 0;

    /// <summary>Use bit set while the item's secondary use runs (<c>bSecondaryIsBeingUsed</c>).</summary>
    public const int SecondaryBeingUsedBit = 1;

    /// <summary>Use bit set once the item in hand is no longer in the belt, used up or moved out of it (<c>bInvalidNode</c>).</summary>
    public const int InvalidBit = 2;

    /// <summary>Use bit that is always set for an item with a remote (<c>bIsRemoteTriggeredItem</c>).</summary>
    public const int RemoteTriggeredBit = 3;

    /// <summary>Use bit set once a use whose switch-on cost waits for the activation delay has paid it, until it ends (<c>bHasAppliedInitialPowerCost</c>).</summary>
    public const int SwitchOnCostPaidBit = 4;

    /// <summary>The Snap Hook's item node; its hook fields are in <see cref="QuickItemProtocol"/>.</summary>
    public static QuickItemNodeLayout SnapHookNode { get; } = new(QuickItemProtocol.ItemNodeDescriptor, QuickItemProtocol.ItemNodePages,
        QuickItemProtocol.ItemNodeDataField, QuickItemProtocol.ItemNodeAssetField, QuickItemProtocol.ItemNodeDurabilityField,
        QuickItemProtocol.ItemNodeItemInstanceField);

    /// <summary>The Grappling Hook's item node; its hook fields are in <see cref="GrapplingHookNodeFields"/>.</summary>
    public static QuickItemNodeLayout GrapplingHookNode { get; } = new(GrapplingHookNodeFields.Descriptor, GrapplingHookNodeFields.Pages,
        GrapplingHookNodeFields.NodeDataField, GrapplingHookNodeFields.AssetField, GrapplingHookNodeFields.DurabilityField,
        GrapplingHookNodeFields.ItemInstanceField)
    {
        ItemCountField = GrapplingHookNodeFields.ItemCountField,
    };

    /// <summary>A metal detector's item node; what it finds is in <see cref="MetalDetectorNodeFields"/>.</summary>
    public static QuickItemNodeLayout MetalDetectorNode { get; } = new(MetalDetectorNodeFields.Descriptor, MetalDetectorNodeFields.Pages,
        MetalDetectorNodeFields.NodeDataField, MetalDetectorNodeFields.AssetField, MetalDetectorNodeFields.DurabilityField,
        MetalDetectorNodeFields.ItemInstanceField)
    {
        ItemCountField = MetalDetectorNodeFields.ItemCountField,
        UseStartTimeField = MetalDetectorNodeFields.UseStartTimeField,
        UseBitsField = MetalDetectorNodeFields.UseBitsField,
        LastUseStateField = MetalDetectorNodeFields.LastUseStateField,
        LastEndUseReasonField = MetalDetectorNodeFields.LastEndUseReasonField,
    };

    /// <summary>A camera's item node; the camera's own fields, with those of its use, are in <see cref="CameraNodeFields"/>.</summary>
    public static QuickItemNodeLayout CameraNode { get; } = new(CameraNodeFields.Descriptor, CameraNodeFields.Pages, CameraNodeFields.NodeDataField,
        CameraNodeFields.AssetField, CameraNodeFields.DurabilityField, CameraNodeFields.ItemInstanceField)
    {
        ItemCountField = CameraNodeFields.ItemCountField,
    };

    /// <summary>The item node of any other quick-use item.</summary>
    public static QuickItemNodeLayout PlainItemNode { get; } = new(PlainItemNodeDescriptor, PlainItemNodePages, PlainItemNodeDataField,
        PlainItemNodeAssetField, PlainItemNodeDurabilityField, PlainItemNodeItemInstanceField)
    {
        ItemCountField = PlainItemNodeCountField,
        UseStartTimeField = PlainItemNodeUseStartTimeField,
        RemoteUseTimeField = PlainItemNodeLastUseTimeField,
        UseBitsField = PlainItemNodeUseBitsField,
        LastUseStateField = PlainItemNodeLastUseStateField,
        LastEndUseReasonField = PlainItemNodeLastEndUseReasonField,
    };
}
