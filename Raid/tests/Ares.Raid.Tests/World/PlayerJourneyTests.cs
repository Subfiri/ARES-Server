using Ares.Common.Game.Players;
using Ares.Raid.World;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Journeys;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>A player's way through the raid and what happened on it, as the raid notes it and as the client gets it at the end of the round.</summary>
public sealed class PlayerJourneyTests
{
    // The lists of a journey with how many entries the game says they have.
    private static readonly (string List, string Count)[] s_lists =
    [
        (PropertyNames.PlayerLocationArray, PropertyNames.PlayerLocationCount),
        (PropertyNames.PlayerDamagedInfoArray, PropertyNames.PlayerDamagedCount),
        (PropertyNames.ConstructDamagedInfoArray, PropertyNames.ConstructDamagedCount),
        (PropertyNames.ExtractionPointInteractionArray, PropertyNames.ExtractionPointInteractionCount),
        (PropertyNames.ItemLootedArray, PropertyNames.ItemLootedCount),
        (PropertyNames.PlayerRevivedArray, PropertyNames.PlayerRevivedCount),
        (PropertyNames.PlayerKilledArray, PropertyNames.PlayerKilledCount),
        (PropertyNames.FullPlayerList, PropertyNames.FullPlayerListCount),
        (PropertyNames.SquadMemberIds, PropertyNames.SquadMemberIdsCount),
    ];

    [Fact]
    public void A_place_is_due_every_ten_seconds_however_late_the_ticks_come()
    {
        PlayerJourney journey = new();
        List<double> noted = [];
        for (int tick = 0; tick < 1000; tick++)
        {
            double now = 100 + (tick * 0.033);
            if (journey.PlaceDue(now))
            {
                noted.Add(now);
            }
        }

        Assert.Equal(4, noted.Count);
        Assert.Equal(100, noted[0]);
        Assert.All(noted.Index(), place => Assert.InRange(place.Item, 100 + (10 * place.Index), 100 + (10 * place.Index) + 0.034));

        // After a pause it goes on from now, without catching up.
        Assert.True(journey.PlaceDue(500));
        Assert.False(journey.PlaceDue(509));
        Assert.True(journey.PlaceDue(510));
    }

    [Fact]
    public void Many_raiders_close_by_never_shorten_the_players_own_way()
    {
        PlayerJourney journey = new();
        for (int place = 0; place < PlayerJourney.Capacity + 10; place++)
        {
            journey.Add(new JourneyPlace(place, 43, default, default, JourneyRelation.Enemy));
        }

        journey.Add(new JourneyPlace(1, 42, default, default, JourneyRelation.Self));

        Assert.Equal(PlayerJourney.Capacity, journey.Others.Count);
        Assert.Single(journey.Places);
    }

    [Fact]
    public void The_way_starts_where_the_player_spawned_and_shows_raiders_of_other_squads_close_by()
    {
        (ScriptedPlayer first, ScriptedPlayer second, double at) = PlayerDeathTests.Two();
        JourneyPlace start = first.Member.Journey.Places[0];
        Assert.Equal((42L, JourneyRelation.Self), (start.Player, start.Relation));
        Assert.Equal(1, Math.Sqrt((start.Forward.X * start.Forward.X) + (start.Forward.Y * start.Forward.Y)), 1e-9);
        Assert.Equal(0, start.Forward.Z);

        // Side by side at the next place.
        Vector3D there = second.Member.Motion!.Motion.Position;
        uint frame = first.Channels.InputFrame!.Value;
        first.Input(frame, frame + 1, position: there with { X = there.X + 1000 });
        int own = first.Member.Journey.Places.Count;
        int close = first.Member.Journey.Others.Count;
        first.Service(at + 11);

        Assert.Equal(own + 1, first.Member.Journey.Places.Count);
        JourneyPlace other = Assert.Single(first.Member.Journey.Others.Skip(close));
        Assert.Equal((43L, JourneyRelation.Enemy), (other.Player, other.Relation));
        Assert.Equal(first.Member.Journey.Places[^1].At, other.At);
        Assert.Equal(there.Z + PlayerStartCapsule.Group.HalfHeight, other.Location.Z, 1e-6);
    }

    [Fact]
    public void A_dead_player_goes_nowhere()
    {
        (ScriptedPlayer session, double at) = PlayerDeathTests.Ready();
        Assert.True(session.Member.Vitals.Kill());
        int places = session.Member.Journey.Places.Count;

        session.Service(at + 11);

        Assert.Equal(places, session.Member.Journey.Places.Count);
    }

    [Fact]
    public void A_raiders_hits_are_on_both_journeys_and_the_last_one_names_the_killer()
    {
        (RaidWorld raid, RaidPlayer shooter, RaidPlayer victim) = Duel();
        PlayerHitSource shown = Shown(raid, shooter) with { Item = ItemOf(raid, shooter).TechnicalName };

        for (int shot = 0; shot < 50 && !victim.Vitals.IsDead; shot++)
        {
            _ = raid.PlayerDamage.Apply(victim, new PlayerHit([new PlayerDamagePart(ArcDamageType.Blunt, 40)], ArmorZone.Head), "test", shown, attacker: shooter.Id);
        }

        Assert.True(victim.Vitals.IsDead);
        Assert.Equal(victim.Journey.Hits, shooter.Journey.Hits);
        Assert.All(victim.Journey.Hits, hit => Assert.Equal((shooter.Id, victim.Id, ItemOf(raid, shooter).AssetId), (hit.By!.Value, hit.Victim, hit.ItemAssetId)));
        Assert.Equal(victim.Vitals.MaxHealth, victim.Journey.Hits.Sum(hit => hit.HealthLost), 1e-6);
        Assert.Equal((PlayerStateStatus.Dbno, PlayerStateStatus.Dead), (victim.Journey.Hits[^1].Before, victim.Journey.Hits[^1].After));

        Dictionary<string, object?> kill = Assert.Single(Entries(JourneyReport.Of(raid, victim), PropertyNames.PlayerKilledArray));
        Assert.Equal(IdOf(raid, shooter), kill[PropertyNames.InstigatorId]);
        Assert.Empty(Entries(JourneyReport.Of(raid, shooter), PropertyNames.PlayerKilledArray));
    }

    [Fact]
    public void A_fall_is_the_players_own_doing_and_what_nobody_dealt_is_left_out()
    {
        (RaidWorld raid, _, RaidPlayer victim) = Duel();
        PlayerHitSource nobody = new(0, null, null, victim.Spawn.Location, victim.Spawn.Location, default, raid.GameData.Data.Names.FallDamageTag);
        PlayerHit hit = new([new PlayerDamagePart(ArcDamageType.ArmorBypass, 10)], null);

        _ = raid.PlayerDamage.Apply(victim, hit, "cold", nobody);
        Assert.Empty(victim.Journey.Hits);

        _ = raid.PlayerDamage.Apply(victim, hit, "fall", nobody, PlayerDeathCause.Fall);
        JourneyHit fall = Assert.Single(victim.Journey.Hits);
        Assert.Equal((victim.Id, 0L, 10.0), (fall.By!.Value, fall.ItemAssetId, fall.HealthLost));

        // Nobody's doing either: the player died by themselves.
        Assert.True(victim.Vitals.Kill());
        Dictionary<string, object?> kill = Assert.Single(Entries(JourneyReport.Of(raid, victim), PropertyNames.PlayerKilledArray));
        Assert.Equal(IdOf(raid, victim), kill[PropertyNames.InstigatorId]);
        Assert.Equal(new Dictionary<string, object?> { [PropertyNames.SpawnId] = JourneyProtocol.NoArc, [PropertyNames.AssetId] = 0L }, kill[PropertyNames.ConstructId]);
    }

    [Fact]
    public void A_raider_who_got_up_again_is_no_longer_killed_by_who_downed_them()
    {
        (RaidWorld raid, RaidPlayer shooter, RaidPlayer victim) = Duel();
        _ = raid.PlayerDamage.Apply(victim, new PlayerHit([new PlayerDamagePart(ArcDamageType.ArmorBypass, 200)], null), "test", Shown(raid, shooter), attacker: shooter.Id);
        Assert.Equal(shooter.Id, victim.Journey.DownedBy?.By);

        Assert.True(victim.Vitals.Revive());

        Assert.Null(victim.Journey.DownedBy);
    }

    [Fact]
    public void A_heal_takes_less_than_nothing()
    {
        (RaidWorld raid, _, RaidPlayer player) = Duel();
        HealingItemDefinition bandage = PlayerHealingTests.Bandage();
        player.Vitals.SetHealth(player.Vitals.MaxHealth - 50);

        player.Healing.Complete(new CompletedUse(bandage, Guid.NewGuid(), 500), 100, DateTime.UnixEpoch);
        player.Healing.Advance(1100);

        Assert.Equal(-bandage.Amount, player.Journey.Hits.Sum(hit => hit.HealthLost), 1e-6);
        Assert.All(player.Journey.Hits, hit => Assert.Equal((player.Id, player.Id), (hit.By!.Value, hit.Victim)));
        Assert.All(player.Journey.Hits, hit => Assert.Equal(raid.GameData.Data.Items.ByTechnicalName[bandage.TechnicalName].AssetId, hit.ItemAssetId));
    }

    [Fact]
    public void What_leaves_an_open_container_or_the_ground_for_the_player_was_looted()
    {
        (_, _, RaidPlayer player) = Duel();
        RaidInventory inventory = player.Inventory;
        ushort duck = checked((ushort)TestGameData.RubberDuck.UsableIndex);
        ContainerItem stack = new(duck, Guid.NewGuid(), 3, 1);
        int loot = inventory.OpenWorldContainer([stack, null], TestGameData.Items.UnitWeights);

        // One of three, the rest back and forth, then the rest for good.
        Assert.True(inventory.Apply(RaidEndTests.Move(loot, 0, inventory.Backpack, 0, 1)));
        Assert.True(inventory.Apply(RaidEndTests.Move(loot, 0, loot, 1)));
        Assert.Equal([(stack.Id, 1)], player.Journey.Loot.Select(item => (item.Id, item.Amount)));
        Assert.True(inventory.Apply(RaidEndTests.Move(inventory.Backpack, 0, loot, 0)));
        Assert.Single(player.Journey.Loot);
        Assert.True(inventory.Apply(RaidEndTests.Move(loot, 1, inventory.Backpack, 1)));
        inventory.CloseWorldContainer();
        ContainerItem found = new(duck, Guid.NewGuid(), 2, 1);
        Assert.Equal(2, inventory.PickUp(found));

        Assert.Equal([(stack.Id, 1), (stack.Id, 2), (found.Id, 2)], player.Journey.Loot.Select(item => (item.Id, item.Amount)));
        Assert.All(player.Journey.Loot, item => Assert.Equal((TestGameData.RubberDuck.AssetId, player.Spawn.Location), (item.AssetId, item.Location)));
    }

    [Fact]
    public void An_extracted_players_client_gets_the_whole_journey_with_the_raids_map()
    {
        (ScriptedPlayer session, double leaves) = DepartureTests.Departing(InventoryTests.StandardLoadout());
        ExtractionPointPlacement placement = TestGameData.Dam.ExtractionPoints[session.Raid.Extraction.Points[0].Index];
        RaidWorld.Summoned(session.Member, session.Raid.Extraction.Points[0], 12.5);
        ContainerItem duck = new(checked((ushort)TestGameData.RubberDuck.UsableIndex), new Guid("01020304-0506-0708-090a-0b0c0d0e0f10"), 2, 1);
        Assert.Equal(2, session.Member.Inventory.PickUp(duck));

        (Dictionary<string, object?> summary, List<Dictionary<string, object?>> parts) = Received(session, leaves);

        Dictionary<string, object?> part = Assert.Single(parts);
        AssertCounted(summary, parts);
        object id = IdOf(session.Raid, session.Member);
        Assert.Equal(id, part[PropertyNames.LocalPlayerId]);
        Assert.Equal([id], List(part, PropertyNames.FullPlayerList));
        Assert.Empty(List(part, PropertyNames.SquadMemberIds));
        Dictionary<string, object?> map = Assert.IsType<Dictionary<string, object?>>(part[PropertyNames.SessionInfo]);
        Assert.Equal(new GameplayTag(RaidProtocol.GameModeTag), map[PropertyNames.GameModeIdentifier]);
        Assert.Equal(new GameplayTag(session.Raid.GameData.Map.GameMode.LocationTag), map[PropertyNames.LocationIdentifier]);
        Dictionary<string, object?> survivor = Assert.Single(Structs(part, PropertyNames.ExtractionInfo));
        Assert.Equal((id, 1.0), (survivor[PropertyNames.PlayerId], survivor[PropertyNames.Health]));

        // Called and left with, by the name the map gives it.
        List<Dictionary<string, object?>> extractions = [.. Structs(part, PropertyNames.ExtractionPointInteractionArray)];
        Assert.Equal([(ulong)ExtractionPointEvent.Summoned, (ulong)ExtractionPointEvent.Extracted], extractions.Select(extraction => Convert.ToUInt64(extraction[PropertyNames.EventType])));
        Assert.All(extractions, extraction => Assert.Equal(ExtractionShutdowns.NameOf(placement.TitleKey), extraction[PropertyNames.ExtractionPointName]));
        Assert.All(extractions, extraction => Assert.Equal(placement.Location, extraction[PropertyNames.ExtractionPointLocation]));
        Assert.All(extractions, extraction => Assert.Empty(List(extraction, PropertyNames.ExtractedPlayerIds)));

        Dictionary<string, object?> looted = Assert.Single(Structs(part, PropertyNames.ItemLootedArray));
        Assert.Equal((TestGameData.RubberDuck.AssetId, 2), (looted[PropertyNames.ItemAssetId], looted[PropertyNames.Amount]));
        Assert.Equal(new Dictionary<string, object?> { ["A"] = 0x01020304, ["B"] = 0x05060708, ["C"] = 0x090a0b0c, ["D"] = 0x0d0e0f10 }, looted[PropertyNames.ItemInstanceId]);
        Assert.All(Structs(part, PropertyNames.PlayerLocationArray), place => Assert.Equal((id, (ulong)JourneyRelation.Self), (place[PropertyNames.PlayerId], Convert.ToUInt64(place[PropertyNames.Relation]))));
    }

    [Fact]
    public void A_dead_players_client_gets_the_journey_with_the_hits_and_the_death()
    {
        (ScriptedPlayer session, double at) = PlayerDeathTests.Ready();
        RaidWorld raid = session.Raid;
        PlayerHitSource fall = new(0, null, null, session.Member.Spawn.Location, session.Member.Spawn.Location, default, raid.GameData.Data.Names.FallDamageTag);
        _ = raid.PlayerDamage.Apply(session.Member, new PlayerHit([new PlayerDamagePart(ArcDamageType.ArmorBypass, 10)], null), "fall", fall, PlayerDeathCause.Fall);
        Assert.True(session.Member.Vitals.Kill());

        (Dictionary<string, object?> summary, List<Dictionary<string, object?>> parts) = Received(session, at);

        Dictionary<string, object?> part = Assert.Single(parts);
        AssertCounted(summary, parts);
        Assert.Empty(List(part, PropertyNames.ExtractionInfo));
        Dictionary<string, object?> hit = Assert.Single(Structs(part, PropertyNames.PlayerDamagedInfoArray));
        Assert.Equal((10.0, 90.0, 100.0), (hit[PropertyNames.HealthDelta], hit[PropertyNames.CurrentHealth], hit[PropertyNames.MaxHealth]));
        Assert.Equal((0L, JourneyProtocol.NoArc), (hit[PropertyNames.ConstructAssetId], hit[PropertyNames.ConstructSpawnId]));
        Assert.Equal(JourneyProtocol.AnyBodyPart, Convert.ToUInt64(hit[PropertyNames.BodyPartHit]));
        Assert.Equal(IdOf(raid, session.Member), Assert.Single(Structs(part, PropertyNames.PlayerKilledArray))[PropertyNames.InstigatorId]);
    }

    [Fact]
    public void A_long_journey_comes_in_parts_that_wait_for_a_client_that_falls_behind()
    {
        (ScriptedPlayer session, double leaves) = LongJourney();
        int unanswered = DepartureTests.Calls(session).Count(call => call.Name == FunctionNames.ReceiveEndOfRoundJourneyData);
        Assert.InRange(unanswered, 1, 10);

        session.HoldAcknowledgements = false;
        session.AcknowledgeSent();
        for (int step = 0; step < 60; step++)
        {
            session.Service(leaves + 0.5 + (0.05 * step));
        }

        // A client reads what comes again only once, by its sequence.
        ChannelBunch[] once = [.. session.Sent.DistinctBy(bunch => (bunch.Channel, bunch.Sequence))];
        session.Sent.Clear();
        session.Sent.AddRange(once);
        List<(string Name, Dictionary<string, object?> Parameters)> calls = DepartureTests.Calls(session);
        Assert.Equal(FunctionNames.EndOfRoundJourneyDataTransferComplete, calls[^1].Name);
        (Dictionary<string, object?> summary, List<Dictionary<string, object?>> parts) = Journey(calls);
        AssertCounted(summary, parts);
        Assert.Equal(1 + (((2 * PlayerJourney.Capacity) + 1) / JourneyProtocol.PartSize), parts.Count);
        Assert.All(parts, part => Assert.InRange(s_lists.Sum(list => List(part, list.List).Length), 1, JourneyProtocol.PartSize));
        double[] times = [.. parts.SelectMany(part => Structs(part, PropertyNames.PlayerLocationArray)).Select(place => (double)place[PropertyNames.Timestamp]!)];
        Assert.Equal(times.Order(), times);
    }

    [Fact]
    public void A_ready_client_gets_the_end_of_the_round_even_when_its_journey_never_arrives()
    {
        (ScriptedPlayer session, double leaves) = LongJourney();
        session.ComponentCall(DepartureTests.ControllerChannel, session.Player.Controller, PlayerClasses.SpectatorManagerComponent, DepartureTests.ReadyToSpectate(session));

        session.Sent.Clear();
        session.Service(leaves + 10);
        Assert.DoesNotContain(FunctionNames.ClientStartEndOfRound, DepartureTests.Calls(session).Select(call => call.Name));

        session.Service(leaves + 21);
        string[] names = [.. DepartureTests.Calls(session).Select(call => call.Name)];
        Assert.Contains(FunctionNames.ClientStartEndOfRound, names);
        Assert.DoesNotContain(FunctionNames.ClientReturnToMainMenuWithTextReason, names);
    }

    // An extracted player with as many places and items as a journey keeps, whose client stopped confirming what it gets once
    // the end of the round started.
    private static (ScriptedPlayer Session, double Leaves) LongJourney()
    {
        (ScriptedPlayer session, double leaves) = DepartureTests.Departing();
        for (int place = 0; place < PlayerJourney.Capacity; place++)
        {
            session.Member.Journey.Add(new JourneyPlace(1000 + place, 42, new Vector3D(place, 0, 0), new Vector3D(1, 0, 0), JourneyRelation.Self));
            session.Member.Journey.Add(new JourneyLoot(place, TestGameData.RubberDuck.AssetId, Guid.NewGuid(), 1, default));
        }

        session.Service(leaves + 0.05);
        session.Service(leaves + 0.1);
        session.Sent.Clear();
        session.HoldAcknowledgements = true;
        for (int step = 0; step < 30; step++)
        {
            session.Service(leaves + 0.15 + (0.01 * step));
        }

        return (session, leaves);
    }

    /// <summary>The entries of one of a journey's lists, from all its parts.</summary>
    /// <param name="report">The journey.</param>
    /// <param name="list">The list.</param>
    /// <returns>The entries, which are structs.</returns>
    internal static IEnumerable<Dictionary<string, object?>> Entries(JourneyReport report, string list) => Enumerable.Range(0, report.Parts)
        .SelectMany(part => Structs(Assert.IsType<Dictionary<string, object?>>(report.Part(part)[PropertyNames.DataWrapper]), list));

    // What the client was sent of the journey in the services after the raid ended for the player.
    private static (Dictionary<string, object?> Summary, List<Dictionary<string, object?>> Parts) Received(ScriptedPlayer session, double at)
    {
        session.Sent.Clear();
        for (int step = 1; step <= 6; step++)
        {
            session.Service(at + (0.05 * step));
        }

        return Journey(DepartureTests.Calls(session));
    }

    private static (Dictionary<string, object?> Summary, List<Dictionary<string, object?>> Parts) Journey(List<(string Name, Dictionary<string, object?> Parameters)> calls) =>
        (Assert.IsType<Dictionary<string, object?>>(Assert.Single(calls, call => call.Name == FunctionNames.ReceiveEndOfRoundJourneySummary).Parameters[PropertyNames.Summary]),
            [.. calls.Where(call => call.Name == FunctionNames.ReceiveEndOfRoundJourneyData)
                .Select(call => Assert.IsType<Dictionary<string, object?>>(call.Parameters[PropertyNames.DataWrapper]))]);

    // The client compares how much it was told of with what it got.
    private static void AssertCounted(Dictionary<string, object?> summary, List<Dictionary<string, object?>> parts)
    {
        Assert.Equal(true, summary[PropertyNames.HadRecording]);
        Assert.All(s_lists, list => Assert.Equal(summary[list.Count], parts.Sum(part => List(part, list.List).Length)));
        Assert.All(parts, part => Assert.Equal(summary[PropertyNames.ExtractionInfoCount], List(part, PropertyNames.ExtractionInfo).Length));
    }

    private static object?[] List(Dictionary<string, object?> part, string list) => Assert.IsType<object?[]>(part[list]);

    private static IEnumerable<Dictionary<string, object?>> Structs(Dictionary<string, object?> part, string list) =>
        List(part, list).Select(Assert.IsType<Dictionary<string, object?>>);

    // Two raiders of different squads, the first with a gun.
    private static (RaidWorld Raid, RaidPlayer Shooter, RaidPlayer Victim) Duel()
    {
        ScriptedPlayer shooter = new(loadout: WeaponTests.WithWeapons());
        shooter.Possess();
        ScriptedPlayer victim = new(shooter, 43, InventoryTests.StandardLoadout() with { UserId = 43 });
        victim.Possess();
        return (shooter.Raid, shooter.Member, victim.Member);
    }

    private static PlayerHitSource Shown(RaidWorld raid, RaidPlayer shooter) =>
        new(raid.State.FindPlayer(shooter.Id)!.Pawn, null, null, shooter.Spawn.Location, shooter.Spawn.Location, default, raid.GameData.Data.Names.BulletDamageTag);

    private static ItemDefinition ItemOf(RaidWorld raid, RaidPlayer shooter) =>
        raid.GameData.Data.Items.All[shooter.Inventory.Containers[shooter.Inventory.Loadout].Items[0]!.AssetIndex];

    private static object IdOf(RaidWorld raid, RaidPlayer player) =>
        raid.State.Actor(raid.State.FindPlayer(player.Id)!.PlayerState).Properties[PropertyNames.UniqueId]!;
}
