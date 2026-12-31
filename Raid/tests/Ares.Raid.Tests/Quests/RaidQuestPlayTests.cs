using System.Globalization;
using Ares.Common.Game.Content;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Common.Game.Quests;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.Tests.World;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Journeys;
using Ares.Raid.World.Players;
using Ares.Raid.World.Quests;
using Ares.Raid.World.Replication;
using Ares.Structs.Backend.Progression;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Pings;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.Quests;

/// <summary>Players who do their quests on a made-up map through their connections, and what their clients are told.</summary>
public sealed class RaidQuestPlayTests
{
    private const string Cell = "/Game/Synthetic/Cells/Quests";
    private const string RadioAsset = "DA_InteractQuest_Radio";
    private const string SwitchAsset = "DA_InteractQuest_Switch";
    private const string YardAsset = "DA_WorldQuest_Yard";
    private const string TowerAsset = "DA_PhotoQuest_Tower";

    private const long Radio = 9;
    private const long Switch = 10;
    private const long Yard = 5;
    private const long WaspId = 20;
    private const long Tower = 30;

    private const long Mate = 43;
    private const long Stranger = 50;

    // The quests, and their goals: one after the other on the made-up map, then what counts anywhere.
    private const int Errand = 1;
    private const int UseRadio = 11;
    private const int GoToYard = 12;
    private const int UseSwitch = 13;
    private const int Hunt = 2;
    private const int DamageWasps = 21;
    private const int BreakThrusters = 22;
    private const int KillWasp = 23;
    private const int PingWasp = 24;
    private const int Collection = 3;
    private const int OwnDucks = 31;
    private const int Marathon = 4;
    private const int FirstLap = 1001;
    private const int Snapshots = 5;
    private const int ShootTower = 51;
    private const int ShootSelfie = 52;
    private const int Demolition = 6;
    private const int GrenadeWasp = 61;
    private const int OtherwiseWasp = 62;
    private const int Secret = 7;
    private const int FindYard = 71;
    private const int Ambush = 8;
    private const int HurtRaiders = 81;

    // More goals than a client's four lists hold, and more objects for one goal than it takes as usable.
    private const int Laps = (4 * PropertyCodec.MaxArrayElements) + 8;
    private const int ManyRadios = PropertyCodec.MaxArrayElements + 12;

    // Clients count a goal for a hundred thousand and more in larger numbers than one for a few.
    private const int MuchDamage = 100_000;

    private static readonly BunkerInteraction s_hold = new(StandardInteractionType.Hold, 2, 0.2, null);
    private static readonly BunkerInteraction s_press = new(StandardInteractionType.Press, 0, 0.2, null);

    private static readonly Lazy<RaidGameData> s_raid = new(static () => Create(radios: 1), LazyThreadSafetyMode.ExecutionAndPublication);

    private static Vector3D Start => SyntheticHarvester.Start;

    private static Vector3D RadioPlace => Start with { X = Start.X + 1000 };

    private static Vector3D SwitchPlace => Start with { X = Start.X + 2000 };

    private static Vector3D YardPlace => Start with { Y = Start.Y + 3000 };

    private static Vector3D TowerPlace => new(Start.X + 1200, Start.Y, Start.Z + 170);

    private static ItemDefinition Grenade => TestGameData.Data.Items.ByTechnicalName["DA_Item_HEGrenade"];

    // A class of containers whose search counts as using the radio too.
    private static LootContainerClass Container => RealGameData.Data.Loot.ContainerClasses[0];

    [Fact]
    public void A_quest_object_can_be_used_by_the_players_on_the_quest_and_their_squad_when_its_turn_comes()
    {
        ScriptedRaiders raid = Party([Errand], out ScriptedPlayer player, out ScriptedPlayer mate);
        ScriptedPlayer stranger = raid.Join(Stranger);
        stranger.ReportVisible((Cell, true, false));
        raid.Run(1);
        ulong radio = player.Raid.QuestObjects.For(Radio).Single().Id;
        Assert.Equal([radio], Offered(player));
        Assert.Equal([radio], Offered(mate));
        Assert.Empty(Offered(stranger));

        // Nobody else can use it, and moving stops the use.
        raid.StandAt(stranger, RadioPlace);
        raid.Press(stranger, radio);
        raid.StandAt(player, RadioPlace);
        raid.Press(player, radio);
        raid.Run(1);
        raid.Move(player);
        raid.Run(3);
        Assert.Equal((0, 0), player.Member.Quests.Amount(UseRadio));

        int lying = player.Raid.Pickups.All.Count;
        raid.Press(player, radio);
        raid.Run(1);
        Assert.Equal((0, 0), player.Member.Quests.Amount(UseRadio));
        raid.Run(2);
        Assert.Equal((1, 1), player.Member.Quests.Amount(UseRadio));
        Assert.Equal([GoToYard], player.Member.Quests.OpenGoals());
        Assert.Empty(Offered(player));
        Assert.Empty(Offered(mate));

        // It leaves what the quest needs.
        WorldPickup given = Assert.Single(player.Raid.Pickups.All.Skip(lying));
        Assert.Equal((TestGameData.RubberDuck.UsableIndex, 2), (given.Item.AssetIndex, given.Item.Amount));
        Assert.InRange(double.Hypot(given.Location.X - RadioPlace.X, given.Location.Y - RadioPlace.Y), 0, 200);
    }

    [Fact]
    public void A_squadmate_can_use_it_for_the_player()
    {
        ScriptedRaiders raid = Party([Errand], out ScriptedPlayer player, out ScriptedPlayer mate);
        raid.Run(1);
        raid.StandAt(mate, RadioPlace);
        raid.Press(mate, player.Raid.QuestObjects.For(Radio).Single().Id);
        raid.Run(3);
        Assert.Equal((1, 1), player.Member.Quests.Amount(UseRadio));
        Assert.Empty(mate.Member.Quests.Goals);
    }

    [Fact]
    public void A_searched_container_counts_as_what_its_class_does_for_quests()
    {
        _ = Party([Errand], out ScriptedPlayer player, out _);
        Assert.DoesNotContain(RadioAsset, Container.Interactions);
        player.Raid.Searched(player.Member, Container, 777, first: true);
        Assert.Equal((1, 1), player.Member.Quests.Amount(UseRadio));
    }

    [Fact]
    public void The_client_is_told_all_amounts_once_and_then_those_that_change()
    {
        ScriptedRaiders raid = Party([Errand, Hunt], out ScriptedPlayer player, out ScriptedPlayer mate);
        Dictionary<string, object?> first = Assert.Single(Told(player));
        Assert.Equal([UseRadio, GoToYard, UseSwitch, KillWasp, PingWasp], List(first, PropertyNames.BoolObjectiveKeys));
        Assert.Equal([BreakThrusters], List(first, PropertyNames.SmallObjectiveKeys));
        Assert.Equal([DamageWasps], List(first, PropertyNames.LargeObjectiveKeys));
        Assert.All(Assert.IsType<object[]>(first[PropertyNames.BoolObjectiveTotalProgresses]), done => Assert.False(Assert.IsType<bool>(done)));
        Assert.Empty(Told(mate));

        player.Sent.Clear();
        raid.Run(1);
        Assert.Empty(Told(player));
        raid.StandAt(player, RadioPlace);
        raid.Press(player, player.Raid.QuestObjects.For(Radio).Single().Id);
        raid.Run(3);
        Dictionary<string, object?> next = Assert.Single(Told(player));
        Assert.Equal([PropertyNames.BoolObjectiveSecuredProgresses, PropertyNames.BoolObjectiveTotalProgresses], next.Keys.Order(StringComparer.Ordinal));
        Assert.Equal([true, false, false, false, false], Assert.IsType<object[]>(next[PropertyNames.BoolObjectiveTotalProgresses]).Cast<bool>());

        // Who connects again knows nothing yet.
        raid.Disconnect(player);
        raid.Run(1);
        ScriptedPlayer back = raid.JoinParty(player.Member.Id);
        Dictionary<string, object?> again = Assert.Single(Told(back));
        Assert.Equal(List(first, PropertyNames.BoolObjectiveKeys), List(again, PropertyNames.BoolObjectiveKeys));
        Assert.Equal([true, false, false, false, false], Assert.IsType<object[]>(again[PropertyNames.BoolObjectiveTotalProgresses]).Cast<bool>());
    }

    [Fact]
    public void A_client_with_more_goals_than_it_takes_is_told_of_as_many_as_fit()
    {
        ScriptedRaiders raid = Party([Marathon], out ScriptedPlayer player, out _);
        raid.Run(2);
        Dictionary<string, object?> told = Assert.Single(Told(player));
        string[] keys = [PropertyNames.BoolObjectiveKeys, PropertyNames.SmallObjectiveKeys, PropertyNames.MediumObjectiveKeys, PropertyNames.LargeObjectiveKeys];
        Assert.Equal(Enumerable.Range(FirstLap, Laps - 8).Select(goal => (long)goal), keys.SelectMany(list => List(told, list)));
        Assert.Equal((player.Member.Id, 8), Assert.Single(player.Raid.QuestGoalsLeftOut));
        Assert.Equal(Laps, player.Raid.Quests.Uses(player.Member.Id).Count());
    }

    [Fact]
    public void A_client_with_more_usable_objects_than_it_takes_is_offered_as_many_as_fit()
    {
        _ = RealGameData.Require();
        ScriptedRaiders raid = Party(Create(ManyRadios), [Errand], out ScriptedPlayer player, out _);
        raid.Run(10);
        Assert.Equal(ManyRadios, player.Raid.QuestObjects.For(Radio).Count());
        Assert.Equal(PropertyCodec.MaxArrayElements, Offered(player).Count);

        // What else is special to the character comes before them.
        SpecialAccess access = ((IPlayerChannelsContext)player.Channels).Access with { Found = [777] };
        Assert.Equal(PropertyCodec.MaxArrayElements, access.Interactions.Count);
        Assert.Contains(777ul, access.Interactions);
    }

    [Fact]
    public void A_place_counts_when_somebody_walks_in_and_a_press_uses_the_next_object()
    {
        ScriptedRaiders raid = Party([Errand], out ScriptedPlayer player, out ScriptedPlayer mate);
        raid.StandAt(mate, YardPlace);
        Assert.Equal((0, 0), player.Member.Quests.Amount(GoToYard));

        raid.StandAt(player, RadioPlace);
        raid.Press(player, player.Raid.QuestObjects.For(Radio).Single().Id);

        // The squadmate is there already when the goal opens.
        raid.Run(5);
        Assert.Equal((1, 1), player.Member.Quests.Amount(GoToYard));
        ulong next = player.Raid.QuestObjects.For(Switch).Single().Id;
        Assert.Equal([next], Offered(player));

        raid.StandAt(player, SwitchPlace);
        raid.Press(player, next);
        raid.Run(1);
        Assert.Equal((1, 1), player.Member.Quests.Amount(UseSwitch));
        Assert.False(player.Raid.Quests.Listens(RaidGoalKind.Use));
        Assert.Equal($"open=0 used=2 {UseRadio}=1/1 {GoToYard}=1/1 {UseSwitch}=1/1", player.Channels.QuestGoals);
        Assert.Empty(mate.Channels.QuestGoals);

        // What the raid counted goes home even with a raider who does not.
        Assert.True(player.Member.Vitals.Kill());
        Assert.Equal([new QuestProgress(Errand, UseRadio, 1), new QuestProgress(Errand, GoToYard, 1), new QuestProgress(Errand, UseSwitch, 1)], player.Member.End!.Quests);
        raid.Run(1);
        Assert.False(player.Raid.Quests.Counts(player.Member.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_hidden_quest_counts_without_a_word_to_the_client_and_whoever_of_the_squad_goes_there(bool squadmate)
    {
        ScriptedRaiders raid = Party([Secret, Errand], out ScriptedPlayer player, out ScriptedPlayer mate);
        Assert.Equal([UseRadio, GoToYard, UseSwitch], List(Assert.Single(Told(player)), PropertyNames.BoolObjectiveKeys));
        player.Sent.Clear();

        raid.StandAt(squadmate ? mate : player, YardPlace);
        raid.Run(1);

        Assert.Equal((1, 1), player.Member.Quests.Amount(FindYard));
        Assert.Empty(Told(player));
        Assert.True(player.Member.Vitals.Kill());
        Assert.Equal([new QuestProgress(Secret, FindYard, 1)], player.Member.End!.Quests);
    }

    [Fact]
    public void A_client_whose_only_quest_is_hidden_is_told_of_none()
    {
        ScriptedRaiders raid = Party([Secret], out ScriptedPlayer player, out _);
        raid.StandAt(player, YardPlace);
        raid.Run(1);

        Assert.Equal((1, 1), player.Member.Quests.Amount(FindYard));
        Assert.Empty(Told(player));
    }

    [Fact]
    public void Shots_at_an_arc_count_as_damage_as_broken_parts_and_as_a_kill()
    {
        ScriptedRaiders raid = Party([Hunt], out ScriptedPlayer player, out _);
        WorldArc arc = Wasp(raid, player);
        Vector3D at = player.Raid.Arcs.Pose(arc).Location;
        double frame = player.Raid.Arcs.Health(arc)!.FrameHealth;
        foreach (string bone in (string[])["Thruster_L_01", "Thruster_L_02", "Thruster_R_01", "Thruster_R_02"])
        {
            if (!player.Raid.Arcs.IsWreck(arc))
            {
                player.Raid.BulletHits.Sink!.Hit(ArcDamageTests.Shot(player.Member.Id, arc, at, 300, bone).FromHand(player.Raid));
            }
        }

        PlayerQuests quests = player.Member.Quests;
        Assert.True(player.Raid.Arcs.IsWreck(arc));
        Assert.Equal((1, 1), quests.Amount(KillWasp));
        Assert.InRange(quests.Amount(DamageWasps).Total, 1, frame);
        Assert.InRange(quests.Amount(BreakThrusters).Total, 1, 4);

        // The hits are on the player's journey too: all of the ARC's health, dealt with the gun in hand, the last one deadly.
        IReadOnlyList<JourneyArcHit> hits = player.Member.Journey.ArcHits;
        Assert.All(hits, hit => Assert.Equal(new JourneyArc(arc.Index, WaspId), hit.Arc));
        Assert.All(hits, hit => Assert.NotEqual(0, hit.ItemAssetId));
        Assert.Equal(quests.Amount(DamageWasps).Total, hits.Sum(hit => hit.Damage), 1.0);
        Assert.Equal([true], hits.Where(hit => hit.Destroyed).Select(hit => hit == hits[^1]));
    }

    [Fact]
    public void The_health_and_the_shield_a_raider_takes_from_a_stranger_count()
    {
        ScriptedRaiders raid = Party([Ambush], out ScriptedPlayer player, out ScriptedPlayer mate);
        ScriptedPlayer stranger = raid.Join(Stranger, ShieldTests.WithShield() with { UserId = Stranger });
        PlayerHit hit = new([new PlayerDamagePart(ArcDamageType.Blunt, 20)], null);

        PlayerDamageOutcome first = Hurt(stranger);
        Assert.True(first is { HealthDealt: > 0, ShieldDamage: > 0 });
        PlayerDamageOutcome second = Hurt(stranger);
        double both = first.HealthDealt + first.ShieldDamage + second.HealthDealt + second.ShieldDamage;
        Assert.Equal(both, player.Member.Quests.Amount(HurtRaiders).Total, 1.0);

        // Nothing for one of the own squad.
        Assert.True(Hurt(mate).HealthDealt > 1);
        Assert.Equal(both, player.Member.Quests.Amount(HurtRaiders).Total, 1.0);
        return;

        PlayerDamageOutcome Hurt(ScriptedPlayer victim)
        {
            Vector3D at = victim.Member.Spawn.Location;
            PlayerHitSource shown = new(player.Player.Pawn, null, null, at, at, default, TestGameData.Data.Names.BulletDamageTag);
            return victim.Raid.PlayerDamage.Apply(victim.Member, hit, "test", shown, attacker: player.Member.Id);
        }
    }

    [Fact]
    public void A_raider_who_bleeds_out_was_killed_by_the_arc_that_downed_them()
    {
        ScriptedRaiders raid = Party([Hunt], out ScriptedPlayer player, out _);
        WorldArc arc = Wasp(raid, player);
        Vector3D at = player.Member.Spawn.Location;
        PlayerHitSource source = new(0, arc.Index, null, at with { X = at.X + 500 }, at, default, TestGameData.Data.Names.BulletDamageTag);
        PlayerHit hit = new([new PlayerDamagePart(ArcDamageType.ArmorBypass, 60)], null);

        _ = player.Raid.PlayerDamage.Apply(player.Member, hit, "wasp", source);
        _ = player.Raid.PlayerDamage.Apply(player.Member, hit, "wasp", source);
        Assert.True(player.Member.Vitals.IsDbno);
        Assert.True(player.Member.Vitals.Kill(PlayerDeathCause.BledOut));

        PlayerJourney journey = player.Member.Journey;
        Assert.Equal([new JourneyArc(arc.Index, WaspId), new JourneyArc(arc.Index, WaspId)], journey.Hits.Select(taken => taken.Arc!.Value));
        Assert.Equal([PlayerStateStatus.Alive, PlayerStateStatus.Dbno], journey.Hits.Select(taken => taken.After));
        Assert.All(journey.Hits, taken => Assert.Null(taken.By));
        Assert.Same(journey.Hits[1], journey.DownedBy);
        Assert.Null(journey.Death?.Killer);
        Dictionary<string, object?> kill = PlayerJourneyTests.Entries(JourneyReport.Of(player.Raid, player.Member), PropertyNames.PlayerKilledArray).Single();
        Assert.Equal(UniqueNetId.Empty, kill[PropertyNames.InstigatorId]);
        Assert.Equal(new Dictionary<string, object?> { [PropertyNames.SpawnId] = arc.Index, [PropertyNames.AssetId] = WaspId }, kill[PropertyNames.ConstructId]);
    }

    [Fact]
    public void An_arc_a_grenade_destroys_counts_for_the_one_who_threw_it()
    {
        ScriptedRaiders raid = Party([Demolition], out ScriptedPlayer player, out ScriptedPlayer mate);
        Assert.SkipUnless(player.Raid.GameData.Data.Items.ThrowablesByTechnicalName.TryGetValue(Grenade.TechnicalName, out ThrowableDefinition? kind), "The game data has no throwables.");
        WorldArc arc = Wasp(raid, player);
        JumpMineBlast blast = kind.Blast! with { Area = kind.Blast.Area with { Radius = 5000 }, Damage = kind.Blast.Damage! with { Amount = 100_000 }, HurtsOwner = false };

        player.Raid.ThrowGrenade(player.Member, new ThrownGrenade(kind with { FuseSeconds = 0.1, Blast = blast }, Guid.NewGuid(), Frame: 0), view: null, player.Now);
        raid.Run(1);

        Assert.InRange(player.Raid.Radius(kind), 6.9, 7.1);
        Assert.True(player.Raid.Arcs.IsWreck(arc));
        Assert.Equal((1, 1), player.Member.Quests.Amount(GrenadeWasp));
        Assert.Equal(0, player.Member.Quests.Amount(OtherwiseWasp).Total);
        Assert.Empty(mate.Member.Quests.Goals);
    }

    [Fact]
    public void A_ping_on_an_arc_counts()
    {
        ScriptedRaiders raid = Party([Hunt], out ScriptedPlayer player, out ScriptedPlayer mate);
        WorldArc arc = Wasp(raid, player);
        NewPingRequest ping = new(new Vector3D(5, 0, 0), new Vector3D(0, 0, 1), PingSpace.Component, new PingAnchor(new NetObjectReference(arc.Guid)), PingBroadcast.Squad, null, "", null,
            PingIntent.Default);
        Ask(mate, ping);
        Assert.Equal((0, 0), player.Member.Quests.Amount(PingWasp));
        Ask(player, ping);
        Assert.Equal((1, 1), player.Member.Quests.Amount(PingWasp));
    }

    // The camera may look where the character doesn't.
    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(Math.PI, 0, true)]
    [InlineData(0, Math.PI, false)]
    public void A_photo_of_a_target_counts_and_is_logged(double yaw, double cameraYaw, bool shown)
    {
        RaidGameData data = Data();
        Assert.SkipWhen(TestGameData.Data.Items.Cameras.IsEmpty, "The game data was extracted before it held the cameras.");
        ItemDefinition camera = TestGameData.Data.Items.ByTechnicalName[TestGameData.Data.Items.Cameras[0].TechnicalName];
        PlayerLoadout loadout = GadgetTests.AddGadget(WeaponTests.WithWeapons(), camera.AssetId, 0) with { Quests = [new AcceptedQuest(Snapshots, [])] };
        ScriptedPlayer player = new(gameData: data, loadout: loadout) { Yaw = yaw, Camera = (170, 0), CameraYaw = cameraYaw };
        ScriptedRaiders raid = new(player);
        Assert.True(player.Raid.Quests.Listens(RaidGoalKind.Photo));

        // The tower stands some way ahead of where the player starts.
        raid.StandAt(player, Start);
        raid.Equip(player, player.Member.Inventory.Containers[player.Member.Inventory.Belt].Items[0]!);
        raid.Run(3);
        const ulong Allowed = 1UL << FirearmProtocol.AllowSecondaryBit;
        raid.Control(player, Allowed | (1UL << WeaponProtocol.SecondaryDownBit));
        raid.Control(player, Allowed | (1UL << WeaponProtocol.SecondaryOldBit));
        raid.Control(player, Allowed | (1UL << (CameraInput.ShutterOldBit + 1)));
        raid.Run(0.5);

        Assert.Equal(1, player.Member.Weapons.PhotosTaken);
        Assert.Contains($"{TowerAsset} {(shown ? PhotoVerdict.Shown : PhotoVerdict.OutOfFrame)}", Assert.Single(player.Raid.Photos), StringComparison.Ordinal);
        Assert.Equal(shown ? (1, 1) : (0, 0), player.Member.Quests.Amount(ShootTower));
        Assert.Equal((0, 0), player.Member.Quests.Amount(ShootSelfie));
    }

    [Fact]
    public void Items_carried_and_in_the_stash_count_as_owned_and_change_with_the_backpack()
    {
        ItemDefinition duck = TestGameData.RubberDuck;
        PlayerLoadout loadout = InventoryTests.StandardLoadout() with
        {
            Quests = [new AcceptedQuest(Collection, [])],
            QuestItemsInStash = [new ItemAssetAmount(duck.AssetId, 3)],
        };
        ScriptedRaiders raid = new(new ScriptedPlayer(gameData: Data(), loadout: loadout));
        RaidPlayer player = raid.First.Member;

        // Four in the backpack, three at home, which stay whatever happens.
        Assert.Equal((7, 3), player.Quests.Amount(OwnDucks));
        Assert.Equal(2, player.Inventory.PickUp(new ContainerItem(checked((ushort)duck.UsableIndex), Guid.NewGuid(), 2, 1)));
        raid.Run(1);
        Assert.Equal((9, 3), player.Quests.Amount(OwnDucks));
        Assert.Equal([9L], List(Told(raid.First)[^1], PropertyNames.SmallObjectiveTotalProgresses));

        // The account counts them itself.
        Assert.True(player.Vitals.Kill());
        Assert.Empty(player.End!.Quests);
    }

    private static RaidGameData Data()
    {
        _ = RealGameData.Require();
        return s_raid.Value;
    }

    // The player on these quests and a squadmate on none, both with the level the objects are in.
    private static ScriptedRaiders Party(IReadOnlyList<int> quests, out ScriptedPlayer player, out ScriptedPlayer mate) => Party(Data(), quests, out player, out mate);

    private static ScriptedRaiders Party(RaidGameData data, IReadOnlyList<int> quests, out ScriptedPlayer player, out ScriptedPlayer mate)
    {
        PlayerLoadout loadout = WeaponTests.WithWeapons() with { Quests = [.. quests.Select(quest => new AcceptedQuest(quest, []))] };
        player = new ScriptedPlayer(gameData: data, party: [42, Mate], loadout: loadout);
        ScriptedRaiders raid = new(player);
        mate = raid.JoinParty(Mate);
        player.ReportVisible((Cell, true, false));
        mate.ReportVisible((Cell, true, false));
        raid.Run(1);
        return raid;
    }

    private static WorldArc Wasp(ScriptedRaiders raid, ScriptedPlayer near)
    {
        Vector3D at = near.Member.Spawn.Location;
        WorldArc arc = near.Raid.Arcs.Spawn(Arcs.Wasp, at with { X = at.X + 800, Z = at.Z + 300 }, default)!;
        Assert.Equal(AdminRefusal.None, near.Operator.ForceArcAlertness(arc.Index, ArcAiState.Idle, null));
        raid.Run(3);
        Assert.True(near.Channels.HasArc(arc.Index));
        return arc;
    }

    // The quest objects the player's client was last told its character may use.
    private static IReadOnlyList<ulong> Offered(ScriptedPlayer player) => ((IPlayerChannelsContext)player.Channels).Access.ForQuests;

    private static void Ask(ScriptedPlayer player, PingRequest request) =>
        player.ComponentCall(ChannelLayout.Controller, player.Player.Controller, PingRequest.ComponentName, PingCalls.Request(request, TestGameData.Data.GameplayTags.Tags.Length));

    // What the client was told of its quests, bunch by bunch.
    private static List<Dictionary<string, object?>> Told(ScriptedPlayer player)
    {
        PropertyCodec codec = new(new ValueCodec(GameReplication.Catalog, []));
        PropertyLayout layout = new(GameReplication.Catalog, ClassPaths.PioneerPlayerQuestComponent);
        List<Dictionary<string, object?>> told = [];
        foreach (ChannelBunch bunch in player.Sent.Where(bunch => bunch is { Channel: ChannelLayout.Controller, Opened: false, PackageExports: false }).OrderBy(bunch => bunch.Sequence))
        {
            BitReader reader = new(bunch.Payload, bunch.PayloadBits);
            BitReader start = new(bunch.Payload, bunch.PayloadBits);
            _ = start.ReadBit();
            if (!start.ReadBit() && NetGuid.Read(start) == player.Player.Quests)
            {
                told.Add(codec.Decode(layout, StableSubobjectContent.Read(reader).Content));
            }
        }

        return told;
    }

    private static IEnumerable<long> List(Dictionary<string, object?> told, string member) =>
        Assert.IsType<object[]>(told[member]).Select(value => Convert.ToInt64(value, CultureInfo.InvariantCulture));

    // Some of the content is read only when it is used, so the folder stays until the rules are built.
    private static RaidGameData Create(int radios)
    {
        string directory = Path.Combine(Path.GetTempPath(), "ares-quests-" + Guid.NewGuid().ToString("N"));
        try
        {
            return Create(Content(directory), radios);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static RaidGameData Create(AresContent quests, int radios)
    {
        QuestTargets targets = new SyntheticGameData().With(content => content with
        {
            QuestTargets =
            [
                new QuestTarget(Yard, YardAsset, QuestTargetKind.Area),
                new QuestTarget(Radio, RadioAsset, QuestTargetKind.Interaction),
                new QuestTarget(Switch, SwitchAsset, QuestTargetKind.Interaction),
                new QuestTarget(Tower, TowerAsset, QuestTargetKind.Photo),
            ],
            QuestEnemies = [new QuestEnemy(Arcs.Wasp.Class.Class, WaspId, [])],
            QuestClasses = [new QuestClass(Container.Container.Class, [new QuestInteraction(LootContainerBlueprintMembers.InteractionComponent, [RadioAsset], Limited: false)])],
        }).Build().QuestTargets;
        return SyntheticHarvester.EmptyMap(Cell, content => content with
        {
            PointsOfInterest = [new PointOfInterest(Cell, "Yard", null, null, default, [], [QuestGoals.Cube(YardPlace, 300)])],
            QuestAreas = [new QuestArea(Cell, "Yard", [YardAsset])],
            QuestPhotoTargets = [new QuestPhotoTarget(Cell, "Tower", [TowerAsset], TowerPlace, TowerPlace, new Vector3D(200, 200, 200))],
            QuestObjects =
            [
                .. Enumerable.Range(1, radios).Select(radio => new QuestObject(Cell, $"Radio{radio}",
                [
                    new QuestInteraction(InteractQuestMembers.DefaultInteraction, [RadioAsset], Location: RadioPlace, Interaction: s_hold,
                        Item: new QuestItemSpawn(TestGameData.RubberDuck.TechnicalName, 2)),
                ])),
                new QuestObject(Cell, "Switch", [new QuestInteraction(InteractQuestMembers.DefaultInteraction, [SwitchAsset], Location: SwitchPlace, Interaction: s_press)]),
            ],
        }, quests, targets);
    }

    // The shipped content with the quests above, in a folder.
    private static AresContent Content(string directory)
    {
        string wasp = WaspId.ToString(CultureInfo.InvariantCulture);
        ShippedContent.CopyTo(directory);
        TestQuests.Write(directory,
            TestQuests.Quest(Errand, [],
                TestQuests.Group(10, QuestObjectiveNodeKinds.Sequence, UseRadio, GoToYard, UseSwitch),
                TestQuests.Goal(UseRadio, QuestActionTypes.Interact, 1, (QuestGoals.Target, "9"), (QuestGoals.Squad, QuestGoals.Yes)),
                TestQuests.Goal(GoToYard, QuestActionTypes.VisitPoi, 1, (QuestGoals.Place, "5")),
                TestQuests.Goal(UseSwitch, QuestActionTypes.Interact, 1, (QuestGoals.Target, "10"))),
            TestQuests.Quest(Hunt, [],
                TestQuests.Group(20, QuestObjectiveNodeKinds.AllOf, DamageWasps, BreakThrusters, KillWasp, PingWasp),
                TestQuests.Goal(DamageWasps, QuestActionTypes.Damage, MuchDamage, (QuestGoals.Target, wasp), ("EnemyTargetType", "1")),
                TestQuests.Goal(BreakThrusters, QuestActionTypes.DestroyConstructablePart, 9, (QuestGoals.Target, wasp)),
                TestQuests.Goal(KillWasp, QuestActionTypes.KillEnemy, 1, (QuestGoals.Target, wasp)),
                TestQuests.Goal(PingWasp, QuestActionTypes.Ping, 1, (QuestGoals.Target, wasp))),
            TestQuests.Quest(Collection, [],
                TestQuests.Goal(OwnDucks, QuestActionTypes.Obtain, 20, (QuestParameters.Item, TestGameData.RubberDuck.AssetId.ToString(CultureInfo.InvariantCulture)))),
            TestQuests.Quest(Snapshots, [],
                TestQuests.Group(50, QuestObjectiveNodeKinds.AllOf, ShootTower, ShootSelfie),
                TestQuests.Goal(ShootTower, QuestActionTypes.Photo, 1, (QuestGoals.Target, "30"), ("CameraMode", "0")),
                TestQuests.Goal(ShootSelfie, QuestActionTypes.Photo, 1, (QuestGoals.Target, "30"), ("CameraMode", "2"))),
            TestQuests.Quest(Demolition, [],
                TestQuests.Group(60, QuestObjectiveNodeKinds.AllOf, GrenadeWasp, OtherwiseWasp),
                TestQuests.Goal(GrenadeWasp, QuestActionTypes.KillEnemy, 1, (QuestGoals.Target, wasp), (QuestParameters.Item, Grenade.AssetId.ToString(CultureInfo.InvariantCulture))),
                TestQuests.Goal(OtherwiseWasp, QuestActionTypes.KillEnemy, 1, (QuestGoals.Target, wasp), (QuestParameters.Item, TestGameData.RubberDuck.AssetId.ToString(CultureInfo.InvariantCulture)))),
            TestQuests.Quest(Ambush, [], TestQuests.Goal(HurtRaiders, QuestActionTypes.Damage, MuchDamage, ("EnemyTargetType", "2"))),
            TestQuests.HiddenQuest(Secret, [], TestQuests.Goal(FindYard, QuestActionTypes.VisitPoi, 1, (QuestGoals.Place, "5"), (QuestGoals.Squad, QuestGoals.Yes))),
            TestQuests.Quest(Marathon, [],
            [
                TestQuests.Group(40, QuestObjectiveNodeKinds.AllOf, [.. Enumerable.Range(FirstLap, Laps)]),
                .. Enumerable.Range(FirstLap, Laps).Select(lap => TestQuests.Goal(lap, QuestActionTypes.Interact, 1, (QuestGoals.Target, "10"))),
            ]));
        return AresContent.Load(directory);
    }
}
