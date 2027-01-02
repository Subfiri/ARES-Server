using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Enemies;

/// <summary>
/// An ARC's capability service, the stably named component (class <c>UPioneerConstructableCapabilityService</c>) that
/// runs its capabilities (weapons, scans) on the server. Clients only mirror it: they follow the capability events
/// (<see cref="CapabilityEvent"/>), the capability state machines' states (<see cref="CapabilityStateChange"/>) and the
/// procedural activation patterns (<see cref="ProceduralActivationCall"/>) it multicasts. The component is named to clients
/// with an export before its first call and gets no property block: each call goes in a content block of its own.
/// </summary>
public static class CapabilityService
{
    /// <summary>Name of the component in the ARC.</summary>
    public const string ComponentName = "CapabilityService";

    /// <summary>Network checksum of the component's class, given with its export.</summary>
    public const uint ExportChecksum = 0xCAAAEE3EU;

    /// <summary>
    /// Number of fields of the class: <c>bReplicates</c>, <c>bIsActive</c>, the two native multicasts
    /// (<see cref="EventsField"/>, <see cref="StatesField"/>), the six <c>UCapabilityServiceBase</c> multicasts by name
    /// and the three <c>UPioneerConstructableCapabilityService</c> multicasts by name.
    /// </summary>
    public const int FieldCount = 13;

    /// <summary>Field of the native multicast carrying capability events.</summary>
    public const int EventsField = 2;

    /// <summary>Field of the native multicast carrying capability state machine states.</summary>
    public const int StatesField = 3;

    /// <summary>Field of <c>Multicast_CustomCapabilityActivationEvent(uint8 CapabilityId)</c>, the first of the script multicasts by name.</summary>
    public const int CustomActivationField = 4;

    /// <summary>Field of <c>Multicast_MultiStagedEffectCentre(uint8 CapabilityId, FVector Centre)</c>, the second of them.</summary>
    public const int EffectCentreField = 5;

    /// <summary>Field of <c>Multicast_MultiStagedTargetEvent(uint8 CapabilityId, EAIMultiStagedTargetCapabilityEvent EventType, UAITargetComponent Target)</c>, the third.</summary>
    public const int PlacelessTargetEventField = 6;

    /// <summary>
    /// Field of <c>Multicast_MultiStagedTargetEvent_WithLocation(uint8 CapabilityId, EAIMultiStagedTargetCapabilityEvent
    /// EventType, UAITargetComponent Target, FVector Location)</c>, the fourth, after the same call without a place.
    /// </summary>
    public const int TargetEventField = 7;

    /// <summary>Field of <c>Multicast_MultiStagedTargetEventWindupsFinished(uint8 CapabilityId)</c>, the fifth.</summary>
    public const int WarningsOverField = 8;

    /// <summary>Field of <c>Multicast_ProceduralActivation(int8 CapabilityID, uint8 CalculationData, int16 Seed)</c>.</summary>
    public const int ProceduralActivationField = 9;

    /// <summary>Field of <c>Multicast_SyncCapabilityTargetLocationSnap(uint8 CapabilityId, FVector Location)</c>, the second of the ARCs' own multicasts by name.</summary>
    public const int TargetLocationField = 11;

    /// <summary>Most elements read from one events or states call.</summary>
    public const int MaxElements = 64;

    // An enum takes the bits of its largest value, which is the one after the last named one.
    private const int TargetEventTypeBits = 3;

    /// <summary>A content block holding one call.</summary>
    /// <param name="field">The call (from <see cref="Events"/>, <see cref="States"/> or <see cref="Activation"/>).</param>
    /// <returns>The block, for the component's <see cref="StableSubobjectContent"/>.</returns>
    public static ActorContentBlock Block(ActorFieldPayload field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return ActorContentBlock.OfFields(FieldCount, field);
    }

    /// <summary>The calls of a content block, in order.</summary>
    /// <param name="block">The block.</param>
    /// <returns>Its field payloads.</returns>
    public static IReadOnlyList<ActorFieldPayload> ReadBlock(ActorContentBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (block.HasRepLayout)
        {
            throw new InvalidPacketException("The capability service sends no properties");
        }

        BitReader reader = new(block.Payload, block.PayloadBits);
        List<ActorFieldPayload> fields = [];
        while (reader.Remaining > 0)
        {
            fields.Add(fields.Count < MaxElements ? ActorFieldPayload.Read(reader, FieldCount) : throw new InvalidPacketException("Too many capability service calls"));
        }

        return fields;
    }

    /// <summary>The events call: a presence bit, a 16-bit count, then the events.</summary>
    /// <param name="events">The events (1 to <see cref="MaxElements"/>).</param>
    /// <returns>The call.</returns>
    public static ActorFieldPayload Events(IReadOnlyList<CapabilityEvent> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        return WriteList(EventsField, events.Count, writer =>
        {
            foreach (CapabilityEvent element in events)
            {
                element.Write(writer);
            }
        });
    }

    /// <summary>Reads the events of an events call.</summary>
    /// <param name="payload">The call.</param>
    /// <returns>The events.</returns>
    public static IReadOnlyList<CapabilityEvent> ReadEvents(ActorFieldPayload payload) => ReadList(payload, EventsField, CapabilityEvent.Read);

    /// <summary>The states call: a presence bit, a 16-bit count, then the state changes.</summary>
    /// <param name="states">The state changes (1 to <see cref="MaxElements"/>).</param>
    /// <returns>The call.</returns>
    public static ActorFieldPayload States(IReadOnlyList<CapabilityStateChange> states)
    {
        ArgumentNullException.ThrowIfNull(states);
        return WriteList(StatesField, states.Count, writer =>
        {
            foreach (CapabilityStateChange element in states)
            {
                element.Write(writer);
            }
        });
    }

    /// <summary>Reads the state changes of a states call.</summary>
    /// <param name="payload">The call.</param>
    /// <returns>The state changes.</returns>
    public static IReadOnlyList<CapabilityStateChange> ReadStates(ActorFieldPayload payload) => ReadList(payload, StatesField, CapabilityStateChange.Read);

    /// <summary>The procedural activation call.</summary>
    /// <param name="activation">Its parameters.</param>
    /// <returns>The call.</returns>
    public static ActorFieldPayload Activation(ProceduralActivationCall activation)
    {
        ArgumentNullException.ThrowIfNull(activation);
        BitWriter writer = new();
        activation.Write(writer);
        return new ActorFieldPayload(ProceduralActivationField, writer.ToArray(), writer.Length);
    }

    /// <summary>Reads a procedural activation call.</summary>
    /// <param name="payload">The call.</param>
    /// <returns>Its parameters.</returns>
    public static ProceduralActivationCall ReadActivation(ActorFieldPayload payload)
    {
        BitReader reader = Reader(payload, ProceduralActivationField);
        ProceduralActivationCall activation = ProceduralActivationCall.Read(reader);
        return reader.Remaining == 0 ? activation : throw new InvalidPacketException("Trailing procedural activation bits");
    }

    /// <summary>The custom activation call: a capability whose ability spaces its activations itself activates once more.</summary>
    /// <param name="capability">The capability; its presence bit is off for capability 0.</param>
    /// <returns>The call.</returns>
    public static ActorFieldPayload CustomActivation(byte capability)
    {
        BitWriter writer = new();
        WriteCapability(writer, capability);
        return new ActorFieldPayload(CustomActivationField, writer.ToArray(), writer.Length);
    }

    /// <summary>Reads a custom activation call.</summary>
    /// <param name="payload">The call.</param>
    /// <returns>The capability.</returns>
    public static byte ReadCustomActivation(ActorFieldPayload payload)
    {
        BitReader reader = Reader(payload, CustomActivationField);
        byte capability = reader.ReadBit() ? reader.ReadByte() : (byte)0;
        return reader.Remaining == 0 ? capability : throw new InvalidPacketException("Trailing custom activation bits");
    }

    /// <summary>
    /// The target location call: where a capability shoots from now on, for one whose shots do not go right at its target. Each
    /// parameter has a presence bit and is left out when zero.
    /// </summary>
    /// <param name="capability">The capability.</param>
    /// <param name="location">The place, in world centimetres.</param>
    /// <returns>The call.</returns>
    public static ActorFieldPayload TargetLocation(byte capability, Vector3D location) => WritePlace(TargetLocationField, capability, location);

    /// <summary>Reads a target location call.</summary>
    /// <param name="payload">The call.</param>
    /// <returns>The capability and the place.</returns>
    public static (byte Capability, Vector3D Location) ReadTargetLocation(ActorFieldPayload payload) => ReadPlace(payload, TargetLocationField);

    /// <summary>The effect centre call: the middle of the places a capability with several is about to fire at. Its parameters are as those of <see cref="TargetLocation"/>.</summary>
    /// <param name="capability">The capability.</param>
    /// <param name="centre">The middle, in world centimetres.</param>
    /// <returns>The call.</returns>
    public static ActorFieldPayload EffectCentre(byte capability, Vector3D centre) => WritePlace(EffectCentreField, capability, centre);

    /// <summary>Reads an effect centre call.</summary>
    /// <param name="payload">The call.</param>
    /// <returns>The capability and the middle.</returns>
    public static (byte Capability, Vector3D Centre) ReadEffectCentre(ActorFieldPayload payload) => ReadPlace(payload, EffectCentreField);

    /// <summary>
    /// The target event call: what a capability that fires at several places or targets does at one of them. Each parameter has
    /// a presence bit and is left out when zero.
    /// </summary>
    /// <param name="capability">The capability.</param>
    /// <param name="type">What it does there.</param>
    /// <param name="target">The target's <see cref="ArcAiState.TargetComponentName"/> component; 0 for a place that is no target's.</param>
    /// <param name="location">The place, in world centimetres; null for a target without one, which has a call of its own.</param>
    /// <returns>The call.</returns>
    public static ActorFieldPayload TargetEvent(byte capability, CapabilityTargetEventType type, ulong target, Vector3D? location)
    {
        BitWriter writer = new();
        WriteCapability(writer, capability);
        writer.WriteBit(type != 0);
        if (type != 0)
        {
            writer.WriteBits((byte)type, TargetEventTypeBits);
        }

        writer.WriteBit(target != 0);
        if (target != 0)
        {
            NetGuid.Write(writer, target);
        }

        if (location is { } place)
        {
            WriteOptionalPlace(writer, place);
        }

        return new ActorFieldPayload(location is null ? PlacelessTargetEventField : TargetEventField, writer.ToArray(), writer.Length);
    }

    /// <summary>Reads a target event call.</summary>
    /// <param name="payload">The call, with a place or without.</param>
    /// <returns>The capability, what it does, the target (0 for none) and the place (null for the call without one).</returns>
    /// <exception cref="InvalidPacketException">It is malformed.</exception>
    public static (byte Capability, CapabilityTargetEventType Type, ulong Target, Vector3D? Location) ReadTargetEvent(ActorFieldPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        bool placeless = payload.Index == PlacelessTargetEventField;
        BitReader reader = Reader(payload, placeless ? PlacelessTargetEventField : TargetEventField);
        byte capability = reader.ReadBit() ? reader.ReadByte() : (byte)0;
        CapabilityTargetEventType type = reader.ReadBit() ? (CapabilityTargetEventType)reader.ReadBits(TargetEventTypeBits) : CapabilityTargetEventType.Warning;
        ulong target = reader.ReadBit() ? NetGuid.Read(reader) : 0;
        Vector3D? location = placeless ? null : reader.ReadBit() ? CapabilityEvent.ReadLocation(reader) : default;
        return reader.Remaining == 0 ? (capability, type, target, location) : throw new InvalidPacketException("Trailing target event bits");
    }

    /// <summary>The warnings over call: a capability has warned of every place it is about to fire at.</summary>
    /// <param name="capability">The capability; its presence bit is off for capability 0.</param>
    /// <returns>The call.</returns>
    public static ActorFieldPayload WarningsOver(byte capability)
    {
        BitWriter writer = new();
        WriteCapability(writer, capability);
        return new ActorFieldPayload(WarningsOverField, writer.ToArray(), writer.Length);
    }

    private static ActorFieldPayload WritePlace(int field, byte capability, Vector3D location)
    {
        BitWriter writer = new();
        WriteCapability(writer, capability);
        WriteOptionalPlace(writer, location);
        return new ActorFieldPayload(field, writer.ToArray(), writer.Length);
    }

    private static (byte Capability, Vector3D Location) ReadPlace(ActorFieldPayload payload, int field)
    {
        BitReader reader = Reader(payload, field);
        byte capability = reader.ReadBit() ? reader.ReadByte() : (byte)0;
        Vector3D location = reader.ReadBit() ? CapabilityEvent.ReadLocation(reader) : default;
        return reader.Remaining == 0 ? (capability, location) : throw new InvalidPacketException("Trailing place bits");
    }

    private static void WriteCapability(BitWriter writer, byte capability)
    {
        writer.WriteBit(capability != 0);
        if (capability != 0)
        {
            writer.WriteByte(capability);
        }
    }

    private static void WriteOptionalPlace(BitWriter writer, Vector3D location)
    {
        bool present = location != default;
        writer.WriteBit(present);
        if (present)
        {
            CapabilityEvent.WriteLocation(writer, location);
        }
    }

    private static ActorFieldPayload WriteList(int field, int count, Action<BitWriter> elements)
    {
        if (count is < 1 or > MaxElements)
        {
            throw new ArgumentException("A capability service call holds 1 to 64 elements");
        }

        BitWriter writer = new();
        writer.WriteBit(true);
        writer.WriteBits((uint)count, 16);
        elements(writer);
        return new ActorFieldPayload(field, writer.ToArray(), writer.Length);
    }

    private static T[] ReadList<T>(ActorFieldPayload payload, int field, Func<BitReader, T> element)
    {
        BitReader reader = Reader(payload, field);
        int count = reader.ReadBit() ? (int)reader.ReadBits(16) : 0;
        if (count > MaxElements)
        {
            throw new InvalidPacketException("Too many capability service elements");
        }

        T[] elements = new T[count];
        for (int index = 0; index < count; index++)
        {
            elements[index] = element(reader);
        }

        return reader.Remaining == 0 ? elements : throw new InvalidPacketException("Trailing capability service bits");
    }

    private static BitReader Reader(ActorFieldPayload payload, int field)
    {
        ArgumentNullException.ThrowIfNull(payload);
        return payload.Index == field
            ? new BitReader(payload.Payload, payload.PayloadBits)
            : throw new InvalidPacketException("Not the expected capability service call");
    }
}

/// <summary>What happened to a capability (2 bits on the wire).</summary>
public enum CapabilityEventType : byte
{
    /// <summary>The capability starts against a target.</summary>
    Start = 0,

    /// <summary>The capability's running pattern is cut short.</summary>
    Reset = 1,

    /// <summary>The capability stops.</summary>
    Stop = 2,
}

/// <summary>What a capability that fires at several places does at one of them (<c>EAIMultiStagedTargetCapabilityEvent</c>).</summary>
public enum CapabilityTargetEventType : byte
{
    /// <summary>It warns of the shot that is to come (<c>WindupStart</c>).</summary>
    Warning = 0,

    /// <summary>It fires there (<c>Activate</c>).</summary>
    Shot = 1,

    /// <summary>It uses the place from now on, not the target (<c>UseLocation</c>).</summary>
    UseLocation = 2,

    /// <summary>It uses the target from now on, not the place (<c>UseTarget</c>).</summary>
    UseTarget = 3,
}

/// <summary>
/// A capability event. Events and state changes of one service share one sequence that rises by one for each element
/// sent, wrapping at 256.
/// </summary>
/// <param name="Type">What happened.</param>
/// <param name="Target">The target's <see cref="ArcAiState.TargetComponentName"/> component; 0 for none (a stop or reset).</param>
/// <param name="Location">The target location when the capability started; kept by later events of the same run.</param>
/// <param name="CapabilityId">The capability.</param>
/// <param name="Sequence">The service's sequence number for this element.</param>
public sealed record CapabilityEvent(CapabilityEventType Type, ulong Target, Vector3D Location, byte CapabilityId, byte Sequence)
{
    private const int TypeBits = 2;

    /// <summary>Writes the event.</summary>
    /// <param name="writer">Destination.</param>
    public void Write(BitWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if ((byte)Type >= 1 << TypeBits)
        {
            throw new InvalidPacketException("Capability event value outside its field");
        }

        writer.WriteBits((byte)Type, TypeBits);
        writer.WriteBit(Target != 0);
        if (Target != 0)
        {
            NetGuid.Write(writer, Target);
        }

        WriteLocation(writer, Location);
        writer.WriteByte(CapabilityId);
        writer.WriteByte(Sequence);
    }

    /// <summary>Reads an event.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>The event.</returns>
    public static CapabilityEvent Read(BitReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        CapabilityEventType type = (CapabilityEventType)reader.ReadBits(TypeBits);
        ulong target = reader.ReadBit() ? NetGuid.Read(reader) : 0;
        return new CapabilityEvent(type, target, ReadLocation(reader), reader.ReadByte(), reader.ReadByte());
    }

    /// <summary>Writes a place with its full precision.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="location">The place, in world centimetres.</param>
    internal static void WriteLocation(BitWriter writer, Vector3D location)
    {
        foreach (double component in (ReadOnlySpan<double>)[location.X, location.Y, location.Z])
        {
            writer.WriteBits(double.IsFinite(component) ? BitConverter.DoubleToUInt64Bits(component) : throw new InvalidPacketException("Non-finite capability location"), 64);
        }
    }

    /// <summary>Reads a place with its full precision.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>The place, in world centimetres.</returns>
    internal static Vector3D ReadLocation(BitReader reader) => new(ReadDouble(reader), ReadDouble(reader), ReadDouble(reader));

    private static double ReadDouble(BitReader reader)
    {
        double value = BitConverter.UInt64BitsToDouble(reader.ReadBits(64));
        return double.IsFinite(value) ? value : throw new InvalidPacketException("Non-finite capability event location");
    }
}

/// <summary>
/// <c>Multicast_ProceduralActivation</c>: the client builds the capability's activation pattern (its shot timings) from
/// the calculation data and seed. Each parameter has a presence bit and is left out when zero.
/// </summary>
/// <param name="CapabilityId">The capability (the function's signed byte, sent as its 8 bits).</param>
/// <param name="CalculationData">The pattern's calculation data.</param>
/// <param name="Seed">The pattern's random seed.</param>
public sealed record ProceduralActivationCall(byte CapabilityId, byte CalculationData, short Seed)
{
    /// <summary>Writes the parameters.</summary>
    /// <param name="writer">Destination.</param>
    public void Write(BitWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        WriteOptional(writer, CapabilityId, 8);
        WriteOptional(writer, CalculationData, 8);
        WriteOptional(writer, (ushort)Seed, 16);
    }

    /// <summary>Reads the parameters.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>The parameters.</returns>
    public static ProceduralActivationCall Read(BitReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        byte capability = (byte)ReadOptional(reader, 8);
        byte calculation = (byte)ReadOptional(reader, 8);
        return new ProceduralActivationCall(capability, calculation, (short)ReadOptional(reader, 16));
    }

    private static void WriteOptional(BitWriter writer, ulong value, int bits)
    {
        writer.WriteBit(value != 0);
        if (value != 0)
        {
            writer.WriteBits(value, bits);
        }
    }

    private static ulong ReadOptional(BitReader reader, int bits) => reader.ReadBit() ? reader.ReadBits(bits) : 0;
}
