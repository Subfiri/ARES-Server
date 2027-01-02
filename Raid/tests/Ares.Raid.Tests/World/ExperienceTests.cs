using System.Globalization;
using System.Text.Json.Nodes;
using Ares.Common.Game.Content;
using Ares.Common.Game.Experience;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>What earns experience in a raid, by the shipped rules, and what the clients are sent of it.</summary>
public sealed class ExperienceTests
{
    private const string Thruster = "Thruster_L_01";
    private const string OtherThruster = "Thruster_L_02";

    private static ExperienceRules Rules => TestGameData.Raid.Experience.Rules;

    [Fact]
    public void Damage_to_an_arcs_frame_and_destroying_it_earn_experience_and_the_squadmate_who_helped_an_assist()
    {
        (ScriptedPlayer host, ScriptedPlayer first, ScriptedPlayer second) = Squad();
        (WorldArcs arcs, WorldArc arc, Vector3D at) = Wasp(host);
        ArcExperience wasp = Rules.Arcs[arc.Class.Name];
        double full = arcs.Health(arc)!.FrameHealth;

        // The thruster passes damage on to the frame; only that counts.
        Hit(host, ArcDamageTests.Shot(first.Member.Id, arc, at, 3000, Thruster));
        int damage = (int)(wasp.DamagePerPoint * (full - arcs.Health(arc)!.FrameHealth));
        Assert.True(damage > 0);
        AssertEarned(first, (ExperienceCategory.DamageArc, damage));

        double left = arcs.Health(arc)!.FrameHealth;
        KillWith(host, second.Member.Id, arc, at);
        Assert.True(arcs.IsWreck(arc));
        Assert.Equal((int)(wasp.DamagePerPoint * left), Earned(second, ExperienceCategory.DamageArc), 2.0);
        Assert.Equal(wasp.Kill, Earned(second, ExperienceCategory.KillArc));
        Assert.Equal(0, Earned(second, ExperienceCategory.KillAssistArc));
        AssertEarned(first, (ExperienceCategory.DamageArc, damage), (ExperienceCategory.KillAssistArc, wasp.KillAssist));
        AssertEarned(host);

        // Every event of it pops up.
        Assert.Equal([Entry(ExperienceCategory.DamageArc, damage), Entry(ExperienceCategory.KillAssistArc, wasp.KillAssist)], first.Member.Experience.PopupsSince(0));

        // The wreck earns nothing more.
        long total = second.Member.Experience.Report.Total;
        Hit(host, ArcDamageTests.Shot(second.Member.Id, arc, at, 300, OtherThruster));
        arcs.Break(arc, "0");
        Assert.Equal(total, second.Member.Experience.Report.Total);
    }

    [Fact]
    public void Another_squad_that_damaged_the_arc_gets_no_assist()
    {
        (ScriptedPlayer host, ScriptedPlayer first, _) = Squad();
        (_, WorldArc arc, Vector3D at) = Wasp(host);
        Hit(host, ArcDamageTests.Shot(host.Member.Id, arc, at, 3000, Thruster));
        long earned = host.Member.Experience.Report.Total;
        KillWith(host, first.Member.Id, arc, at);

        Assert.Equal(Rules.Arcs[arc.Class.Name].Kill, Earned(first, ExperienceCategory.KillArc));
        Assert.Equal(earned, host.Member.Experience.Report.Total);
    }

    [Fact]
    public void An_operators_kill_earns_nothing()
    {
        (ScriptedPlayer host, _, _) = Squad();
        (WorldArcs arcs, WorldArc arc, Vector3D at) = Wasp(host);
        Hit(host, ArcDamageTests.Shot(host.Member.Id, arc, at, 3000, Thruster));
        long earned = host.Member.Experience.Report.Total;

        Assert.NotNull(arcs.Break(arc, arcs.Health(arc)!.Model.FramePartId.ToString(CultureInfo.InvariantCulture)));

        Assert.True(arcs.IsWreck(arc));
        Assert.Equal(earned, host.Member.Experience.Report.Total);
    }

    [Theory]
    [InlineData(ArcDeathCause.Stuck, 29, true, false)]
    [InlineData(ArcDeathCause.UpsideDown, 31, false, false)]
    [InlineData(ArcDeathCause.Collision, 2, true, true)]
    [InlineData(ArcDeathCause.Collision, 20, true, false)]
    public void An_arc_that_dies_by_itself_counts_for_its_last_attacker_for_a_while(ArcDeathCause cause, double after, bool killed, bool damaged)
    {
        (ScriptedPlayer host, ScriptedPlayer first, ScriptedPlayer second) = Squad();
        (_, WorldArc arc, _) = Wasp(host);
        RaidExperience experience = host.Raid.Experience;
        ArcExperience wasp = Rules.Arcs[arc.Class.Name];

        // Damage to a part other than the frame makes an attacker too.
        experience.ArcDamaged(new ArcDamageTaken(arc, ArcDeathCause.Shot, 0, 0, false, 1000), second.Member.Id);
        experience.ArcDamaged(new ArcDamageTaken(arc, ArcDeathCause.Shot, 0, 0, false, 1001), first.Member.Id);
        experience.ArcDamaged(new ArcDamageTaken(arc, cause, 0, 10, true, 1001 + after), null);

        Assert.Equal(killed ? wasp.Kill : 0, Earned(first, ExperienceCategory.KillArc));
        Assert.Equal(killed ? wasp.KillAssist : 0, Earned(second, ExperienceCategory.KillAssistArc));
        Assert.Equal(damaged ? (int)(wasp.DamagePerPoint * 10) : 0, Earned(first, ExperienceCategory.DamageArc));
    }

    [Fact]
    public void Hurting_and_downing_a_raider_of_another_squad_earns_experience_without_popups()
    {
        (ScriptedPlayer victim, ScriptedPlayer first, ScriptedPlayer second) = Squad();
        RaiderExperience rules = Rules.Raiders;

        double helped = Hurt(victim, second, 30);
        double dealt = Hurt(victim, first, 1000);
        Assert.Equal(PlayerStateStatus.Dbno, victim.Member.Vitals.Status);
        AssertEarned(second, (ExperienceCategory.DamageRaider, (int)(rules.DamagePerPoint * helped)), (ExperienceCategory.KillAssistRaider, rules.KnockdownAssist));
        AssertEarned(first, (ExperienceCategory.DamageRaider, (int)(rules.DamagePerPoint * dealt)), (ExperienceCategory.KillRaider, rules.Knockdown));

        // Neither the damage while down nor the death earns anything.
        long total = first.Member.Experience.Report.Total;
        while (victim.Member.Vitals.Status != PlayerStateStatus.Dead)
        {
            Hurt(victim, first, 50);
        }

        Assert.Equal(total, first.Member.Experience.Report.Total);
        Assert.Equal((0, 0), (first.Member.Experience.PopupsEnd, second.Member.Experience.PopupsEnd));
    }

    [Fact]
    public void Hurting_and_downing_a_squadmate_earns_nothing()
    {
        (_, ScriptedPlayer first, ScriptedPlayer second) = Squad();
        Hurt(first, second, 30);
        Hurt(first, second, 1000);
        Assert.Equal(PlayerStateStatus.Dbno, first.Member.Vitals.Status);
        AssertEarned(first);
        AssertEarned(second);
    }

    [Fact]
    public void Downing_the_same_raider_again_earns_the_knockdown_only_after_a_while()
    {
        (ScriptedPlayer victim, ScriptedPlayer first, ScriptedPlayer second) = Squad();
        RaiderExperience rules = Rules.Raiders;
        double at = 200;
        Down(at);
        Assert.Equal((rules.Knockdown, rules.KnockdownAssist), Downs());

        Down(at += rules.RepeatKnockdownSeconds - 1);
        Assert.Equal((rules.Knockdown, rules.KnockdownAssist), Downs());

        // The unrewarded down started the time again.
        Down(at += rules.RepeatKnockdownSeconds - 1);
        Assert.Equal((rules.Knockdown, rules.KnockdownAssist), Downs());

        Down(at + rules.RepeatKnockdownSeconds);
        Assert.Equal((2 * rules.Knockdown, 2 * rules.KnockdownAssist), Downs());
        return;

        void Down(double now)
        {
            victim.Service(now);
            if (victim.Member.Vitals.Status == PlayerStateStatus.Dbno)
            {
                Assert.True(victim.Member.Vitals.Revive());
            }

            Hurt(victim, second, 1);
            Hurt(victim, first, 1000);
            Assert.Equal(PlayerStateStatus.Dbno, victim.Member.Vitals.Status);
        }

        (int, int) Downs() => (Earned(first, ExperienceCategory.KillRaider), Earned(second, ExperienceCategory.KillAssistRaider));
    }

    [Fact]
    public void Searching_a_container_earns_once_per_player_and_pops_up_on_the_client()
    {
        ScriptedPlayer host = new();
        ScriptedPlayer other = new(host, 43);
        LootContainer container = LootTests.Cabinet(host);
        InteractionExperience search = Rules.Interactions[container.Class.Interactions.Single(Rules.Interactions.ContainsKey)];
        (uint frame, double at) = LootTests.Reach(host, container);
        (uint otherFrame, double otherAt) = LootTests.Reach(other, container, at);
        AssertEarned(host);

        host.Sent.Clear();
        (frame, at) = LootRevealTests.Open(host, container, frame, otherAt);
        AssertEarned(host, (search.Category, search.Amount));
        ChannelBunch popup = Popup(host, search.Category, search.Amount);
        host.Service(at += 0.05);
        Assert.Single(host.Sent, bunch => Same(bunch, popup));

        frame = LootRevealTests.Close(host, container, frame, at + 1);
        (frame, at) = LootRevealTests.Open(host, container, frame, at + 2);
        LootRevealTests.Close(host, container, frame, at + 1);
        AssertEarned(host, (search.Category, search.Amount));
        Assert.Single(host.Sent, bunch => Same(bunch, popup));

        // The other player is shown only their own.
        AssertEarned(other);
        LootRevealTests.Open(other, container, otherFrame, at + 2);
        AssertEarned(other, (search.Category, search.Amount));
    }

    [Fact]
    public void Each_interaction_of_an_object_counts_by_its_own_rule()
    {
        ScriptedPlayer host = new();
        ScriptedPlayer other = new(host, 43);
        RaidExperience experience = new(Rules with
        {
            Interactions = new Dictionary<string, InteractionExperience>
            {
                ["Search"] = new(200, ExperienceCategory.Scavenge, FirstOnly: false, Repeats: false),
                ["First"] = new(30, ExperienceCategory.Explore, FirstOnly: true, Repeats: false),
                ["Again"] = new(1, ExperienceCategory.QuestObjective, FirstOnly: false, Repeats: true),
            },
        }, host.Raid.Player, () => 0);

        experience.Interacted(host.Member, 1, ["Search", "First", "Unknown"], first: true);
        AssertEarned(host, (ExperienceCategory.Scavenge, 200), (ExperienceCategory.Explore, 30));
        experience.Interacted(other.Member, 1, ["Search", "First"], first: false);
        AssertEarned(other, (ExperienceCategory.Scavenge, 200));

        // The same object again gives nothing, another object does, and an interaction that repeats always does.
        experience.Interacted(host.Member, 1, ["Search"], first: false);
        experience.Interacted(host.Member, 2, ["Search", "Again"], first: true);
        experience.Interacted(host.Member, 2, ["Search", "Again"], first: false);
        AssertEarned(host, (ExperienceCategory.Scavenge, 400), (ExperienceCategory.Explore, 30), (ExperienceCategory.QuestObjective, 2));
    }

    [Fact]
    public void Breaching_a_door_earns_experience_when_it_opens()
    {
        ScriptedPlayer session = new();
        Door barricaded = session.Raid.Doors.Doors.First(door => TestGameData.Dam.Doors[door.Index].StartAsSealed);
        InteractionExperience breach = Rules.Interactions[GameNames.Interactions.BreachDoor];
        session.Possess();
        session.ReportVisible((barricaded.Cell, true, false));
        foreach (double at in (double[])[100.0, 106.0, 121.0, 121.5, 122.0, 122.5, 123.0])
        {
            session.Service(at);
        }

        session.Input(30, 33, barricaded.Breach);
        session.Service(123.5);
        Assert.Equal(1, session.Channels.DoorBreaches);
        AssertEarned(session);

        const double Done = 123.5 + DoorClasses.BreachAlignmentSeconds + DoorClasses.BreachHoldSeconds + 0.1;
        session.Service(Done);
        session.Input(33, 36);
        session.Service(Done + 0.1);
        AssertEarned(session, (breach.Category, breach.Amount));
        Assert.Single(session.Sent, bunch => Same(bunch, Popup(session, breach.Category, breach.Amount)));
    }

    [Fact]
    public void Opening_a_dead_raiders_body_earns_once_when_the_rules_have_it()
    {
        RaidGameData gameData = WithBodyExperience(amount: 40);
        (ScriptedPlayer dead, ScriptedPlayer looter, double at) = PlayerDeathTests.Two(gameData: gameData);
        Assert.True(dead.Member.Vitals.Kill());
        at = PlayerDeathTests.Run(dead, looter, at);
        AssertEarned(looter);

        PlayerDeathTests.OpenBody(dead, looter, ref at);
        AssertEarned(looter, (ExperienceCategory.Scavenge, 40));
        PlayerDeathTests.CloseBody(dead, looter, at += 0.1);
        PlayerDeathTests.OpenBody(dead, looter, ref at);
        AssertEarned(looter, (ExperienceCategory.Scavenge, 40));
    }

    [Fact]
    public void An_extracted_player_is_sent_their_experience_with_the_bonus_and_brings_home_the_total()
    {
        (ScriptedPlayer session, double leaves) = DepartureTests.Departing();
        session.Member.Experience.Earn(ExperienceCategory.Scavenge, 201, popup: false);
        double spawned = session.Member.SpawnedAt!.Value;

        session.Sent.Clear();
        session.Service(leaves + 0.05);
        int survived = (int)Math.Floor((Rules.SurvivalPerSecond * (leaves + 0.05 - spawned)) + 0.5);
        // The departed character's client is shown no popup any more.
        Assert.DoesNotContain(session.Sent, bunch => Same(bunch, Popup(session, ExperienceCategory.TimeOnSurface, survived)));

        long sum = 201 + survived;
        long total = sum + (long)Math.Floor((sum * Rules.ExtractionBonus) + 0.5);
        Assert.Equal((RaidOutcomes.Extracted, total), (session.Member.End!.Outcome, session.Member.End.Experience));
        Assert.Equal(leaves + 0.05 - spawned, session.Member.End.Seconds, 6);

        // Nothing is earned after the end.
        session.Member.Experience.Earn(ExperienceCategory.KillArc, 100, popup: true);
        session.Service(leaves + 0.1);
        (Dictionary<string, object?>[] entries, Dictionary<string, object?>[] rewards) = SentReport(session);
        Assert.Equal([(CategoryId(ExperienceCategory.Scavenge), 201), (CategoryId(ExperienceCategory.TimeOnSurface), survived)],
            entries.Select(entry => ((long)entry[PropertyNames.CategoryId]!, (int)entry[PropertyNames.XpAmount]!)));
        Assert.Equal(new Dictionary<string, object?>
        {
            [PropertyNames.Reason] = 0UL,
            [PropertyNames.XpMultiplier] = Rules.ExtractionBonus,
            [PropertyNames.ItemAssetId] = TestGameData.Data.Experience.ItemAssetId,
            [PropertyNames.ItemAmountGrantedByServer] = 0L,
            [PropertyNames.SoftCapAmount] = -1L,
        }, Assert.Single(rewards));
    }

    [Fact]
    public void The_buff_of_a_players_Expeditions_is_a_bonus_of_its_own()
    {
        (ScriptedPlayer session, double leaves) = DepartureTests.Departing(InventoryTests.StandardLoadout() with { Bonuses = new RaidBonuses(0.05, 0) });
        session.Member.Experience.Earn(ExperienceCategory.Scavenge, 1000, popup: false);

        session.Sent.Clear();
        session.Service(leaves + 0.05);
        session.Service(leaves + 0.1);

        (Dictionary<string, object?>[] entries, Dictionary<string, object?>[] rewards) = SentReport(session);
        Assert.Equal([(0UL, Rules.ExtractionBonus), (1UL, 0.05)], rewards.Select(reward => ((ulong)reward[PropertyNames.Reason]!, (double)reward[PropertyNames.XpMultiplier]!)));
        int sum = entries.Sum(entry => (int)entry[PropertyNames.XpAmount]!);
        Assert.Equal(sum + (long)Math.Floor((sum * (Rules.ExtractionBonus + 0.05)) + 0.5), session.Member.End!.Experience);
    }

    [Fact]
    public void A_dead_player_keeps_their_experience_without_the_bonus_and_sees_the_time_survived()
    {
        (ScriptedPlayer dead, ScriptedPlayer other, double at) = PlayerDeathTests.Two();
        dead.Member.Experience.Earn(ExperienceCategory.Scavenge, 200, popup: false);
        int survived = (int)Math.Floor((Rules.SurvivalPerSecond * (at - dead.Member.SpawnedAt!.Value)) + 0.5);
        Assert.True(dead.Member.Vitals.Kill());
        Assert.Equal((RaidOutcomes.Lost, 200L + survived), (dead.Member.End!.Outcome, dead.Member.End.Experience));
        Assert.Equal(at - dead.Member.SpawnedAt!.Value, dead.Member.End.Seconds, 6);

        dead.Sent.Clear();
        PlayerDeathTests.Run(dead, other, at);
        Assert.Single(dead.Sent, bunch => Same(bunch, Popup(dead, ExperienceCategory.TimeOnSurface, survived)));
        (Dictionary<string, object?>[] entries, Dictionary<string, object?>[] rewards) = SentReport(dead);
        Assert.Equal([(CategoryId(ExperienceCategory.Scavenge), 200), (CategoryId(ExperienceCategory.TimeOnSurface), survived)],
            entries.Select(entry => ((long)entry[PropertyNames.CategoryId]!, (int)entry[PropertyNames.XpAmount]!)));
        Assert.Empty(rewards);
    }

    [Fact]
    public void A_player_who_leaves_keeps_their_experience_without_the_bonus()
    {
        ScriptedPlayer session = new();
        session.Possess();
        (_, double at) = session.Settle(30, 101);
        session.Service(at + 10);
        session.Member.Experience.Earn(ExperienceCategory.Explore, 100, popup: false);
        session.Worlds.Leave(session.Raid.MatchId, [session.Member.Id]);

        ExperienceReport report = session.Member.Experience.Report;
        Assert.Null(report.ExtractionBonus);
        Assert.True(report.Total > 100);
        Assert.Equal(report.Total, session.Member.End!.Experience);
    }

    // A player alone (42), and a squad of two (43 and 44) in the same raid, all with a gun in hand.
    private static (ScriptedPlayer Alone, ScriptedPlayer First, ScriptedPlayer Second) Squad()
    {
        ScriptedPlayer alone = new(loadout: WeaponTests.WithWeapons());
        alone.Possess();
        alone.Worlds.Join(alone.Raid.MatchId, [43, 44], loadouts: [WeaponTests.WithWeapons() with { UserId = 43 }, WeaponTests.WithWeapons() with { UserId = 44 }]);
        ScriptedPlayer first = new(alone, 43, reserved: true);
        first.Possess();
        ScriptedPlayer second = new(alone, 44, reserved: true);
        second.Possess();
        return (alone, first, second);
    }

    private static (WorldArcs Arcs, WorldArc Arc, Vector3D At) Wasp(ScriptedPlayer session)
    {
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D feet = session.Member.Spawn.Location;
        Vector3D at = feet with { X = feet.X + 3000, Z = feet.Z + 300 };
        WorldArc arc = arcs.Spawn(Arcs.Wasp, at, default)!;
        arcs.Advance(1000);
        return (arcs, arc, at);
    }

    private static void Hit(ScriptedPlayer session, BulletHit hit) => session.Raid.BulletHits.Sink!.Hit(hit.FromHand(session.Raid));

    // The player shoots the ARC's thrusters until it is destroyed.
    private static void KillWith(ScriptedPlayer session, long shooter, WorldArc arc, Vector3D at)
    {
        foreach (string bone in (string[])[OtherThruster, Thruster, "Thruster_R_01", "Thruster_R_02"])
        {
            if (!session.Raid.Arcs.IsWreck(arc))
            {
                Hit(session, ArcDamageTests.Shot(shooter, arc, at, 300, bone));
            }
        }

        Assert.True(session.Raid.Arcs.IsWreck(arc));
    }

    // Damage one raider deals to another; returns the health it took.
    private static double Hurt(ScriptedPlayer victim, ScriptedPlayer attacker, double damage)
    {
        Vector3D at = victim.Member.Spawn.Location;
        PlayerHitSource shown = new(attacker.Player.Pawn, null, null, at, at, default, TestGameData.Data.Names.BulletDamageTag);
        return victim.Raid.PlayerDamage.Apply(victim.Member, new PlayerHit(ArcDamageType.Thermal, damage, ArmorZone.Body), "test", shown, attacker: attacker.Member.Id).HealthDealt;
    }

    // The shipped content with experience for opening a raider's body.
    private static RaidGameData WithBodyExperience(int amount)
    {
        string directory = Path.Combine(Path.GetTempPath(), "ares-experience-" + Guid.NewGuid().ToString("N"));
        try
        {
            ShippedContent.CopyTo(directory);
            string path = Path.Combine(directory, AresContent.ExperienceFile);
            JsonNode document = JsonNode.Parse(File.ReadAllText(path))!;
            document["interactions"]![GameNames.Interactions.LootRaider] = new JsonObject { ["amount"] = amount, ["category"] = "scavenge" };
            File.WriteAllText(path, document.ToJsonString());
            return new RaidGameData(TestGameData.Data, TestGameData.Dam, AresContent.Load(directory));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static long CategoryId(ExperienceCategory category) => TestGameData.Raid.Experience.CategoryId(category);

    private static ExperienceEntry Entry(ExperienceCategory category, int amount) => new(CategoryId(category), amount);

    private static int Earned(ScriptedPlayer session, ExperienceCategory category) =>
        session.Member.Experience.Report.Entries.FirstOrDefault(entry => entry.CategoryId == CategoryId(category)).Amount;

    private static void AssertEarned(ScriptedPlayer session, params (ExperienceCategory Category, int Amount)[] earned) =>
        Assert.Equal(earned.Select(entry => Entry(entry.Category, entry.Amount)), session.Member.Experience.Report.Entries);

    // The two logs of the end-of-round experience call the client was sent.
    private static (Dictionary<string, object?>[] Entries, Dictionary<string, object?>[] Rewards) SentReport(ScriptedPlayer session)
    {
        Dictionary<string, object?> parameters = Assert.Single(DepartureTests.Calls(session), call => call.Name == FunctionNames.ReceiveXpData).Parameters;
        return (Elements(PropertyNames.XpEventLog, PropertyNames.Entries), Elements(PropertyNames.XpBasedRewardsLog, PropertyNames.Rewards));

        Dictionary<string, object?>[] Elements(string log, string member) =>
            [.. Assert.IsType<object[]>(Assert.IsType<Dictionary<string, object?>>(parameters[log])[member]).Cast<Dictionary<string, object?>>()];
    }

    private static ChannelBunch Popup(ScriptedPlayer session, ExperienceCategory category, int amount) =>
        Bunches.Actor(ChannelLayout.Pawn, session.Raid.State.Replication.Calls().Call(PlayerClasses.Pawn.Class, FunctionNames.ClientOnPlayerXpLogUpdated,
            new Dictionary<string, object?> { [PropertyNames.CategoryId] = CategoryId(category), [PropertyNames.XpAmount] = amount }, RpcDirection.Client));

    private static bool Same(ChannelBunch bunch, ChannelBunch expected) =>
        bunch.Channel == expected.Channel && bunch.PayloadBits == expected.PayloadBits && bunch.Payload.AsSpan().SequenceEqual(expected.Payload);
}
