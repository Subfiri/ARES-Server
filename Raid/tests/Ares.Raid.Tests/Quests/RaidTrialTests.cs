using System.Globalization;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Common.Game.Quests;
using Ares.Common.Game.Trials;
using Ares.Common.Testing;
using Ares.Raid.Tests.World;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.Quests;

/// <summary>Trials in a raid: what counts, and what the player's client is told.</summary>
public sealed class RaidTrialTests
{
    private const long Mate = 43;

    // One after the other: snowballs at ARCs, the same under a map condition the raid is not under, damage while riding a Wasp and lightning.
    private const int Snowballs = TestTrials.Trial;
    private const int Elsewhere = TestTrials.Trial + 1;
    private const int Riding = TestTrials.Trial + 2;
    private const int Struck = TestTrials.Trial + 3;
    private static readonly int[] s_trials = [Snowballs, Elsewhere, Riding, Struck];

    private static readonly Lazy<RaidGameData> s_raid = new(Create, LazyThreadSafetyMode.ExecutionAndPublication);

    private static ItemDefinition Snowball => TestGameData.Data.Items.ByTechnicalName["DA_Item_Snowball"];

    [Fact]
    public void The_client_is_told_which_Trials_there_are_then_what_counts_and_each_new_star()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer player);
        (Dictionary<string, object?> first, _) = Assert.Single(Told(player));
        Assert.Equal(1, first[PropertyNames.ObjectiveMultiplier]);
        Assert.Equal(s_trials.Select(trial => (long)trial), Numbers(first, PropertyNames.ObjectiveKeys));
        Assert.Equal([0L, 0, 0, 0], Numbers(first, PropertyNames.ObjectiveProgresses));
        player.Sent.Clear();

        // Two points each, and a star at ten.
        WorldArc wasp = Wasp(player);
        for (int thrown = 0; thrown < 5; thrown++)
        {
            Throw(raid, player, wasp);
        }

        Assert.Equal(5, player.Member.Quests.Amount(Snowballs).Total);
        Assert.Equal(0, player.Member.Quests.Amount(Elsewhere).Total);
        List<(Dictionary<string, object?> Values, bool Star)> told = Told(player);
        Assert.Equal([1L, 2, 3, 4, 5], told.Where(one => !one.Star).Select(one => Numbers(one.Values, PropertyNames.ObjectiveProgresses)[0]));
        Assert.DoesNotContain(told, one => one.Values.ContainsKey(PropertyNames.ObjectiveKeys) || one.Values.ContainsKey(PropertyNames.RequestedFinalizePlayer));
        IReadOnlyDictionary<string, object> star = Assert.IsType<IReadOnlyDictionary<string, object>>(Assert.Single(told, one => one.Star).Values[PropertyNames.AnnouncementData], exactMatch: false);
        Assert.Equal((TrialTexts.Description(Snowballs), 1), (star[PropertyNames.ObjectiveLocalizationKey], star[PropertyNames.MilestoneReached]));

        // The quests of the client know nothing of them, and the raid reports what it counted.
        Assert.Empty(player.Member.Quests.Shown);
        player.Sent.Clear();
        Assert.True(player.Member.Vitals.Kill());
        raid.Run(1);
        Assert.Equal([new QuestProgress(Snowballs, Snowballs, 5)], player.Member.End!.Quests);
        Assert.Equal(true, Told(player)[^1].Values[PropertyNames.RequestedFinalizePlayer]);
    }

    [Fact]
    public void A_snowball_that_hits_nobody_does_not_count()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer player);
        ThrowableDefinition kind = TestGameData.Data.Items.ThrowablesByTechnicalName[Snowball.TechnicalName];
        player.Raid.ThrowGrenade(player.Member, new ThrownGrenade(kind, Guid.NewGuid(), Frame: 0), new CameraView(player.Member.Spawn.Location, new Rotator(-80, 180, 0)), player.Now);
        raid.Run(3);
        Assert.Equal(0, player.Member.Quests.Amount(Snowballs).Total);
    }

    [Fact]
    public void Damage_counts_as_riding_while_the_client_stands_on_the_arc()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer player);
        WorldArc mount = Wasp(player);
        WorldArc other = Wasp(player, aside: 1500);

        Shoot();
        Assert.Equal(0, player.Member.Quests.Amount(Riding).Total);

        Vector3D under = player.Raid.Arcs.Pose(mount).Location;
        raid.StandAt(player, under with { Z = under.Z + 40 });
        Shoot();
        Assert.Equal(0, player.Member.Quests.Amount(Riding).Total);
        raid.StandOnMovingObject(player);
        raid.Run(0.4);
        Assert.True(player.Member.Motion!.OnMovingObject);
        Shoot();
        int counted = player.Member.Quests.Amount(Riding).Total;
        Assert.True(counted > 0);

        // Not what the ridden one takes itself.
        player.Raid.BulletHits.Sink!.Hit(ArcDamageTests.Shot(player.Member.Id, mount, player.Raid.Arcs.Pose(mount).Location, 5, "Thruster_L_01").FromHand(player.Raid));
        Assert.Equal(counted, player.Member.Quests.Amount(Riding).Total);
        return;

        void Shoot() => player.Raid.BulletHits.Sink!.Hit(ArcDamageTests.Shot(player.Member.Id, other, player.Raid.Arcs.Pose(other).Location, 5, "Thruster_L_01").FromHand(player.Raid));
    }

    [Fact]
    public void Lightning_counts_and_other_electricity_does_not()
    {
        _ = Party(out ScriptedPlayer player);
        PlayerHit hit = new([new PlayerDamagePart(ArcDamageType.ArmorBypass, 20)], null);
        Vector3D at = player.Member.Spawn.Location;
        _ = player.Raid.PlayerDamage.Apply(player.Member, hit, "lightning", new PlayerHitSource(0, null, null, at, at, default, TestGameData.Data.Names.ElectricDamageTag));
        Assert.Equal(20, player.Member.Quests.Amount(Struck).Total);

        _ = player.Raid.PlayerDamage.Apply(player.Member, hit, "mine", new PlayerHitSource(5, null, null, at, at, default, TestGameData.Data.Names.ElectricDamageTag));
        _ = player.Raid.PlayerDamage.Apply(player.Member, hit, "fall", new PlayerHitSource(0, null, null, at, at, default, TestGameData.Data.Names.FallDamageTag));
        Assert.Equal(20, player.Member.Quests.Amount(Struck).Total);
    }

    private static void Throw(ScriptedRaiders raid, ScriptedPlayer player, WorldArc arc)
    {
        ThrowableDefinition kind = TestGameData.Data.Items.ThrowablesByTechnicalName[Snowball.TechnicalName];
        Vector3D at = player.Raid.Arcs.Pose(arc).Location;
        player.Raid.Grenades.Throw(new RoundShooter(player.Member.Id, (uint)player.Player.Pawn, player.Player.AiTarget, player.Member.Spawn.Location, Vanished: false), kind,
            at with { X = at.X - 90, Z = at.Z - 15 }, new Vector3D(1, 0, 0), radius: 5, player.Raid.WorldSeconds(player.Now));
        raid.Run(0.5);
    }

    private static WorldArc Wasp(ScriptedPlayer near, double aside = 0)
    {
        Vector3D at = near.Member.Spawn.Location;
        WorldArc arc = near.Raid.Arcs.Spawn(Arcs.Wasp, new Vector3D(at.X + 800, at.Y + aside, at.Z + 300), default)!;
        Assert.Equal(AdminRefusal.None, near.Operator.ForceArcAlertness(arc.Index, ArcAiState.Idle, null));
        return arc;
    }

    private static ScriptedRaiders Party(out ScriptedPlayer player)
    {
        _ = RealGameData.Require();
        Assert.SkipWhen(!TestGameData.Data.Items.ThrowablesByTechnicalName.ContainsKey(Snowball.TechnicalName), "The game data has no throwables.");
        PlayerLoadout loadout = WeaponTests.WithWeapons() with { Quests = [.. s_trials.Select(trial => new AcceptedQuest(trial, []))] };
        player = new ScriptedPlayer(gameData: s_raid.Value, party: [42, Mate], loadout: loadout);
        ScriptedRaiders raid = new(player);
        raid.Run(1);
        return raid;
    }

    private static List<long> Numbers(Dictionary<string, object?> told, string member) =>
        [.. Assert.IsType<object[]>(told[member]).Select(value => Convert.ToInt64(value, CultureInfo.InvariantCulture))];

    // What the client was told of its Trials, and the stars that were announced, bunch by bunch.
    private static List<(Dictionary<string, object?> Values, bool Star)> Told(ScriptedPlayer player)
    {
        PropertyCodec codec = new(new ValueCodec(GameReplication.Catalog, []));
        PropertyLayout layout = new(GameReplication.Catalog, ClassPaths.PioneerPlayerMasteryComponent);
        List<(Dictionary<string, object?>, bool)> told = [];
        foreach (ChannelBunch bunch in player.Sent.Where(bunch => bunch is { Channel: ChannelLayout.Controller, Opened: false, PackageExports: false }).OrderBy(bunch => bunch.Sequence))
        {
            BitReader start = new(bunch.Payload, bunch.PayloadBits);
            _ = start.ReadBit();
            if (start.ReadBit())
            {
                continue;
            }

            ulong about = NetGuid.Read(start);
            BitReader reader = new(bunch.Payload, bunch.PayloadBits);
            if (about == player.Player.Trials)
            {
                told.Add((codec.Decode(layout, StableSubobjectContent.Read(reader).Content), false));
            }
            else if (about == player.Player.Announcements)
            {
                (string function, Dictionary<string, object?> parameters) = player.Raid.State.Replication.Calls()
                    .ReadCall(ClassPaths.GameModeAnnouncementComponent, StableSubobjectContent.Read(reader).Content, RpcDirection.Client);
                Assert.Equal(FunctionNames.ClientOnMasteryObjectiveAnnouncement, function);
                told.Add((parameters, true));
            }
        }

        return told;
    }

    // Some of the content is read only when it is used, so the folder stays until the rules are built.
    private static RaidGameData Create()
    {
        string directory = Path.Combine(Path.GetTempPath(), "ares-trials-" + Guid.NewGuid().ToString("N"));
        try
        {
            ShippedContent.CopyTo(directory);
            string snowball = Snowball.AssetId.ToString(CultureInfo.InvariantCulture);
            Dictionary<string, string> thrown = new() { ["EnemyTargetType"] = "1", ["Item"] = snowball };
            string wasp = TestGameData.Data.QuestTargets.EnemyOf(Arcs.Wasp.Class.Class)!.Value.ToString(CultureInfo.InvariantCulture);
            TestTrials.Write(directory, TestGameData.RubberDuck.AssetId, change: trial => trial.Id switch
            {
                Snowballs => trial with { Type = QuestActionTypes.DamageInstance, Parameters = thrown },
                Elsewhere => trial with { Type = QuestActionTypes.DamageInstance, Parameters = thrown, MapCondition = 7 },
                Riding => trial with
                {
                    Type = QuestActionTypes.DamageWhileStandingOnArc,
                    Parameters = new Dictionary<string, string> { ["EnemyTargetType"] = "1", ["ARCtoStandOn"] = wasp, ["ExcludeStandingOnTargetDamage"] = "true" },
                },
                _ => trial with { Type = QuestActionTypes.ReceiveDamage, Parameters = new Dictionary<string, string> { ["EnvironmentalDamageSource"] = "7" } },
            });
            return SyntheticHarvester.EmptyMap("/Game/Synthetic/Cells/Trials", content => content, AresContent.Load(directory), TestGameData.Data.QuestTargets);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
