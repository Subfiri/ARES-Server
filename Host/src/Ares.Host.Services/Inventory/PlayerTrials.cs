using System.Text.Json.Serialization;

namespace Ares.Host.Services.Inventory;

/// <summary>What a player has of the Trials.</summary>
/// <param name="Round">Which time around the weeks are; what the player did is of this one. After the last week the first comes again.</param>
/// <param name="Week">When the week began that <paramref name="Rank"/> is of, in Unix seconds.</param>
/// <param name="Rank">The player's rank, 0 for the lowest.</param>
/// <param name="Trials">How far the player is with each Trial they scored in.</param>
/// <param name="Weeks">The last weeks the player scored in, the oldest first.</param>
/// <param name="Seasons">The seasons that are over and that the player scored in.</param>
public sealed record PlayerTrials(long Round, long Week, int Rank, IReadOnlyList<PlayerTrial> Trials, IReadOnlyList<PlayerTrialWeek> Weeks, IReadOnlyList<PlayerTrialSeason> Seasons)
{
    /// <summary>The points of the week <see cref="Rank"/> has been asked about already (<see cref="Plugins.HostPlugin.ChangeTrialRank"/>).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long CountedPoints { get; init; }

    /// <summary>Points a plugin keeps for the player's next rank. ARES has no use for them.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long KeptPoints { get; init; }

    internal PlayerTrial? Of(int trial) => Trials.FirstOrDefault(own => own.TrialId == trial);

    internal PlayerTrials With(PlayerTrial trial) => this with
    {
        Trials = Of(trial.TrialId) is null ? [.. Trials, trial] : [.. Trials.Select(own => own.TrialId == trial.TrialId ? trial : own)],
    };
}

/// <summary>How far a player is with a Trial.</summary>
/// <param name="TrialId">The Trial's definition.</param>
/// <param name="Best">What was counted in the player's best raid. The points are this times the Trial's multiplier.</param>
/// <param name="Given">The stars whose rewards the player got, 0 for the first.</param>
public sealed record PlayerTrial(int TrialId, int Best, IReadOnlyList<int> Given);

/// <summary>A week a player scored in.</summary>
/// <param name="Week">When it began, in Unix seconds.</param>
/// <param name="Rank">The rank the player had in it.</param>
/// <param name="Points">The player's points.</param>
public sealed record PlayerTrialWeek(long Week, int Rank, long Points);

/// <summary>A season a player scored in.</summary>
/// <param name="SeasonId">The season's definition.</param>
/// <param name="RankId">The rank the player ended it with.</param>
/// <param name="Given">The player got the rank's rewards.</param>
public sealed record PlayerTrialSeason(long SeasonId, long RankId, bool Given);

/// <summary>A player of this Host, for the tables of the Trials.</summary>
/// <param name="UserId">User id.</param>
/// <param name="Name">The account's name.</param>
/// <param name="Trials">What the player has of the Trials; null until they scored.</param>
internal sealed record TrialPlayer(long UserId, string Name, PlayerTrials? Trials);
