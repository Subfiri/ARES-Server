using System.Text.Json.Serialization;

namespace Ares.Structs.Backend.Progression;

/// <summary>Request of <c>POST /v1/pioneer/stats/player-v2</c>.</summary>
/// <param name="Scopes">Whose numbers, and over what; empty or missing for the ones that count now.</param>
public sealed record PlayerStatsRequest([property: JsonPropertyName("scopes")] IReadOnlyList<PlayerStatScope>? Scopes = null);

/// <summary>Response of <c>POST /v1/pioneer/stats/player-v2</c>.</summary>
public sealed record PlayerStatsResponse([property: JsonPropertyName("scopedPlayerStats")] IReadOnlyList<ScopedPlayerStats> ScopedPlayerStats);

/// <summary>What a player did, within a scope.</summary>
/// <param name="Scope">The scope.</param>
/// <param name="PlayerStats">The sums, one for every event and target.</param>
public sealed record ScopedPlayerStats(
    [property: JsonPropertyName("scope")] PlayerStatScope Scope,
    [property: JsonPropertyName("playerStats")] IReadOnlyList<PlayerStat> PlayerStats);

/// <summary>What a player's numbers are counted over.</summary>
/// <param name="Discriminant">The kind of scope, see <see cref="PlayerStatScopeKinds"/>.</param>
public sealed record PlayerStatScope([property: JsonPropertyName("discriminant")] string Discriminant)
{
    /// <summary>The raider of a <see cref="PlayerStatScopeKinds.Raider"/> scope; null in the others.</summary>
    [JsonPropertyName("raiderId"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RaiderId { get; init; }
}

/// <summary>Values of <see cref="PlayerStatScope.Discriminant"/>.</summary>
public static class PlayerStatScopeKinds
{
    /// <summary>Everything the account ever did.</summary>
    public const string Global = "global";

    /// <summary>What one raider did, from one expedition to the next.</summary>
    public const string Raider = "raider";
}

/// <summary>How often, or how much, a player did something.</summary>
/// <param name="EventId">What, see <see cref="PlayerStatEvents"/>.</param>
/// <param name="TargetId">To whom or with what: an asset id, <see cref="PlayerStatRaiders"/> for raiders; zero for nothing in particular.</param>
/// <param name="Amount">The sum.</param>
public sealed record PlayerStat(
    [property: JsonPropertyName("eventId")] int EventId,
    [property: JsonPropertyName("targetId")] long TargetId,
    [property: JsonPropertyName("amount")] long Amount);

/// <summary>Response of <c>GET /v1/pioneer/stats/rounds-v2</c>.</summary>
/// <param name="Rounds">The raids, the oldest first: the client shows the last one on top.</param>
/// <param name="NextPageToken">What to ask the next page with; empty when there is none.</param>
public sealed record RoundStatsResponse(
    [property: JsonPropertyName("rounds")] IReadOnlyList<RoundStats> Rounds,
    [property: JsonPropertyName("nextPageToken")] string NextPageToken = "");

/// <summary>What a player did in one raid.</summary>
/// <param name="RoundId">The raid.</param>
/// <param name="Stats">The sums; the raid history reads the <c>Round</c> events of <see cref="PlayerStatEvents"/>.</param>
public sealed record RoundStats(
    [property: JsonPropertyName("roundId")] string RoundId,
    [property: JsonPropertyName("stats")] IReadOnlyList<PlayerStat> Stats);

/// <summary>What raids and the stations of Speranza count about players, as the player statistics of the Codex read it.</summary>
public static class PlayerStatEvents
{
    /// <summary>Damage dealt, by ARC type or kind of raider.</summary>
    public const int Damaged = 100;

    /// <summary>Damage taken, by ARC type or kind of raider.</summary>
    public const int DamagedBy = 101;

    /// <summary>Damage dealt, by weapon.</summary>
    public const int DamagedWithItem = 102;

    /// <summary>ARCs destroyed by type, and raiders knocked out.</summary>
    public const int Killed = 200;

    /// <summary>Knocked out, by ARC type or kind of raider.</summary>
    public const int KilledBy = 201;

    /// <summary>Raiders downed.</summary>
    public const int Downed = 204;

    /// <summary>Health given back, by kind of raider.</summary>
    public const int Healed = 301;

    /// <summary>Raiders revived, by kind of raider.</summary>
    public const int Revived = 400;

    /// <summary>Revived by somebody else, by kind of raider.</summary>
    public const int RevivedBy = 401;

    /// <summary>Consumables used, by item.</summary>
    public const int UsedConsumable = 500;

    /// <summary>Containers opened, each once in a raid, by container.</summary>
    public const int LootedContainer = 501;

    /// <summary>Items crafted in raids, by item, counted like <see cref="CraftedItem"/>.</summary>
    public const int FieldCraftedItem = 504;

    /// <summary>Items crafted in Speranza, by item. ARES counts the items made; that the official game doesn't count the crafts is a guess.</summary>
    public const int CraftedItem = 600;

    /// <summary>Raids played, by map.</summary>
    public const int RoundPlayed = 9800;

    /// <summary>Raids left alive, by map.</summary>
    public const int RoundWon = 9801;

    /// <summary>Raids not left alive, by map.</summary>
    public const int RoundLost = 9802;

    /// <summary>Milliseconds in raids, by map.</summary>
    public const int RoundDuration = 9803;

    /// <summary>What the loadout was worth at the start, by map.</summary>
    public const int RoundBeganWithValue = 9804;

    /// <summary>What the player left with was worth, by map.</summary>
    public const int RoundFinishedWithValue = 9805;

    /// <summary>Experience earned in raids.</summary>
    public const int Experience = 9902;
}

/// <summary>Targets of <see cref="PlayerStat"/> that stand for raiders: asset ids the game files name.</summary>
public static class PlayerStatRaiders
{
    /// <summary>A raider of another squad.</summary>
    public const long Enemy = 995408715;

    /// <summary>The player.</summary>
    public const long Self = 200993951;

    /// <summary>A raider of the player's squad.</summary>
    public const long SquadMember = -12896838;
}
