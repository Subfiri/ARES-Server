using System.Globalization;
using Ares.Common.Game.Identity;
using Ares.Common.Game.Inventory;
using Ares.Common.Maps;
using Ares.Raid.Transport;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Plugins;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

// Plays one joined player against the world channels: acknowledges every packet at once and records the
// bunches the server sends.
internal sealed class ScriptedPlayer
{
    private const string MatchId = "0b7c6c7e-6a0e-4c43-9c1e-3f1b8a3f2d41";
    private const int Seed = 123456789;
    private const string Lighting = "Lighting.GreyMorning";

    private const int SenderSeed = 300;
    private const int ReceiverSeed = 500;

    private readonly double[] _now = [100.0];
    private int _packet = SenderSeed;
    private int _clientSequence = ReceiverSeed & (ChannelBunch.SequenceCount - 1);
    private int _pawnSequence = ReceiverSeed & (ChannelBunch.SequenceCount - 1);
    private ulong _focus;
    private Vector3D? _position;
    private (uint Frame, double At)? _firstInput;
    private readonly Dictionary<uint, (sbyte Forward, MovementButtons Buttons)> _movementInputs = [];
    private readonly Dictionary<uint, InventoryCommand> _inventoryInputs = [];
    private readonly Dictionary<(int Channel, int Sequence), ChannelBunch> _pieces = [];
    private readonly Dictionary<int, (int Packet, List<ChannelBunch> Pieces)> _unreliablePieces = [];
    private readonly Dictionary<uint, ulong> _weaponInputs = [];
    private readonly SortedDictionary<uint, (ulong Target, byte Change)> _equipInputs = [];
    private readonly Dictionary<uint, ulong> _useTargets = [];

    public ScriptedPlayer(IReadOnlyList<CompactPlayerProfile>? profiles = null, PlayerLoadout? loadout = null, LootSpawnRules? lootRules = null,
        MapCollision? collision = null, PlayerAppearance? appearance = null, IReadOnlyList<long>? party = null, RaidGameData? gameData = null,
        RoundConfiguration? condition = null, MapCollision? arrivals = null, RaidPlugins? plugins = null)
    {
        // Every socket gets a container by default, so the scripted raids always have the containers they search.
        gameData ??= TestGameData.Raid;
        Worlds = new RaidWorlds(gameData, () => _now[0], gameData.Map is { WorldName: GameNames.Maps.Dam, Onboarding: null } ? Lighting : null, () => Seed, lootRules ?? LootSpawnRules.EverySocket, collision,
            condition: condition, wallClock: () => _now[0] + ClockStoodStill, arrivals: arrivals,
            trees: collision is null || arrivals is not null ? null : RealMaps.SharedTrees(collision), plugins: plugins);
        Principal = new SessionPrincipal(42, MatchId);
        // The rest of the party brings nothing.
        IReadOnlyList<PlayerLoadout>? loadouts = loadout is null ? null
            : [loadout, .. (party ?? []).Where(id => id != loadout.UserId).Select(id => new PlayerLoadout(id, 0, []))];
        Worlds.Prepare(MatchId, party ?? [42], loadouts: loadouts, profiles: profiles, appearances: appearance is null ? null : [appearance]);
        Io = new ChannelIo(new ReliableSender(SenderSeed), new ReliableReceiver(ReceiverSeed));
        Channels = Start();
    }

    // Another party of one joining the raid of an earlier scripted player, or (reserved) a member of that player's party
    // connecting; both share its clock.
    public ScriptedPlayer(ScriptedPlayer host, long userId, PlayerLoadout? loadout = null, PlayerAppearance? appearance = null, bool reserved = false)
    {
        _now = host._now;
        Worlds = host.Worlds;
        Principal = new SessionPrincipal(userId, MatchId);
        if (!reserved)
        {
            Worlds.Join(MatchId, [userId], loadouts: loadout is null ? null : [loadout], appearances: appearance is null ? null : [appearance]);
        }

        Io = new ChannelIo(new ReliableSender(SenderSeed), new ReliableReceiver(ReceiverSeed));
        Channels = Start();
    }

    // How far the time of day is ahead of the raid's clock, which stood still while the machine slept.
    public double ClockStoodStill { get; set; }

    public SessionPrincipal Principal { get; }

    private UniqueNetId UniqueId => new(5, Principal.UserId.ToString(CultureInfo.InvariantCulture), "", false, false);

    public RaidWorlds Worlds { get; }

    public RaidWorld Raid => Worlds.Current!;

    /// <summary>The operator commands on the raid.</summary>
    public RaidOperator Operator => new(Raid);

    public RaidPlayer Member => Raid.Player(Principal.UserId)!;

    public WorldPlayer Player => Raid.State.Player(Principal);

    private PlayerChannels Start() => (PlayerChannels)Worlds.StartPlayer(Principal, new PlayerLogin(7, 0, UniqueId), Io);

    // The first door a press can open; Possess makes its cell visible.
    public Door Door => Raid.Doors.Doors.First(door => Raid.DoorStates.Usable(door.Index));

    // A door a press could open, in a cell that stays hidden.
    public Door HiddenDoor => Raid.Doors.Doors.Last(door => Raid.DoorStates.Usable(door.Index) && door.Cell != Door.Cell);

    public ChannelIo Io { get; }

    public PlayerChannels Channels { get; }

    public List<string> Trace { get; } = [];

    public List<ChannelBunch> Sent { get; } = [];

    /// <summary>The raid's clock.</summary>
    public double Now
    {
        get => _now[0];
        set => _now[0] = value;
    }

    // Whether the client reports the next packet as not received.
    public bool LoseNextPacket { get; set; }

    // More payload bits than most unreliable bunches have.
    private const int LargeBits = 4000;

    // How many of the next packets with a large unreliable bunch, or a large piece of one, never reach the client.
    public int LoseLargePackets { get; set; }

    /// <summary>Which way every input looks, in radians; the input's default when null.</summary>
    public double? Yaw { get; init; }

    /// <summary>
    /// How high above the feet the camera of every input is, in centimetres, and how far it looks down, in radians; the input's
    /// defaults when null.
    /// </summary>
    public (double Height, double Down)? Camera { get; init; }

    /// <summary>Which way the camera of every input looks, in radians, when that is not where the character does.</summary>
    public double? CameraYaw { get; init; }

    /// <summary>
    /// Where a client whose character moves as the raid has it is when it sends its next input, one frame after the last: that
    /// tick is not simulated yet. A client that reported where the raid has it now would hold its character back.
    /// </summary>
    public Vector3D NextPosition
    {
        get
        {
            CharacterState state = Channels.SimulatedCharacter!.Value;
            return new Vector3D(state.Position.X + (state.Velocity.X * PawnBlackboard.TickSeconds), state.Position.Y + (state.Velocity.Y * PawnBlackboard.TickSeconds),
                state.Position.Z + (state.Velocity.Z * PawnBlackboard.TickSeconds));
        }
    }

    public bool HoldAcknowledgements { get; set; }

    /// <summary>
    /// Something happens to the character that ends what it is using, at the raid's present time. A push starts with the next
    /// input the raid gets.
    /// </summary>
    /// <param name="what">stunned, pushed, downed or dead.</param>
    public void Suffer(string what) => Assert.True(what switch
    {
        "stunned" => Member.Electrification.Electrify(Raid.WorldSeconds(Now)),
        "pushed" => Shove(),
        "downed" => Member.Vitals.Down(),
        "dead" => Member.Vitals.Kill(PlayerDeathCause.Surrendered),
        _ => throw new ArgumentOutOfRangeException(nameof(what), what, null),
    });

    /// <summary>How often the client was told that its interaction ended unsuccessfully.</summary>
    public int InteractionsEnded
    {
        get
        {
            ChannelBunch ended = Bunches.Actor(ChannelLayout.Pawn, Raid.State.InteractorCall(Player, FunctionNames.ClientEndInteractionUnsuccessfullyImplementation).Write);
            return Sent.Count(bunch => bunch.Channel == ended.Channel && bunch.PayloadBits == ended.PayloadBits && bunch.Payload.AsSpan().SequenceEqual(ended.Payload));
        }
    }

    private bool Shove()
    {
        Assert.NotEmpty(TestGameData.Data.Movement.KnockbackLevels);
        Member.Shove(new Push(ForceMagnitude.Medium, new Vector3D(0, 1, 0)));
        return true;
    }

    public void AcknowledgeSent(bool received = true) =>
        Channels.Acknowledge(Io, new NotificationHeader(1, (_packet - 1) & PacketSequence.Mask, [received ? uint.MaxValue : 0]));

    // The client got everything but the last packet.
    public void AcknowledgeAllButLast() => Channels.Acknowledge(Io, new NotificationHeader(1, (_packet - 1) & PacketSequence.Mask, [uint.MaxValue - 1]));

    public void Flush(string label)
    {
        Trace.Add($"# {label}");
        while (Io.Sender.Select(Now, 8000) is { Count: > 0 } keys)
        {
            bool lost = LoseLargePackets > 0 && Io.Sender.Bunches(keys).Any(bunch => bunch is { Sequence: null, PayloadBits: > LargeBits });
            if (lost)
            {
                (LoseLargePackets, LoseNextPacket) = (LoseLargePackets - 1, true);
            }

            // What is reliable comes again; the tests see it at its first send.
            foreach (ChannelBunch bunch in Io.Sender.Bunches(keys).Where(bunch => !lost || bunch.Sequence is not null))
            {
                Receive(bunch);
                if (bunch is { Channel: 6, Opened: true })
                {
                    _spawnTimeOffset = Channels.TimeOffset ?? 0;
                }

                string close = bunch.CloseReason?.ToString(CultureInfo.InvariantCulture) ?? "None";
                Trace.Add($"{bunch.Channel}|{bunch.Sequence}|{(bunch.Opened ? 1 : 0)}|{close}|{(bunch.PackageExports ? 1 : 0)}|{(bunch.MustBeMapped ? 1 : 0)}|{bunch.PayloadBits}|{Convert.ToHexStringLower(bunch.Payload.AsSpan(0, (int)((bunch.PayloadBits + 7) / 8)))}");
            }

            Io.Sender.Sent(_packet, keys, Now);
            if (!HoldAcknowledgements)
            {
                Channels.Acknowledge(Io, new NotificationHeader(1, _packet, [LoseNextPacket ? uint.MaxValue - 1 : uint.MaxValue]));
            }

            LoseNextPacket = false;
            _packet = (_packet + 1) & PacketSequence.Mask;
        }
    }

    // Like the client, reads a split bunch once all its pieces are there; a small last piece can overtake the others.
    private void Receive(ChannelBunch bunch)
    {
        if (bunch.Piece is null)
        {
            Sent.Add(bunch);
            return;
        }

        if (bunch.Sequence is null)
        {
            ReceiveUnreliable(bunch);
            return;
        }

        _pieces[(bunch.Channel, bunch.Sequence!.Value)] = bunch;
        List<ChannelBunch> pieces = [bunch];
        while (pieces[0].Piece is { First: false })
        {
            if (Next(pieces[0], -1) is not { } before)
            {
                return;
            }

            pieces.Insert(0, before);
        }

        while (pieces[^1].Piece is { Last: false })
        {
            if (Next(pieces[^1], 1) is not { } after)
            {
                return;
            }

            pieces.Add(after);
        }

        foreach (ChannelBunch part in pieces)
        {
            _pieces.Remove((part.Channel, part.Sequence!.Value));
        }

        Sent.Add(Whole(pieces));
        return;

        ChannelBunch? Next(ChannelBunch part, int step) => _pieces.GetValueOrDefault((part.Channel, (part.Sequence!.Value + step) & (ChannelBunch.SequenceCount - 1)));
    }

    // The pieces of an unreliable split bunch count only when all of them arrive, in the same packet or the next one.
    private void ReceiveUnreliable(ChannelBunch bunch)
    {
        BunchPiece piece = bunch.Piece!.Value;
        bool begun = _unreliablePieces.Remove(bunch.Channel, out (int Packet, List<ChannelBunch> Pieces) earlier)
            && PacketSequence.Delta(_packet, earlier.Packet) is 0 or 1;
        if (LoseNextPacket || (!piece.First && !begun))
        {
            return;
        }

        List<ChannelBunch> pieces = piece.First ? [bunch] : [.. earlier.Pieces, bunch];
        if (piece.Last)
        {
            Sent.Add(Whole(pieces));
        }
        else
        {
            _unreliablePieces[bunch.Channel] = (_packet, pieces);
        }
    }

    private static ChannelBunch Whole(List<ChannelBunch> pieces) => pieces[^1] with
    {
        Payload = [.. pieces.SelectMany(part => part.Payload)],
        PayloadBits = pieces.Sum(part => part.PayloadBits),
        Opened = pieces[0].Opened,
        Piece = null,
    };

    // When the channels were serviced so far.
    public List<double> ServiceTimes { get; } = [];

    public void Service(double at)
    {
        Now = at;
        ServiceTimes.Add(at);
        Channels.Service(Io, at);
        Flush($"service {at.ToString("0.0", CultureInfo.InvariantCulture)}");
    }

    // A reliable call from the client on its controller channel.
    public void Call(string function, Dictionary<string, object?> parameters)
    {
        Channels.Receive(Io, ControllerCall(function, parameters));
        Channels.Commit();
    }

    public ChannelBunch ControllerCall(string function, Dictionary<string, object?> parameters, bool reliable = true)
    {
        WorldPlayer player = Player;
        RpcCodec calls = Raid.State.Replication.Calls(Raid.State.Objects([player.Controller, player.PlayerState, player.Pawn, Raid.State.GameState.Guid]));
        ActorContentBlock block = calls.Call(PlayerClasses.PlayerController.Class, function, parameters, RpcDirection.Server);
        BitWriter writer = new();
        block.Write(writer);
        if (!reliable)
        {
            return new ChannelBunch(2, writer.ToArray(), writer.Length);
        }

        _clientSequence = (_clientSequence + 1) & (ChannelBunch.SequenceCount - 1);
        return new ChannelBunch(2, writer.ToArray(), writer.Length) { Name = ChannelName.Actor, Sequence = _clientSequence };
    }

    // A reliable call from the client on its own character.
    public void PawnCall(string function, Dictionary<string, object?> parameters)
    {
        WorldPlayer player = Player;
        RpcCodec calls = Raid.State.Replication.Calls(Raid.State.Objects([player.Controller, player.PlayerState, player.Pawn, Raid.State.GameState.Guid]));
        ActorContentBlock block = calls.Call(Raid.State.PawnClass, function, parameters, RpcDirection.Server);
        BitWriter writer = new();
        block.Write(writer);
        _pawnSequence = (_pawnSequence + 1) & (ChannelBunch.SequenceCount - 1);
        Channels.Receive(Io, new ChannelBunch(ChannelLayout.Pawn, writer.ToArray(), writer.Length) { Name = ChannelName.Actor, Sequence = _pawnSequence });
        Channels.Commit();
    }

    // A reliable call from the client on a component of its controller (channel 2) or character (any other
    // channel) that the client names by path (the server has not replicated it); placeholder content unless given.
    public void ComponentCall(int channel, ulong outer, string component, ActorContentBlock? content = null)
    {
        Channels.Receive(Io, ComponentBunch(channel, outer, component, content));
        Channels.Commit();
    }

    // The bunch of such a call, for a test that receives it itself.
    public ChannelBunch ComponentBunch(int channel, ulong outer, string component, ActorContentBlock? content = null)
    {
        BitWriter writer = ComponentContent(outer, component, content);
        ref int sequence = ref channel == 2 ? ref _clientSequence : ref _pawnSequence;
        sequence = (sequence + 1) & (ChannelBunch.SequenceCount - 1);
        return new ChannelBunch(channel, writer.ToArray(), writer.Length) { Name = ChannelName.Actor, Sequence = sequence };
    }

    // What a client sends for a call on a component it names by path.
    public static BitWriter ComponentContent(ulong outer, string component, ActorContentBlock? content = null)
    {
        BitWriter writer = new();
        writer.WriteBit(false);
        writer.WriteBit(false);
        NetGuid.Write(writer, 1);
        writer.WriteByte(1);
        NetGuid.Write(writer, outer);
        writer.WriteString(component, 256);
        if (content is null)
        {
            writer.WritePacked(8);
            writer.WriteByte(0x5a);
        }
        else
        {
            writer.WritePacked(checked((uint)content.PayloadBits));
            writer.WriteBits(content.Payload, content.PayloadBits);
        }

        return writer;
    }

    // The item object blocks sent on the controller's channel, in order: every block that names its object's class and the
    // character as the owner (creations and updates alike), with the bunch it rode in.
    public List<(ChannelBunch Bunch, DynamicSubobjectContent Item)> ItemObjectBlocks()
    {
        List<(ChannelBunch, DynamicSubobjectContent)> found = [];
        foreach (ChannelBunch bunch in Sent.Where(bunch => bunch is { Channel: ChannelLayout.Controller, Opened: false, PackageExports: false, PayloadBits: > 2 }))
        {
            BitReader reader = new(bunch.Payload, bunch.PayloadBits);
            while (reader.Remaining > 0 && NamesItsClass(bunch, reader.Position))
            {
                DynamicSubobjectContent item = DynamicSubobjectContent.Read(reader);
                if (item.OuterGuid != Player.Pawn)
                {
                    break;
                }

                found.Add((bunch, item));
            }
        }

        return found;

        static bool NamesItsClass(ChannelBunch bunch, long position)
        {
            BitReader header = new(bunch.Payload, bunch.PayloadBits);
            header.ReadBitArray(position + 1);
            if (header.ReadBit())
            {
                return false;
            }

            NetGuid.Read(header);
            return !header.ReadBit() && !header.ReadBit();
        }
    }

    // A reliable call from the client on a component of its controller (channel 2) or character (any other channel) that
    // the server named to it, by its id.
    public void SubobjectCall(int channel, ulong guid, ActorContentBlock content)
    {
        BitWriter writer = new();
        writer.WriteBit(content.HasRepLayout);
        writer.WriteBit(false);
        NetGuid.Write(writer, guid);
        writer.WritePacked(checked((uint)content.PayloadBits));
        writer.WriteBits(content.Payload, content.PayloadBits);
        ref int sequence = ref channel == 2 ? ref _clientSequence : ref _pawnSequence;
        sequence = (sequence + 1) & (ChannelBunch.SequenceCount - 1);
        Channels.Receive(Io, new ChannelBunch(channel, writer.ToArray(), writer.Length) { Name = ChannelName.Actor, Sequence = sequence });
        Channels.Commit();
    }

    public void ReportVisible(params (string Package, bool Visible, bool Client)[] levels) =>
        Report(levels.Select((level, index) => new LevelVisibility(level.Package, level.Package, level.Visible, false, new VisibilityTransaction(index == 0 ? 1 : 0, level.Client))));

    // A level the client loaded from a file under another package name.
    public void ReportOwnCopy(string file, string package, bool visible = true) =>
        Report([new LevelVisibility(package, file, visible, false, new VisibilityTransaction(1, true))]);

    private void Report(IEnumerable<LevelVisibility> reports) =>
        Call(FunctionNames.ServerUpdateMultipleLevelsVisibility, new Dictionary<string, object?> { [PropertyNames.LevelVisibilities] = reports.Cast<object?>().ToArray() });

    public void Input(uint baseline, uint latest, ulong? press = null, ulong focus = 0, Vector3D? position = null, InventoryCommand? inventory = null, ulong weaponFlags = 0, sbyte? forward = null, int request = PendulumInput.PressRequest,
        MovementButtons buttons = MovementButtons.None)
    {
        if (forward is not null || buttons != MovementButtons.None)
        {
            _movementInputs[latest] = (forward ?? 0, buttons);
        }

        if (inventory is not null)
        {
            _inventoryInputs[latest] = inventory;
        }

        _weaponInputs[latest] = weaponFlags;
        _useTargets[latest] = ItemUseTarget;
        double now = Now;
        if (!CountsFramesTooFast)
        {
            _firstInput ??= (latest, now);
            Now = Math.Max(now, _firstInput.Value.At + ((latest - (double)_firstInput.Value.Frame - InputPace.SlackFrames) * PawnBlackboard.TickSeconds));
        }

        Channels.ObserveDirect(PendulumInput.DirectStreamKind, InputPayload(baseline, latest, press, (_focus, focus), (_position, position), _inventoryInputs, _weaponInputs, _movementInputs, request, _equipInputs, Yaw, Camera, MovingGround, CameraYaw, _useTargets));
        (_focus, _position) = (focus, position);
        Channels.Commit();
        Now = now;
    }

    /// <summary>
    /// Whether the client's frames may run ahead of the raid's clock. A test that plays many frames at once means the time they
    /// take to have passed: by default the clock is that far while the raid takes them.
    /// </summary>
    public bool CountsFramesTooFast { get; init; }

    /// <summary>What the client's frames say of an object under the character that can move, by frame.</summary>
    public Dictionary<uint, ReportedGround> MovingGround { get; } = [];

    /// <summary>The character in front of the player that the inputs from now on name for the healing item in hand; 0 for none.</summary>
    public ulong ItemUseTarget { get; set; }

    /// <summary>From <paramref name="frame"/> on, the input names <paramref name="target"/> as the item wanted in hand, like the client's equip requests.</summary>
    public void Equip(uint frame, ulong target, byte change) => _equipInputs[frame] = (target, change);

    public static byte[] InventoryPayload(uint baseline, uint latest, InventoryCommand command) =>
        InputPayload(baseline, latest, null, (0, 0), (null, null), new Dictionary<uint, InventoryCommand> { [latest] = command });

    // Frames that ask for nothing.
    public static byte[] StandingPayload(uint baseline, uint latest) => InputPayload(baseline, latest, null, (0, 0), (null, null), []);

    // The client's input history: a header and the last frames, every slot at its descriptor default
    // (the new frames optionally report a position and focus a button, and the latest frame optionally presses one).
    private static byte[] InputPayload(uint baseline, uint latest, ulong? press, (ulong Baseline, ulong Latest) focus, (Vector3D? Baseline, Vector3D? Latest) reported, Dictionary<uint, InventoryCommand> inventory,
        Dictionary<uint, ulong>? weapons = null, Dictionary<uint, (sbyte Forward, MovementButtons Buttons)>? movement = null, int request = PendulumInput.PressRequest,
        SortedDictionary<uint, (ulong Target, byte Change)>? equips = null, double? yaw = null, (double Height, double Down)? camera = null,
        Dictionary<uint, ReportedGround>? grounds = null, double? cameraYaw = null, Dictionary<uint, ulong>? useTargets = null)
    {
        BitWriter writer = new();
        writer.WriteBit(true);
        writer.WriteBounded(baseline, PendulumFrames.BaselineRange);
        PendulumFrames.WriteRelative(writer, latest, baseline);
        Dictionary<int, PendulumSlot> previous = baseline == 0 ? [] : Slots(baseline);
        for (uint frame = Math.Max(baseline + 1, Math.Max(latest, 2) - 2); frame <= latest; frame++)
        {
            Dictionary<int, PendulumSlot> current = Slots(frame);
            PendulumCodec.Input.WriteFrame(writer, current.Values, previous);
            previous = current;
        }

        return writer.ToArray();

        Dictionary<int, PendulumSlot> Slots(uint frame)
        {
            Dictionary<int, PendulumSlot> slots = [];
            int position = 0;
            for (int slot = 0; slot < PendulumInput.SlotDescriptors.Count; slot++)
            {
                int descriptor = PendulumInput.SlotDescriptors[slot];
                byte[] value = PendulumCodec.Default.DefaultValue(descriptor);
                switch (slot)
                {
                    case InventoryInput.Slot when inventory.TryGetValue(frame, out InventoryCommand? command):
                        value = PendulumCodec.Default.Value(descriptor, [
                            new PendulumIntegerValue(InventoryInput.CommandField, (ulong)command.Type),
                            new PendulumIntegerValue(InventoryInput.FromContainerField, (uint)command.From.Parent.Id ^ 0x80000000U),
                            new PendulumIntegerValue(InventoryInput.ToContainerField, (uint)command.To.Parent.Id ^ 0x80000000U),
                            new PendulumIntegerValue(InventoryInput.AmountField, (uint)command.Amount ^ 0x80000000U),
                            new PendulumIntegerValue(InventoryInput.FromRevisionField, command.From.Parent.Revision),
                            new PendulumIntegerValue(InventoryInput.ToRevisionField, command.To.Parent.Revision),
                            new PendulumIntegerValue(InventoryInput.FromSlotField, command.From.Index),
                            new PendulumIntegerValue(InventoryInput.ToSlotField, command.To.Index),
                        ]);
                        break;
                    case PendulumInput.InteractionSlot:
                        List<PendulumValue> claim = [new PendulumIntegerValue(PendulumInput.InteractionFocusField, frame == baseline ? focus.Baseline : focus.Latest)];
                        if (press is { } target && frame == latest)
                        {
                            claim.Add(new PendulumIntegerValue(PendulumInput.InteractionRequestField, (ulong)request));
                            claim.Add(new PendulumIntegerValue(PendulumInput.InteractionTargetField, target));
                        }

                        value = PendulumCodec.Default.Value(descriptor, claim);
                        break;
                    case PendulumInput.MovementSlot when movement is not null && movement.TryGetValue(frame, out (sbyte Forward, MovementButtons Buttons) move):
                        value = PendulumCodec.Default.Value(descriptor, [
                            new PendulumIntegerValue(PendulumInput.ForwardField, (ulong)(move.Forward + PendulumInput.MovementAxisBias)),
                            new PendulumIntegerValue(PendulumInput.RightField, PendulumInput.MovementAxisBias),
                            new PendulumIntegerValue(PendulumInput.MovementFlagsField, (ulong)move.Buttons),
                        ]);
                        break;
                    case PendulumInput.ControlRotationSlot when yaw is not null || camera is not null:
                        PendulumQuaternionField rotation = (PendulumQuaternionField)PendulumRegistry.Descriptors[descriptor].Fields[PendulumInput.ControlRotationField];
                        value = PendulumCodec.Default.Value(descriptor, [new PendulumQuaternionValue(PendulumInput.ControlRotationField, camera is { } looks
                            ? PendulumRotations.FromRotation(yaw ?? 0, -looks.Down, 0, rotation)
                            : PendulumRotations.FromYaw(yaw ?? 0, rotation))]);
                        break;
                    case PendulumInput.PositionSlot when (frame == baseline ? reported.Baseline : reported.Latest) is { } at:
                        value = PendulumCodec.Default.Value(descriptor, [
                            Quantized(descriptor, PendulumInput.PositionXField, at.X),
                            Quantized(descriptor, PendulumInput.PositionYField, at.Y),
                            Quantized(descriptor, PendulumInput.PositionZField, at.Z),
                            .. camera is { } eyes ? Eyes(descriptor, eyes.Height, cameraYaw ?? yaw ?? 0, -eyes.Down) : [],
                        ]);
                        break;
                }

                if (slot == WeaponProtocol.InputSlot && weapons is not null && weapons.TryGetValue(frame, out ulong flags))
                {
                    PendulumCodec.Apply(PendulumRegistry.Descriptors[descriptor].Fields, value,
                        [new PendulumIntegerValue(WeaponProtocol.InputFlagsField, flags)]);
                }

                if (slot == WeaponProtocol.InputSlot && useTargets?.GetValueOrDefault(frame) is > 0 and var usedOn)
                {
                    PendulumCodec.Apply(PendulumRegistry.Descriptors[descriptor].Fields, value, [new PendulumIntegerValue(ItemUseProtocol.InputTargetField, usedOn)]);
                }

                if (slot == WeaponProtocol.InputSlot && equips?.LastOrDefault(entry => entry.Key <= frame) is { Key: > 0 } equip)
                {
                    PendulumCodec.Apply(PendulumRegistry.Descriptors[descriptor].Fields, value,
                        [new PendulumIntegerValue(WeaponProtocol.InputEquipTargetField, equip.Value.Target),
                            new PendulumIntegerValue(WeaponProtocol.InputEquipChangeField, equip.Value.Change)]);
                }

                if (slot is PendulumInput.PositionSlot or PendulumInput.MovementSlot && grounds?.TryGetValue(frame, out ReportedGround ground) == true)
                {
                    PendulumCodec.Apply(PendulumRegistry.Descriptors[descriptor].Fields, value, slot == PendulumInput.MovementSlot
                        ? [new PendulumIntegerValue(PendulumInput.MovementObjectField, ground.Object)]
                        : [
                            new PendulumIntegerValue(PendulumInput.PlatformTimeField, (ulong)Math.Round(ground.PoseTime / PendulumInput.PlatformTimeRange * ((1 << 30) - 1))),
                            new PendulumIntegerValue(PendulumInput.PlatformYawField, (ulong)Math.Round(32768 + (ground.Yaw * 65536 / 360))),
                        ]);
                }

                int size = (value.Length + 255) / 256;
                slots[slot] = new PendulumSlot(slot, position, size, descriptor, value);
                position += size;
            }

            return slots;
        }
    }

    // The state the character opens with: the spawn frame inside the pawn's opening bunch.
    public Dictionary<int, PendulumSlot> SpawnState => new(PawnBlackboardFrames.State(TestGameData.Data, PawnBlackboardFrames.FirstTick,
        new PawnMotion(Member.Spawn.Location, Yaw: Member.Spawn.Yaw * Math.PI / 180), 0, Member.Inventory.InitialBlackboard,
        Member.Weapons.Variables(PawnBlackboardFrames.FirstTick), _spawnTimeOffset));

    // The time offset of the spawn frame, kept when the character's opening bunch is sent.
    private long _spawnTimeOffset;

    public (uint Baseline, uint Latest) LastFrameNumbers { get; private set; }

    // The one pawn blackboard frame on a character's channel (the player's own by default) among the bunches sent
    // since the last clear, decoded against the state of the frame before it (empty for a full frame) with the codec
    // the receiving client uses (the owner's by default); its baseline and frame numbers are kept in LastFrameNumbers.
    public Dictionary<int, PendulumSlot> PawnFrame(Dictionary<int, PendulumSlot> previous, int channel = 6, PendulumCodec? codec = null)
    {
        ChannelBunch bunch = Assert.Single(Sent, item => item.Channel == channel && (item.Payload[0] & 3) == 2);
        ActorContentBlock block = ActorContentBlock.Read(new BitReader(bunch.Payload, bunch.PayloadBits));
        NetFieldTable fields = Raid.State.Replication.Calls().Fields(Raid.State.PawnClass);
        ActorFieldPayload payload = ActorFieldPayload.Read(new BitReader(block.Payload, block.PayloadBits), fields.Count);
        Assert.Equal(PropertyNames.BlackBoardReplicationPtr, fields.FieldAt(payload.Index).Name);
        BitReader reader = new(payload.Payload, payload.PayloadBits);
        Assert.True(reader.ReadBit());
        BlackboardUpdateHeader header = BlackboardUpdate.ReadHeader(reader);
        Assert.Equal(previous.Count == 0, header.Reset);
        LastFrameNumbers = (header.Baseline, header.Latest);
        // Like the client, read the body with the field set the header names.
        PendulumCodec decoder = header.Fields == PendulumFieldFlags.Others ? PendulumCodec.Others : PendulumCodec.Default;
        Assert.Same(codec ?? PendulumCodec.Default, decoder);
        Assert.Equal(decoder.Fields, header.Fields);
        Dictionary<int, PendulumSlot> result = decoder.ReadFrame(reader, previous);
        Assert.Equal(0, reader.Remaining);
        return result;
    }

    private static PendulumIntegerValue Quantized(int descriptor, int field, double world, double range = PawnBlackboard.PositionRange)
    {
        PendulumScalarField scalar = (PendulumScalarField)PendulumRegistry.Descriptors[descriptor].Fields[field];
        return new PendulumIntegerValue(field, (ulong)Math.Round((world + range) * (scalar.Maximum - 1) / (2 * range)));
    }

    // A camera straight above the feet.
    private static PendulumValue[] Eyes(int descriptor, double height, double yaw, double pitch) =>
    [
        new PendulumQuaternionValue(PendulumInput.CameraRotationField, PendulumRotations.FromRotation(yaw, pitch, 0,
            (PendulumQuaternionField)PendulumRegistry.Descriptors[descriptor].Fields[PendulumInput.CameraRotationField])),
        Quantized(descriptor, PendulumInput.CameraPositionXField, 0, PendulumInput.CameraPositionRange),
        Quantized(descriptor, PendulumInput.CameraPositionXField + 1, 0, PendulumInput.CameraPositionRange),
        Quantized(descriptor, PendulumInput.CameraPositionXField + 2, height, PendulumInput.CameraPositionRange),
    ];

    // Join, possession, the map and the usable door's cell visible, and the first input frames, up to the given one.
    // Joins up to the first input, which arrives some seconds after the client got its character.
    public void Possess(uint latest = 30, double after = 0)
    {
        Flush("start");
        Call(FunctionNames.ServerNotifyHasLoadedInitialLevels, []);
        Flush("initial levels loaded");
        Call(FunctionNames.ServerAcknowledgePossession, new Dictionary<string, object?> { [PropertyNames.P] = Player.Pawn });
        ReportVisible((Raid.GameData.Map.MapPackage, true, true), (Door.Cell, true, false));
        Flush("possession and visibility");
        Now += after;
        Input(0, latest);
    }

    /// <summary>Frames sent until the held items are linked: spawn, first input, filled containers, item links.</summary>
    public const int SettledFrames = 4;

    // Standing inputs from the given frame until the first input frame, the filled containers and the linked held
    // items are delivered; returns the next input frame and service time.
    public (uint Frame, double At) Settle(uint frame, double at, Vector3D? position = null)
    {
        for (int step = 0; step < 10 && Channels.BlackboardFrames < SettledFrames; step++)
        {
            Input(frame, frame + 3, position: position ?? Member.Spawn.Location);
            Service(at);
            (frame, at) = (frame + 3, at + 0.1);
        }

        Assert.Equal(SettledFrames, Channels.BlackboardFrames);
        return (frame, at);
    }
}
