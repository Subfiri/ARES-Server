using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Ares.Common.Control;
using Ares.Common.Control.Server;
using Ares.Common.Game.Identity;
using Ares.Common.Game.Inventory;
using Ares.Common.Logging;
using Ares.Raid.Transport;
using Ares.Raid.World;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;

namespace Ares.Raid;

/// <summary>
/// The raid's reservations, one per matchmaking ticket. The first ticket prepares the raid; later
/// tickets join it while it has room and its fill window is open. Every player of a reservation has their own
/// routing credential, which admits only them and which they keep alive themselves: a player whose credential goes
/// unused past the timeout is taken out of the raid without affecting the rest of the party. A party ends once all
/// its players have left (or expired) and Host has settled their results, or when the settle timeout passes. A Raid process hosts one raid: it closes once every party has ended, or when none arrives in time.
/// </summary>
public sealed class RaidAllocations : IAllocationService, IRouteResolver
{
    /// <summary>Seconds a reservation lives without activity.</summary>
    private const double DefaultInitializationTimeout = 120;

    /// <summary>Seconds after the first reservation during which other parties may join.</summary>
    private const double DefaultFillWindow = RoundSessionDefaults.LateJoinSeconds;

    /// <summary>Seconds a finished party waits for Host to settle its results before they are dropped.</summary>
    private const double DefaultSettleTimeout = 600;

    private const double PollingInterval = 2.0;

    private readonly Lock _lock = new();
    private readonly GameServerEndpoint _endpoint;
    private readonly string _scenario;
    private readonly string? _mapCondition;
    private readonly IWorldLifecycle _worlds;
    private readonly Func<double> _clock;
    private readonly double _timeout;
    private readonly int _maxPlayers;
    private readonly double _fillWindow;
    private readonly double _settleTimeout;
    private readonly JsonEventLog? _log;
    private readonly double _idleDeadline;
    private readonly List<Reservation> _parties = [];
    private string? _matchId;
    private double _fillDeadline;
    private bool _released;

    /// <summary>Creates the service.</summary>
    /// <param name="endpoint">
    /// Where players connect. Its name is the match id, which the
    /// client shows in its build-version corner; operators address the raid by it.
    /// </param>
    /// <param name="scenario">The matchmaking scenario of the raid; parties of another one are refused.</param>
    /// <param name="worlds">Prepares the raid world.</param>
    /// <param name="clock">Monotonic clock in seconds.</param>
    /// <param name="maxPlayers">Most players in the raid, across every party.</param>
    /// <param name="initializationTimeout">Seconds a reservation lives without activity, and the first one may take to arrive (up to 600).</param>
    /// <param name="fillWindow">Seconds after the first reservation during which other parties may join (0 or more; by default as long as the game lets parties join a regular raid).</param>
    /// <param name="settleTimeout">Seconds a finished party waits for Host to settle its results (more than 0).</param>
    /// <param name="log">Where results dropped unsettled are reported, or null.</param>
    /// <param name="mapCondition">Key of the map condition the raid is under, or null for a regular raid; parties that queued for another are refused.</param>
    public RaidAllocations(GameServerEndpoint endpoint, string scenario, IWorldLifecycle worlds, Func<double>? clock = null, int maxPlayers = 1,
        double initializationTimeout = DefaultInitializationTimeout, double fillWindow = DefaultFillWindow,
        double settleTimeout = DefaultSettleTimeout, JsonEventLog? log = null, string? mapCondition = null)
    {
        _endpoint = endpoint ?? throw new ArgumentNullException(nameof(endpoint));
        ArgumentException.ThrowIfNullOrEmpty(scenario);
        _scenario = scenario;
        _mapCondition = mapCondition;
        _worlds = worlds ?? throw new ArgumentNullException(nameof(worlds));
        if (initializationTimeout is <= 0 or > 600)
        {
            throw new ArgumentOutOfRangeException(nameof(initializationTimeout));
        }

        if (fillWindow < 0 || !double.IsFinite(fillWindow))
        {
            throw new ArgumentOutOfRangeException(nameof(fillWindow));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(maxPlayers, 1);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(settleTimeout);

        long started = Stopwatch.GetTimestamp();
        _clock = clock ?? (() => Stopwatch.GetElapsedTime(started).TotalSeconds);
        _timeout = initializationTimeout;
        _maxPlayers = maxPlayers;
        _fillWindow = fillWindow;
        _settleTimeout = settleTimeout;
        _log = log;
        _idleDeadline = _clock() + initializationTimeout;
    }

    /// <summary>True once this raid is over: every party has ended, or none arrived in time.</summary>
    public bool Closed
    {
        get
        {
            lock (_lock)
            {
                Maintain();
                return _released || (_matchId is null && _clock() >= _idleDeadline);
            }
        }
    }

    /// <inheritdoc />
    public AllocationResult Reserve(AllocationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!SessionAllocatorClient.IsCanonicalUuid(request.TicketId) || request.ScenarioName != _scenario || request.MapCondition != _mapCondition
            || request.PartyMemberIds.Count < 1 || request.PartyMemberIds.Count > _maxPlayers || request.PartyMemberIds.Any(player => player <= 0))
        {
            return AllocationResult.Failure(StatusCodes.Status400BadRequest, "unsupported_session_allocation");
        }

        IReadOnlyList<PlayerLoadout> loadouts;
        try
        {
            loadouts = InventorySnapshots.ForPlayers(request.PartyMemberIds, request.Loadouts);
        }
        catch (InvalidDataException)
        {
            return AllocationResult.Failure(StatusCodes.Status400BadRequest, "invalid_session_loadout");
        }

        IReadOnlyList<CompactPlayerProfile> profiles;
        try
        {
            profiles = SquadProfiles.ForPlayers(request.PartyMemberIds, request.Profiles);
        }
        catch (InvalidDataException)
        {
            return AllocationResult.Failure(StatusCodes.Status400BadRequest, "invalid_session_profiles");
        }

        IReadOnlyList<PlayerAppearance>? appearances;
        try
        {
            appearances = PlayerAppearances.ForPlayers(request.PartyMemberIds, request.Appearances);
        }
        catch (InvalidDataException)
        {
            return AllocationResult.Failure(StatusCodes.Status400BadRequest, "invalid_session_appearances");
        }

        lock (_lock)
        {
            Maintain();
            if (_parties.Find(item => item.TicketId == request.TicketId) is { } existing)
            {
                if (!existing.Players.SequenceEqual(request.PartyMemberIds)
                    || !existing.Profiles.SequenceEqual(profiles)
                    || !existing.Loadouts.Zip(loadouts).All(pair => InventorySnapshots.Same(pair.First, pair.Second)))
                {
                    return AllocationResult.Failure(StatusCodes.Status409Conflict, "session_allocation_conflict");
                }

                // Looks may change while a player is reserved: a retry carries the current ones.
                foreach (PlayerAppearance appearance in appearances ?? [])
                {
                    _worlds.UpdateAppearance(_matchId!, appearance);
                }

                return AllocationResult.Success(Status(existing));
            }

            if (_parties.Any(item => item.Players.Intersect(request.PartyMemberIds).Any()))
            {
                return AllocationResult.Failure(StatusCodes.Status409Conflict, "session_allocation_conflict");
            }

            return _matchId is null ? Open(request, loadouts, profiles, appearances) : Join(_matchId, request, loadouts, profiles, appearances);
        }
    }

    /// <inheritdoc />
    public AllocationResult Status(AllocationStatusRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!SessionAllocatorClient.IsCanonicalUuid(request.TicketId)
            || (request.MatchId is not null && !SessionAllocatorClient.IsCanonicalUuid(request.MatchId)))
        {
            return AllocationResult.Failure(StatusCodes.Status400BadRequest, "invalid_session_lookup");
        }

        lock (_lock)
        {
            Maintain();
            return _parties.Find(party => party.TicketId == request.TicketId) is { } item && (request.MatchId is null || _matchId == request.MatchId)
                ? AllocationResult.Success(Status(item))
                : AllocationResult.Failure(StatusCodes.Status404NotFound, "unknown_session_allocation");
        }
    }

    /// <inheritdoc />
    public AllocationResult Settle(AllocationSettleRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!SessionAllocatorClient.IsCanonicalUuid(request.TicketId) || !SessionAllocatorClient.IsCanonicalUuid(request.MatchId)
            || Missing(request.UserIds))
        {
            return AllocationResult.Failure(StatusCodes.Status400BadRequest, "invalid_session_settlement");
        }

        lock (_lock)
        {
            Maintain();
            if (_parties.Find(party => party.TicketId == request.TicketId) is not { } item || _matchId != request.MatchId)
            {
                return AllocationResult.Failure(StatusCodes.Status404NotFound, "unknown_session_allocation");
            }

            item.Results.RemoveAll(result => request.UserIds.Contains(result.UserId));
            Maintain();
            return AllocationResult.NoContent();
        }
    }

    /// <inheritdoc />
    public AllocationResult UpdateAppearance(AllocationAppearanceRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!SessionAllocatorClient.IsCanonicalUuid(request.TicketId))
        {
            return AllocationResult.Failure(StatusCodes.Status400BadRequest, "invalid_session_lookup");
        }

        PlayerAppearance appearance;
        try
        {
            appearance = PlayerAppearances.ForPlayer(request.Appearance);
        }
        catch (InvalidDataException)
        {
            return AllocationResult.Failure(StatusCodes.Status400BadRequest, "invalid_session_appearances");
        }

        lock (_lock)
        {
            Maintain();
            if (_matchId is not { } matchId || _parties.Find(party => party.TicketId == request.TicketId) is not { } item)
            {
                return AllocationResult.Failure(StatusCodes.Status404NotFound, "unknown_session_allocation");
            }

            return item.Players.Contains(appearance.UserId) && _worlds.UpdateAppearance(matchId, appearance)
                ? AllocationResult.NoContent()
                : AllocationResult.Failure(StatusCodes.Status404NotFound, "unknown_session_player");
        }
    }

    /// <inheritdoc />
    public SessionPrincipal? Route(ReadOnlySpan<byte> token, bool renew)
    {
        if (token.Length != RoutingAuthenticator.TokenBytes)
        {
            return null;
        }

        lock (_lock)
        {
            Maintain();
            if (_matchId is not { } matchId || !_worlds.AcceptingPlayers(matchId))
            {
                return null;
            }

            foreach (Reservation item in _parties)
            {
                foreach (Seat seat in item.Seats)
                {
                    if (!CryptographicOperations.FixedTimeEquals(token, seat.RoutingToken))
                    {
                        continue;
                    }

                    // A player who left has their result, so a newer connection of theirs ends too.
                    if (item.Finished is not null || seat.Expired || seat.Left)
                    {
                        return null;
                    }

                    if (renew)
                    {
                        seat.Deadline = _clock() + _timeout;
                    }

                    return new SessionPrincipal(seat.UserId, matchId);
                }
            }

            return null;
        }
    }

    private AllocationResult Open(AllocationRequest request, IReadOnlyList<PlayerLoadout> loadouts, IReadOnlyList<CompactPlayerProfile> profiles,
        IReadOnlyList<PlayerAppearance>? appearances)
    {
        if (_released || _clock() >= _idleDeadline)
        {
            return AllocationResult.Failure(StatusCodes.Status409Conflict, "session_capacity_reached");
        }

        string matchId = Guid.NewGuid().ToString();
        Reservation candidate = Candidate(request, loadouts, profiles, appearances);
        try
        {
            _worlds.Prepare(matchId, candidate.Players, candidate.Loadouts, candidate.Profiles.Count == 0 ? null : candidate.Profiles, candidate.Appearances);
        }
        catch (WorldPreparationException)
        {
            _worlds.Release(matchId);
            return AllocationResult.Failure(StatusCodes.Status503ServiceUnavailable, "world_initialization_failed");
        }

        _matchId = matchId;
        _fillDeadline = _clock() + _fillWindow;
        _parties.Add(candidate);
        return AllocationResult.Success(Status(candidate));
    }

    private AllocationResult Join(string matchId, AllocationRequest request, IReadOnlyList<PlayerLoadout> loadouts, IReadOnlyList<CompactPlayerProfile> profiles,
        IReadOnlyList<PlayerAppearance>? appearances)
    {
        int activePlayers = _parties.Sum(item => item.Finished is not null ? 0 : item.Seats.Count(seat => seat is { Expired: false, Left: false }));
        if (_clock() >= _fillDeadline || activePlayers + request.PartyMemberIds.Count > _maxPlayers
            || _parties.TrueForAll(item => item.Finished is not null) || !_worlds.AcceptingPlayers(matchId))
        {
            return AllocationResult.Failure(StatusCodes.Status409Conflict, "session_capacity_reached");
        }

        Reservation candidate = Candidate(request, loadouts, profiles, appearances);
        try
        {
            _worlds.Join(matchId, candidate.Players, candidate.Loadouts, candidate.Profiles.Count == 0 ? null : candidate.Profiles, candidate.Appearances);
        }
        catch (WorldPreparationException)
        {
            // The raid keeps its other parties; this one is sent to another raid.
            return AllocationResult.Failure(StatusCodes.Status409Conflict, "session_capacity_reached");
        }

        _parties.Add(candidate);
        return AllocationResult.Success(Status(candidate));
    }

    private Reservation Candidate(AllocationRequest request, IReadOnlyList<PlayerLoadout> loadouts, IReadOnlyList<CompactPlayerProfile> profiles,
        IReadOnlyList<PlayerAppearance>? appearances)
    {
        double deadline = _clock() + _timeout;
        Seat[] seats = [.. request.PartyMemberIds.Select(player => new Seat(player, RandomNumberGenerator.GetBytes(RoutingAuthenticator.TokenBytes)) { Deadline = deadline })];
        return new Reservation(request.TicketId, [.. request.PartyMemberIds], seats, loadouts, profiles, appearances);
    }

    // Runs with every packet of every player, so it allocates nothing while the parties play.
    private void Maintain()
    {
        if (_matchId is not { } matchId)
        {
            return;
        }

        double now = _clock();
        foreach (Reservation item in _parties)
        {
            Follow(matchId, item, now);
            GiveUpResults(item, now);
        }

        _parties.RemoveAll(item => item.Finished is not null && item.Results.Count == 0);

        if (_parties.Count > 0)
        {
            return;
        }

        _worlds.Release(matchId);
        _matchId = null;
        _released = true;
    }

    // Results are collected as players leave; the party finishes once its players all left or expired.
    private void Follow(string matchId, Reservation item, double now)
    {
        if (item.Finished is not null)
        {
            return;
        }

        Expire(matchId, item, now);
        Collect(matchId, item);
        if (Array.TrueForAll(item.Seats, seat => seat.Left ? seat.Collected : seat.Expired))
        {
            item.Finished = now;
        }
    }

    // A finished party ends once Host settled its results or the settle timeout passed.
    private void GiveUpResults(Reservation item, double now)
    {
        if (item.Results.Count == 0 || !(now >= item.Finished + _settleTimeout))
        {
            return;
        }

        _log?.Write(new JsonObject
        {
            ["raid_results_unsettled"] = item.TicketId,
            ["users"] = new JsonArray([.. item.Results.Select(result => JsonValue.Create(result.UserId))]),
        });
        item.Results.Clear();
    }

    // A player whose credential expired is taken out of the world.
    private void Expire(string matchId, Reservation item, double now)
    {
        List<long>? expired = null;
        foreach (Seat seat in item.Seats)
        {
            if (seat.Expired || now < seat.Deadline)
            {
                continue;
            }

            if (!_worlds.HasLeft(matchId, seat.UserId))
            {
                (expired ??= []).Add(seat.UserId);
            }
        }

        if (expired is not null)
        {
            _worlds.Leave(matchId, expired);
        }

        foreach (Seat seat in item.Seats)
        {
            seat.Expired |= now >= seat.Deadline;
        }
    }

    // Each player's result is taken once, when the world reports them gone and has the whole result; one who never connected has none.
    private void Collect(string matchId, Reservation item)
    {
        foreach (Seat seat in item.Seats)
        {
            seat.Left = seat.Left || _worlds.HasLeft(matchId, seat.UserId);
            if (!seat.Left || seat.Collected || !_worlds.HasFinalResult(matchId, seat.UserId))
            {
                continue;
            }

            seat.Collected = true;
            AddResult(matchId, item, seat.UserId);
        }
    }

    // Apart from Collect, for its search by player allocates at the start of the method it is in.
    private void AddResult(string matchId, Reservation item, long player)
    {
        if (_worlds.Result(matchId, player) is not { } end)
        {
            return;
        }

        long revision = item.Loadouts.FirstOrDefault(loadout => loadout.UserId == player)?.Revision ?? 0;
        item.Results.Add(new RaidResult(item.TicketId, player, revision, end.Outcome, end.Items)
        {
            Experience = end.Experience,
            Seconds = end.Seconds,
            Quests = end.Quests,
            CodexTexts = end.CodexTexts,
            Stats = end.Stats,
            Plugins = end.Plugins,
        });
    }

    // Settlement lists come from JSON, so a missing one must be rejected rather than trusted to be present.
    private static bool Missing(IReadOnlyList<long>? values) => values is null;

    private Allocation Status(Reservation item)
    {
        string matchId = _matchId!;
        bool accepting = _worlds.AcceptingPlayers(matchId);
        return new Allocation(
            item.TicketId,
            matchId,
            _scenario,
            item.Players,
            accepting ? AllocationStates.Available : AllocationStates.Waiting,
            accepting ? ServerInitializationStates.Ready : ServerInitializationStates.Initializing,
            PollingInterval,
            _endpoint with { Name = matchId },
            [.. item.Seats.Select(seat => new PlayerRoute(seat.UserId, Convert.ToBase64String(seat.RoutingToken)))],
            [.. item.Loadouts.Select(InventorySnapshots.Receipt)],
            item.Results.Count == 0 ? null : [.. item.Results]);
    }

    private sealed record Reservation(string TicketId, long[] Players, Seat[] Seats, IReadOnlyList<PlayerLoadout> Loadouts, IReadOnlyList<CompactPlayerProfile> Profiles,
        IReadOnlyList<PlayerAppearance>? Appearances)
    {
        /// <summary>When the last player left or the reservation expired; null while the party plays.</summary>
        public double? Finished { get; set; }

        /// <summary>Collected results Host has not settled yet.</summary>
        public List<RaidResult> Results { get; } = [];
    }

    /// <summary>One player of a reservation and the credential that admits them.</summary>
    private sealed class Seat(long userId, byte[] routingToken)
    {
        public long UserId { get; } = userId;

        public byte[] RoutingToken { get; } = routingToken;

        /// <summary>Until when the credential stays valid without activity.</summary>
        public double Deadline { get; set; }

        /// <summary>Whether the credential went unused past its deadline; the player cannot come back.</summary>
        public bool Expired { get; set; }

        /// <summary>Whether the player left the raid.</summary>
        public bool Left { get; set; }

        /// <summary>Whether the result of the player who left was taken.</summary>
        public bool Collected { get; set; }
    }
}
