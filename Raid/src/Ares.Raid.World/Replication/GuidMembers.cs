using System.Buffers.Binary;
using Ares.Structs.Game.Replication;

namespace Ares.Raid.World.Replication;

/// <summary>The members of an engine <c>FGuid</c> in the parameters of a call.</summary>
internal static class GuidMembers
{
    /// <summary>An id as the engine splits it: four numbers, its hexadecimal digits in order.</summary>
    /// <param name="id">The id.</param>
    /// <returns>The members by name.</returns>
    public static Dictionary<string, object?> Of(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        _ = id.TryWriteBytes(bytes, bigEndian: true, out _);
        return new Dictionary<string, object?>
        {
            [PropertyNames.A] = BinaryPrimitives.ReadInt32BigEndian(bytes),
            [PropertyNames.B] = BinaryPrimitives.ReadInt32BigEndian(bytes[4..]),
            [PropertyNames.C] = BinaryPrimitives.ReadInt32BigEndian(bytes[8..]),
            [PropertyNames.D] = BinaryPrimitives.ReadInt32BigEndian(bytes[12..]),
        };
    }
}
