using Ares.Common.Game.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.Tests.World;

public sealed class EndOfRoundJourneyTests
{
    [Fact]
    public void Extraction_snapshot_accumulates_distance_samples_and_counters()
    {
        PlayerJourney journey = new();
        journey.RecordLocation(new Vector3D(0, 0, 0));
        // Small steps (< 200 cm) should accumulate distance but not inflate sampled location count.
        journey.RecordLocation(new Vector3D(100, 0, 0));
        journey.RecordLocation(new Vector3D(250, 0, 0));
        journey.RecordLocation(new Vector3D(550, 0, 0));

        journey.RecordPlayerDamage();
        journey.RecordPlayerDamage();
        journey.RecordConstructDamage();
        journey.RecordKill();
        journey.RecordRevive();
        journey.RecordContainerOpened();
        journey.RecordContainerOpened();
        journey.RecordItemLooted();
        journey.RecordExtractionInteraction();

        JourneySummarySnapshot snap = journey.BuildSnapshot(
            map: "Dam_01_P",
            durationSeconds: 185.5,
            outcome: RaidOutcomes.Extracted,
            fullPlayerListCount: 6,
            squadMemberIdsCount: 3,
            endItemsCount: 4);

        Assert.Equal("Dam_01_P", snap.Map);
        Assert.Equal(185.5, snap.DurationSeconds);
        Assert.Equal(RaidOutcomes.Extracted, snap.Outcome);
        Assert.Equal(5.5, snap.DistanceMeters, precision: 5);
        Assert.Equal(3, snap.LocationCount);
        Assert.Equal(2, snap.PlayerDamagedCount);
        Assert.Equal(1, snap.ConstructDamagedCount);
        Assert.Equal(1, snap.PlayerKilledCount);
        Assert.Equal(1, snap.PlayerRevivedCount);
        Assert.Equal(2, snap.ContainersOpened);
        Assert.Equal(4, snap.ItemLootedCount);
        Assert.Equal(1, snap.ExtractionPointInteractionCount);
        Assert.Equal(6, snap.FullPlayerListCount);
        Assert.Equal(3, snap.SquadMemberIdsCount);
    }

    [Fact]
    public void Defeat_snapshot_keeps_zero_extraction_interactions_and_floor_defaults()
    {
        PlayerJourney journey = new();
        journey.RecordLocation(new Vector3D(100, 200, 0));
        journey.RecordPlayerDamage();
        journey.RecordContainerOpened();

        JourneySummarySnapshot snap = journey.BuildSnapshot(
            map: "BuriedCity_01_P",
            durationSeconds: -5.0,
            outcome: RaidOutcomes.Lost,
            fullPlayerListCount: 0,
            squadMemberIdsCount: 0,
            endItemsCount: 0);

        Assert.Equal("BuriedCity_01_P", snap.Map);
        Assert.Equal(0.0, snap.DurationSeconds);
        Assert.Equal(RaidOutcomes.Lost, snap.Outcome);
        Assert.Equal(0.0, snap.DistanceMeters);
        Assert.Equal(1, snap.LocationCount);
        Assert.Equal(1, snap.PlayerDamagedCount);
        Assert.Equal(0, snap.ConstructDamagedCount);
        Assert.Equal(0, snap.PlayerKilledCount);
        Assert.Equal(0, snap.PlayerRevivedCount);
        Assert.Equal(1, snap.ContainersOpened);
        Assert.Equal(1, snap.ItemLootedCount);
        Assert.Equal(0, snap.ExtractionPointInteractionCount);
        Assert.Equal(1, snap.FullPlayerListCount);
        Assert.Equal(1, snap.SquadMemberIdsCount);
    }
}
