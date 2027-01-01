using System.Text.Json;
using Ares.Common.Game.Content;
using Ares.Common.Game.RewardPasses;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Testing;

/// <summary>Small Reward Passes.</summary>
public static class TestRewardPasses
{
    /// <summary>A pass without an end that costs 100 points a level.</summary>
    /// <param name="id">The pass's id. Its free item is the id plus 1, and the entry of a level the id plus 10 times the level.</param>
    /// <param name="points">Technical name of the currency of its points.</param>
    /// <param name="rewards">What each level gives.</param>
    public static RewardPass Pass(long id, string points, params IReadOnlyList<RewardItem> rewards) =>
        new(id, $"Pass {id}", 0, points, 0, 4_000_000_000, id + 1, [new RewardPassPage(id + 2, [.. rewards.Select((reward, index) => Entry(id, index + 1, reward))])]);

    /// <summary>Replaces the Reward Passes of a content folder, with the free item of each.</summary>
    /// <param name="directory">The content folder.</param>
    /// <param name="pointsFrom">Technical name of the currency that becomes points.</param>
    /// <param name="passes">Its new passes.</param>
    public static void Write(string directory, string pointsFrom, params IReadOnlyList<RewardPass> passes) =>
        Write(directory, pointsFrom, [.. passes.Select(pass => pass.FreeItem)], passes);

    /// <summary>Replaces the Reward Passes of a content folder.</summary>
    /// <param name="directory">The content folder.</param>
    /// <param name="pointsFrom">Technical name of the currency that becomes points.</param>
    /// <param name="items">The asset ids of its items.</param>
    /// <param name="passes">Its new passes.</param>
    public static void Write(string directory, string pointsFrom, IReadOnlyList<long> items, IReadOnlyList<RewardPass> passes) =>
        File.WriteAllText(Path.Combine(directory, AresContent.RewardPassesFile), JsonSerializer.Serialize(new
        {
            enabled = true,
            pointsFrom,
            items = items.Select(item => new ItemDescription(item, "OnlineItem", 1, Stackable: false, Unique: true, [], [])),
            passes,
        }));

    private static RewardPassEntry Entry(long pass, int level, RewardItem reward) => new(pass + (level * 10), level, 100, [reward]);
}
