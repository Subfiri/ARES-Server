using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;
using Ares.Raid.Transport;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Onboarding;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Pings;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Players;

/// <summary>
/// What the client sends on its own actors: the input stream, the controller's start-up calls and reports (possession,
/// level visibility, squad profiles, surrender), the calls on the pawn (the downed player's give-up) and its components,
/// and the spectator manager's ready for the end of the round. Calls the server does not handle yet are counted by name.
/// </summary>
public sealed partial class PlayerChannels
{
    private const int TelemetryBitLimit = 256;
    private const ulong PathReference = 1;
    private const string TooEarly = "Actor traffic before the player actors opened";

    // Most levels a connection's reports are remembered of that the raid does not know.
    private const int MostUnknownLevels = 32;

    // A client names its copy of a placed level after the level's file, with the instance's id: longer than that is no such
    // name, and would not fit in a packet with the objects of the level.
    private const int LongestOwnSuffix = 64;

    private static readonly HashSet<string> s_startupCalls = new(StringComparer.Ordinal)
    {
        FunctionNames.ServerAcknowledgePossession,
        FunctionNames.ServerUpdateLevelVisibility,
        FunctionNames.ServerUpdateMultipleLevelsVisibility,
        FunctionNames.ServerShortTimeout,
        FunctionNames.ServerNotifyHasReplicatedPlayerState,
        FunctionNames.ServerNotifyHasReplicatedGameModeInfo,
        FunctionNames.ServerNotifyHasLoadedInitialLevels,
        FunctionNames.ServerSetPlayerInitAllAttributeSetsReplicated,
        FunctionNames.ServerSetPlayerInitClientIsListeningToAttributeSetRegistration,
        FunctionNames.ServerUpdateLoginResult,
        FunctionNames.ServerSendClientTelemetryInfo,
        FunctionNames.ServerSurrender,
        FunctionNames.ServerRequestSquadPlayersProfiles,
    };

    private ImmutableArray<string> _unknownLevels = [];
    private int _unknownLevelsTaken;

    /// <summary>The levels the client reported that the raid does not know and that were not taken yet, each once.</summary>
    /// <returns>A line for each: whose, and the level's package, with its file when that has another name.</returns>
    public IReadOnlyList<string> TakeUnknownLevels()
    {
        if (_unknownLevelsTaken == _unknownLevels.Length)
        {
            return [];
        }

        ImmutableArray<string> taken = _unknownLevels[_unknownLevelsTaken..];
        _unknownLevelsTaken = _unknownLevels.Length;
        return [.. taken.Select(level => $"player {_member.Id}: {level}")];
    }

    /// <inheritdoc />
    public void Receive(ChannelIo io, ChannelBunch bunch)
    {
        ArgumentNullException.ThrowIfNull(io);
        ArgumentNullException.ThrowIfNull(bunch);
        if (Array.FindIndex(_bindings, binding => binding.Channel == bunch.Channel) < 0)
        {
            // The client owns nothing but its controller, player state and character; it only sends channel bookkeeping for the
            // rest, which it gets after them.
            if (Phase < DeliveryPhase.ActorOpensPending)
            {
                throw new InvalidPacketException(TooEarly);
            }

            // Bookkeeping has no content. Content would be for something the server does not handle yet.
            if (bunch.PayloadBits > 0)
            {
                Count(string.Create(CultureInfo.InvariantCulture, $"channel:{bunch.Channel}"));
            }

            return;
        }

        if (bunch.Opened || bunch.CloseReason is not null || bunch.PackageExports || bunch.MustBeMapped || bunch.ReplicationPaused)
        {
            throw new InvalidPacketException("Unsupported actor channel traffic");
        }

        List<(string Function, Dictionary<string, object?> Parameters)> replies = [];
        foreach (ChannelBunch item in io.Receiver.Receive(bunch))
        {
            if (Phase < DeliveryPhase.ActorOpensPending)
            {
                throw new InvalidPacketException(TooEarly);
            }

            BitReader reader = new(item.Payload, item.PayloadBits);
            ulong actor = Array.Find(_bindings, binding => binding.Channel == item.Channel).Guid;
            if (actor == _player.Controller)
            {
                ReceiveControllerCalls(item, reader, replies);
            }
            else if (actor == _player.Pawn && CharacterOpened)
            {
                ReceivePawnCalls(item, reader);
            }
            else
            {
                throw new InvalidPacketException($"Unsupported calls on an owned actor: {string.Join(", ", Calls(Actor(actor).ClassPath, ActorContentBlock.Read(reader)).Take(8))}");
            }
        }

        RpcCodec calls = _raid.State.Replication.Calls(_raid.State.Objects(_mapped));
        foreach ((string function, Dictionary<string, object?> parameters) in replies)
        {
            io.Sender.Queue(Bunches.Actor(ChannelLayout.Controller, calls.Call(PlayerClasses.PlayerController.Class, function, parameters, RpcDirection.Client)));
        }

        while (Advance(io.Sender))
        {
        }
    }

    /// <inheritdoc />
    public bool ObserveDirect(int kind, byte[] payload)
    {
        if (kind != PendulumInput.DirectStreamKind)
        {
            return false;
        }

        // What waited comes first: read after newer input, its requests would count as old.
        double now = _raid.Clock();
        ReadDueInput(now);
        ReadInput(payload, now);
        return true;
    }

    // Reads the waiting input that the raid's clock has reached.
    private void ReadDueInput(double now)
    {
        while (_pace.TakeDue(ClientTime(now)) is { } due)
        {
            ReadInput(due, now);
        }
    }

    // The raid's clock as the clients saw it: theirs went on whenever it stood still.
    private double ClientTime(double now) => now + _raid.ClockPauses.Missed;

    // Reads an input payload, or lets it wait while its frames are ahead of the raid's clock.
    private void ReadInput(byte[] payload, double now)
    {
        try
        {
            if (_pace.Holds(payload, _input, ClientTime(now)))
            {
                return;
            }

            (uint? latest, IReadOnlyList<InteractionRequest> requests, IReadOnlyList<InventoryRequest> inventory) = _input.Read(payload, _pace.Needs);
            if (latest is { } frame && (InputFrame is null || frame > InputFrame))
            {
                InputFrame = frame;
                _pace.Start(frame, ClientTime(Phase < DeliveryPhase.PawnOpenPending ? now : _pawnSpawnedAt));
            }

            _requests.AddRange(requests);
            _inventoryRequests.AddRange(inventory);
            _weaponRequests.AddRange(_input.Weapons);
            foreach (WeaponInput weapon in _input.Weapons)
            {
                if (LatestWeaponInput is not { } current || weapon.Frame > current.Frame)
                {
                    LatestWeaponInput = weapon;
                }
            }
        }
        catch (InvalidPacketException error)
        {
            // Never let an undecoded input payload reject the channel traffic it rides with.
            InputDecodeFailures++;
            LastInputDecodeError = error.Message;
        }
    }

    // A package name with a folder, without the characters the engine refuses in one.
    [GeneratedRegex("""^(/[^/\\:*?"<>|' ,.&!~@#\p{C}]+){2,}\z""")]
    private static partial Regex PackagePattern();

    [GeneratedRegex("^[A-Za-z_0-9]{1,128}$")]
    private static partial Regex ComponentNamePattern();

    private void ReceiveControllerCalls(ChannelBunch item, BitReader reader, List<(string, Dictionary<string, object?>)> replies)
    {
        RpcCodec calls = _raid.State.Replication.Calls(_raid.State.Objects(_mapped));
        string controllerClass = PlayerClasses.PlayerController.Class;
        bool reliable = item.Sequence is not null;
        while (reader.Remaining > 0)
        {
            if (CharacterOpened && SkipComponentCalls(item, reader, _player.Controller))
            {
                continue;
            }

            foreach ((NetField field, ActorFieldPayload payload) in calls.ReadFields(controllerClass, ActorContentBlock.Read(reader), RpcDirection.Server))
            {
                string name = field.Name;
                switch (name)
                {
                    case FunctionNames.ServerUpdateCamera or FunctionNames.ServerSetSpectatorLocation:
                        // View telemetry: never applied to the server's character or camera.
                        if (payload.PayloadBits is < 1 or > TelemetryBitLimit)
                        {
                            throw new InvalidPacketException("Oversized view telemetry");
                        }

                        continue;
                    case FunctionNames.ServerCheckClientPossession:
                        // The client controls its character but was not restarted with it yet, and asks for the restart (sent
                        // unreliably, again and again): the restart ends the character's delivery.
                        continue;
                }

                if (!reliable)
                {
                    throw new InvalidPacketException($"Reliable call sent unreliably: {name}");
                }

                if (name == FunctionNames.SendInputDeviceChanged)
                {
                    // An optional input-device hint (a presence bit and the device); not used.
                    bool present = new BitReader(payload.Payload, payload.PayloadBits).ReadBit();
                    if (payload.PayloadBits != (present ? 3 : 1))
                    {
                        throw new InvalidPacketException("Unexpected input-device report");
                    }

                    continue;
                }

                if (!s_startupCalls.Contains(name))
                {
                    if (!CharacterOpened)
                    {
                        throw new InvalidPacketException($"Unsupported controller call: {name}");
                    }

                    Count($"controller:{name}");
                    continue;
                }

                // The other start-up calls are client reports and telemetry: accepted, not stored.
                Dictionary<string, object?> parameters = calls.ReadParameters(field, payload);
                switch (name)
                {
                    case FunctionNames.ServerRequestSquadPlayersProfiles:
                        IReadOnlyList<object?> requested = parameters[PropertyNames.TenancyUserIds] as IReadOnlyList<object?> ?? [];
                        replies.Add((FunctionNames.ClientReceiveSquadPlayersProfiles, ProfileParameters(_member.Profiles.IntersectBy(requested.OfType<TenancyUserId>(), profile => profile.TenancyUserId))));
                        break;
                    case FunctionNames.ServerNotifyHasLoadedInitialLevels:
                        _initialLevelsLoaded = true;
                        break;
                    case FunctionNames.ServerAcknowledgePossession:
                        ReceivePossession(parameters);
                        break;
                    case FunctionNames.ServerUpdateLevelVisibility:
                        ReceiveVisibility([parameters[PropertyNames.LevelVisibility]], replies);
                        break;
                    case FunctionNames.ServerUpdateMultipleLevelsVisibility:
                        ReceiveVisibility(parameters[PropertyNames.LevelVisibilities] as IReadOnlyList<object?> ?? [], replies);
                        break;
                    case FunctionNames.ServerSurrender when Phase == DeliveryPhase.Possessed:
                        // The game mode kills a surrendering player, up or downed, as any death: the raid is lost, the
                        // player's round ends as a defeat (the client returns to the main menu after it by itself) and
                        // the character stays as the player's body.
                        _surrenderToCommit = true;
                        break;
                    case FunctionNames.ServerSurrender:
                        throw new InvalidPacketException("Surrender before possession");
                }
            }
        }
    }

    private static Dictionary<string, object?> ProfileParameters(IEnumerable<CompactPlayerProfile> profiles) => new()
    {
        [PropertyNames.Profiles] = profiles.Cast<object?>().ToArray(),
    };

    // The raid's name of the level a client reports, or null for one the raid does not know. The Frigate's level has the name
    // the raid gave it where the raid had it loaded; a level the map places, as most maps do the Frigate's, has the name the
    // client first showed it under, which the raid names its objects by. So does a copy of a level the raid told the client to load.
    private string? KnownLevel(LevelVisibility report)
    {
        if (_raid.GameData.Map.LevelCopies.FirstOrDefault(copy => report.File == copy.Package || report.Package == LevelCopyNames.Package(copy)) is { } levelCopy)
        {
            return KnownUnderOneName(levelCopy.Package, report);
        }

        if (!_raid.GameData.Map.PlacedLevels.ContainsKey(report.File) && !(_raid.Frigate is { Placed: true } ship && report.File == ship.LevelFile))
        {
            return _raid.LevelPackages.Contains(report.Package) && (report.File == report.Package || IsShip(report)) ? report.Package : null;
        }

        return KnownUnderOneName(report.File, report);
    }

    // The map places the level once, so its copy keeps its name. The ids of its objects stay with that name: under another one the
    // client could not find them.
    private string? KnownUnderOneName(string level, LevelVisibility report)
    {
        if (report.Package.Length > level.Length + LongestOwnSuffix || (_placedLevelNames.TryGetValue(level, out string? name) && name != report.Package))
        {
            return null;
        }

        if (report.Visible)
        {
            _placedLevelNames = _placedLevelNames.SetItem(level, report.Package);
        }

        return level;
    }

    private bool IsShip(LevelVisibility report) =>
        _raid.Frigate is { } frigate && report.Package == frigate.LevelPackage && report.File == frigate.LevelFile;

    private void ReceiveVisibility(IReadOnlyList<object?> reports, List<(string, Dictionary<string, object?>)> replies)
    {
        HashSet<string> visible = new(_visibleLevels, StringComparer.Ordinal);
        foreach (object? item in reports)
        {
            if (item is not LevelVisibility report || !PackagePattern().IsMatch(report.Package) || !PackagePattern().IsMatch(report.File))
            {
                throw new InvalidPacketException("Visibility report without a level's name");
            }

            if (report.Transaction.Client)
            {
                // The client may show every level without server-synchronized streaming, and waits for the answer.
                replies.Add((FunctionNames.ClientAckUpdateLevelVisibility, new Dictionary<string, object?>
                {
                    [PropertyNames.PackageName] = NetworkName.Split(report.Package),
                    [PropertyNames.TransactionId] = report.Transaction,
                    [PropertyNames.ClientAckCanMakeVisible] = true,
                }));
            }

            if (KnownLevel(report) is not { } level)
            {
                NoteUnknownLevel(report);
            }
            else if (report.Visible)
            {
                visible.Add(level);
            }
            else
            {
                visible.Remove(level);
            }
        }

        if (!visible.SetEquals(_visibleLevels))
        {
            _visibleLevelsChangedAt = _raid.Clock();
            _visibleLevelsRevision++;
        }

        _visibleLevels = visible;
    }

    // A level the raid does not know has nothing the raid could show or hide, so the report changes nothing, as in the engine.
    private void NoteUnknownLevel(LevelVisibility report)
    {
        string level = report.File == report.Package ? report.Package : $"{report.Package} from {report.File}";
        if (_unknownLevels.Length < MostUnknownLevels && !_unknownLevels.Contains(level))
        {
            _unknownLevels = _unknownLevels.Add(level);
        }
    }

    // Calls on the possessed pawn and its components: emote and crafting calls, the downed player's give-up and what the film
    // of a new player's ambush tells are taken, the others (other predicted ability requests, component events) are decoded and counted, not applied yet.
    private void ReceivePawnCalls(ChannelBunch item, BitReader reader)
    {
        while (reader.Remaining > 0)
        {
            if (SkipComponentCalls(item, reader, _player.Pawn))
            {
                continue;
            }

            RpcCodec calls = _raid.State.Replication.Calls(_raid.State.Objects(_mapped));
            foreach ((NetField field, ActorFieldPayload payload) in calls.ReadFields(_raid.State.PawnClass, ActorContentBlock.Read(reader), RpcDirection.Server))
            {
                if (field.Name == FunctionNames.ServerForceSelfDeath)
                {
                    // The downed player held the give-up prompt: their character dies (a character that is not downed
                    // stays as it is).
                    _giveUpToCommit = true;
                }
                else if (!ReceiveAmbushCall(calls, field, payload))
                {
                    Count(field.Name);
                }
            }
        }
    }

    // Reads the next block when it targets one of the actor's components rather than the actor: the emote calls on the
    // character's emote component and ability system and those on its crafting, salvaging, repair and inventory components are taken,
    // its other ability calls counted; the controller's spectator manager, bullet proxy and ping manager calls and the calls
    // on the held items' objects (which live on the controller's channel, owned by the character) are handled; components the
    // server does not simulate yet (named by path) are counted by name. Returns false for the actor's own content.
    private bool SkipComponentCalls(ChannelBunch item, BitReader reader, ulong outer)
    {
        if (At(item, reader.Position + 1).ReadBit())
        {
            return false;
        }

        if (NetGuid.Read(At(item, reader.Position + 2)) == PathReference)
        {
            ClientSubobjectReference reference = ClientSubobjectReference.Read(reader);
            string name = reference.Name.TrimEnd('\0');
            if (reference.Outer != outer || !ComponentNamePattern().IsMatch(name))
            {
                throw new InvalidPacketException("Unsupported client component reference");
            }

            if (outer == _player.Controller && name == PlayerClasses.SpectatorManagerComponent)
            {
                ReceiveSpectatorCalls(reference.Content);
                return true;
            }

            if (outer == _player.Controller && name == BulletProxyCall.ComponentName)
            {
                ReceiveBulletCalls(reference.Content);
                return true;
            }

            if (outer == _player.Controller && name == PingRequest.ComponentName)
            {
                ReceivePingCalls(reference.Content);
                return true;
            }

            if (outer == _player.Pawn && name == EmoteProtocol.ComponentName)
            {
                ReceiveEmoteCalls(reference.Content);
                return true;
            }

            if (outer == _player.Pawn && FieldWorkClass(name) is { } fieldWork)
            {
                ReceiveFieldWorkCalls(fieldWork, reference.Content);
                return true;
            }

            Count($"path:{name}");
            return true;
        }

        StableSubobjectContent content = StableSubobjectContent.ReadFromClient(reader);
        if (content.Guid == _player.BulletProxy && outer == _player.Controller)
        {
            ReceiveBulletCalls(content.Content);
            return true;
        }

        if (outer == _player.Controller && content.Guid == _raid.State.PingManagerOf(_player))
        {
            ReceivePingCalls(content.Content);
            return true;
        }

        if ((outer == _player.Controller || outer == _player.Pawn) && _frames.ItemObjects?.FirstOrDefault(entry => entry.Value == content.Guid) is { Value: not 0 } held)
        {
            ReceiveItemCalls(held.Key, content.Content);
            return true;
        }

        if (content.Guid == _player.Emote && outer == _player.Pawn)
        {
            ReceiveEmoteCalls(content.Content);
            return true;
        }

        if (outer == _player.Pawn && FieldWorkClass(content.Guid) is { } component)
        {
            ReceiveFieldWorkCalls(component, content.Content);
            return true;
        }

        if (content.Guid != _player.AbilitySystem || outer != _player.Pawn)
        {
            Count($"subobject:{content.Guid}");
            return true;
        }

        ReceiveAbilityCalls(content.Content);
        return true;
    }

    // Calls on a held item's object: the client's cancel of the item's use ends it with the next input frame. Other calls
    // are counted.
    private void ReceiveItemCalls(Guid item, ActorContentBlock content)
    {
        foreach (string name in Calls(ClassPaths.ItemBase, content))
        {
            if (name == FunctionNames.ServerCancelUse)
            {
                _cancelledUse = item;
            }
            else
            {
                Count($"item:{name}");
            }
        }
    }

    // Hits the client's own bullet simulation reports on the controller's bullet proxy, named by path until the server
    // names the proxy to the client and by its id after.
    private void ReceiveBulletCalls(ActorContentBlock content) =>
        _bullets.Receive(_raid, _member.Id, content, calls => _raid.State.Replication.Calls(_raid.State.Objects(_mapped))
            .ReadFields(BulletProxyCall.ComponentClass, calls, RpcDirection.Server), _mapped);

    // Calls on the controller's spectator manager: the client says it is ready for the end of the round once its
    // end-of-round data is collected. Other calls are counted.
    private void ReceiveSpectatorCalls(ActorContentBlock content)
    {
        foreach (string name in Calls(ClassPaths.PioneerSpectatorManagerComponent, content))
        {
            if (name == FunctionNames.ServerReadyToSpectate && _departure.Transitioning)
            {
                _departure.Ready(_raid);
                _readyToSpectateToCommit = true;
            }
            else
            {
                Count($"spectator:{name}");
            }
        }
    }

    private static BitReader At(ChannelBunch item, long position)
    {
        BitReader reader = new(item.Payload, item.PayloadBits);
        reader.ReadBitArray(position);
        return reader;
    }

    private IEnumerable<string> Calls(string classPath, ActorContentBlock block) =>
        _raid.State.Replication.Calls(_raid.State.Objects(_mapped)).ReadFields(classPath, block, RpcDirection.Server).Select(call => call.Field.Name);

    // Names can hold what the client sent, so only so many are kept: calls by any further name are counted together.
    private void Count(string name)
    {
        string key = _ignoredCalls.ContainsKey(name) || _ignoredCalls.Count < MaxIgnoredCallNames ? name : OtherIgnoredCalls;
        _ignoredCalls[key] = _ignoredCalls.GetValueOrDefault(key) + 1;
    }
}
