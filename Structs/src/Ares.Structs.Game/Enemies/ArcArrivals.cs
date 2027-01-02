using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// How an ARC drops in during a raid: a smoke trail falls out of the sky to a place, and the ARC is there when it hits.
/// The trail is an actor of its own, which opens at that place; a call then starts it with the seconds it takes to fall.
/// The client plays everything about it: the trail, its sound and the impact. The ARC only spawns when it hits.
/// </summary>
public static class ArcArrivals
{
    /// <summary>Class default of the trail of most ARCs.</summary>
    public const string Trail = "/Game/Pioneer/Effects/Blueprints/Enemies/BP_SmokeTrail_Drone.Default__BP_SmokeTrail_Drone_C";

    /// <summary>Class default of the trail of heavy ARCs.</summary>
    public const string HeavyTrail = "/Game/Pioneer/Effects/Blueprints/Enemies/BP_SmokeTrail_OrbitalStrike_Heavy.Default__BP_SmokeTrail_OrbitalStrike_Heavy_C";

    /// <summary>Class whose replicated properties a trail has.</summary>
    public const string ActorClass = ClassPaths.Actor;

    /// <summary>Name of a trail's root component, the path it falls along.</summary>
    public const string SplineComponent = "Spline";

    /// <summary>Export checksum of that component.</summary>
    public const uint SplineExportChecksum = 261546132;

    /// <summary>Seconds a trail stays after it hit, for its impact.</summary>
    public const double SecondsAfterImpact = 1;

    // The start call is the first field a trail has beyond those of every actor, and its last.
    private const int StartField = 10;
    private const int FieldCount = StartField + 1;

    private const uint RelativeLocationHandle = 6;
    private const uint EndHandle = 0;

    /// <summary>The trail an ARC arrives with.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>Its class default, <see cref="Trail"/> or <see cref="HeavyTrail"/>.</returns>
    public static string TrailOf(ArcClass arc) => arc == Arcs.Rocketeer || arc == Arcs.Vaporizer || arc == Arcs.Turbine ? HeavyTrail : Trail;

    /// <summary>What a trail's component opens with: where it falls to.</summary>
    /// <param name="place">The place, in world centimetres.</param>
    /// <returns>The content block.</returns>
    public static ActorContentBlock SplineContent(Vector3D place)
    {
        BitWriter writer = new();
        writer.WriteBit(false);
        writer.WritePacked(RelativeLocationHandle);
        WriteDouble(writer, place.X);
        WriteDouble(writer, place.Y);
        WriteDouble(writer, place.Z);
        writer.WritePacked(EndHandle);
        return new ActorContentBlock(writer.ToArray(), writer.Length, true);
    }

    /// <summary>The call that starts a trail, sent right after its open.</summary>
    /// <param name="seconds">Seconds until it hits.</param>
    /// <returns>The content block.</returns>
    public static ActorContentBlock Start(double seconds)
    {
        BitWriter parameters = new();
        parameters.WriteBit(true);
        WriteDouble(parameters, seconds);
        return ActorContentBlock.OfFields(FieldCount, new ActorFieldPayload(StartField, parameters.ToArray(), parameters.Length));
    }

    /// <summary>Reads the seconds a start call names.</summary>
    /// <param name="block">The content block.</param>
    /// <returns>The seconds until the trail hits.</returns>
    /// <exception cref="InvalidPacketException">The content is not a trail's start call.</exception>
    public static double StartSeconds(ActorContentBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        ActorFieldPayload call = ActorFieldPayload.Read(new BitReader(block.Payload, block.PayloadBits), FieldCount);
        BitReader reader = new(call.Payload, call.PayloadBits);
        return !block.HasRepLayout && call.Index == StartField && reader.ReadBit()
            ? BitConverter.UInt64BitsToDouble(reader.ReadBits(64))
            : throw new InvalidPacketException("Not the start of an arrival");
    }

    private static void WriteDouble(BitWriter writer, double value) =>
        writer.WriteBits(double.IsFinite(value) ? BitConverter.DoubleToUInt64Bits(value) : throw new InvalidPacketException("An arrival's numbers must be finite"), 64);
}
