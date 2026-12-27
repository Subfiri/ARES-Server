using System.Collections.Immutable;
using Ares.Common.Game.Quests;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World.Quests;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.Quests;

/// <summary>Made-up goals, quests and areas.</summary>
internal static class QuestGoals
{
    public const string Target = "Target";
    public const string Place = "POIVolume";
    public const string Squad = "SquadMatesCount";
    public const string Yes = "true";
    public const string No = "false";

    /// <summary>A single goal.</summary>
    public static QuestGoal Goal(int id, string type, int amount = 1, params IReadOnlyList<(string Name, string Value)> parameters) =>
        new(id, QuestGoalKind.Atomic, new QuestAction(type, amount, [], parameters.ToDictionary(parameter => parameter.Name, parameter => parameter.Value, StringComparer.Ordinal)),
            [], 0, InOneRaid: false, Hidden: false, Optional: false);

    /// <summary>A group of goals.</summary>
    public static QuestGoal Group(int id, QuestGoalKind kind, params IReadOnlyList<QuestGoal> children) => new(id, kind, null, children, 0, InOneRaid: false, Hidden: false, Optional: false);

    /// <summary>The quests of a player who has nothing of their goals yet. The first has id 1, and so on.</summary>
    public static PlayerQuests Accepted(params IReadOnlyList<QuestGoal> quests) => Accepted(new Dictionary<int, int>(), quests);

    /// <summary>The quests of a player with what they have of the goals.</summary>
    public static PlayerQuests Accepted(IReadOnlyDictionary<int, int> amounts, params IReadOnlyList<QuestGoal> quests) => new(quests.Index().Select(quest => (quest.Index + 1, quest.Item)), amounts);

    extension(PlayerQuests quests)
    {
        /// <summary>What the player has of a goal, and what of it they keep whatever happens.</summary>
        public (int Total, int Secured) Amount(int goal) => quests.Goals.Where(progress => progress.Goal.Id == goal).Select(progress => (progress.Total, progress.Secured)).Single();

        /// <summary>The ids of the goals that are open.</summary>
        public IEnumerable<int> OpenGoals() => quests.Goals.Where(goal => goal.Open).Select(goal => goal.Goal.Id);
    }

    /// <summary>What the numbers in goals stand for in a made-up game.</summary>
    public static QuestTargets Targets(ImmutableArray<QuestTarget> targets, params ImmutableArray<QuestEnemy> arcs) =>
        new SyntheticGameData().With(content => content with { QuestTargets = targets, QuestEnemies = arcs }).Build().QuestTargets;

    /// <summary>A cube, by its centre and half its side.</summary>
    public static LootVolumeHull Cube(Vector3D center, double half) => new(
    [
        new LootVolumePlane(new Vector3D(1, 0, 0), center.X + half),
        new LootVolumePlane(new Vector3D(-1, 0, 0), half - center.X),
        new LootVolumePlane(new Vector3D(0, 1, 0), center.Y + half),
        new LootVolumePlane(new Vector3D(0, -1, 0), half - center.Y),
        new LootVolumePlane(new Vector3D(0, 0, 1), center.Z + half),
        new LootVolumePlane(new Vector3D(0, 0, -1), half - center.Z),
    ]);

    /// <summary>An area of a map, a metre from its centre to each side.</summary>
    public static MapQuestArea Area(Vector3D center, bool countsVisits = true) => new($"Area_{center.X}", [], [Cube(center, 100)], countsVisits);
}
