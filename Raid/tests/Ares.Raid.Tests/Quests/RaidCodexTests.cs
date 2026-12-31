using System.Globalization;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Common.Game.Quests;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.Tests.World;
using Ares.Raid.World;
using Ares.Raid.World.Codex;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Pings;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.Quests;

/// <summary>What raiders do on a made-up map as it unlocks texts of their Codex and counts for their statistics, and what their clients are told.</summary>
public sealed class RaidCodexTests
{
    private const string Cell = "/Game/Synthetic/Cells/Codex";
    private const string RadioAsset = "DA_InteractQuest_Radio";
    private const string YardAsset = "DA_WorldQuest_Yard";
    private const long Radio = 9;
    private const long Yard = 5;
    private const long WaspId = 20;
    private const long Mate = 43;
    private const long Stranger = 50;

    private const int Hurt = 1;
    private const int Kill = 2;
    private const int PingIt = 3;
    private const int HurtBy = 4;
    private const int Visit = 5;
    private const int Use = 6;
    private const int Own = 7;
    private const int Leave = 8;
    private const int HurtRaider = 9;
    private const int HurtByRaider = 10;
    private const int KillWithWires = 11;

    private static readonly int[] s_all = [Hurt, Kill, PingIt, HurtBy, Visit, Use, Own, Leave, HurtRaider, HurtByRaider, KillWithWires];

    private static readonly Lazy<RaidGameData> s_raid = new(Create, LazyThreadSafetyMode.ExecutionAndPublication);

    private static Vector3D YardPlace => SyntheticHarvester.Start with { Y = SyntheticHarvester.Start.Y + 3000 };

    // What the loadouts have none of.
    private static ItemDefinition Wires => TestGameData.Data.Items.ByTechnicalName[ItemTechnicalNames.Wires];

    [Fact]
    public void Shots_at_an_arc_unlock_and_count_for_the_one_who_fired()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer player, out ScriptedPlayer mate);
        WorldArc arc = Wasp(raid, player);

        Destroy(player, arc);

        Assert.Equal([Hurt, Kill], Found(player));
        Assert.Empty(Found(mate));
        IReadOnlyList<PlayerStat> stats = Stats(player);
        long dealt = Sum(stats, PlayerStatEvents.Damaged, WaspId);
        Assert.True(dealt > 0);
        Assert.Equal(dealt, stats.Where(stat => stat.EventId == PlayerStatEvents.DamagedWithItem).Sum(stat => stat.Amount));
        Assert.Equal(1, Sum(stats, PlayerStatEvents.Killed, WaspId));
    }

    [Fact]
    public void A_ping_a_place_and_a_use_unlock_for_the_player_who_did_it()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer player, out ScriptedPlayer mate);
        WorldArc arc = Wasp(raid, player);
        NewPingRequest ping = new(new Vector3D(5, 0, 0), new Vector3D(0, 0, 1), PingSpace.Component, new PingAnchor(new NetObjectReference(arc.Guid)), PingBroadcast.Squad, null, "", null,
            PingIntent.Default);
        player.ComponentCall(ChannelLayout.Controller, player.Player.Controller, PingRequest.ComponentName, PingCalls.Request(ping, TestGameData.Data.GameplayTags.Tags.Length));
        Assert.Equal([PingIt], Found(player));

        raid.StandAt(player, YardPlace);
        raid.Run(1);
        Assert.Equal([PingIt, Visit], Found(player));

        player.Raid.Interacted(player.Member, 777, [RadioAsset], first: false);
        Assert.Equal([PingIt, Visit, Use], Found(player));
        Assert.Empty(Found(mate));
    }

    [Fact]
    public void An_item_the_player_gets_hold_of_unlocks_also_when_they_lose_it_again()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer player, out _);
        Assert.Empty(Found(player));

        Assert.Equal(1, player.Member.Inventory.PickUp(new ContainerItem(checked((ushort)Wires.UsableIndex), Guid.NewGuid(), 1, 1)));
        raid.Run(1);
        Assert.Equal([Own], Found(player));

        // Death takes the wires, but not the text, and a raid lost is none left.
        Assert.True(player.Member.Vitals.Kill());
        Assert.Equal([Own], player.Member.End!.CodexTexts);
        player.Raid.Interacted(player.Member, 777, [RadioAsset], first: false);
        Assert.Equal([Own], Found(player));
    }

    [Fact]
    public void Leaving_with_an_extraction_unlocks_and_says_how_the_raid_went()
    {
        _ = Party(out ScriptedPlayer player, out _);

        player.Member.Depart();

        Assert.Equal([Leave], player.Member.End!.CodexTexts);
        IReadOnlyList<PlayerStat> stats = player.Member.End.Stats;
        long map = player.Raid.GameData.QuestMap!.Value;
        Assert.Equal((1, 1, 0), (Sum(stats, PlayerStatEvents.RoundPlayed, map), Sum(stats, PlayerStatEvents.RoundWon, map), Sum(stats, PlayerStatEvents.RoundLost, map)));
        Assert.True(Sum(stats, PlayerStatEvents.RoundDuration, map) > 0);
        Assert.True(Sum(stats, PlayerStatEvents.RoundBeganWithValue, map) > 0);
        Assert.Equal(Sum(stats, PlayerStatEvents.RoundBeganWithValue, map), Sum(stats, PlayerStatEvents.RoundFinishedWithValue, map));
        Assert.Equal(player.Member.End.Experience, Sum(stats, PlayerStatEvents.Experience, 0));
    }

    [Fact]
    public void A_raid_a_server_error_ended_keeps_what_was_found_and_is_no_round()
    {
        _ = Party(out ScriptedPlayer player, out _);
        player.Raid.Interacted(player.Member, 777, [RadioAsset], first: true);

        player.Member.LeaveAfterError();

        Assert.Equal(RaidOutcomes.Returned, player.Member.End!.Outcome);
        Assert.Equal([Use], player.Member.End.CodexTexts);
        Assert.DoesNotContain(player.Member.End.Stats, stat => stat.EventId >= PlayerStatEvents.RoundPlayed);
    }

    [Fact]
    public void Only_a_hit_that_leaves_the_player_up_unlocks()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer player, out _);
        WorldArc arc = Wasp(raid, player);

        Hit(player, 1000, arc);
        Assert.True(player.Member.Vitals.IsDbno);
        Assert.Empty(Found(player));
        Assert.True(player.Member.Vitals.Kill(PlayerDeathCause.BledOut));

        // What downed them knocked them out.
        IReadOnlyList<PlayerStat> stats = player.Member.End!.Stats;
        Assert.Equal(1, Sum(stats, PlayerStatEvents.KilledBy, WaspId));
        Assert.True(Sum(stats, PlayerStatEvents.DamagedBy, WaspId) > 0);

        raid = Party(out player, out _);
        Hit(player, 5, Wasp(raid, player));
        Assert.Equal([HurtBy], Found(player));
    }

    [Fact]
    public void Raiders_of_other_squads_unlock_for_both_and_squadmates_do_not()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer player, out ScriptedPlayer mate);
        ScriptedPlayer stranger = raid.Join(Stranger, Loadout() with { UserId = Stranger });
        raid.Run(1);

        Hit(player, 5, by: mate);
        Assert.Empty(Found(player));
        Assert.Empty(Found(mate));

        Hit(player, 5, by: stranger);
        Assert.Equal([HurtByRaider], Found(player));
        Assert.Equal([HurtRaider], Found(stranger));

        Hit(player, 1000, by: stranger);
        Hit(player, 1000, by: stranger);
        Assert.True(player.Member.Vitals.IsDead);
        IReadOnlyList<PlayerStat> theirs = Stats(stranger);
        Assert.Equal((1, 1), (Sum(theirs, PlayerStatEvents.Downed, PlayerStatRaiders.Enemy), Sum(theirs, PlayerStatEvents.Killed, PlayerStatRaiders.Enemy)));
        IReadOnlyList<PlayerStat> own = player.Member.End!.Stats;
        Assert.Equal(1, Sum(own, PlayerStatEvents.KilledBy, PlayerStatRaiders.Enemy));
        Assert.Equal(Sum(theirs, PlayerStatEvents.Damaged, PlayerStatRaiders.Enemy), Sum(own, PlayerStatEvents.DamagedBy, PlayerStatRaiders.Enemy));
        Assert.True(Sum(Stats(mate), PlayerStatEvents.Damaged, PlayerStatRaiders.SquadMember) > 0);
    }

    [Fact]
    public void Heals_revives_containers_and_consumables_count()
    {
        _ = Party(out ScriptedPlayer player, out ScriptedPlayer mate);
        LootContainerClass container = RealGameData.Data.Loot.ContainerClasses[0];
        ItemDefinition bandage = player.Raid.GameData.Items.Carried.Values.First(item => item.Category == ItemCategory.Consumable);
        Guid used = Guid.NewGuid();
        Assert.Equal(2, player.Member.Inventory.PickUp(new ContainerItem(checked((ushort)bandage.UsableIndex), used, 2, 1)));

        player.Raid.NoteHeal(mate.Member, player.Member.Id, bandage.TechnicalName, 12.4);
        player.Raid.Revived(player.Member, mate.Member);
        player.Raid.Searched(player.Member, container, 701, first: true);
        player.Raid.Searched(player.Member, container, 701, first: false);
        player.Raid.Searched(player.Member, container, 702, first: false);
        Guid held = player.Member.Inventory.Containers.SelectMany(part => part.Items).OfType<ContainerItem>().First(item => item.AssetIndex == bandage.UsableIndex).Id;
        Assert.True(player.Member.Inventory.TakeFrom(held, 1));

        IReadOnlyList<PlayerStat> stats = Stats(player);
        Assert.Equal((12, 1, 2, 1), (Sum(stats, PlayerStatEvents.Healed, PlayerStatRaiders.SquadMember), Sum(stats, PlayerStatEvents.Revived, PlayerStatRaiders.SquadMember),
            Sum(stats, PlayerStatEvents.LootedContainer, 0), Sum(stats, PlayerStatEvents.UsedConsumable, bandage.AssetId)));
        Assert.Equal(1, Sum(Stats(mate), PlayerStatEvents.RevivedBy, PlayerStatRaiders.SquadMember));
    }

    [Fact]
    public void The_client_is_told_the_texts_once_and_then_each_time_one_unlocks()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer player, out _);
        Dictionary<string, object?> first = Assert.Single(Told(player));
        Assert.Equal(s_all.Select(id => (long)id), Assert.IsType<object[]>(first[PropertyNames.CodexSectionKeys]).Select(key => Convert.ToInt64(key, CultureInfo.InvariantCulture)));
        Assert.All(Values(first), Assert.False);

        player.Sent.Clear();
        raid.Run(1);
        Assert.Empty(Told(player));
        player.Raid.Interacted(player.Member, 777, [RadioAsset], first: true);
        raid.Run(1);
        Dictionary<string, object?> next = Assert.Single(Told(player));
        Assert.Equal([PropertyNames.CodexSectionUnlockValues], next.Keys);
        Assert.Equal(s_all.Select(id => id == Use), Values(next));

        // The same again is nothing new.
        player.Sent.Clear();
        player.Raid.Interacted(player.Member, 777, [RadioAsset], first: true);
        raid.Run(1);
        Assert.Empty(Told(player));

        // Who connects again gets the whole list, with the unlocked ones in it from the start.
        raid.Disconnect(player);
        raid.Run(1);
        Dictionary<string, object?> again = Assert.Single(Told(raid.JoinParty(player.Member.Id)));
        Assert.True(again.ContainsKey(PropertyNames.CodexSectionKeys));
        Assert.Equal(s_all.Select(id => id == Use), Values(again));
    }

    [Fact]
    public void A_player_with_nothing_to_find_is_told_of_nothing()
    {
        _ = RealGameData.Require();
        ScriptedRaiders raid = new(new ScriptedPlayer(gameData: s_raid.Value, loadout: InventoryTests.StandardLoadout()));
        raid.Run(1);

        Assert.Empty(raid.First.Member.Codex.Texts);
        Assert.Empty(Told(raid.First));
    }

    private static IEnumerable<bool> Values(Dictionary<string, object?> told) => Assert.IsType<object[]>(told[PropertyNames.CodexSectionUnlockValues]).Cast<bool>();

    private static IEnumerable<int> Found(ScriptedPlayer player)
    {
        PlayerCodex codex = player.Member.Codex;
        return codex.Texts.Zip(codex.State.Found).Where(entry => entry.Second).Select(entry => entry.First.Id);
    }

    private static IReadOnlyList<PlayerStat> Stats(ScriptedPlayer player) => player.Member.Tally.Finish([]);

    private static long Sum(IReadOnlyList<PlayerStat> stats, int statEvent, long target) =>
        stats.Where(stat => stat.EventId == statEvent && stat.TargetId == target).Sum(stat => stat.Amount);

    private static void Hit(ScriptedPlayer victim, double amount, WorldArc? arc = null, ScriptedPlayer? by = null)
    {
        Vector3D at = victim.Member.Spawn.Location;
        _ = victim.Raid.PlayerDamage.Apply(victim.Member, new PlayerHit([new PlayerDamagePart(ArcDamageType.ArmorBypass, amount)], null), "a test",
            new PlayerHitSource(0, arc?.Index, null, at with { X = at.X + 500 }, at, default, TestGameData.Data.Names.BulletDamageTag), attacker: by?.Member.Id);
    }

    private static void Destroy(ScriptedPlayer player, WorldArc arc)
    {
        foreach (string bone in (string[])["Thruster_L_01", "Thruster_L_02", "Thruster_R_01", "Thruster_R_02"])
        {
            if (!player.Raid.Arcs.IsWreck(arc))
            {
                player.Raid.BulletHits.Sink!.Hit(ArcDamageTests.Shot(player.Member.Id, arc, player.Raid.Arcs.Pose(arc).Location, 300, bone).FromHand(player.Raid));
            }
        }

        Assert.True(player.Raid.Arcs.IsWreck(arc));
    }

    private static WorldArc Wasp(ScriptedRaiders raid, ScriptedPlayer near)
    {
        Vector3D at = near.Member.Spawn.Location;
        WorldArc arc = near.Raid.Arcs.Spawn(Arcs.Wasp, at with { X = at.X + 800, Z = at.Z + 300 }, default)!;
        Assert.Equal(AdminRefusal.None, near.Operator.ForceArcAlertness(arc.Index, ArcAiState.Idle, null));
        raid.Run(3);
        return arc;
    }

    private static PlayerLoadout Loadout() => WeaponTests.WithWeapons() with { LockedCodexTexts = s_all };

    private static ScriptedRaiders Party(out ScriptedPlayer player, out ScriptedPlayer mate)
    {
        _ = RealGameData.Require();
        player = new ScriptedPlayer(gameData: s_raid.Value, party: [42, Mate], loadout: Loadout());
        ScriptedRaiders raid = new(player);
        mate = raid.JoinParty(Mate);
        raid.Run(1);
        return raid;
    }

    // What the client was told of its Codex, bunch by bunch.
    private static List<Dictionary<string, object?>> Told(ScriptedPlayer player)
    {
        PropertyCodec codec = new(new ValueCodec(GameReplication.Catalog, []));
        PropertyLayout layout = new(GameReplication.Catalog, ClassPaths.PioneerPlayerCodexComponent);
        List<Dictionary<string, object?>> told = [];
        foreach (ChannelBunch bunch in player.Sent.Where(bunch => bunch is { Channel: ChannelLayout.Controller, Opened: false, PackageExports: false }).OrderBy(bunch => bunch.Sequence))
        {
            BitReader reader = new(bunch.Payload, bunch.PayloadBits);
            BitReader start = new(bunch.Payload, bunch.PayloadBits);
            _ = start.ReadBit();
            if (!start.ReadBit() && NetGuid.Read(start) == player.Player.Codex)
            {
                told.Add(codec.Decode(layout, StableSubobjectContent.Read(reader).Content));
            }
        }

        return told;
    }

    private static RaidGameData Create()
    {
        string directory = Path.Combine(Path.GetTempPath(), "ares-codex-" + Guid.NewGuid().ToString("N"));
        try
        {
            string wasp = WaspId.ToString(CultureInfo.InvariantCulture);
            string wires = Wires.AssetId.ToString(CultureInfo.InvariantCulture);
            ShippedContent.CopyTo(directory);
            TestCodex.Write(directory,
                TestCodex.Find(Hurt, CodexObjectiveTypes.Damage, (QuestGoals.Target, wasp), ("EnemyTargetType", "1")),
                TestCodex.Find(Kill, CodexObjectiveTypes.KillEnemy, (QuestGoals.Target, wasp)),
                TestCodex.Find(PingIt, CodexObjectiveTypes.Ping, (QuestGoals.Target, wasp)),
                TestCodex.Find(HurtBy, CodexObjectiveTypes.ReceiveDamage, ("Instigator", wasp)),
                TestCodex.Find(Visit, CodexObjectiveTypes.VisitPoi, (QuestGoals.Place, "5")),
                TestCodex.Find(Use, CodexObjectiveTypes.Interact, (QuestGoals.Target, "9")),
                TestCodex.Find(Own, CodexObjectiveTypes.Obtain, (QuestParameters.Item, wires)),
                TestCodex.Find(Leave, CodexObjectiveTypes.Extract),
                TestCodex.Find(HurtRaider, CodexObjectiveTypes.Damage, ("EnemyTargetType", "2")),
                TestCodex.Find(HurtByRaider, CodexObjectiveTypes.ReceiveDamage, ("InstigatorTargetType", "2")),
                TestCodex.Find(KillWithWires, CodexObjectiveTypes.KillEnemy, (QuestGoals.Target, wasp), (QuestParameters.Item, wires)));
            QuestTargets targets = new SyntheticGameData().With(content => content with
            {
                QuestTargets = [new QuestTarget(Yard, YardAsset, QuestTargetKind.Area), new QuestTarget(Radio, RadioAsset, QuestTargetKind.Interaction)],
                QuestEnemies = [new QuestEnemy(Arcs.Wasp.Class.Class, WaspId, [])],
            }).Build().QuestTargets;
            return SyntheticHarvester.EmptyMap(Cell, content => content with
            {
                PointsOfInterest = [new PointOfInterest(Cell, "Yard", null, null, default, [], [QuestGoals.Cube(YardPlace, 300)])],
                QuestAreas = [new QuestArea(Cell, "Yard", [YardAsset])],
            }, AresContent.Load(directory), targets);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
