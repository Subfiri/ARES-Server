using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Characters;

/// <summary>
/// The call of the health component that actors other than players and ARCs have (class <c>ActorHealthComponent</c>):
/// <c>Multicast_TakeDamage</c>, which tells every client of a hit with the same struct as <see cref="DamageTakenCall"/>.
/// </summary>
public static class ActorHealthComponentCalls
{
    private static readonly NetFieldTable s_fields = new(GameReplication.Catalog, ClassPaths.ActorHealthComponent);

    /// <summary>Number of fields of the class, which sets the width of a call's field index.</summary>
    public static int FieldCount => s_fields.Count;

    /// <summary>Field of <c>Multicast_TakeDamage</c>.</summary>
    public static int TakeDamageField { get; } = s_fields.Field(FunctionNames.MulticastTakeDamage).RequireDirection(RpcDirection.Multicast).Index;

    /// <summary>A content block that tells of a hit.</summary>
    /// <param name="hit">The hit.</param>
    /// <returns>The block, without property layout.</returns>
    public static ActorContentBlock Block(DamageTakenCall hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        return ActorContentBlock.OfFields(FieldCount, hit.ToPayload(TakeDamageField));
    }

    /// <summary>The hit a content block tells of.</summary>
    /// <param name="block">The block.</param>
    /// <returns>The hit.</returns>
    public static DamageTakenCall Read(ActorContentBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        return block.HasRepLayout
            ? throw new InvalidPacketException("Expected a block of calls only")
            : DamageTakenCall.Read(ActorFieldPayload.Read(new BitReader(block.Payload, block.PayloadBits), FieldCount), TakeDamageField);
    }
}
