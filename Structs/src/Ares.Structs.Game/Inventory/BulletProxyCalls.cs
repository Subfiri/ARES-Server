using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Inventory;

/// <summary>
/// A hit actor's location and time as the shooting client saw it (struct <c>FBulletRepHitActorData</c>).
/// </summary>
/// <param name="Actor">The hit actor.</param>
/// <param name="Location">Its location on the client, in centimetres.</param>
/// <param name="Timestamp">The client's time for that location, in seconds.</param>
public sealed record BulletHitActor(NetObjectReference Actor, Vector3D Location, float Timestamp);

/// <summary>
/// A bullet impact's effect data (struct <c>FBulletHitData</c>). Directions are kept as the game sends them: pitch and
/// yaw each quantized to a signed byte.
/// </summary>
/// <param name="ProjectileClass">The projectile class.</param>
/// <param name="ImpactPoint">Where the bullet hit, in centimetres (sent in whole units).</param>
/// <param name="ImpactNormal">Quantized pitch and yaw of the hit surface's normal.</param>
/// <param name="Direction">Quantized pitch and yaw of the bullet's direction.</param>
/// <param name="PhysicalMaterial">Physical material of the hit surface.</param>
/// <param name="MainHit">Whether this is the bullet's main hit.</param>
/// <param name="FriendlyFire">Whether the bullet hit someone on the shooter's side.</param>
public sealed record BulletHitData(
    NetObjectReference ProjectileClass,
    Vector3D ImpactPoint,
    (sbyte Pitch, sbyte Yaw) ImpactNormal,
    (sbyte Pitch, sbyte Yaw) Direction,
    NetObjectReference PhysicalMaterial,
    bool MainHit,
    bool FriendlyFire)
{
    /// <summary>The data of an absent struct: every member zero or empty.</summary>
    public static BulletHitData None { get; } = new(NetObjectReference.None, default, default, default, NetObjectReference.None, false, false);

    /// <summary>Writes the members, one after another without presence bits of their own.</summary>
    /// <param name="writer">Destination.</param>
    public void Write(BitWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ProjectileClass.Write(writer);
        QuantizedVector.Write(writer, ImpactPoint, QuantizedVector.Whole);
        foreach ((sbyte pitch, sbyte yaw) in (ReadOnlySpan<(sbyte, sbyte)>)[ImpactNormal, Direction])
        {
            writer.WriteByte((byte)pitch);
            writer.WriteByte((byte)yaw);
        }

        PhysicalMaterial.Write(writer);
        writer.WriteBit(MainHit);
        writer.WriteBit(FriendlyFire);
    }

    /// <summary>Reads the members.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>The data.</returns>
    public static BulletHitData Read(BitReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return new BulletHitData(
            NetObjectReference.Read(reader),
            QuantizedVector.Read(reader, QuantizedVector.Whole),
            ((sbyte)reader.ReadByte(), (sbyte)reader.ReadByte()),
            ((sbyte)reader.ReadByte(), (sbyte)reader.ReadByte()),
            NetObjectReference.Read(reader),
            reader.ReadBit(),
            reader.ReadBit());
    }
}

/// <summary>
/// A server call on the player controller's bullet proxy component (class <c>BulletSubsystemPlayerProxy</c>): the
/// client simulates its own bullets and reports what they hit. Each parameter but a boolean has a presence bit; an
/// absent parameter is zero or empty.
/// </summary>
/// <param name="Function">Function name (one of <see cref="FunctionNames"/>' <c>Server_HandleClient…</c> names).</param>
public abstract record BulletProxyCall(string Function)
{
    /// <summary>Name of the bullet proxy component in the player controller.</summary>
    public const string ComponentName = "BulletSubsystemPlayerProxy";

    /// <summary>Class of the bullet proxy component.</summary>
    public const string ComponentClass = ClassPaths.BulletSubsystemPlayerProxy;

    /// <summary>Most hits or hit actors accepted in one call.</summary>
    protected const int MaxElements = 64;

    /// <summary>Whether a function is one of the decoded server calls.</summary>
    /// <param name="function">Function name.</param>
    /// <returns>True for the hit, pawn hit, penetration hits and break calls.</returns>
    public static bool IsDecoded(string function) => function is FunctionNames.ServerHandleClientHit or FunctionNames.ServerHandleClientHitOnPawn
        or FunctionNames.ServerHandleClientPenetrationHits or FunctionNames.ServerHandleClientBreak;

    /// <summary>Writes the parameters.</summary>
    /// <param name="writer">Destination.</param>
    public abstract void WriteParameters(BitWriter writer);

    /// <summary>Reads the parameters of a call.</summary>
    /// <param name="function">Function name.</param>
    /// <param name="payload">The call's parameter bits.</param>
    /// <returns>The call.</returns>
    public static BulletProxyCall Read(string function, ActorFieldPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        BitReader reader = new(payload.Payload, payload.PayloadBits);
        BulletProxyCall call = function switch
        {
            FunctionNames.ServerHandleClientHit or FunctionNames.ServerHandleClientHitOnPawn or FunctionNames.ServerHandleClientPenetrationHits
                => BulletHitReport.ReadParameters(function, reader),
            FunctionNames.ServerHandleClientBreak => BulletBreakReport.ReadParameters(reader),
            _ => throw new InvalidPacketException("Not a decoded bullet proxy call"),
        };
        return reader.Remaining == 0 ? call : throw new InvalidPacketException("Trailing bullet call bits");
    }

    private protected static float ReadFloat(BitReader reader)
    {
        if (!reader.ReadBit())
        {
            return 0;
        }

        float value = BitConverter.UInt32BitsToSingle((uint)reader.ReadBits(32));
        return float.IsFinite(value) ? value : throw new InvalidPacketException("Non-finite bullet call number");
    }

    private protected static void WriteFloat(BitWriter writer, float value)
    {
        if (!float.IsFinite(value))
        {
            throw new InvalidPacketException("Bullet call numbers must be finite");
        }

        writer.WriteBit(value != 0);
        if (value != 0)
        {
            writer.WriteBits(BitConverter.SingleToUInt32Bits(value), 32);
        }
    }

    private protected static int ReadInt(BitReader reader) => reader.ReadBit() ? (int)(uint)reader.ReadBits(32) : 0;

    private protected static void WriteInt(BitWriter writer, int value)
    {
        writer.WriteBit(value != 0);
        if (value != 0)
        {
            writer.WriteBits((uint)value, 32);
        }
    }

    private protected static Vector3D ReadVector(BitReader reader) =>
        reader.ReadBit() ? ReadDoubles(reader) : default;

    private protected static Vector3D ReadDoubles(BitReader reader) => new(ReadDouble(reader), ReadDouble(reader), ReadDouble(reader));

    private protected static void WriteVector(BitWriter writer, Vector3D value)
    {
        writer.WriteBit(value != default);
        if (value != default)
        {
            WriteDoubles(writer, value);
        }
    }

    private protected static void WriteDoubles(BitWriter writer, Vector3D value)
    {
        foreach (double component in (ReadOnlySpan<double>)[value.X, value.Y, value.Z])
        {
            writer.WriteBits(BitConverter.DoubleToUInt64Bits(double.IsFinite(component) ? component : throw new InvalidPacketException("Bullet call numbers must be finite")), 64);
        }
    }

    private static double ReadDouble(BitReader reader)
    {
        double value = BitConverter.UInt64BitsToDouble(reader.ReadBits(64));
        return double.IsFinite(value) ? value : throw new InvalidPacketException("Non-finite bullet call number");
    }
}

/// <summary>
/// A bullet's hits: <c>Server_HandleClientHit</c> (Hit, RangeLeft, ID), <c>Server_HandleClientHit_OnPawn</c> (Hit,
/// RangeLeft, ID, PawnLocation as three doubles, PawnTimestamp) or <c>Server_HandleClientPenetrationHits</c> (Hits,
/// ActorData, RangeLeft, ID; each array a 16-bit count and its elements). A pawn hit's location and time are given as
/// its single <see cref="Actors"/> entry.
/// </summary>
/// <param name="Function">Function name.</param>
/// <param name="Id">The client's bullet id.</param>
/// <param name="RangeLeft">Range the bullet had left, in centimetres.</param>
/// <param name="Hits">The hits, in order along the bullet.</param>
/// <param name="Actors">Hit actors with where and when the client saw them.</param>
public sealed record BulletHitReport(string Function, int Id, float RangeLeft, IReadOnlyList<HitResult> Hits, IReadOnlyList<BulletHitActor> Actors)
    : BulletProxyCall(Function)
{
    /// <inheritdoc />
    public override void WriteParameters(BitWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        switch (Function)
        {
            case FunctionNames.ServerHandleClientHit when Hits.Count == 1 && Actors.Count == 0:
                WriteHit(writer, Hits[0]);
                WriteFloat(writer, RangeLeft);
                WriteInt(writer, Id);
                return;
            case FunctionNames.ServerHandleClientHitOnPawn when Hits.Count == 1 && Actors.Count == 1:
                WriteHit(writer, Hits[0]);
                WriteFloat(writer, RangeLeft);
                WriteInt(writer, Id);
                WriteVector(writer, Actors[0].Location);
                WriteFloat(writer, Actors[0].Timestamp);
                return;
            case FunctionNames.ServerHandleClientPenetrationHits when Hits.Count <= MaxElements && Actors.Count <= MaxElements:
                WriteCount(writer, Hits.Count);
                foreach (HitResult hit in Hits)
                {
                    hit.Write(writer);
                }

                WriteCount(writer, Actors.Count);
                foreach (BulletHitActor actor in Actors)
                {
                    actor.Actor.Write(writer);
                    WriteDoubles(writer, actor.Location);
                    writer.WriteBits(BitConverter.SingleToUInt32Bits(float.IsFinite(actor.Timestamp) ? actor.Timestamp : throw new InvalidPacketException("Bullet call numbers must be finite")), 32);
                }

                WriteFloat(writer, RangeLeft);
                WriteInt(writer, Id);
                return;
            default:
                throw new InvalidPacketException("Hits do not match the bullet call");
        }
    }

    internal static BulletHitReport ReadParameters(string function, BitReader reader)
    {
        if (function == FunctionNames.ServerHandleClientPenetrationHits)
        {
            HitResult[] hits = new HitResult[ReadCount(reader)];
            for (int index = 0; index < hits.Length; index++)
            {
                hits[index] = HitResult.Read(reader);
            }

            BulletHitActor[] actors = new BulletHitActor[ReadCount(reader)];
            for (int index = 0; index < actors.Length; index++)
            {
                NetObjectReference actor = NetObjectReference.Read(reader);
                Vector3D location = ReadDoubles(reader);
                float timestamp = BitConverter.UInt32BitsToSingle((uint)reader.ReadBits(32));
                actors[index] = float.IsFinite(timestamp) ? new BulletHitActor(actor, location, timestamp) : throw new InvalidPacketException("Non-finite bullet call number");
            }

            float rangeLeft = ReadFloat(reader);
            return new BulletHitReport(function, ReadInt(reader), rangeLeft, hits, actors);
        }

        HitResult hit = reader.ReadBit() ? HitResult.Read(reader) : new HitResult();
        float range = ReadFloat(reader);
        int id = ReadInt(reader);
        if (function == FunctionNames.ServerHandleClientHit)
        {
            return new BulletHitReport(function, id, range, [hit], []);
        }

        Vector3D pawnLocation = ReadVector(reader);
        float pawnTimestamp = ReadFloat(reader);
        return new BulletHitReport(function, id, range, [hit], [new BulletHitActor(hit.HitObject.Actor, pawnLocation, pawnTimestamp)]);
    }

    // A struct parameter is always sent here: a hit is never all defaults.
    private static void WriteHit(BitWriter writer, HitResult hit)
    {
        writer.WriteBit(true);
        hit.Write(writer);
    }

    private static int ReadCount(BitReader reader)
    {
        if (!reader.ReadBit())
        {
            return 0;
        }

        int count = (int)reader.ReadBits(16);
        return count <= MaxElements ? count : throw new InvalidPacketException("Too many bullet hits");
    }

    private static void WriteCount(BitWriter writer, int count)
    {
        writer.WriteBit(count != 0);
        if (count != 0)
        {
            writer.WriteBits((uint)count, 16);
        }
    }
}

/// <summary>
/// A bullet breaking a breakable component (<c>Server_HandleClientBreak</c>: Data, Breakable, TraceStart as three
/// doubles). The data struct's members follow one another without presence bits of their own.
/// </summary>
/// <param name="Data">The impact.</param>
/// <param name="Breakable">The broken component.</param>
/// <param name="TraceStart">Where the bullet's trace started, in centimetres.</param>
public sealed record BulletBreakReport(BulletHitData Data, NetObjectReference Breakable, Vector3D TraceStart)
    : BulletProxyCall(FunctionNames.ServerHandleClientBreak)
{
    /// <inheritdoc />
    public override void WriteParameters(BitWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteBit(true);
        Data.Write(writer);
        Breakable.WriteParameter(writer);
        WriteVector(writer, TraceStart);
    }

    internal static BulletBreakReport ReadParameters(BitReader reader)
    {
        BulletHitData data = reader.ReadBit() ? BulletHitData.Read(reader) : BulletHitData.None;
        NetObjectReference breakable = NetObjectReference.ReadParameter(reader);
        return new BulletBreakReport(data, breakable, ReadVector(reader));
    }
}
