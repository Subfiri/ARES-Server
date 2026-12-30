using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Pings;

/// <summary>Where a ping is now.</summary>
/// <param name="PingId">The ping.</param>
/// <param name="Position">Its place, in centimetres.</param>
/// <param name="Anchor">What it is attached to, or null.</param>
public sealed record PingPlace(int PingId, Vector3D Position, PingAnchor? Anchor);

/// <summary>
/// The calls that give a client its pings, on its own player controller's ping manager. The client shows nothing of a ping
/// before the first of them, not even its own player's.
/// </summary>
public static class PingCalls
{
    /// <summary>Most places in one call.</summary>
    public const int MaxPlaces = 64;

    private static readonly NetFieldTable s_fields = new(GameReplication.Catalog, PingRequest.ComponentClass);

    /// <summary>A new ping.</summary>
    /// <param name="ping">The ping.</param>
    /// <param name="tagCount">Tags in the game's network tag list.</param>
    /// <returns>The call.</returns>
    public static ActorContentBlock Spawn(Ping ping, int tagCount)
    {
        ArgumentNullException.ThrowIfNull(ping);
        BitWriter writer = new();
        writer.WriteBit(true);
        ping.Write(writer, tagCount);
        return Block(FunctionNames.ClientSpawnNewPing, writer, RpcDirection.Client);
    }

    /// <summary>A ping is gone.</summary>
    /// <param name="pingId">The ping.</param>
    /// <returns>The call.</returns>
    public static ActorContentBlock Remove(int pingId) => ById(FunctionNames.ClientRemovePing, pingId);

    /// <summary>A ping stays where it is from now on.</summary>
    /// <param name="pingId">The ping.</param>
    /// <returns>The call.</returns>
    public static ActorContentBlock Detach(int pingId) => ById(FunctionNames.ClientDetachPing, pingId);

    /// <summary>A player answered a ping, or takes their own off.</summary>
    /// <param name="pingId">The ping.</param>
    /// <param name="answer">The answer, a ping with a number of its own.</param>
    /// <param name="tagCount">Tags in the game's network tag list.</param>
    /// <returns>The call.</returns>
    public static ActorContentBlock Interact(int pingId, Ping answer, int tagCount)
    {
        ArgumentNullException.ThrowIfNull(answer);
        BitWriter writer = new();
        WriteId(writer, pingId);
        writer.WriteBit(true);
        answer.Write(writer, tagCount);
        return Block(FunctionNames.ClientInteractWithExistingPing, writer, RpcDirection.Client);
    }

    /// <summary>A ping's spoken line for a player outside the squad.</summary>
    /// <param name="ping">The dialogue ping.</param>
    /// <param name="tagCount">Tags in the game's network tag list.</param>
    /// <returns>The call.</returns>
    public static ActorContentBlock Dialogue(DialoguePing ping, int tagCount)
    {
        ArgumentNullException.ThrowIfNull(ping);
        BitWriter writer = new();
        writer.WriteBit(true);
        ping.Write(writer, tagCount);
        return Block(FunctionNames.ClientMakeDialogueOnlyPing, writer, RpcDirection.Client);
    }

    /// <summary>Where pings are now, for clients that do not have what they are attached to.</summary>
    /// <param name="places">The places.</param>
    /// <returns>The call.</returns>
    public static ActorContentBlock Places(IReadOnlyList<PingPlace> places)
    {
        ArgumentNullException.ThrowIfNull(places);
        if (places.Count is 0 or > MaxPlaces)
        {
            throw new ArgumentException($"A call holds 1 to {MaxPlaces} places", nameof(places));
        }

        BitWriter writer = new();
        writer.WriteBit(true);
        writer.WriteBits((uint)places.Count, 16);
        foreach (PingPlace place in places)
        {
            writer.WriteBits((uint)place.PingId, 32);
            PingWire.WriteVector(writer, place.Position);
            PingAnchor.Write(writer, place.Anchor);
        }

        return Block(FunctionNames.ClientUpdateBackupWorldPositions, writer, RpcDirection.Client);
    }

    /// <summary>A client's request, as its call.</summary>
    /// <param name="request">The request.</param>
    /// <param name="tagCount">Tags in the game's network tag list.</param>
    /// <returns>The call.</returns>
    public static ActorContentBlock Request(PingRequest request, int tagCount)
    {
        ArgumentNullException.ThrowIfNull(request);
        BitWriter writer = new();
        request.WriteParameters(writer, tagCount);
        return Block(request.Function, writer, RpcDirection.Server);
    }

    /// <summary>Reads the calls of a block sent to a client.</summary>
    /// <param name="block">The block.</param>
    /// <param name="tagCount">Tags in the game's network tag list.</param>
    /// <returns>The calls, in order.</returns>
    public static IReadOnlyList<PingCall> Read(ActorContentBlock block, int tagCount)
    {
        ArgumentNullException.ThrowIfNull(block);
        BitReader reader = new(block.Payload, block.PayloadBits);
        List<PingCall> calls = [];
        while (reader.Remaining > 0)
        {
            ActorFieldPayload payload = ActorFieldPayload.Read(reader, s_fields.Count);
            BitReader parameters = new(payload.Payload, payload.PayloadBits);
            string function = s_fields.FieldAt(payload.Index).RequireDirection(RpcDirection.Client).Name;
            PingCall call = function switch
            {
                FunctionNames.ClientSpawnNewPing => new PingCall(function, 0) { Ping = ReadPing(parameters, tagCount) },
                FunctionNames.ClientRemovePing or FunctionNames.ClientDetachPing => new PingCall(function, ReadId(parameters)),
                FunctionNames.ClientInteractWithExistingPing => new PingCall(function, ReadId(parameters)) { Ping = ReadPing(parameters, tagCount) },
                FunctionNames.ClientMakeDialogueOnlyPing => new PingCall(function, 0) { Dialogue = ReadDialogue(parameters, tagCount) },
                FunctionNames.ClientUpdateBackupWorldPositions => new PingCall(function, 0) { Places = parameters.ReadBit() ? ReadPlaces(parameters) : [] },
                _ => throw new InvalidPacketException("Not a ping call the server sends"),
            };
            calls.Add(parameters.Remaining == 0 ? call : throw new InvalidPacketException("Trailing ping call bits"));
        }

        return calls;
    }

    private static Ping ReadPing(BitReader reader, int tagCount) =>
        reader.ReadBit() ? Ping.Read(reader, tagCount) : throw new InvalidPacketException("Ping call without a ping");

    private static DialoguePing ReadDialogue(BitReader reader, int tagCount) =>
        reader.ReadBit() ? DialoguePing.Read(reader, tagCount) : throw new InvalidPacketException("Dialogue ping call without a ping");

    private static PingPlace[] ReadPlaces(BitReader reader)
    {
        int count = (int)reader.ReadBits(16);
        if (count > MaxPlaces)
        {
            throw new InvalidPacketException("Too many ping places");
        }

        PingPlace[] places = new PingPlace[count];
        for (int index = 0; index < count; index++)
        {
            places[index] = new PingPlace((int)(uint)reader.ReadBits(32), PingWire.ReadVector(reader), PingAnchor.Read(reader));
        }

        return places;
    }

    private static ActorContentBlock ById(string function, int pingId)
    {
        BitWriter writer = new();
        WriteId(writer, pingId);
        return Block(function, writer, RpcDirection.Client);
    }

    private static void WriteId(BitWriter writer, int pingId)
    {
        writer.WriteBit(true);
        writer.WriteBits((uint)pingId, 32);
    }

    private static int ReadId(BitReader reader) => reader.ReadBit() ? (int)(uint)reader.ReadBits(32) : 0;

    private static ActorContentBlock Block(string function, BitWriter parameters, RpcDirection direction)
    {
        NetField field = s_fields.Field(function).RequireDirection(direction);
        return ActorContentBlock.OfFields(s_fields.Count, new ActorFieldPayload(field.Index, parameters.ToArray(), parameters.Length));
    }
}

/// <summary>A ping call a client was sent.</summary>
/// <param name="Function">The client function's name.</param>
/// <param name="PingId">The ping that is detached, removed or answered; 0 for the other calls.</param>
public sealed record PingCall(string Function, int PingId)
{
    /// <summary>The new ping, or the answer.</summary>
    public Ping? Ping { get; init; }

    /// <summary>The dialogue-only ping for a player outside the squad.</summary>
    public DialoguePing? Dialogue { get; init; }

    /// <summary>Where pings are.</summary>
    public IReadOnlyList<PingPlace> Places { get; init; } = [];
}
