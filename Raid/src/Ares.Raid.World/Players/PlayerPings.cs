using Ares.Raid.Transport;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Pings;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Pings;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The pings of the player's squad (<see cref="WorldPings"/>) as calls on the ping manager of the player's controller, and
/// the player's own requests on it. The client is given a ping once it has the character of its maker, without which it
/// would take the ping off again; one that joins late gets the pings that are still there. What a ping is on is named only
/// to a client that has it. Any other gets the ping's place, which is sent again from time to time.
/// </summary>
internal sealed class PlayerPings : IPlayerFamily
{
    /// <summary>Seconds between the places of pings that follow something, as in the game.</summary>
    private const double PlacesInterval = 4;

    // The client takes off the pings of characters outside its squad, which it looks at once a second: a squadmate it was just
    // given counts from then on.
    private const double SquadmateSettles = 1;

    // How often the squadmates' characters are looked for.
    private const double MeetInterval = 0.5;

    // Requests kept from one packet; the raid takes fewer.
    private const int MostRequests = 16;

    // Calls that did not decode kept with their bits.
    private const int MostUndecoded = 4;

    private List<PingRequest> _requests = [];
    private List<ShownPing> _shown = [];
    private HashSet<int> _heard = [];
    private List<string> _undecoded = [];
    private Dictionary<long, (int Opening, double Since)> _known = [];

    // The components the client was named, by the opening of the character they are of.
    private Dictionary<(ulong Component, int Opening), ReliableKey> _named = [];
    private double _placesAt;
    private double _metAt = double.NegativeInfinity;

    /// <summary>The pings this client has.</summary>
    public IReadOnlyList<int> Shown => [.. _shown.Select(shown => shown.Ping.Id)];

    /// <summary>
    /// The first calls that did not decode, each with its function, why it did not, and its bits in hexadecimal: enough to find
    /// out later what the client sent.
    /// </summary>
    public IReadOnlyList<string> Undecoded => _undecoded;

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerPings copy = (PlayerPings)MemberwiseClone();
        copy._requests = [.. _requests];
        copy._shown = [.. _shown];
        copy._heard = [.. _heard];
        copy._undecoded = [.. _undecoded];
        copy._known = new Dictionary<long, (int Opening, double Since)>(_known);
        copy._named = new Dictionary<(ulong Component, int Opening), ReliableKey>(_named);
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => false;

    /// <summary>Reads the calls of one block on the ping manager. What does not decode is left out, never held against the client.</summary>
    /// <param name="calls">The block's calls.</param>
    /// <param name="tagCount">Tags in the game's network tag list.</param>
    /// <returns>The calls that were left out, as names to count them by.</returns>
    public IReadOnlyList<string> Receive(IReadOnlyList<(NetField Field, ActorFieldPayload Payload)> calls, int tagCount)
    {
        List<string> dropped = [];
        foreach ((NetField field, ActorFieldPayload payload) in calls)
        {
            try
            {
                PingRequest request = PingRequest.Read(field.Name, payload, tagCount);
                if (_requests.Count < MostRequests)
                {
                    _requests.Add(request);
                }
                else
                {
                    dropped.Add($"ping:{field.Name}:too-many");
                }
            }
            catch (InvalidPacketException error)
            {
                if (_undecoded.Count < MostUndecoded)
                {
                    _undecoded.Add($"{field.Name} ({error.Message}) {payload.PayloadBits}b {Convert.ToHexString(payload.Payload)}");
                }

                dropped.Add($"ping:{field.Name}:undecoded");
            }
        }

        return dropped;
    }

    /// <summary>Hands the requests to the raid (the packet was accepted).</summary>
    /// <param name="player">The player's channels.</param>
    /// <param name="view">What the client looks at.</param>
    /// <param name="now">Raid clock.</param>
    /// <returns>The requests nothing came of, as names to count them by.</returns>
    public IReadOnlyList<string> Commit(IPlayerChannelsContext player, CameraView? view, double now)
    {
        if (_requests.Count == 0)
        {
            return [];
        }

        // Taken before they are handled: when one fails, the next packet must not repeat it.
        List<PingRequest> requests = _requests;
        _requests = [];
        return [.. requests.Select(request => Take(player, request, view, now)).OfType<string>()];
    }

    // Handles a request; returns the name to count it by when nothing came of it.
    private static string? Take(IPlayerChannelsContext player, PingRequest request, CameraView? view, double now)
    {
        string? problem = player.Phase < DeliveryPhase.Possessed ? "too-early" : player.Raid.Pings.Take(player, request, view, now);
        return problem is null ? null : $"ping:{request.Function}:{problem}";
    }

    /// <summary>Drops the requests of a player who is out of the raid.</summary>
    public void Forget() => _requests = [];

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (player.Phase < DeliveryPhase.Possessed)
        {
            return;
        }

        Meet(player, sender, now);
        WorldPings pings = player.Raid.Pings;
        if (_shown.Count == 0 && pings.Active.Count == 0)
        {
            return;
        }

        RaidPing[] squad = [.. pings.Active.Where(ping => player.Raid.AreFriends(ping.Owner, player.Member.Id))];
        RaidPing[] global = [.. pings.Active.Where(ping => !player.Raid.AreFriends(ping.Owner, player.Member.Id)
            && (ping.Broadcast == PingBroadcast.Global || ping.Answers.Any(answer => answer.Broadcast == PingBroadcast.Global)))];
        if ((_shown.Count == 0 && squad.Length == 0 && global.Length == 0) || !Named(sender, player.Raid.State.PingManagerOf(player.Player), 0, () => player.Raid.State.PingManagerExports(player.Player)))
        {
            return;
        }

        PingCallSink calls = new(player, sender);
        SendDialogue(player, calls, pings, global);
        foreach (ShownPing gone in _shown.Where(shown => shown.Ping.Ended))
        {
            if (gone.Ping.Removal is { } removal)
            {
                Answer(player, calls, gone.Ping, removal);
            }

            calls.Send(PingCalls.Remove(gone.Ping.Id));
        }

        _shown.RemoveAll(shown => shown.Ping.Ended);
        foreach (RaidPing ping in squad.Where(ping => !_shown.Exists(shown => shown.Ping == ping)))
        {
            if (!Knows(player, ping.Owner, now) || !Anchor(player, sender, ping, out PingAnchor? anchor))
            {
                continue;
            }

            calls.Send(PingCalls.Spawn(Content(player, ping, anchor), calls.TagCount));
            _shown.Add(new ShownPing(ping, 0, ping.Detached));
        }

        for (int index = 0; index < _shown.Count; index++)
        {
            _shown[index] = Update(player, calls, _shown[index]);
        }

        SendPlaces(player, sender, calls, now);
    }

    private static ShownPing Update(IPlayerChannelsContext player, PingCallSink calls, ShownPing shown)
    {
        RaidPing ping = shown.Ping;
        foreach (PingAnswer answer in ping.Answers.Where(answer => answer.Id > shown.LastAnswer).OrderBy(answer => answer.Id))
        {
            Answer(player, calls, ping, answer);
            shown = shown with { LastAnswer = answer.Id };
        }

        if (!ping.Detached || shown.Detached)
        {
            return shown;
        }

        calls.Send(PingCalls.Detach(ping.Id));
        return shown with { Detached = true };
    }

    // The places of the pings that follow something. A client heeds none for a ping its maker has to see the target of.
    private void SendPlaces(IPlayerChannelsContext player, ReliableSender sender, PingCallSink calls, double now)
    {
        if (now - _placesAt < PlacesInterval)
        {
            return;
        }

        _placesAt = now;
        List<PingPlace> places = [];
        foreach (RaidPing ping in _shown.Select(shown => shown.Ping).Where(ping => ping is { Detached: false, Look.RequiresSight: false }).Take(PingCalls.MaxPlaces))
        {
            if (Anchor(player, sender, ping, out PingAnchor? anchor))
            {
                places.Add(new PingPlace(ping.Id, ping.Position, anchor));
            }
        }

        if (places.Count > 0)
        {
            calls.Send(PingCalls.Places(places));
        }
    }

    // Whether the client has a squadmate's character and has had the time to count it to the squad.
    private bool Knows(IPlayerChannelsContext player, long owner, double now)
    {
        if (owner == player.Member.Id)
        {
            return true;
        }

        return _known.TryGetValue(owner, out (int Opening, double Since) known) && now - known.Since >= SquadmateSettles && player.CharacterOpening(owner) == known.Opening;
    }

    // Notes since when the client has each squadmate's character, before any of them pings. While a character is closed, as
    // when its player connects again, the client takes that player's pings off: they are sent again once it is back.
    private void Meet(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (now - _metAt < MeetInterval)
        {
            return;
        }

        _metAt = now;
        foreach (WorldPlayer mate in player.Raid.State.Squadmates(player.Player))
        {
            long id = mate.Principal.UserId;
            if (player.CharacterOpening(id) is not { } opening || (_known.TryGetValue(id, out (int Opening, double Since) known) && known.Opening == opening))
            {
                continue;
            }

            _known[id] = (opening, now);
            foreach (ShownPing shown in _shown.Where(shown => shown.Ping.Owner == id))
            {
                new PingCallSink(player, sender).Send(PingCalls.Remove(shown.Ping.Id));
            }

            _shown.RemoveAll(shown => shown.Ping.Owner == id);
        }
    }

    // What a ping is attached to for this client: nothing when it lacks the target. False while the target's component is
    // still on its way to the client.
    private bool Anchor(IPlayerChannelsContext player, ReliableSender sender, RaidPing ping, out PingAnchor? anchor)
    {
        anchor = null;
        if (ping.Detached || ping.Look.Follows is not { } target)
        {
            return true;
        }

        switch (target)
        {
            case { Arc: { } arc }:
                anchor = player.HasArc(arc.Index) ? new PingAnchor(new NetObjectReference(arc.Guid), ping.Look.Part) : null;
                return true;
            case { Pickup: { } pickup }:
                anchor = player.HasPickup(pickup) ? new PingAnchor(new NetObjectReference(player.Raid.Pickups.All[pickup].RootCollider)) : null;
                return true;
            case { Player: { } id } when player.Raid.State.FindPlayer(id) is { } pinged && (id == player.Member.Id ? 0 : player.CharacterOpening(id)) is { } opening:
                (ObjectExports Exports, ulong Guid) mesh = player.Raid.State.MeshExports(pinged);
                anchor = new PingAnchor(new NetObjectReference(mesh.Guid));
                return Named(sender, mesh.Guid, opening, () => mesh);
            default:
                return true;
        }
    }

    // Whether the client has a component's name; the first time, it is sent.
    private bool Named(ReliableSender sender, ulong component, int opening, Func<(ObjectExports Exports, ulong Guid)> exports)
    {
        if (_named.TryGetValue((component, opening), out ReliableKey key))
        {
            return !sender.Pending(key);
        }

        (ObjectExports names, ulong named) = exports();
        _named[(named, opening)] = sender.Queue(Bunches.Exports(names, [named]));
        return false;
    }

    private static Ping Content(IPlayerChannelsContext player, RaidPing ping, PingAnchor? anchor)
    {
        PingLook look = ping.Look;
        WorldPlayer maker = player.Raid.State.FindPlayer(ping.Owner)!;
        return Made(player, ping.Id, maker, look.Intent, ping.Position, ping.Broadcast) with
        {
            Normal = look.Normal,
            Information = look.Information,
            Anchor = anchor,
            RequiresSight = look.RequiresSight,
            AttachedLimit = look.AttachedLimit,
            Detached = ping.Detached && look.Follows is not null,
            Tags = [.. look.Tags.Select(player.Raid.GameData.Data.GameplayTags.Find).OfType<NetGameplayTag>()],
            OnWreck = look.OnWreck,
            OnStranger = look.OnStranger,
            VerticalOffset = look.VerticalOffset,
            FollowsPlace = look.FollowsPlace,
        };
    }

    // An answer is a ping of its own that shows nothing.
    private static void Answer(IPlayerChannelsContext player, PingCallSink calls, RaidPing ping, PingAnswer answer)
    {
        if (player.Raid.State.FindPlayer(answer.Player) is not { } from || (answer.Player != player.Member.Id && !player.Mapped(from.Pawn)))
        {
            return;
        }

        Ping content = Made(player, answer.Id, from, answer.Intent, ping.Position, answer.Broadcast) with { IsReply = PingIntents.IsReply(answer.Intent) };
        calls.Send(PingCalls.Interact(ping.Id, content, calls.TagCount));
    }

    // Sends global ping lines once to nearby players outside the squad who have the speaker mapped.
    private void SendDialogue(IPlayerChannelsContext player, PingCallSink calls, WorldPings pings, RaidPing[] global)
    {
        if (_heard.Count > 0)
        {
            _heard.RemoveWhere(id => !pings.Active.Any(ping => ping.Id == id || ping.Answers.Any(answer => answer.Id == id)));
        }

        foreach (RaidPing ping in global)
        {
            if (ping.Broadcast == PingBroadcast.Global)
            {
                Say(player, calls, ping, ping.Id, ping.Owner, ping.Look.Intent);
            }

            foreach (PingAnswer answer in ping.Answers.Where(answer => answer.Broadcast == PingBroadcast.Global).OrderBy(answer => answer.Id))
            {
                Say(player, calls, ping, answer.Id, answer.Player, answer.Intent);
            }
        }
    }

    // Sends the line of a ping, or of an answer to it, unless the player heard it already or does not have who says it. An
    // answer's line says what the ping is on too.
    private void Say(IPlayerChannelsContext player, PingCallSink calls, RaidPing ping, int id, long speaker, PingIntent intent)
    {
        if (_heard.Contains(id) || player.Raid.State.FindPlayer(speaker) is not { } from || !player.Mapped(from.Pawn))
        {
            return;
        }

        IEnumerable<string> tags = ping.Look.Tags.Append(GameNames.PingTags.Global);
        if (PingIntents.DialogueItemTag(intent) is { } asked)
        {
            tags = tags.Append(asked);
        }

        DialoguePing line = new(
            id,
            player.Raid.GameData.Data.GameplayTags.Find(PingIntents.DialogueIntentTag(intent)),
            ping.Look.Information.ObjectTag ?? ping.Look.Information.DialogueTag,
            ping.Position,
            from.Pawn,
            HeardTarget(player, ping),
            from.Squad,
            [.. tags.Select(player.Raid.GameData.Data.GameplayTags.Find).OfType<NetGameplayTag>()]);
        calls.Send(PingCalls.Dialogue(line, calls.TagCount));
        _heard.Add(id);
    }

    // Names a pinged actor to a listener outside the squad only if that listener already has it.
    private static ulong HeardTarget(IPlayerChannelsContext player, RaidPing ping) => ping.Detached ? 0 : ping.Look.Follows switch
    {
        { Arc: { } arc } when player.HasArc(arc.Index) => arc.Guid,
        { Player: { } id } when player.Raid.State.FindPlayer(id) is { } target && (id == player.Member.Id || player.Mapped(target.Pawn)) => target.Pawn,
        { Pickup: { } pickup } when player.HasPickup(pickup) => player.Raid.Pickups.All[pickup].Guid,
        _ => 0,
    };

    private static Ping Made(IPlayerChannelsContext player, int id, WorldPlayer maker, PingIntent intent, Vector3D position, PingBroadcast broadcast)
    {
        IReadOnlyDictionary<string, object?> state = player.Raid.State.Actor(maker.PlayerState).Properties;
        return new Ping(id, (UniqueNetId)state[PropertyNames.UniqueId]!, intent, position, default, (int)state[PropertyNames.PlayerId]!, maker.Squad, broadcast,
            PingInformation.Empty, null, maker.Pawn);
    }

    /// <summary>A ping the client has.</summary>
    /// <param name="Ping">The ping.</param>
    /// <param name="LastAnswer">Number of the last answer the client was sent.</param>
    /// <param name="Detached">Whether the client knows it follows nothing.</param>
    private sealed record ShownPing(RaidPing Ping, int LastAnswer, bool Detached);

    /// <summary>Sends calls on the player's own ping manager, in order.</summary>
    private readonly struct PingCallSink(IPlayerChannelsContext player, ReliableSender sender)
    {
        private readonly ulong _manager = player.Raid.State.PingManagerOf(player.Player);

        public int TagCount { get; } = player.Raid.GameData.Data.GameplayTags.Tags.Length;

        public void Send(ActorContentBlock call) => sender.Queue(Bunches.Actor(ChannelLayout.Controller, new StableSubobjectContent(_manager, call).Write));
    }
}
