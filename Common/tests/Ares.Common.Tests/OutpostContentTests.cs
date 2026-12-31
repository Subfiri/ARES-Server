using Ares.Common.Game.Content;
using Ares.Common.Testing;
using Ares.Structs.Backend.Progression;

namespace Ares.Common.Tests;

/// <summary><c>outpost.json</c> in a content folder.</summary>
public sealed class OutpostContentTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "ares-outpost-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void The_shipped_Outpost_has_a_place_for_every_station_and_offers_for_all_furniture()
    {
        AresContent content = ShippedContent.Value;
        OutpostContent outpost = content.Outpost;
        long[] rooms = [.. outpost.Definitions.Select(definition => definition.GameAssetId).Where(outpost.IsRoom)];
        HashSet<long> sold = [.. content.OutpostOffers.SelectMany(offer => offer.RewardPackage.RewardedItems).Select(reward => reward.GameAssetId)];

        Assert.Equal((5, 4), (rooms.Length, outpost.Levels.Count));
        Assert.All(content.Workshop.Stations.Keys, station => Assert.Contains(rooms, room => Enumerable.Range(0, outpost.Slots(room).Count).Any(slot => outpost.Allows(room, slot, station))));
        Assert.All(outpost.Definitions.Select(definition => definition.GameAssetId).Where(asset => outpost.IsPiece(asset) && !outpost.IsRoom(asset)), asset =>
        {
            Assert.Contains(asset, sold);
            Assert.NotNull(outpost.Recycled(asset));
        });
        Assert.All(content.OutpostOffers.SelectMany(offer => offer.RequiredItems).Select(required => required.ItemGameAssetId).Where(asset => content.RecipeUnlocks.Any(unlock => unlock.GameAssetId == asset)),
            unlock => Assert.True(sold.Contains(unlock) || outpost.Levels.Any(level => level.Rewards.Contains(unlock)) || outpost.MoveIn.RewardPackage.RewardedItems.Any(reward => reward.GameAssetId == unlock)));
    }

    [Fact]
    public void A_contradictory_Outpost_is_refused()
    {
        OfferRewardedItem hall = TestOutpost.First[0];
        OfferRewardedItem rooms = TestOutpost.First[1];
        Refused("more rooms than the one before", levels: [new OutpostLevel(2, []), new OutpostLevel(2, [])]);
        Refused("gives 9 for a level", levels: [new OutpostLevel(1, [9])]);
        Refused("waits for project 9", project: 9);
        Refused("give the first room and count it", moveIn: TestOutpost.Move(rooms));
        Refused("give the first room and count it", moveIn: TestOutpost.Move(hall with { Slots = [] }));
        Refused("must each hold another piece", moveIn: TestOutpost.Move(hall, rooms));
        Refused("name none twice", moveIn: TestOutpost.Move(rooms, TestOutpost.Reward(TestOutpost.Chair, "a"), TestOutpost.Reward(TestOutpost.Chair, "a")));
        Refused("holds something its slot does not allow", moveIn: TestOutpost.Move(TestOutpost.Reward(TestOutpost.Hall, "", "", "", "chair"), rooms, TestOutpost.Reward(TestOutpost.Chair, "chair")));
        Refused("must be defined", moveIn: TestOutpost.Move(hall with { Slots = [] }, rooms) with { OwnerGameAssetId = 9 });
    }

    private void Refused(string problem, int project = 0, IReadOnlyList<OutpostLevel>? levels = null, OfferDescription? moveIn = null)
    {
        ShippedContent.CopyTo(_directory);
        TestQuests.Write(_directory);
        TestOutpost.Write(_directory, project: project, levels: levels, moveIn: moveIn);
        AresContentException error = Assert.Throws<AresContentException>(() => AresContent.Load(_directory));
        Assert.Contains(AresContent.OutpostFile, error.Message, StringComparison.Ordinal);
        Assert.Contains(problem, error.Message, StringComparison.Ordinal);
    }
}
