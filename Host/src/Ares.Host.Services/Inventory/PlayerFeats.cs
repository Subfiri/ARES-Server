namespace Ares.Host.Services.Inventory;

/// <summary>The feats a player has for a day, and the milestones of the week.</summary>
/// <param name="DayEnds">When the feats make way for new ones, in Unix seconds. It stands for the day.</param>
/// <param name="WeekEnds">When the milestones start over, in Unix seconds. It stands for the week.</param>
/// <param name="Daily">The feats, one of each tier, with how far the player is.</param>
/// <param name="Milestones">The milestones, with how far the player is.</param>
public sealed record PlayerFeats(long DayEnds, long WeekEnds, IReadOnlyList<PlayerQuestState> Daily, IReadOnlyList<PlayerQuestState> Milestones)
{
    /// <summary>How many feats the player swapped that day.</summary>
    public int Rerolls { get; init; }

    /// <summary>The ids of the feats the player had that day and has no longer. They don't come back while the tier has others.</summary>
    public IReadOnlyList<int> Seen { get; init; } = [];
}
