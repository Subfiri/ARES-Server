using Ares.Common.Game.Enemies;
using Ares.Common.Testing;
using Ares.Raid.World.Enemies;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.Tests.World;

/// <summary>Open-core hit staggers on Queen and Matriarch and longest-wins overlap behavior.</summary>
public sealed class GiantCoreStaggerTests
{
    private const double Precision = 1e-9;
    private const string CoreTag = "Part.Decorator.ID.Core";
    private const string LegTag = "Part.Decorator.ID.Leg";

    [Fact]
    public void Shipped_queen_and_matriarch_content_configure_ten_second_open_core_hit_stagger()
    {
        foreach (ArcClass giant in new[] { Arcs.Queen, Arcs.Matriarch })
        {
            ArcProfile profile = ShippedContent.Value.ArcProfiles[giant];
            ArcStaggerProfile core = Assert.Single(profile.Staggers,
                rule => rule.PartTags.Contains(CoreTag, StringComparer.Ordinal));

            Assert.Equal(10, core.Seconds);
            Assert.True(core.OnHit);
            Assert.True(core.OpenCoreOnly);
            Assert.True(core.Again);
        }
    }

    [Fact]
    public void Animator_reports_core_open_for_queen_attack_window_and_matriarch_stun()
    {
        ArcAnimator queen = new(Arcs.Queen.Animations!);
        Assert.False(queen.CoreOpen);
        queen.CoverCore(10, attack: true, stunned: false);
        Assert.True(queen.CoreOpen);
        queen.CoverCore(13.1, attack: true, stunned: false);
        Assert.False(queen.CoreOpen);

        ArcAnimator matriarch = new(Arcs.Matriarch.Animations!);
        Assert.False(matriarch.CoreOpen);
        matriarch.CoverCore(10, attack: false, stunned: true);
        Assert.True(matriarch.CoreOpen);
        matriarch.CoverCore(11, attack: false, stunned: false);
        Assert.False(matriarch.CoreOpen);
    }

    [Fact]
    public void Open_core_hit_staggers_both_giants_for_ten_seconds_while_closed_core_hit_does_not()
    {
        ArcDamagePart core = new(1, "Core_01", [CoreTag], ArcResistanceGroup.Critical, -1, 2000, false, false, false, true);

        foreach (ArcClass giant in new[] { Arcs.Queen, Arcs.Matriarch })
        {
            IReadOnlyList<ArcStaggerProfile> rules = ShippedContent.Value.ArcProfiles[giant].Staggers;

            // Closed core: hitting the core does not stagger.
            Assert.Null(WorldArcs.PickStagger(rules, [], [core], staggered: false, double.NegativeInfinity, inCombat: true, coreOpen: false, now: 10));

            // Open core: hitting the core staggers for 10 seconds.
            (ArcDamagePart part, ArcStaggerProfile stagger, double until) = Assert.NotNull(
                WorldArcs.PickStagger(rules, [], [core], staggered: false, double.NegativeInfinity, inCombat: true, coreOpen: true, now: 10));
            Assert.Equal(core.PartId, part.PartId);
            Assert.Equal(10, stagger.Seconds, Precision);
            Assert.Equal(20, until, Precision);
        }
    }

    [Fact]
    public void Overlapping_staggers_keep_the_longer_remaining_duration()
    {
        ArcDamagePart leg = new(2, "Leg_01", [LegTag], ArcResistanceGroup.Armor, -1, 100, false, false, false, false);
        ArcDamagePart core = new(1, "Core_01", [CoreTag], ArcResistanceGroup.Critical, -1, 2000, false, false, false, true);
        IReadOnlyList<ArcStaggerProfile> rules =
        [
            new ArcStaggerProfile([LegTag], 5, Again: true, CombatOnly: false),
            new ArcStaggerProfile([CoreTag], 10, Again: true, CombatOnly: false, OnHit: true, OpenCoreOnly: true),
        ];

        // Start a 5s leg stagger at t=10 (ends at t=15).
        (_, _, double legUntil) = Assert.NotNull(
            WorldArcs.PickStagger(rules, [leg], [], staggered: false, double.NegativeInfinity, inCombat: true, coreOpen: false, now: 10));
        Assert.Equal(15, legUntil, Precision);

        // At t=11, an open-core hit triggers a 10s stagger (ends at t=21 > 15): longer wins.
        (_, _, double coreUntil) = Assert.NotNull(
            WorldArcs.PickStagger(rules, [], [core], staggered: true, legUntil, inCombat: true, coreOpen: true, now: 11));
        Assert.Equal(21, coreUntil, Precision);

        // At t=12, another 5s leg break (would end at t=17 <= 21) must NOT shorten the 10s stagger.
        Assert.Null(WorldArcs.PickStagger(rules, [leg], [], staggered: true, coreUntil, inCombat: true, coreOpen: false, now: 12));
    }
}
