using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Characters;

/// <summary>
/// <c>NetMulticast_InvokeGameplayCueExecuted_WithParams</c> on a character's ability system component
/// (<see cref="CharacterDefaults.AbilitySystem"/>): plays a gameplay cue once. The parameters are the cue tag (presence
/// bit, then <see cref="GameplayTagNetIndex"/>), the prediction key (always sent; the server sends no key: two clear
/// bits) and the cue parameters (always sent, <see cref="GameplayCueParameters"/>).
/// </summary>
/// <param name="CueTag">The cue's tag.</param>
/// <param name="Parameters">The cue parameters.</param>
public sealed record GameplayCueExecutedCall(NetGameplayTag CueTag, GameplayCueParameters Parameters)
{
    private const int PredictionKeyBits = 2;

    private static readonly NetFieldTable s_fields = new(GameReplication.Catalog, CharacterDefaults.AbilitySystem.Class);

    /// <summary>Number of fields of the ability system class, which sets the width of a call's field index.</summary>
    public static int FieldCount => s_fields.Count;

    /// <summary>Field of the call.</summary>
    public static int Field { get; } = s_fields.Field(FunctionNames.NetMulticastInvokeGameplayCueExecutedWithParams).RequireDirection(RpcDirection.Multicast).Index;

    /// <summary>The call.</summary>
    /// <returns>Its field payload.</returns>
    public ActorFieldPayload ToPayload()
    {
        ArgumentNullException.ThrowIfNull(Parameters);
        BitWriter writer = new();
        writer.WriteBit(true);
        CueTag.Write(writer);
        writer.WriteBit(true);
        writer.WriteBits(0, PredictionKeyBits);
        writer.WriteBit(true);
        Parameters.Write(writer);
        return new ActorFieldPayload(Field, writer.ToArray(), writer.Length);
    }

    /// <summary>The call as a content block for the ability system component.</summary>
    /// <returns>The block.</returns>
    public ActorContentBlock ToBlock() => ActorContentBlock.OfFields(FieldCount, ToPayload());

    /// <summary>Reads the call.</summary>
    /// <param name="payload">Its field payload.</param>
    /// <param name="tagBits">Index bits of the game build's network tag list (<see cref="GameplayTagNetIndex.BitsFor"/>).</param>
    /// <returns>The call.</returns>
    public static GameplayCueExecutedCall Read(ActorFieldPayload payload, int tagBits)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.Index != Field)
        {
            throw new InvalidPacketException("Not the expected gameplay cue call");
        }

        BitReader reader = new(payload.Payload, payload.PayloadBits);
        if (!reader.ReadBit())
        {
            throw new InvalidPacketException("Gameplay cue sent without a tag");
        }

        NetGameplayTag tag = NetGameplayTag.Read(reader, tagBits);
        if (reader.ReadBit() && reader.ReadBits(PredictionKeyBits) != 0)
        {
            throw new InvalidPacketException("Gameplay cue prediction keys are not supported");
        }

        GameplayCueParameters parameters = reader.ReadBit() ? GameplayCueParameters.Read(reader) : GameplayCueParameters.None;
        return reader.Remaining == 0 ? new GameplayCueExecutedCall(tag, parameters) : throw new InvalidPacketException("Trailing gameplay cue bits");
    }
}

/// <summary>
/// Gameplay cue parameters (struct <c>FGameplayCueParameters</c>, which has its own serializer): 14 bits saying which
/// members follow, the aggregated source and target tag containers (one set bit each when empty), then the flagged
/// members in bit order. Supported: the magnitudes (32-bit floats, bits 0 and 1), the location
/// (<see cref="QuantizedVector"/>, tenths, bit 3), the normal (<see cref="QuantizedNormal"/>, bit 4), the instigator (bit 5),
/// the component it attaches to (bit 8) and the affected part ids (bit 12: a 6-bit count, then 16 bits each). A member at
/// zero or empty is not sent.
/// </summary>
/// <param name="NormalizedMagnitude">The cue's magnitude, normalized.</param>
/// <param name="RawMagnitude">The cue's raw magnitude.</param>
/// <param name="Location">Where the cue plays, in centimetres (sent in tenths).</param>
/// <param name="Normal">The surface normal there.</param>
/// <param name="Instigator">The actor that caused the cue.</param>
/// <param name="AffectedPartIds">Ids of the affected parts.</param>
public sealed record GameplayCueParameters(
    float NormalizedMagnitude,
    float RawMagnitude,
    Vector3D Location,
    Vector3D Normal,
    NetObjectReference Instigator,
    IReadOnlyList<short> AffectedPartIds)
{
    /// <summary>Bits saying which members are sent.</summary>
    public const int MemberBits = 14;

    /// <summary>Most affected part ids one cue carries.</summary>
    public const int MaxPartIds = (1 << PartCountBits) - 1;

    private const int NormalizedMagnitudeBit = 0;
    private const int RawMagnitudeBit = 1;
    private const int LocationBit = 3;
    private const int NormalBit = 4;
    private const int InstigatorBit = 5;
    private const int AttachedToBit = 8;
    private const int AffectedPartIdsBit = 12;
    private const int PartCountBits = 6;

    private const uint SupportedBits = (1U << NormalizedMagnitudeBit) | (1U << RawMagnitudeBit) | (1U << LocationBit) | (1U << NormalBit)
        | (1U << InstigatorBit) | (1U << AttachedToBit) | (1U << AffectedPartIdsBit);

    /// <summary>The component of the cue's target that the cue attaches to (<c>TargetAttachComponent</c>).</summary>
    public NetObjectReference AttachedTo { get; init; } = NetObjectReference.None;

    /// <summary>Parameters with every member zero or empty.</summary>
    public static GameplayCueParameters None { get; } = new(0, 0, default, default, NetObjectReference.None, []);

    /// <summary>Writes the parameters.</summary>
    /// <param name="writer">Destination.</param>
    public void Write(BitWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(Instigator);
        ArgumentNullException.ThrowIfNull(AffectedPartIds);
        if (!float.IsFinite(NormalizedMagnitude) || !float.IsFinite(RawMagnitude) || AffectedPartIds.Count > MaxPartIds)
        {
            throw new InvalidPacketException("Gameplay cue parameters outside their fields");
        }

        uint members = Flag(NormalizedMagnitude != 0, NormalizedMagnitudeBit) | Flag(RawMagnitude != 0, RawMagnitudeBit)
            | Flag(Location != default, LocationBit) | Flag(Normal != default, NormalBit) | Flag(Instigator.Guid != 0, InstigatorBit)
            | Flag(AttachedTo.Guid != 0, AttachedToBit) | Flag(AffectedPartIds.Count != 0, AffectedPartIdsBit);
        writer.WriteBits(members, MemberBits);
        writer.WriteBit(true);
        writer.WriteBit(true);
        if (NormalizedMagnitude != 0)
        {
            writer.WriteBits(BitConverter.SingleToUInt32Bits(NormalizedMagnitude), 32);
        }

        if (RawMagnitude != 0)
        {
            writer.WriteBits(BitConverter.SingleToUInt32Bits(RawMagnitude), 32);
        }

        if (Location != default)
        {
            QuantizedVector.Write(writer, Location, QuantizedVector.Tenths);
        }

        if (Normal != default)
        {
            QuantizedNormal.Write(writer, Normal);
        }

        if (Instigator.Guid != 0)
        {
            Instigator.Write(writer);
        }

        if (AttachedTo.Guid != 0)
        {
            AttachedTo.Write(writer);
        }

        if (AffectedPartIds.Count == 0)
        {
            return;
        }

        writer.WriteBits((uint)AffectedPartIds.Count, PartCountBits);
        foreach (short part in AffectedPartIds)
        {
            writer.WriteBits((ushort)part, 16);
        }
    }

    /// <summary>Reads parameters.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>The parameters.</returns>
    public static GameplayCueParameters Read(BitReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        uint members = (uint)reader.ReadBits(MemberBits);
        if ((members & ~SupportedBits) != 0)
        {
            throw new InvalidPacketException("Gameplay cue parameter members are not supported");
        }

        if (!reader.ReadBit() || !reader.ReadBit())
        {
            throw new InvalidPacketException("Gameplay cue tag containers are not supported");
        }

        float normalized = Has(members, NormalizedMagnitudeBit) ? ReadSingle(reader) : 0;
        float raw = Has(members, RawMagnitudeBit) ? ReadSingle(reader) : 0;
        Vector3D location = Has(members, LocationBit) ? QuantizedVector.Read(reader, QuantizedVector.Tenths) : default;
        Vector3D normal = Has(members, NormalBit) ? QuantizedNormal.Read(reader) : default;
        NetObjectReference instigator = Has(members, InstigatorBit) ? NetObjectReference.Read(reader) : NetObjectReference.None;
        NetObjectReference attachedTo = Has(members, AttachedToBit) ? NetObjectReference.Read(reader) : NetObjectReference.None;
        short[] parts = new short[Has(members, AffectedPartIdsBit) ? (int)reader.ReadBits(PartCountBits) : 0];
        for (int index = 0; index < parts.Length; index++)
        {
            parts[index] = (short)reader.ReadBits(16);
        }

        return new GameplayCueParameters(normalized, raw, location, normal, instigator, parts) { AttachedTo = attachedTo };
    }

    private static uint Flag(bool set, int bit) => set ? 1U << bit : 0;

    private static bool Has(uint members, int bit) => (members & (1U << bit)) != 0;

    private static float ReadSingle(BitReader reader)
    {
        float value = BitConverter.UInt32BitsToSingle((uint)reader.ReadBits(32));
        return float.IsFinite(value) ? value : throw new InvalidPacketException("Non-finite gameplay cue magnitude");
    }
}
