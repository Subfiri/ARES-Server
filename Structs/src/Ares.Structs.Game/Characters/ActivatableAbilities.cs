using Ares.Structs.Core.Serialization;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Characters;

/// <summary>A granted ability in the ability component's list.</summary>
/// <param name="ReplicationId">Element replication id (unique in the list).</param>
/// <param name="Handle">Ability spec handle.</param>
/// <param name="Ability">Exported class default object of the ability.</param>
public readonly record struct GrantedAbility(int ReplicationId, int Handle, ulong Ability);

/// <summary>
/// The ability component's granted abilities (<c>ActivatableAbilities</c>), a fast array sent through its own
/// delta serializer.
/// </summary>
public static class ActivatableAbilities
{
    /// <summary>Largest number of abilities in one update.</summary>
    public const int MaxAbilities = 64;

    /// <summary>The list's replication key after its first update.</summary>
    public const int InitialKey = 1;

    private const int NoIndex = -1;

    /// <summary>Writes the field payload of the list's first state: every ability added, at level 0 with no input.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="abilities">The abilities.</param>
    public static void WriteInitial(BitWriter writer, IReadOnlyList<GrantedAbility> abilities) =>
        WriteAdded(writer, InitialKey, NoIndex, abilities);

    /// <summary>Writes the field payload that adds abilities to the list, at level 0 with no input.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="arrayKey">The list's replication key after the change.</param>
    /// <param name="baseKey">The list's replication key the client last received (-1 before the first update).</param>
    /// <param name="abilities">The added abilities.</param>
    public static void WriteAdded(BitWriter writer, int arrayKey, int baseKey, IReadOnlyList<GrantedAbility> abilities)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(abilities);
        if (abilities.Count is < 1 or > MaxAbilities || abilities.Any(ability => ability.Ability < 3 || !NetGuid.IsStatic(ability.Ability)))
        {
            throw new InvalidPacketException("Invalid ability list");
        }

        new FastArrayHeader(arrayKey, baseKey, Removed: 0, Changed: abilities.Count).Write(writer, deltaStruct: false);
        foreach (GrantedAbility ability in abilities)
        {
            writer.WriteInt32(ability.ReplicationId);
            writer.WriteInt32(ability.Handle);
            NetGuid.Write(writer, ability.Ability);
            writer.WriteInt32(0); // Level.
            writer.WriteInt32(NoIndex); // Input id.
            NetGuid.Write(writer, 0); // Source object.
            writer.WriteBit(true); // No dynamic ability tags.
            writer.WriteBits(0, 16); // Replicated instances.
        }
    }

    /// <summary>Writes the field payload that removes abilities from the list.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="arrayKey">The list's replication key after the change.</param>
    /// <param name="baseKey">The list's replication key the client last received.</param>
    /// <param name="replicationIds">Replication ids of the removed elements.</param>
    public static void WriteRemoved(BitWriter writer, int arrayKey, int baseKey, IReadOnlyList<int> replicationIds)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(replicationIds);
        if (replicationIds.Count is < 1 or > MaxAbilities)
        {
            throw new InvalidPacketException("Invalid ability list");
        }

        new FastArrayHeader(arrayKey, baseKey, Removed: replicationIds.Count, Changed: 0).Write(writer, deltaStruct: false);
        foreach (int id in replicationIds)
        {
            writer.WriteInt32(id);
        }
    }
}
