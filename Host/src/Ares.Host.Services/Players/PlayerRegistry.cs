using System.Text.Json.Nodes;
using Ares.Common.Control;
using Ares.Common.Logging;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Identity;
using Ares.Host.Services.Inventory;
using Ares.Host.Services.Matchmaking;
using Ares.Host.Services.Persistence;
using Ares.Host.Services.Plugins;
using Ares.Host.Services.Social;
using Ares.Structs.Backend.Matchmaking;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Players;

/// <summary>One account's settings, inventory, party and matchmaking.</summary>
public sealed class PlayerServices : IDisposable
{
    internal PlayerServices(Account account, HostDatabase database, InventoryCatalog catalog, RaidScenarios scenarios, RaidFleet? raids, JsonEventLog log,
        TimeProvider time, PartyDirectory parties, PartyMatches matches, TimeSpan offlineAfter, Action wentOffline, FreeLoadoutConfig? freeLoadout = null, Func<int, int>? freeLoadoutRng = null,
        HostPlugins? plugins = null)
    {
        Account = account;
        Settings = new AccountStore(database, account.UserId);
        Inventory = new InventoryStore(database, account.UserId, catalog, log, plugins);
        Inventory.InitializeLayout(time.GetUtcNow());
        Profiles = new ProfileFactory(() => Account, time);
        Gate = new BackendGate();
        Notifications = new NotificationStream(log, time, offlineAfter, wentOffline);
        Party = new PartyService(Gate, Profiles, Notifications, parties);
        Matchmaking = new MatchmakingService(Gate, Party, Profiles, scenarios, raids, log, Inventory, account.UserId, time, matches, Settings, freeLoadout, freeLoadoutRng);
        matches.Register(new MatchMember(account.UserId, Inventory, Profiles, Notifications, Settings, freeLoadout, freeLoadoutRng));
        Inventory.ReservedLookChanged += Matchmaking.PushLook;
    }

    /// <summary>The account, as last loaded or changed on this Host.</summary>
    public Account Account { get; internal set; }

    /// <summary>Persistent game settings.</summary>
    public AccountStore Settings { get; }

    /// <summary>Owned items and loadout.</summary>
    public InventoryStore Inventory { get; }

    /// <summary>Profile builder.</summary>
    public ProfileFactory Profiles { get; }

    /// <summary>The player's notification stream; publishing needs no gate.</summary>
    public NotificationStream Notifications { get; }

    /// <summary>The player's party.</summary>
    public PartyService Party { get; }

    /// <summary>The player's matchmaking ticket and raid assignment.</summary>
    public MatchmakingService Matchmaking { get; }

    private BackendGate Gate { get; }

    /// <inheritdoc/>
    public void Dispose() => Gate.Dispose();
}

/// <summary>
/// The players this Host has loaded, keyed by user id. A player is loaded on its first signed-in
/// request, or at startup while it holds a raid reservation, and stays loaded until its account is deleted.
/// Inventories are served with the definitions and stash upgrade prices of <paramref name="catalog"/>; parties hold at
/// most <paramref name="maxPartySize"/> players, and members have <paramref name="partyConfirmSeconds"/> to confirm a
/// party ticket. A player is offline once nothing was heard of their game for <paramref name="offlineAfterSeconds"/>.
/// </summary>
public sealed class PlayerRegistry(HostDatabase database, AccountDirectory accounts, InventoryCatalog catalog, RaidScenarios scenarios, RaidFleet? raids,
    JsonEventLog log, TimeProvider time, int maxPartySize = RaidScenarios.RegularSquad, int partyConfirmSeconds = HostSettings.DefaultPartyConfirmSeconds,
    FreeLoadoutConfig? freeLoadout = null, Func<int, int>? freeLoadoutRng = null, HostPlugins? plugins = null,
    int offlineAfterSeconds = HostSettings.DefaultOfflineAfterSeconds) : IDisposable
{
    private readonly Dictionary<long, PlayerServices> _players = [];
    private readonly Lock _lock = new();
    private readonly (PartyDirectory Parties, PartyMatches Matches) _social = Social(raids, log, maxPartySize, partyConfirmSeconds, time);

    /// <summary>Raised with a player's user id when nothing was heard of their game any more (it went offline).</summary>
    public event Action<long>? WentOffline;

    /// <summary>The definitions every inventory is served with.</summary>
    public InventoryCatalog Catalog => catalog;

    /// <summary>The tickets of parties with several members.</summary>
    public PartyMatches Matches => _social.Matches;

    /// <summary>True when Host starts Raid servers.</summary>
    public bool HasAllocator => raids is not null;

    /// <summary>Every loaded player.</summary>
    public IReadOnlyList<PlayerServices> Loaded
    {
        get
        {
            lock (_lock)
            {
                return [.. _players.Values];
            }
        }
    }

    /// <summary>The signed-in player with <paramref name="userId"/>; null when the account is missing or banned.</summary>
    public PlayerServices? SignedIn(long userId)
    {
        PlayerServices? player = Find(userId);
        return player is { Account.Record.Banned: false } ? player : null;
    }

    /// <summary>
    /// The loaded player with <paramref name="userId"/> while their client is connected, else null. Never loads a
    /// player and takes no player gate.
    /// </summary>
    public PlayerServices? Online(long userId)
    {
        PlayerServices? player;
        lock (_lock)
        {
            player = _players.GetValueOrDefault(userId);
        }

        return player is { Account.Record.Banned: false, Notifications.IsOnline: true } ? player : null;
    }

    /// <summary>
    /// A game signed in as <paramref name="userId"/>: when it has just started, it gets no notifications meant for an earlier
    /// game of the account. A player that is not loaded has no stream yet.
    /// </summary>
    public void GameStarted(long userId)
    {
        PlayerServices? player;
        lock (_lock)
        {
            player = _players.GetValueOrDefault(userId);
        }

        player?.Notifications.StartGame();
    }

    /// <summary>
    /// Loads every player that holds a raid reservation, so their locks are reconciled. A player whose data cannot be read is
    /// reported and skipped: their reservation stays until a later request can load them.
    /// </summary>
    public void LoadReservationOwners()
    {
        foreach (long userId in database.ReservationOwners())
        {
            try
            {
                _ = Find(userId);
            }
            catch (InvalidDataException error)
            {
                ReportUnreadable(userId, error);
            }
        }
    }

    /// <summary>Logs why saved data could not be used, and for which player; null when the request had no signed-in player.</summary>
    public void ReportUnreadable(long? userId, InvalidDataException error)
    {
        ArgumentNullException.ThrowIfNull(error);
        log.Write(new JsonObject { ["player_data"] = "unreadable", ["player"] = userId, ["problem"] = error.Message });
    }

    /// <summary>Applies an account change made on this Host to a loaded player.</summary>
    public void Update(Account account)
    {
        lock (_lock)
        {
            if (_players.TryGetValue(account.UserId, out PlayerServices? player))
            {
                player.Account = account;
            }
        }
    }

    /// <summary>Unloads a deleted account.</summary>
    public void Forget(long userId)
    {
        lock (_lock)
        {
            if (_players.Remove(userId, out PlayerServices? player))
            {
                player.Dispose();
            }
        }

        _social.Parties.Forget(userId);
        _social.Matches.Unregister(userId);
    }

    /// <summary>
    /// <c>POST /v1/pioneer/inventory/list</c>: the items of each requested player who is <paramref name="userId"/> or in
    /// their party, which the lobby dresses party members from. Other ids are left out.
    /// </summary>
    public ListInventoriesResponse PartyInventories(long userId, IReadOnlyList<long> embarkUserIds)
    {
        ArgumentNullException.ThrowIfNull(embarkUserIds);
        IEnumerable<long> members = _social.Parties.RosterOf(userId)?.Members.Select(member => member.UserId) ?? [];
        List<EmbarkUserInventory> inventories = [];
        foreach (long member in members.Prepend(userId).Distinct())
        {
            PlayerServices? player;
            lock (_lock)
            {
                player = _players.GetValueOrDefault(member);
            }

            if (player is not null && embarkUserIds.Contains(player.Account.Record.EmbarkUserId))
            {
                inventories.Add(new EmbarkUserInventory(player.Account.Record.EmbarkUserId, player.Inventory.Snapshot.Items));
            }
        }

        return new ListInventoriesResponse(inventories);
    }

    /// <summary>
    /// Players in live raid assignments, and how many assignments are live without those of onboarding raids, which
    /// <see cref="HostSettings.RaidCapacity"/> does not count either.
    /// </summary>
    public (int Raids, int Players) CurrentRaids
    {
        get
        {
            Dictionary<string, Allocation> assignments = new(StringComparer.Ordinal);
            foreach (PlayerServices player in Loaded)
            {
                if (player.Matchmaking.CurrentRaid is { } assignment)
                {
                    assignments[assignment.TicketId] = assignment;
                }
            }

            return (assignments.Values.Count(assignment => assignment.ScenarioName != ScenarioNames.Onboarding), assignments.Values.Sum(assignment => assignment.PartyMemberIds.Count));
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_lock)
        {
            foreach (PlayerServices player in _players.Values)
            {
                player.Dispose();
            }

            _players.Clear();
        }
    }

    // The party directory and the party tickets it cancels when a queued party changes.
    private static (PartyDirectory Parties, PartyMatches Matches) Social(RaidFleet? raids, JsonEventLog log, int maxPartySize, int partyConfirmSeconds, TimeProvider time)
    {
        PartyDirectory parties = new(maxPartySize, log);
        PartyMatches matches = new(raids, log, maxPartySize, TimeSpan.FromSeconds(partyConfirmSeconds), time);
        parties.Changed += matches.OnPartyChanged;
        return (parties, matches);
    }

    /// <summary>The player with <paramref name="userId"/>, loading it when needed; null when the account is missing.</summary>
    public PlayerServices? Find(long userId)
    {
        lock (_lock)
        {
            if (_players.TryGetValue(userId, out PlayerServices? loaded))
            {
                return loaded;
            }

            if (accounts.Find(userId) is not { } account)
            {
                return null;
            }

            PlayerServices player = new(account, database, catalog, scenarios, raids, log, time, _social.Parties, _social.Matches,
                TimeSpan.FromSeconds(offlineAfterSeconds), () =>
            {
                _social.Parties.Disconnect(userId);
                WentOffline?.Invoke(userId);
            }, freeLoadout, freeLoadoutRng, plugins);
            _players.Add(userId, player);
            return player;
        }
    }
}
