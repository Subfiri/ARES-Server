using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Pings;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pings;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

public sealed class PingTests
{
    private const int ControllerChannel = 2;

    // Longer than the client takes to count a squadmate it was just given.
    private const double Settled = 3;

    private static int TagCount => TestGameData.Data.GameplayTags.Tags.Length;

    [Fact]
    public void A_ping_shows_for_its_maker_and_their_squad_and_nobody_else()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        ScriptedPlayer stranger = raid.Join(50);
        raid.Run(Settled);
        Vector3D place = maker.Member.Spawn.Location with { X = maker.Member.Spawn.Location.X + 900 };
        NetGameplayTag line = Tag("DialogueBucketParameter.POI.Building");
        Ask(maker, At(place) with { DialogueTag = line });
        raid.Run(1);

        Ping made = Spawned(maker);
        Assert.Equal((1, PingIntent.Location, place, maker.Player.Pawn, maker.Player.Squad), (made.Id, made.Intent, made.Position, made.Pawn, made.Squad));
        Assert.Equal(new PingInformation(PingCategory.Location, null, "", null, line), made.Information);
        Assert.Null(made.Anchor);
        Assert.Equal(made with { Tags = [] }, Spawned(mate) with { Tags = [] });
        Assert.Empty(Calls(stranger));
        Assert.Empty(stranger.Channels.PingsShown);
        Assert.DoesNotContain(maker.Channels.IgnoredCalls.Keys, name => name.StartsWith("ping:", StringComparison.Ordinal));
    }

    [Fact]
    public void The_ping_manager_is_named_to_the_client_before_the_first_call_and_answers_by_that_name()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out _);
        Assert.Equal(0UL, maker.Raid.State.PingManagerOf(maker.Player));
        Ask(maker, At(maker.Member.Spawn.Location));
        raid.Run(1);

        ulong manager = maker.Raid.State.PingManagerOf(maker.Player);
        List<ChannelBunch> sent = [.. maker.Sent];
        int named = sent.FindIndex(bunch => bunch.PackageExports && ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Roots.Contains(manager));
        Assert.InRange(named, 0, sent.FindIndex(bunch => IsOn(bunch, manager)) - 1);

        maker.SubobjectCall(ControllerChannel, manager, PingCalls.Request(new PingReplyRequest(new NetObjectReference(maker.Player.Pawn), 1, new NetObjectReference(maker.Player.Pawn),
            PingIntent.Removed, PingBroadcast.Squad), TagCount));
        Assert.Empty(maker.Raid.Pings.Active);
    }

    [Fact]
    public void A_new_ping_takes_the_place_of_the_last_and_a_marker_that_of_the_last_marker()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        Vector3D place = maker.Member.Spawn.Location;
        Ask(maker, At(place));
        Ask(maker, new GroundPingRequest(place with { X = place.X + 5000 }, PingBroadcast.Squad, 100, PingIntent.Pin, null));
        raid.Run(1);
        Assert.Equal([1, 2], mate.Channels.PingsShown);
        Ping marker = Calls(mate).Last(call => call.Ping is not null).Ping!;
        Assert.Equal((PingIntent.Pin, PingCategory.Location, new StringTableText(GameNames.PingTexts.Waypoint.Table, GameNames.PingTexts.Waypoint.Key)),
            (marker.Intent, marker.Information.Category, marker.Information.Description));

        Ask(maker, At(place));
        raid.Run(1);
        Assert.Equal([2, 3], mate.Channels.PingsShown.Order());
        Ask(maker, new GroundPingRequest(place, PingBroadcast.Squad, 100, PingIntent.Pin, null));
        raid.Run(1);
        Assert.Equal([3, 4], mate.Channels.PingsShown.Order());
        Assert.Equal([1, 2], Calls(mate).Where(call => call.Function == FunctionNames.ClientRemovePing).Select(call => call.PingId));
        Assert.Equal([1, 2], Calls(maker).Where(call => call.Function == FunctionNames.ClientRemovePing).Select(call => call.PingId));

        // The old one goes before the new one comes.
        Assert.Equal([FunctionNames.ClientRemovePing, FunctionNames.ClientSpawnNewPing], Calls(mate).TakeLast(2).Select(call => call.Function));
    }

    [Fact]
    public void A_ping_goes_when_its_time_is_up()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        Ask(maker, At(maker.Member.Spawn.Location));
        raid.Run(PingIntents.Timeout(PingIntent.Location) - 1);
        Assert.Single(mate.Channels.PingsShown);
        raid.Run(2);
        Assert.Empty(mate.Channels.PingsShown);
        Assert.Equal((FunctionNames.ClientRemovePing, 1), Last(mate));
    }

    [Fact]
    public void Only_its_maker_takes_a_ping_off()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        ScriptedPlayer stranger = raid.Join(50);
        Ask(maker, At(maker.Member.Spawn.Location));
        raid.Run(1);
        foreach (ScriptedPlayer other in new[] { mate, stranger })
        {
            Ask(other, Reply(maker, other, 1, PingIntent.Removed));
            Ask(other, new DetachPingRequest(1));
        }

        raid.Run(1);
        Assert.Equal([1], maker.Channels.PingsShown);
        Ask(maker, Reply(maker, maker, 1, PingIntent.Removed));
        raid.Run(1);
        foreach (ScriptedPlayer player in new[] { maker, mate })
        {
            Assert.Empty(player.Channels.PingsShown);
            List<PingCall> calls = Calls(player);
            Assert.Equal([(FunctionNames.ClientInteractWithExistingPing, 1), (FunctionNames.ClientRemovePing, 1)], calls.TakeLast(2).Select(call => (call.Function, call.PingId)));
            Assert.Equal((2, PingIntent.Removed), (calls[^2].Ping!.Id, calls[^2].Ping!.Intent));
        }
    }

    [Fact]
    public void A_squadmate_answers_a_ping_and_a_stranger_cannot()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        ScriptedPlayer stranger = raid.Join(50);
        PingIntent answer = Enum.GetValues<PingIntent>().First(candidate => PingIntents.Allows(PingIntent.Location, candidate));
        Ask(maker, At(maker.Member.Spawn.Location));
        raid.Run(1);
        Ask(stranger, Reply(maker, stranger, 1, answer));
        Ask(maker, Reply(maker, maker, 1, answer));
        Ask(mate, Reply(maker, mate, 1, PingIntent.Default));
        Ask(mate, Reply(maker, mate, 1, answer));
        Ask(mate, Reply(maker, mate, 1, answer));
        raid.Run(1);

        foreach (ScriptedPlayer player in new[] { maker, mate })
        {
            PingCall answered = Assert.Single(Calls(player), call => call.Function == FunctionNames.ClientInteractWithExistingPing);
            Assert.Equal((1, answer, mate.Player.Pawn, true), (answered.PingId, answered.Ping!.Intent, answered.Ping.Pawn, answered.Ping.IsReply));
        }

        Assert.Empty(Calls(stranger));
    }

    [Fact]
    public void A_squadmate_who_connects_late_gets_the_pings_that_are_still_there()
    {
        ScriptedPlayer first = new(party: [42, 43]);
        ScriptedRaiders raid = new(first);
        Ask(first, new GroundPingRequest(first.Member.Spawn.Location, PingBroadcast.Squad, 100, PingIntent.Pin, null));
        raid.Run(1);
        Assert.Equal([1], first.Channels.PingsShown);
        ScriptedPlayer late = raid.JoinParty(43);
        raid.Run(Settled);
        Assert.Equal([1], late.Channels.PingsShown);
        Assert.Equal(first.Player.Pawn, Spawned(late).Pawn);
    }

    [Fact]
    public void The_pings_of_a_player_who_leaves_go_with_them()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        Ask(mate, new GroundPingRequest(maker.Member.Spawn.Location, PingBroadcast.Squad, 100, PingIntent.Pin, null));
        raid.Run(1);
        Assert.Equal([1], maker.Channels.PingsShown);
        maker.Worlds.Leave(maker.Raid.MatchId, [43]);
        raid.Disconnect(mate);
        raid.Run(1);
        Assert.Empty(maker.Channels.PingsShown);
        Assert.Equal((FunctionNames.ClientRemovePing, 1), Last(maker));
    }

    [Fact]
    public void The_marker_of_a_squadmate_who_connects_again_is_sent_again_once_their_character_is_back()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        Ask(mate, new GroundPingRequest(maker.Member.Spawn.Location, PingBroadcast.Squad, 100, PingIntent.Pin, null));
        raid.Run(1);
        raid.Disconnect(mate);
        raid.Run(1);
        Assert.Equal([1], maker.Channels.PingsShown);
        ScriptedPlayer back = raid.JoinParty(43);
        raid.Run(Settled);
        Assert.Equal([1], maker.Channels.PingsShown);
        Assert.Equal([1], back.Channels.PingsShown);
        Assert.Equal([FunctionNames.ClientSpawnNewPing, FunctionNames.ClientRemovePing, FunctionNames.ClientSpawnNewPing], Calls(maker).Select(call => call.Function));
        Assert.Single(Calls(back));
    }

    [Fact]
    public void A_client_learns_nothing_by_naming_what_it_was_never_sent()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out _);
        Vector3D far = maker.Member.Spawn.Location with { X = maker.Member.Spawn.Location.X + 100_000 };
        WorldArc arc = maker.Raid.Arcs.Spawn(Arcs.Wasp, far, default)!;
        ushort duck = checked((ushort)TestGameData.Items.Definitions.UsableIndex(TestGameData.RubberDuck.AssetId));
        WorldPickup pickup = maker.Raid.Pickups.Drop(1, 0, new ContainerItem(duck, Guid.NewGuid(), 1, 1), new PickupRelease(far, 90, 0), raid.World);
        raid.Run(1);
        Assert.Equal((false, false), (maker.Channels.HasArc(arc.Index), maker.Channels.HasPickup(pickup.Index)));
        foreach (ulong id in new[] { arc.Guid, pickup.Guid })
        {
            Ask(maker, On(new NetObjectReference(id), null) with { Location = default });
            raid.Run(1);
            Assert.DoesNotContain(maker.Raid.Pings.Active, ping => ping.Look.Follows is not null || Math.Abs(ping.Position.X - far.X) < 10_000);
        }
    }

    [Fact]
    public void A_ping_on_an_arc_names_it_follows_it_and_lets_go_when_its_maker_loses_sight_of_it()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        WorldArc arc = Wasp(raid, maker);
        Ask(maker, On(new NetObjectReference(arc.Guid), 0));
        raid.Run(1);
        Ping ping = Spawned(mate);
        Assert.Equal((PingCategory.Enemy, true, arc.Guid), (ping.Information.Category, ping.RequiresSight, ping.Anchor?.Object.Guid));
        Assert.NotNull(ping.Anchor?.Part);
        if (TestGameData.Data.PingInfos.TryGetValue(arc.Class.Class.Class, out PingInfo? info))
        {
            Assert.Equal(new StringTableText(info.Title!.Table, info.Title.Key), ping.Information.Description);
            Assert.Equal((info.Icon, info.VerticalOffset, true), (ping.Information.Icon, ping.VerticalOffset, ping.FollowsPlace));
        }

        Ask(maker, new DetachPingRequest(1));
        raid.Run(1);
        Assert.Equal((FunctionNames.ClientDetachPing, 1), Last(mate));
        Assert.Equal((FunctionNames.ClientDetachPing, 1), Last(maker));

        // It stays where it was, also once the ARC is gone.
        Assert.True(maker.Raid.Arcs.Kill(arc));
        raid.Run(1);
        Assert.Equal([1], mate.Channels.PingsShown);
    }

    [Fact]
    public void A_ping_on_a_bombardier_starts_from_the_place_below_its_body_that_clients_know()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        WorldArc arc = Near(raid, maker, Arcs.Bombardier, 20);
        Vector3D shown = maker.Raid.Arcs.ShownPose(arc).Location;
        Assert.InRange(maker.Raid.Arcs.Pose(arc).Location.Z - shown.Z, 130, 155.001);
        Ask(maker, On(new NetObjectReference(arc.Guid), null) with { Space = PingSpace.Actor, Location = default });
        raid.Run(1);
        Assert.InRange(Spawned(mate).Position.Z - shown.Z, -60, 60);
    }

    [Fact]
    public void A_ping_on_an_arc_goes_when_the_arc_dies_and_one_on_its_wreck_says_salvage()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        WorldArc arc = Wasp(raid, maker);
        Ask(maker, On(new NetObjectReference(arc.Guid), 0));
        raid.Run(1);
        Assert.True(maker.Raid.Arcs.Kill(arc));
        raid.Run(1);
        Assert.Empty(mate.Channels.PingsShown);

        Ask(maker, On(new NetObjectReference(arc.Guid), 0));
        raid.Run(1);
        Ping wreck = Calls(mate).Last(call => call.Ping is not null).Ping!;
        Assert.Equal((true, false, null), (wreck.OnWreck, wreck.RequiresSight, wreck.Anchor));
        Assert.Equal(Tag(GameNames.PingTags.Scavenge), wreck.Information.ObjectTag);
    }

    [Fact]
    public void A_ping_on_a_stranger_names_their_character_only_to_clients_that_have_it_and_lets_go_after_a_while()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        ScriptedPlayer stranger = raid.Join(50);
        raid.StandAt(stranger, maker.Member.Spawn.Location with { X = maker.Member.Spawn.Location.X + 600 });
        raid.Run(Settled);
        Ask(maker, On(new NetObjectReference(stranger.Player.Pawn), null));
        raid.Run(1);
        Ping ping = Spawned(maker);
        Assert.Equal((PingCategory.Player, true, true, 5.0), (ping.Information.Category, ping.OnStranger, ping.RequiresSight, ping.AttachedLimit));
        Assert.Equal([Tag(GameNames.PingTags.EnemyRaider)], ping.Tags);

        foreach (ScriptedPlayer player in new[] { maker, mate })
        {
            if (Spawned(player).Anchor is { } anchor)
            {
                Assert.Contains(player.Sent, bunch => bunch.PackageExports && ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Roots.Contains(anchor.Object.Guid));
            }
        }

        Assert.NotNull(ping.Anchor);
        Assert.Empty(Calls(stranger));

        // Its maker's client says when; the raid does so when that does not come.
        raid.Run(7);
        Assert.Equal((FunctionNames.ClientDetachPing, 1), Last(mate));
    }

    [Fact]
    public void A_ping_on_an_item_goes_when_the_item_is_picked_up()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        ushort duck = checked((ushort)TestGameData.Items.Definitions.UsableIndex(TestGameData.RubberDuck.AssetId));
        WorldPickup pickup = maker.Raid.Pickups.Drop(42, 0, new ContainerItem(duck, Guid.NewGuid(), 1, 1), new PickupRelease(maker.Member.Spawn.Location, 90, 0), raid.World);
        raid.Run(Settled);
        Ask(maker, On(new NetObjectReference(pickup.RootCollider), null));
        raid.Run(1);
        Ping ping = Spawned(mate);
        Assert.Equal((PingIntent.Item, new PingAnchor(new NetObjectReference(pickup.RootCollider))), (ping.Intent, ping.Anchor));
        if (TestGameData.Data.ItemPingInfos.TryGetValue(TestGameData.RubberDuck.AssetId, out ItemPingInfo? info))
        {
            Assert.Equal(info.Icon, ping.Information.Icon);
        }

        // It is told again where the ping is while it follows something.
        raid.Run(5);
        Assert.Contains(Calls(mate), call => call.Function == FunctionNames.ClientUpdateBackupWorldPositions && call.Places[0].PingId == 1);
        raid.Press(maker, pickup.Interaction);
        raid.Run(2);
        Assert.NotNull(maker.Raid.Pickups.All[pickup.Index].PickedUpBy);
        Assert.Empty(mate.Channels.PingsShown);
    }

    [Fact]
    public void A_ping_on_a_raider_hatch_is_placed_at_the_hatch_not_at_the_players_view()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        Hatch hatch = maker.Raid.Hatches.Hatches[0];
        Ask(maker, new NewPingRequest(default, new Vector3D(0, 0, 1), PingSpace.Actor, new PingAnchor(new NetObjectReference(hatch.Guid)),
            PingBroadcast.Squad, null, "", null, PingIntent.Pin));
        raid.Run(1);
        Ping pinned = Spawned(mate);
        Assert.Equal((PingIntent.Pin, hatch.Placement.Location), (pinned.Intent, pinned.Position));

        Ask(maker, new NewPingRequest(default, new Vector3D(0, 0, 1), PingSpace.Component, new PingAnchor(new NetObjectReference(hatch.Extraction)),
            PingBroadcast.Squad, null, "", null, PingIntent.Default));
        raid.Run(1);
        Ping component = Calls(mate).Last(call => call.Ping is not null).Ping!;
        Assert.Equal((PingIntent.Location, hatch.Placement.Location), (component.Intent, component.Position));
    }

    [Fact]
    public void A_ping_on_a_part_of_an_extraction_point_is_placed_at_the_point()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        ExtractionPoint point = maker.Raid.Extraction.Points[0];
        NetObjectReference part = new(NetObjectReference.PathGuid, new NetObjectReference(NetObjectReference.PathGuid, NetObjectReference.None, point.Name, 1), "StaticMesh", 1);
        Ask(maker, On(part, null) with { Location = default });
        raid.Run(1);
        Assert.Equal(point.Placement.Location, Spawned(mate).Position);
    }

    [Fact]
    public void A_pin_on_a_door_keeps_its_place_on_it()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        Door door = maker.Raid.Doors.Doors[0];
        Vector3D place = Assert.IsType<Vector3D>(maker.Raid.Doors.PlaceOf(door.Buttons[0]));
        NewPingRequest request = On(new NetObjectReference(door.Guid), null) with { Intent = PingIntent.Pin };
        Ask(maker, request);
        raid.Run(1);
        Assert.Equal(place with { X = place.X + request.Location.X }, Spawned(mate).Position);
    }

    [Fact]
    public void An_unknown_target_is_never_passed_on()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        Vector3D place = maker.Member.Spawn.Location;
        NetObjectReference path = new(NetObjectReference.PathGuid, new NetObjectReference(maker.Player.Controller), "Anything", 1);
        Ask(maker, At(place) with { Target = new PingAnchor(new NetObjectReference(987_654_321), 3), Text = new StringTableText("/Game/No.No", "NO"), Icon = "/Game/No.No" });
        raid.Run(1);
        Ask(maker, At(place) with { Target = new PingAnchor(path) });
        raid.Run(1);
        Ping[] pings = [.. Calls(mate).Select(call => call.Ping).OfType<Ping>()];
        Assert.Equal(2, pings.Length);
        Assert.All(pings, ping => Assert.Equal((null, null, ""), (ping.Anchor, ping.Information.Description, ping.Information.Icon)));
    }

    [Fact]
    public void Nonsense_is_counted_and_harms_nobody()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        NetFieldTable table = new(GameReplication.Catalog, PingRequest.ComponentClass);
        int field = table.Field(FunctionNames.ServerDetachPing).Index;
        maker.ComponentCall(ControllerChannel, maker.Player.Controller, PingRequest.ComponentName, ActorContentBlock.OfFields(table.Count, new ActorFieldPayload(field, [0xff], 3)));
        Assert.Equal(1, maker.Channels.IgnoredCalls[$"ping:{FunctionNames.ServerDetachPing}:undecoded"]);
        string undecoded = Assert.Single(maker.Channels.UndecodedPings);
        Assert.StartsWith(FunctionNames.ServerDetachPing, undecoded, StringComparison.Ordinal);
        Assert.EndsWith(" 3b 07", undecoded, StringComparison.Ordinal);

        Ask(maker, At(new Vector3D(1e300, 0, 0)));
        Assert.Equal(1, maker.Channels.IgnoredCalls[$"ping:{FunctionNames.ServerSetNewPing}:nowhere"]);
        Ask(maker, At(default) with { Intent = PingIntent.Removed });
        Assert.Equal(1, maker.Channels.IgnoredCalls[$"ping:{FunctionNames.ServerSetNewPing}:not-a-ping"]);
        Ask(maker, new DetachPingRequest(77));
        Assert.Equal(1, maker.Channels.IgnoredCalls[$"ping:{FunctionNames.ServerDetachPing}:no-such-ping"]);
        raid.Run(1);
        Assert.Empty(Calls(mate));
    }

    [Fact]
    public void A_player_who_pings_without_end_is_held_to_a_few_a_second()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        for (int ping = 0; ping < 100; ping++)
        {
            Ask(maker, At(maker.Member.Spawn.Location));
        }

        Assert.Equal(WorldPings.MostAtOnce, Assert.Single(maker.Raid.Pings.Active).Id);
        Assert.Equal(100 - WorldPings.MostAtOnce, maker.Channels.IgnoredCalls[$"ping:{FunctionNames.ServerSetNewPing}:too-many"]);

        // Taking one's own ping off always works.
        Ask(maker, Reply(maker, maker, WorldPings.MostAtOnce, PingIntent.Removed));
        Assert.Empty(maker.Raid.Pings.Active);

        // One player's spam costs the others nothing.
        Ask(mate, At(maker.Member.Spawn.Location));
        Assert.Single(maker.Raid.Pings.Active);
        raid.Run(1);
        Ask(maker, At(maker.Member.Spawn.Location) with { Normal = new Vector3D(1e308, 1e308, 0) });
        Assert.Equal((WorldPings.MostAtOnce + 3, new Vector3D(0, 0, 1)), (maker.Raid.Pings.Active[^1].Id, maker.Raid.Pings.Active[^1].Look.Normal));
    }

    [Fact]
    public void The_game_has_a_name_for_a_ping_on_every_arc()
    {
        Assert.SkipWhen(TestGameData.Data.PingInfos.Count == 0, "The game data was extracted before it had what pings show");
        Assert.All(Arcs.All, arc => Assert.True(TestGameData.Data.PingInfos.TryGetValue(arc.Class.Class, out PingInfo? info) && info.Title is not null, arc.Name));
    }

    [Fact]
    public void A_ping_on_a_dead_raider_uses_dead_raider_identity()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        ScriptedPlayer stranger = raid.Join(50);
        raid.StandAt(stranger, maker.Member.Spawn.Location with { X = maker.Member.Spawn.Location.X + 600 });
        raid.Run(Settled);
        Vector3D at = stranger.Member.Spawn.Location;
        PlayerHitSource shown = new(maker.Player.Pawn, null, null, at, at, default, TestGameData.Data.Names.BulletDamageTag);
        stranger.Raid.PlayerDamage.Apply(stranger.Member, new PlayerHit(ArcDamageType.Thermal, 1000, ArmorZone.Body), "test", shown, attacker: maker.Member.Id);
        while (stranger.Member.Vitals.Status != PlayerStateStatus.Dead)
        {
            stranger.Raid.PlayerDamage.Apply(stranger.Member, new PlayerHit(ArcDamageType.Thermal, 50, ArmorZone.Body), "test", shown, attacker: maker.Member.Id);
        }
        raid.Run(1);

        Ask(maker, On(new NetObjectReference(stranger.Player.Pawn), null));
        raid.Run(1);

        Ping ping = Spawned(mate);
        Assert.Equal((PingCategory.None, true, false), (ping.Information.Category, ping.OnStranger, ping.RequiresSight));
        Assert.Equal([Tag(GameNames.PingTags.EnemyRaider), Tag(GameNames.PingTags.Dead)], ping.Tags);
        PingInfo deadInfo = TestGameData.Data.PingInfos[GameNames.DeadRaiderClass];
        Assert.Equal(deadInfo.Icon, ping.Information.Icon);
        Assert.Equal(new StringTableText(deadInfo.Title!.Table, deadInfo.Title.Key), ping.Information.Description);
    }

    [Fact]
    public void Non_squad_raiders_hear_global_ping_lines_once_and_never_squad_lines()
    {
        ScriptedRaiders raid = Party(out ScriptedPlayer maker, out ScriptedPlayer mate);
        ScriptedPlayer stranger = raid.Join(50);
        raid.StandAt(stranger, maker.Member.Spawn.Location with { X = maker.Member.Spawn.Location.X + 600 });
        raid.Run(Settled);

        Vector3D place = maker.Member.Spawn.Location with { X = maker.Member.Spawn.Location.X + 900 };
        Ask(maker, At(place) with { Broadcast = PingBroadcast.Squad });
        raid.Run(1);
        Assert.Empty(Calls(stranger));

        Ask(maker, At(place) with { Broadcast = PingBroadcast.Global, Intent = PingIntent.Avoid });
        raid.Run(2);
        PingCall heard = Assert.Single(Calls(stranger));
        Assert.Equal(FunctionNames.ClientMakeDialogueOnlyPing, heard.Function);
        Assert.NotNull(heard.Dialogue);
        Assert.Equal((2, maker.Player.Pawn, maker.Player.Squad, place), (heard.Dialogue.PingId, heard.Dialogue.Pinger, heard.Dialogue.PingerSquad, heard.Dialogue.Position));
        Assert.Equal(Tag("DialogueIntent.Ping.Avoid"), heard.Dialogue.Intent);
        Assert.Contains(Tag(GameNames.PingTags.Global), heard.Dialogue.ParameterTags);
        Assert.Empty(stranger.Channels.PingsShown);

        // Global reply is also heard once by nearby non-squad raiders.
        Ask(mate, Reply(maker, mate, 2, PingIntent.Accept) with { Broadcast = PingBroadcast.Global });
        raid.Run(2);
        List<PingCall> strangerCalls = Calls(stranger);
        Assert.Equal(2, strangerCalls.Count);
        Assert.Equal(FunctionNames.ClientMakeDialogueOnlyPing, strangerCalls[1].Function);
        Assert.Equal(mate.Player.Pawn, strangerCalls[1].Dialogue!.Pinger);
        Assert.Equal(Tag("DialogueIntent.Ping.Accept"), strangerCalls[1].Dialogue!.Intent);
        Assert.Equal((heard.Dialogue.Object, heard.Dialogue.PingedActor), (strangerCalls[1].Dialogue!.Object, strangerCalls[1].Dialogue!.PingedActor));
        Assert.Equal(heard.Dialogue.ParameterTags, strangerCalls[1].Dialogue!.ParameterTags);
    }

    [Fact]
    public void Every_kind_of_ping_has_a_line_the_game_knows()
    {
        GameplayTagTable known = TestGameData.Data.GameplayTags;
        PingIntent[] intents = Enum.GetValues<PingIntent>();
        string[] names = [GameNames.PingTags.Global, .. intents.Select(PingIntents.DialogueIntentTag), .. intents.Select(PingIntents.DialogueItemTag).OfType<string>()];
        Assert.All(names, name => Assert.True(known.Find(name) is not null, name));
        Assert.Equal(PingIntents.DialogueIntentTag(PingIntent.NeedAmmo), PingIntents.DialogueIntentTag(PingIntent.NeedShieldRecharger));
    }

    private static ScriptedRaiders Party(out ScriptedPlayer first, out ScriptedPlayer second)
    {
        first = new ScriptedPlayer(party: [42, 43]);
        ScriptedRaiders raid = new(first);
        second = raid.JoinParty(43);
        raid.Run(Settled);
        return raid;
    }

    private static WorldArc Wasp(ScriptedRaiders raid, ScriptedPlayer near) => Near(raid, near, Arcs.Wasp, 300);

    private static WorldArc Near(ScriptedRaiders raid, ScriptedPlayer near, ArcClass type, double above)
    {
        Vector3D at = near.Member.Spawn.Location;
        WorldArc arc = near.Raid.Arcs.Spawn(type, at with { X = at.X + 800, Z = at.Z + above }, default)!;
        Assert.Equal(AdminRefusal.None, near.Operator.ForceArcAlertness(arc.Index, ArcAiState.Idle, null));
        raid.Run(Settled);
        Assert.True(near.Channels.HasArc(arc.Index));
        return arc;
    }

    private static NewPingRequest At(Vector3D place) => new(place, new Vector3D(0, 0, 1), PingSpace.World, null, PingBroadcast.Squad, null, "", null, PingIntent.Default);

    private static NewPingRequest On(NetObjectReference target, ushort? part) =>
        new(new Vector3D(5, 0, 0), new Vector3D(0, 0, 1), PingSpace.Component, new PingAnchor(target, part), PingBroadcast.Squad, null, "", null, PingIntent.Default);

    private static PingReplyRequest Reply(ScriptedPlayer maker, ScriptedPlayer from, int ping, PingIntent answer) =>
        new(new NetObjectReference(maker.Player.Pawn), ping, new NetObjectReference(from.Player.Pawn), answer, PingBroadcast.Squad);

    private static NetGameplayTag Tag(string name) => TestGameData.Data.GameplayTags.Find(name) ?? throw new KeyNotFoundException(name);

    private static void Ask(ScriptedPlayer player, PingRequest request) =>
        player.ComponentCall(ControllerChannel, player.Player.Controller, PingRequest.ComponentName, PingCalls.Request(request, TagCount));

    private static Ping Spawned(ScriptedPlayer player) => Assert.Single(Calls(player), call => call.Function == FunctionNames.ClientSpawnNewPing).Ping!;

    private static (string Function, int PingId) Last(ScriptedPlayer player) => Calls(player)[^1] is var call ? (call.Function, call.PingId) : default;

    // The calls a client got on its ping manager, in the order it reads them: a small bunch can overtake a split one.
    private static List<PingCall> Calls(ScriptedPlayer player)
    {
        ulong manager = player.Raid.State.PingManagerOf(player.Player);
        return manager == 0 ? [] : [.. player.Sent.Where(bunch => IsOn(bunch, manager)).OrderBy(bunch => bunch.Sequence)
            .SelectMany(bunch => PingCalls.Read(StableSubobjectContent.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Content, TagCount))];
    }

    private static bool IsOn(ChannelBunch bunch, ulong component)
    {
        if (bunch is not { Channel: ControllerChannel, Opened: false, PackageExports: false })
        {
            return false;
        }

        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        _ = reader.ReadBit();
        return !reader.ReadBit() && NetGuid.Read(reader) == component;
    }
}
