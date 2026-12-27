namespace Ares.Structs.Game.Inventory;

/// <summary>
/// The fields of a metal detector's item node in the character state (<c>UMetalDetectorItemPendulumNode</c>): what it finds,
/// then the members of the plain item node in the same order. The client draws and beeps from the two detection fields
/// while the use bit is set.
/// </summary>
public static class MetalDetectorNodeFields
{
    /// <summary>Descriptor of the node.</summary>
    public const int Descriptor = 42;

    /// <summary>Pages the node takes in the character state: two small members more than the plain item node, which takes one.</summary>
    public const int Pages = 1;

    /// <summary>
    /// Field holding how near the nearest find is (<c>NormalizedDetectionAmount</c>), over 0..<see cref="DetectionMaximum"/>:
    /// nothing at 0, found at the maximum.
    /// </summary>
    public const int DetectionAmountField = 1;

    /// <summary>
    /// Field holding which way the nearest find is (<c>NormalizedDetectionAngle</c>), over 0..<see cref="DetectionMaximum"/>. Only the
    /// detector that finds directions shows it.
    /// </summary>
    public const int DetectionAngleField = 2;

    /// <summary>Field naming the node data (<see cref="QuickItemProtocol.ItemNodeDataId"/>).</summary>
    public const int NodeDataField = 3;

    /// <summary>Field holding the amount of the item's stack.</summary>
    public const int ItemCountField = 5;

    /// <summary>Field holding when the latest use started.</summary>
    public const int UseStartTimeField = 7;

    /// <summary>Field holding the use bits (<see cref="QuickItemNodes.ItemBeingUsedBit"/>).</summary>
    public const int UseBitsField = 8;

    /// <summary>Field holding the usable-item index.</summary>
    public const int AssetField = 9;

    /// <summary>Field holding the durability over 0..<see cref="WeaponProtocol.DurabilityMaximum"/>.</summary>
    public const int DurabilityField = 10;

    /// <summary>Field naming the latest use (<see cref="LastItemUseState"/>).</summary>
    public const int LastUseStateField = 11;

    /// <summary>Field naming why the latest use ended (<see cref="ItemEndUseReason"/>).</summary>
    public const int LastEndUseReasonField = 12;

    /// <summary>Field linking the held item object.</summary>
    public const int ItemInstanceField = 13;

    /// <summary>What the two detection fields hold for 1.</summary>
    public const int DetectionMaximum = 63;
}
