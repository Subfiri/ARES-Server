using Ares.Common.Game.Content;
using Ares.Common.Game.RewardPasses;
using Ares.Common.Testing;

namespace Ares.Common.Tests;

/// <summary><c>reward-passes.json</c> in a content folder.</summary>
public sealed class RewardPassContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-passes-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_passes_have_a_free_reward_on_every_level()
    {
        RewardPassContent passes = ShippedContent.Value.RewardPasses;

        Assert.True(passes.Enabled);
        Assert.Equal(passes.PointsFrom, ShippedContent.Value.Feats.Currencies[0]);
        Assert.Equal([("Frozen Trail", 60, 50, 9000L), ("Legacy", 62, 0, 6200L), ("Flickering Flames", 12, 10, 1665L)],
            passes.Passes.Select(pass => (pass.Name, pass.Entries.Count(entry => !entry.Premium), pass.Entries.Count(entry => entry.Premium), pass.Entries.Sum(entry => entry.Cost))));
        Assert.All(passes.Passes, pass => Assert.Equal(Enumerable.Range(1, pass.Entries[^1].Level), pass.Entries.Where(entry => !entry.Premium).Select(entry => entry.Level)));
    }

    [Fact]
    public void A_contradictory_file_is_refused()
    {
        RewardPass pass = TestRewardPasses.Pass(100, "points", new RewardPassItem(1));
        RewardPassEntry entry = pass.Entries[0];
        Refused("defines 100 twice", pass, pass with { FreeItem = 7 });
        Refused("defines 110 twice", With(entry, entry));
        Refused("must end after it starts", pass with { EndAt = 0 });
        Refused("premiumItem among the items", pass with { PremiumItem = 7 });
        Refused("level from 1", With(entry with { Level = 0 }));
        Refused("cost from 0", With(entry with { Cost = -1 }));
        Refused("rewards", With(entry with { Rewards = [] }));
        Refused("amounts from 1", With(entry with { Rewards = [new RewardPassItem(1, Parts: [new RewardPassItem(2, 0)])] }));
        Refused("premiumItem if it is premium", With(entry with { Premium = true }));
        return;

        RewardPass With(params IReadOnlyList<RewardPassEntry> entries) => pass with { Pages = [new RewardPassPage(1, entries)] };
    }

    private void Refused(string problem, params IReadOnlyList<RewardPass> passes)
    {
        ShippedContent.CopyTo(_directory);
        TestRewardPasses.Write(_directory, "points", passes);
        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(AresContent.RewardPassesFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }
}
