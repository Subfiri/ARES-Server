using Ares.Common.Game.Quests;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// A quest a player has accepted or completed. Quests that are open but not accepted follow from the completed ones and the
/// definitions (<see cref="QuestBook"/>) and are not stored.
/// </summary>
/// <param name="QuestId">The quest's definition.</param>
/// <param name="State"><see cref="QuestStatuses.Accepted"/> or <see cref="QuestStatuses.Completed"/>.</param>
/// <param name="Goals">The goals with progress. Goals Host counts from what the player owns are in it once the quest is completed.</param>
/// <param name="ETag">Version of the quest.</param>
/// <param name="UpdatedAt">When it last changed, in Unix milliseconds.</param>
public sealed record PlayerQuestState(int QuestId, string State, IReadOnlyList<QuestGoalAmount> Goals, string ETag, long UpdatedAt);
