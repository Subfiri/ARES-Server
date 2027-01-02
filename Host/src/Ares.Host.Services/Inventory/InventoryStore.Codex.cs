using Ares.Common.Game.Codex;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Host.Services.Content;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>What a player did in one raid, for their raid history.</summary>
/// <param name="Id">The ticket the player entered the raid with.</param>
/// <param name="EndedAt">When the raid was settled, in Unix seconds.</param>
/// <param name="Stats">What the history shows (<see cref="PlayerStatEvents.RoundPlayed"/> and up).</param>
public sealed record PlayerRound(string Id, long EndedAt, IReadOnlyList<PlayerStat> Stats);

/// <summary>A text of the Codex of a player, for the operator console.</summary>
/// <param name="Text">The text.</param>
/// <param name="Unlocked">Whether the player has unlocked it.</param>
public sealed record PlayerCodexLine(CodexTextDefinition Text, bool Unlocked);

/// <content>The player's Codex, and what raids count for its statistics.</content>
public sealed partial class InventoryStore
{
    // How far back the raid history goes: the client asks for this long.
    private static readonly TimeSpan s_roundsKept = TimeSpan.FromDays(14);

    // Most raids in the history. ARES's own limit, far above what fits in the time, so that it cannot fill the save.
    private const int MaximumRounds = 50;

    /// <summary>The player's Codex (<c>GET /v1/pioneer/codex/entries/list</c>).</summary>
    public CodexEntriesResponse CodexEntries()
    {
        lock (_lock)
        {
            Refresh();
            return new CodexEntriesResponse(Catalog.CodexBook.Project(UnlockedCodex(_state)));
        }
    }

    /// <summary>Every text of the Codex, with whether the player has unlocked it.</summary>
    public IReadOnlyList<PlayerCodexLine> CodexLines()
    {
        lock (_lock)
        {
            Refresh();
            IReadOnlySet<int> unlocked = UnlockedCodex(_state);
            return [.. Catalog.Codex.Texts.Select(text => new PlayerCodexLine(text, unlocked.Contains(text.Id)))];
        }
    }

    /// <summary>Unlocks texts of the Codex from the local operator console, also while a raid is reserved.</summary>
    /// <param name="texts">The ids of the texts.</param>
    public void UnlockCodex(IEnumerable<int> texts)
    {
        lock (_lock)
        {
            Refresh();
            SaveCodex(Catalog.CodexBook.With(_state.CodexTexts, texts));
        }
    }

    /// <summary>
    /// Locks texts of the Codex again from the local operator console. Those of quests the player accepted or completed stay, and
    /// those of items they have come back at the latest at sign-in.
    /// </summary>
    /// <param name="texts">The ids of the texts.</param>
    public void LockCodex(IReadOnlySet<int> texts)
    {
        lock (_lock)
        {
            Refresh();
            int[] kept = [.. _state.CodexTexts.Where(text => !texts.Contains(text))];
            SaveCodex(kept.Length == _state.CodexTexts.Count ? _state.CodexTexts : kept);
        }
    }

    /// <summary>
    /// What raids and the stations counted about the player (<c>POST /v1/pioneer/stats/player-v2</c>), for the account and for its raider: what
    /// came since the last departure of an Expedition.
    /// </summary>
    public PlayerStatsResponse PlayerStats()
    {
        PlayerInventory inventory = Inventory;
        IReadOnlyList<PlayerStat> raider = inventory.StatsOfEarlierRaiders is { } earlier
            ? PlayerStatLists.Sum(inventory.Stats, [.. earlier.Select(stat => stat with { Amount = -stat.Amount })]) : inventory.Stats;
        return new PlayerStatsResponse(
        [
            new ScopedPlayerStats(new PlayerStatScope(PlayerStatScopeKinds.Global), inventory.Stats),
            new ScopedPlayerStats(new PlayerStatScope(PlayerStatScopeKinds.Raider) { RaiderId = PlayerDefaults.RaiderId(_userId) }, raider),
        ]);
    }

    /// <summary>The raids the player finished lately (<c>GET /v1/pioneer/stats/rounds-v2</c>), the oldest first.</summary>
    /// <param name="now">The time.</param>
    public RoundStatsResponse RoundStats(DateTimeOffset now) => new([.. Recent(Inventory.Rounds, now).Select(round => new RoundStats(round.Id, round.Stats))]);

    // What a raid unlocked and counted. A raid without a map the game has, or one a server error ended, is not in the history.
    private PlayerInventory WithRaid(PlayerInventory inventory, RaidResult result, DateTimeOffset now)
    {
        PlayerStat[] round = [.. result.Stats.Where(stat => stat.EventId >= PlayerStatEvents.RoundPlayed)];
        return WithCodexOfItems(inventory with
        {
            CodexTexts = Catalog.CodexBook.With(inventory.CodexTexts, result.CodexTexts),
            Stats = PlayerStatLists.Sum(inventory.Stats, result.Stats),
            Rounds = round.Any(stat => stat.EventId == PlayerStatEvents.RoundPlayed)
                ? [.. Recent(inventory.Rounds, now).Append(new PlayerRound(result.TicketId, now.ToUnixTimeSeconds(), round)).TakeLast(MaximumRounds)]
                : inventory.Rounds,
        });
    }

    // Whoever has an item, a station or an unlock got it once, also before ARES kept the Codex. The unlocks every account is given don't count. Who has a
    // station at a higher level had its first.
    private PlayerInventory WithCodexOfItems(PlayerInventory inventory)
    {
        HashSet<long> owned =
        [
            .. Enum.GetValues<InventoryArea>().SelectMany(area => InventoryAreas.Items(inventory, area)).Select(item => Catalog.AssetId(item.Type)),
            .. inventory.Unlocks.Except(Catalog.UnlockItems),
            .. (inventory.Workshop?.Stations ?? []).Select(station => Catalog.Workshop.FirstLevel(station.AssetId)),
        ];
        IReadOnlyList<int> texts = Catalog.CodexBook.With(inventory.CodexTexts, Catalog.CodexBook.FromItems(owned));
        return ReferenceEquals(texts, inventory.CodexTexts) ? inventory : inventory with { CodexTexts = texts };
    }

    private static IEnumerable<PlayerRound> Recent(IReadOnlyList<PlayerRound> rounds, DateTimeOffset now) =>
        rounds.Where(round => round.EndedAt >= (now - s_roundsKept).ToUnixTimeSeconds());

    private IReadOnlySet<int> UnlockedCodex(PlayerInventory inventory) => Catalog.CodexBook.Unlocked(inventory.CodexTexts, inventory.Quests);

    private void SaveCodex(IReadOnlyList<int> texts)
    {
        if (!ReferenceEquals(texts, _state.CodexTexts))
        {
            Save(_state with { Revision = checked(_state.Revision + 1), CodexTexts = texts });
        }
    }
}
