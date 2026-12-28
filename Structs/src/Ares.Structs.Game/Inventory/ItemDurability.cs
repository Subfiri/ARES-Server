namespace Ares.Structs.Game.Inventory;

/// <summary>
/// An item's durability as containers and pickups replicate it (<c>QuantizedDurability</c>): a signed byte that spans the
/// whole range, from <see cref="sbyte.MinValue"/> for none to <see cref="Full"/>.
/// </summary>
public static class ItemDurability
{
    /// <summary>Full durability, which is also the value of an item that does not wear.</summary>
    public const sbyte Full = sbyte.MaxValue;

    /// <summary>
    /// Quantizes a durability. The game takes half a step off and rounds down, so a last bit of durability (less than
    /// 1.5 of 256 steps) reads as none.
    /// </summary>
    /// <param name="durability">Durability as a fraction of maximum durability, from 0 to 1.</param>
    /// <returns>The signed byte.</returns>
    public static sbyte Quantize(double durability) => checked((sbyte)(Math.Clamp(
        Math.Floor((durability * InventoryBlackboard.DurabilityScale) - 0.5), byte.MinValue, byte.MaxValue) + sbyte.MinValue));
}
