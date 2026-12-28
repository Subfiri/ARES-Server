using Ares.Structs.Backend.Progression;

namespace Ares.Structs.Tests.Backend;

public sealed class XpScoreTrackingItemsTests
{
    private static readonly long[] s_allIds =
    [
        XpScoreTrackingItems.CombatBaronSlayer,
        XpScoreTrackingItems.CombatDoubleKill,
        XpScoreTrackingItems.CombatKill,
        XpScoreTrackingItems.CombatMeleeKill,
        XpScoreTrackingItems.CombatQuadrupleKill,
        XpScoreTrackingItems.CombatQueenSlayer,
        XpScoreTrackingItems.CombatScrapAssist,
        XpScoreTrackingItems.CombatStunBoss,
        XpScoreTrackingItems.CombatStunMinion,
        XpScoreTrackingItems.CombatTripleKill,
        XpScoreTrackingItems.ExplorationActivateOutpost,
        XpScoreTrackingItems.ExplorationActivateRadar,
        XpScoreTrackingItems.ExplorationCraftFirstSchematic,
        XpScoreTrackingItems.ExplorationCraftLegendarySchematic,
        XpScoreTrackingItems.MatchDefeat,
        XpScoreTrackingItems.MatchVictory,
        XpScoreTrackingItems.TeamworkHealOtherPlayer,
        XpScoreTrackingItems.TeamworkHealSquadMate,
        XpScoreTrackingItems.TeamworkReviveOtherPlayer,
        XpScoreTrackingItems.TeamworkReviveSquadMate,
        XpScoreTrackingItems.TeamworkSquadSavior,
    ];

    [Fact]
    public void Decoded_asset_ids_are_distinct_non_zero_and_match_int32_range()
    {
        Assert.Equal(21, s_allIds.Length);
        Assert.Equal(s_allIds.Length, s_allIds.Distinct().Count());
        Assert.All(s_allIds, id => Assert.NotEqual(0L, id));
        Assert.All(s_allIds, id => Assert.Equal((int)id, id));
    }

    [Fact]
    public void Decoded_asset_ids_match_pak_values_and_do_not_collide_with_synced_tracking_items()
    {
        Assert.Equal(-2009357967L, XpScoreTrackingItems.CombatBaronSlayer);
        Assert.Equal(1599065380L, XpScoreTrackingItems.CombatKill);
        Assert.Equal(1209006446L, XpScoreTrackingItems.CombatQueenSlayer);
        Assert.Equal(879439524L, XpScoreTrackingItems.ExplorationActivateOutpost);
        Assert.Equal(-1891476527L, XpScoreTrackingItems.ExplorationActivateRadar);
        Assert.Equal(2105460563L, XpScoreTrackingItems.MatchDefeat);
        Assert.Equal(-772212335L, XpScoreTrackingItems.MatchVictory);
        Assert.Equal(1834958127L, XpScoreTrackingItems.TeamworkReviveOtherPlayer);
        Assert.Equal(-85697512L, XpScoreTrackingItems.TeamworkReviveSquadMate);
        Assert.Equal(1341503804L, XpScoreTrackingItems.TeamworkSquadSavior);
        Assert.DoesNotContain(SyncedLevelTrackingItems.RoundsPlayed, s_allIds);
    }
}
