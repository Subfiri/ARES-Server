using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Characters;

/// <summary>
/// Calls of a character's health component (class <c>HealthComponent</c>, the <see cref="ShieldProtocol.ComponentName"/>
/// component) that show damage: <see cref="DamageTakenCall"/> to the damaged player, <see cref="HitReactCall"/> and
/// <see cref="ArmorBreakCall"/> to everyone. In a content block the calls follow the component's properties, if any.
/// </summary>
public static class HealthComponentCalls
{
    private static readonly NetFieldTable s_fields = new(GameReplication.Catalog, ClassPaths.HealthComponent);

    /// <summary>Number of fields of the class, which sets the width of a call's field index.</summary>
    public static int FieldCount => s_fields.Count;

    /// <summary>Field of <c>Client_TakeDamage</c>.</summary>
    public static int TakeDamageField { get; } = Index(FunctionNames.ClientTakeDamage, RpcDirection.Client);

    /// <summary>Field of <c>Multicast_ArmorBreak</c>.</summary>
    public static int ArmorBreakField { get; } = Index(FunctionNames.MulticastArmorBreak, RpcDirection.Multicast);

    /// <summary>Field of <c>Multicast_SendAnimationHitReactData</c>.</summary>
    public static int HitReactField { get; } = Index(FunctionNames.MulticastSendAnimationHitReactData, RpcDirection.Multicast);

    /// <summary>
    /// A content block holding calls, in order. To send them with property changes in one block, append the block's
    /// bits after the property block's.
    /// </summary>
    /// <param name="calls">The calls (from the call records' <c>ToPayload</c>).</param>
    /// <returns>The block, without property layout.</returns>
    public static ActorContentBlock Block(IReadOnlyList<ActorFieldPayload> calls)
    {
        ArgumentNullException.ThrowIfNull(calls);
        return calls.Count == 0 ? throw new ArgumentException("A call block needs calls", nameof(calls)) : ActorContentBlock.OfFields(FieldCount, [.. calls]);
    }

    /// <summary>The calls of a content block without properties, in order.</summary>
    /// <param name="block">The block.</param>
    /// <returns>Its field payloads.</returns>
    public static IReadOnlyList<ActorFieldPayload> ReadBlock(ActorContentBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (block.HasRepLayout)
        {
            throw new InvalidPacketException("Expected a block of calls only");
        }

        BitReader reader = new(block.Payload, block.PayloadBits);
        List<ActorFieldPayload> calls = [];
        while (reader.Remaining > 0)
        {
            calls.Add(ActorFieldPayload.Read(reader, FieldCount));
        }

        return calls;
    }

    internal static BitReader Reader(ActorFieldPayload payload, int field)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return payload.Index == field
            ? new BitReader(payload.Payload, payload.PayloadBits)
            : throw new InvalidPacketException("Not the expected health component call");
    }

    internal static ActorFieldPayload Payload(int field, BitWriter writer) => new(field, writer.ToArray(), writer.Length);

    internal static void WriteSingle(BitWriter writer, float value) =>
        writer.WriteBits(BitConverter.SingleToUInt32Bits(float.IsFinite(value) ? value : throw new InvalidPacketException("Damage numbers must be finite")), 32);

    internal static float ReadSingle(BitReader reader)
    {
        float value = BitConverter.UInt32BitsToSingle((uint)reader.ReadBits(32));
        return float.IsFinite(value) ? value : throw new InvalidPacketException("Non-finite damage number");
    }

    internal static T Finish<T>(BitReader reader, T value) =>
        reader.Remaining == 0 ? value : throw new InvalidPacketException("Trailing call bits");

    private static int Index(string function, RpcDirection direction) => s_fields.Field(function).RequireDirection(direction).Index;
}

/// <summary>
/// <c>Client_TakeDamage</c>: the damaged player's own record of a hit (struct <c>FPioneerClientDamageTakenData</c>, which
/// has its own serializer). The struct is always sent: its presence bit, two bits whose meaning is unknown
/// (<see cref="UnknownFlags"/>), the two actors by network id, the raw and health damage (32-bit floats), the damage type
/// (8 bits), the health after and before the hit (32-bit floats), the attack origin and impact location
/// (<see cref="QuantizedVector"/>, whole units) and the impact normal (<see cref="QuantizedNormal"/>).
/// </summary>
/// <param name="DamageInstigatorActor">The actor that dealt the damage (the shooter).</param>
/// <param name="DamageCauserActor">What dealt it (the shooter, or the projectile's class default object).</param>
/// <param name="TotalRawDamageDealt">The damage before the shield.</param>
/// <param name="PhysicalDamageDealt">The damage taken by health.</param>
/// <param name="DamageType">The kind of damage.</param>
/// <param name="CurrentHealth">Health after the hit.</param>
/// <param name="PreviousHealth">Health before the hit.</param>
/// <param name="AttackOrigin">Where the attack came from, in centimetres (sent in whole units).</param>
/// <param name="ImpactLocation">Where it hit, in centimetres (sent in whole units).</param>
/// <param name="ImpactNormal">The surface normal at the impact.</param>
public sealed record DamageTakenCall(
    NetObjectReference DamageInstigatorActor,
    NetObjectReference DamageCauserActor,
    float TotalRawDamageDealt,
    float PhysicalDamageDealt,
    ArcDamageType DamageType,
    float CurrentHealth,
    float PreviousHealth,
    Vector3D AttackOrigin,
    Vector3D ImpactLocation,
    Vector3D ImpactNormal)
{
    /// <summary>The value of <see cref="UnknownFlags"/> in every hit seen: both bits set.</summary>
    public const byte DefaultUnknownFlags = 3;

    private const int UnknownFlagBits = 2;

    /// <summary>The two bits sent before the actors (meaning unknown).</summary>
    public byte UnknownFlags { get; init; } = DefaultUnknownFlags;

    /// <summary>The call.</summary>
    /// <returns>Its field payload.</returns>
    public ActorFieldPayload ToPayload() => ToPayload(HealthComponentCalls.TakeDamageField);

    /// <summary>Reads the call.</summary>
    /// <param name="payload">Its field payload.</param>
    /// <returns>The call.</returns>
    public static DamageTakenCall Read(ActorFieldPayload payload) => Read(payload, HealthComponentCalls.TakeDamageField);

    // The same struct is the parameter of other classes' calls, each with its own field.
    internal ActorFieldPayload ToPayload(int field)
    {
        ArgumentNullException.ThrowIfNull(DamageInstigatorActor);
        ArgumentNullException.ThrowIfNull(DamageCauserActor);
        if (UnknownFlags >= 1 << UnknownFlagBits)
        {
            throw new InvalidPacketException("Damage flags outside their field");
        }

        BitWriter writer = new();
        writer.WriteBit(true);
        writer.WriteBits(UnknownFlags, UnknownFlagBits);
        DamageInstigatorActor.Write(writer);
        DamageCauserActor.Write(writer);
        HealthComponentCalls.WriteSingle(writer, TotalRawDamageDealt);
        HealthComponentCalls.WriteSingle(writer, PhysicalDamageDealt);
        writer.WriteByte((byte)DamageType);
        HealthComponentCalls.WriteSingle(writer, CurrentHealth);
        HealthComponentCalls.WriteSingle(writer, PreviousHealth);
        QuantizedVector.Write(writer, AttackOrigin, QuantizedVector.Whole);
        QuantizedVector.Write(writer, ImpactLocation, QuantizedVector.Whole);
        QuantizedNormal.Write(writer, ImpactNormal);
        return HealthComponentCalls.Payload(field, writer);
    }

    internal static DamageTakenCall Read(ActorFieldPayload payload, int field)
    {
        BitReader reader = HealthComponentCalls.Reader(payload, field);
        if (!reader.ReadBit())
        {
            throw new InvalidPacketException("Damage data not sent");
        }

        byte flags = (byte)reader.ReadBits(UnknownFlagBits);
        NetObjectReference instigator = NetObjectReference.Read(reader);
        NetObjectReference causer = NetObjectReference.Read(reader);
        float raw = HealthComponentCalls.ReadSingle(reader);
        float physical = HealthComponentCalls.ReadSingle(reader);
        ArcDamageType type = (ArcDamageType)reader.ReadByte();
        float current = HealthComponentCalls.ReadSingle(reader);
        float previous = HealthComponentCalls.ReadSingle(reader);
        Vector3D origin = QuantizedVector.Read(reader, QuantizedVector.Whole);
        Vector3D impact = QuantizedVector.Read(reader, QuantizedVector.Whole);
        Vector3D normal = QuantizedNormal.Read(reader);
        return HealthComponentCalls.Finish(reader, new DamageTakenCall(instigator, causer, raw, physical, type, current, previous, origin, impact, normal)
        {
            UnknownFlags = flags,
        });
    }
}

/// <summary>
/// <c>Multicast_SendAnimationHitReactData</c>: plays the character's hit reaction. Each parameter but a boolean has a
/// presence bit and is left out when zero or empty; the hit normal (struct <c>FQuantizedVectorInt8</c>, sent as its three
/// signed bytes) is always sent, and the damage type tag is sent by its network index (<see cref="GameplayTagNetIndex"/>).
/// </summary>
/// <param name="HitNormal">The hit's quantized direction (see <see cref="HitNormalOf"/>).</param>
/// <param name="CausedBy">What dealt the damage (for a bullet, the projectile's class default object).</param>
/// <param name="Damage">The damage taken by health.</param>
/// <param name="IsHeadshot">Whether the hit was a headshot.</param>
/// <param name="DamageTypeTag">The damage type tag; null for none.</param>
/// <param name="SkipLocalCauser">Whether the client that caused the hit skips the reaction (it played it already).</param>
public sealed record HitReactCall(
    (sbyte X, sbyte Y, sbyte Z) HitNormal,
    NetObjectReference CausedBy,
    double Damage,
    bool IsHeadshot,
    NetGameplayTag? DamageTypeTag,
    bool SkipLocalCauser)
{
    /// <summary>The quantized value of a unit component.</summary>
    public const int HitNormalSteps = 127;

    /// <summary>
    /// A hit normal from the hit's direction: its horizontal part as a unit vector, each component scaled by
    /// <see cref="HitNormalSteps"/> and rounded, with no vertical part.
    /// </summary>
    /// <param name="direction">The hit's direction (from the attacker to the impact; any length).</param>
    /// <returns>The quantized hit normal; zero for a vertical or zero direction.</returns>
    public static (sbyte X, sbyte Y, sbyte Z) HitNormalOf(Vector3D direction)
    {
        double length = Math.Sqrt((direction.X * direction.X) + (direction.Y * direction.Y));
        if (!double.IsFinite(length) || length == 0)
        {
            return default;
        }

        return (Step(direction.X / length), Step(direction.Y / length), 0);
    }

    /// <summary>The call.</summary>
    /// <returns>Its field payload.</returns>
    public ActorFieldPayload ToPayload()
    {
        ArgumentNullException.ThrowIfNull(CausedBy);
        if (!double.IsFinite(Damage))
        {
            throw new InvalidPacketException("Damage numbers must be finite");
        }

        BitWriter writer = new();
        writer.WriteBit(true);
        writer.WriteByte((byte)HitNormal.X);
        writer.WriteByte((byte)HitNormal.Y);
        writer.WriteByte((byte)HitNormal.Z);
        CausedBy.WriteParameter(writer);
        writer.WriteBit(Damage != 0);
        if (Damage != 0)
        {
            writer.WriteBits(BitConverter.DoubleToUInt64Bits(Damage), 64);
        }

        writer.WriteBit(IsHeadshot);
        writer.WriteBit(DamageTypeTag is not null);
        if (DamageTypeTag is { } tag)
        {
            tag.Write(writer);
        }

        writer.WriteBit(SkipLocalCauser);
        return HealthComponentCalls.Payload(HealthComponentCalls.HitReactField, writer);
    }

    /// <summary>Reads the call.</summary>
    /// <param name="payload">Its field payload.</param>
    /// <param name="tagBits">Index bits of the game build's network tag list (<see cref="GameplayTagNetIndex.BitsFor"/>).</param>
    /// <returns>The call.</returns>
    public static HitReactCall Read(ActorFieldPayload payload, int tagBits)
    {
        BitReader reader = HealthComponentCalls.Reader(payload, HealthComponentCalls.HitReactField);
        (sbyte, sbyte, sbyte) normal = reader.ReadBit() ? ((sbyte)reader.ReadByte(), (sbyte)reader.ReadByte(), (sbyte)reader.ReadByte()) : default;
        NetObjectReference causedBy = NetObjectReference.ReadParameter(reader);
        double damage = reader.ReadBit() ? BitConverter.UInt64BitsToDouble(reader.ReadBits(64)) : 0;
        if (!double.IsFinite(damage))
        {
            throw new InvalidPacketException("Non-finite damage number");
        }

        bool headshot = reader.ReadBit();
        NetGameplayTag? tag = reader.ReadBit() ? NetGameplayTag.Read(reader, tagBits) : null;
        bool skip = reader.ReadBit();
        return HealthComponentCalls.Finish(reader, new HitReactCall(normal, causedBy, damage, headshot, tag, skip));
    }

    // Rounds half away from zero.
    private static sbyte Step(double component) => (sbyte)Math.Round(Math.Clamp(component, -1, 1) * HitNormalSteps, MidpointRounding.AwayFromZero);
}

/// <summary><c>Multicast_ArmorBreak</c>: the character's shield broke (its break effect plays).</summary>
/// <param name="InstigatorPawn">The pawn whose hit broke it; none when sent without one.</param>
public sealed record ArmorBreakCall(NetObjectReference InstigatorPawn)
{
    /// <summary>The call.</summary>
    /// <returns>Its field payload.</returns>
    public ActorFieldPayload ToPayload()
    {
        ArgumentNullException.ThrowIfNull(InstigatorPawn);
        BitWriter writer = new();
        InstigatorPawn.WriteParameter(writer);
        return HealthComponentCalls.Payload(HealthComponentCalls.ArmorBreakField, writer);
    }

    /// <summary>Reads the call.</summary>
    /// <param name="payload">Its field payload.</param>
    /// <returns>The call.</returns>
    public static ArmorBreakCall Read(ActorFieldPayload payload)
    {
        BitReader reader = HealthComponentCalls.Reader(payload, HealthComponentCalls.ArmorBreakField);
        return HealthComponentCalls.Finish(reader, new ArmorBreakCall(NetObjectReference.ReadParameter(reader)));
    }
}
