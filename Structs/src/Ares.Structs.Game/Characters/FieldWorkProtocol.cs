using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Characters;

/// <summary>
/// How crafting, salvaging and repairing during a raid reach the server and the other clients: three components of the
/// character. Its client says when it starts and stops holding the craft button, names the recipe once the hold is
/// complete, and names the slot of an item to salvage or repair.
/// </summary>
public static class FieldWorkProtocol
{
    /// <summary>Object name of the character's crafting component.</summary>
    public const string CraftingComponent = "FieldCraftingComponent";

    /// <summary>Object name of the character's salvaging component.</summary>
    public const string SalvagingComponent = "FieldSalvagingComponent";

    /// <summary>Object name of the character's repair component.</summary>
    public const string RepairComponent = "FieldRepairComponent";

    // Clients send a bit after the last parameter of some calls (see EmotePickCall).
    private const int ToleratedTrailingBits = 1;

    /// <summary>Reads whether the client starts (true) or stops crafting (<c>ServerStartOrStopCrafting</c>).</summary>
    /// <param name="payload">The call's field payload.</param>
    /// <returns>Whether it starts.</returns>
    public static bool ReadStart(ActorFieldPayload payload) => Read(payload, reader => reader.ReadBit());

    /// <summary>Reads the recipe the client crafts (<c>ServerCraftOffer</c>).</summary>
    /// <param name="payload">The call's field payload.</param>
    /// <returns>The recipe's offer id; 0 when the call leaves it out.</returns>
    public static long ReadOffer(ActorFieldPayload payload) => Read(payload, reader => reader.ReadBit() ? unchecked((long)reader.ReadBits(64)) : 0);

    /// <summary>
    /// Reads the slot of the item the client salvages, repairs or unloads (<c>ServerSalvageItemInSlot</c>,
    /// <c>ServerRepairItemInSlot</c>, <c>Server_UnloadAmmo</c> on the inventory component).
    /// </summary>
    /// <param name="payload">The call's field payload.</param>
    /// <returns>The slot, as the client names its containers.</returns>
    public static ItemContainerSlot ReadSlot(ActorFieldPayload payload) => Read(payload, reader => reader.ReadBit()
        ? new ItemContainerSlot(new ItemContainerHandle(unchecked((int)reader.ReadBits(32)), (ushort)reader.ReadBits(16)), (ushort)reader.ReadBits(16))
        : throw new InvalidPacketException("A slot call without its slot"));

    private static T Read<T>(ActorFieldPayload payload, Func<BitReader, T> read)
    {
        ArgumentNullException.ThrowIfNull(payload);
        BitReader reader = new(payload.Payload, payload.PayloadBits);
        T value = read(reader);
        return reader.Remaining <= ToleratedTrailingBits ? value : throw new InvalidPacketException("Trailing bits after a crafting call");
    }
}

/// <summary>Whether a character crafts (<c>EFieldCraftingState</c>).</summary>
public enum FieldCraftingState : byte
{
    /// <summary>It does not.</summary>
    Idle,

    /// <summary>Its player holds the craft button.</summary>
    InProgress,
}

/// <summary>What a character just did, which every client plays the sound of (<c>ESimpleAction</c>).</summary>
public enum SimpleAction : byte
{
    /// <summary>Repaired an item.</summary>
    Repaired,

    /// <summary>Salvaged an item.</summary>
    Salvaged,
}

/// <summary>The moments a character's animation graph reacts to that the server sends (<c>EPlayerAnimEvents</c>).</summary>
public enum PlayerAnimationEvent : byte
{
    /// <summary>A craft is done.</summary>
    FieldCraftingSuccessful = 2,
}
