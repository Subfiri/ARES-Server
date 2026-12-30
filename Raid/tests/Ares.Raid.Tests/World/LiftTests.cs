using System.Numerics;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>A lift as raiders see, send off and ride it.</summary>
public sealed class LiftTests
{
    private const string Cell = "/Game/Cell/Lift";
    private const string Actor = "Lift_1";
    private const long OtherId = 43;
    private const double Rise = 1000;
    private const double Seconds = 11;

    // Half the thickness of the platform and of the floor (cm).
    private const float HalfThickness = 10;
    private const PlacementFlags Solid = PlacementFlags.BlocksPawn | PlacementFlags.BlocksClimbable;

    private static readonly LiftButtonId s_platform = new(0, false);
    private static readonly LiftButtonId s_base = new(0, true);

    [Fact]
    public void A_press_sends_the_lift_off_for_everybody_and_shows_on_its_button()
    {
        ScriptedRaiders raid = Raid();
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(OtherId);
        RaidWorld world = player.Raid;
        raid.StandAt(other, Foot(player));
        Assert.All((ScriptedPlayer[])[player, other], raider => raider.ReportVisible((Cell, true, false)));
        raid.Run(1);
        int channel = world.Channels.Lifts.Channel(0);
        LiftView still = world.Lifts!.Get(0).View;
        Assert.Equal(1, world.Channels.Lifts.Count);
        Assert.All((ScriptedPlayer[])[player, other], raider => Assert.Single(raider.Sent, bunch => bunch.Channel == channel && bunch.Opened));

        raid.Press(player, world.LiftCatalog!.Interaction(s_platform));
        raid.Run(0.8);
        LiftView sent = world.Lifts.Get(0).View;
        Assert.Equal((MovablePlatformState.MovingToEnd, CurrentInteractionState.SuccessDisabled, CurrentInteractionState.Idle), (sent.Platform.State, sent.OnPlatform, sent.AtBase));
        LiftView pressed = still with { OnPlatform = CurrentInteractionState.Ongoing };
        Assert.All((ScriptedPlayer[])[player, other], raider =>
        {
            Assert.Single(raider.Sent, bunch => Same(bunch, world.LiftCatalog.UpdateBunch(0, channel, still, pressed)));
            Assert.Single(raider.Sent, bunch => Same(bunch, world.LiftCatalog.UpdateBunch(0, channel, pressed, sent)));
        });
        Assert.Equal("ready=1 moves=1 pressed=1", player.Channels.Lifts);
        Assert.Equal("ready=1 moves=1 pressed=0", other.Channels.Lifts);

        // The one at the foot calls it back on its way.
        raid.Run(1);
        raid.Press(other, world.LiftCatalog.Interaction(s_base));
        raid.Run(1);
        Assert.Equal((MovablePlatformState.MovingToStart, 2), (world.Lifts.Get(0).Platform.State, world.Lifts.Moves));
        raid.Run(Seconds);
        Assert.True(world.Lifts.IsLowered(0));
        Assert.Equal((CurrentInteractionState.Idle, CurrentInteractionState.SuccessDisabled), (world.Lifts.Button(s_platform).Interaction, world.Lifts.Button(s_base).Interaction));
    }

    [Fact]
    public void A_client_has_a_lift_only_while_it_has_its_level()
    {
        ScriptedRaiders raid = Raid();
        ScriptedPlayer player = raid.First;
        int channel = player.Raid.Channels.Lifts.Channel(0);
        Assert.DoesNotContain(player.Sent, bunch => bunch.Channel == channel);
        player.ReportVisible((Cell, true, false));
        raid.Run(1);
        player.ReportVisible((Cell, false, false));
        raid.Run(2);
        Assert.Single(player.Sent, bunch => bunch.Channel == channel && bunch.CloseReason is not null);
    }

    [Fact]
    public void A_player_who_disconnects_lets_go_of_the_button()
    {
        ScriptedRaiders raid = Raid();
        ScriptedPlayer other = raid.Join(OtherId);
        LiftStates lifts = raid.First.Raid.Lifts!;
        other.ReportVisible((Cell, true, false));
        raid.StandAt(other, raid.First.Member.Spawn.Location);
        raid.Press(other, raid.First.Raid.LiftCatalog!.Interaction(s_platform));
        Assert.Equal(OtherId, lifts.Button(s_platform).Hold?.Player);
        raid.Disconnect(other);
        raid.Run(1);
        Assert.Equal((0, CurrentInteractionState.Idle), (lifts.Moves, lifts.Button(s_platform).Interaction));
    }

    /// <summary>The button on the platform is where the platform is: out of reach from the ground once the lift is up, and in reach of who rides along.</summary>
    [Fact]
    public void The_button_on_the_platform_is_in_reach_of_who_is_on_it()
    {
        ScriptedRaiders raid = Raid();
        ScriptedPlayer player = raid.First;
        LiftStates lifts = player.Raid.Lifts!;
        ulong button = player.Raid.LiftCatalog!.Interaction(s_platform);
        player.ReportVisible((Cell, true, false));
        raid.Run(1);
        raid.Press(player, button);
        raid.Run(Seconds + 1);
        Assert.True(lifts.IsRaised(0));
        raid.Press(player, button);
        raid.Run(1);
        Assert.Equal(1, lifts.Moves);

        Vector3D spawn = player.Member.Spawn.Location;
        raid.StandAt(player, spawn with { Z = spawn.Z + Rise });
        raid.Press(player, button);
        raid.Run(2);
        Assert.Equal((2, MovablePlatformState.MovingToStart), (lifts.Moves, lifts.Get(0).Platform.State));

        // Somewhere on the way: the raider still reports the height they had.
        raid.Press(player, button);
        raid.Run(1);
        Assert.Equal((3, MovablePlatformState.MovingToEnd), (lifts.Moves, lifts.Get(0).Platform.State));
    }

    [Fact]
    public void A_lift_is_solid_down_or_up_and_nowhere_on_its_way()
    {
        ScriptedPlayer player = Player();
        CollisionWorld world = player.Raid.Collision!;
        LiftStates lifts = player.Raid.Lifts!;
        Vector3D foot = player.Member.Spawn.Location;
        Assert.Equal((true, false), Stands());

        Send(lifts, s_platform, 100);
        Assert.Equal((false, false), Stands());
        Assert.Single(world.Doors!.TakeGone());
        lifts.Advance(100 + Seconds);
        Assert.Equal((false, true), Stands());
        Assert.Empty(world.Doors.TakeGone());

        Send(lifts, s_base, 120);
        Assert.Equal((false, false), Stands());
        Assert.Single(world.Doors.TakeGone());
        lifts.Advance(120 + Seconds);
        Assert.Equal((true, false), Stands());
        return;

        (bool Down, bool Up) Stands() => (Carries(foot), Carries(foot with { Z = foot.Z + Rise }));

        bool Carries(Vector3D feet) => world.SweepSphere(feet with { Z = feet.Z + 50 }, feet with { Z = feet.Z - 7 }, 5, PlacementFlags.BlocksPawn) is not null;
    }

    /// <summary>
    /// The client moves the platform and its own raider on it, and only reports where that raider is. Its picture of the lift is
    /// behind the raid's by what the packets take, so the raid has the lift arrive while the reports still come from the way.
    /// </summary>
    [Theory]
    [InlineData(true, 100, 0)]
    [InlineData(true, 100, 0.1)]
    [InlineData(true, 100, 0.25)]
    [InlineData(true, 60, 0.1)]
    [InlineData(false, 100, 0)]
    [InlineData(false, 100, 0.1)]
    [InlineData(false, 100, 0.25)]
    [InlineData(false, 60, 0.1)]
    public void A_raider_rides_along_unhurt_and_stays_where_their_client_has_them(bool up, double speed, double lag)
    {
        double seconds = (Rise / speed) + 1;
        ScriptedPlayer session = Player(up ? MovablePlatformState.Start : MovablePlatformState.End, seconds);
        Vector3D low = session.Member.Spawn.Location;
        LiftStates lifts = session.Raid.Lifts!;
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100, low);
        if (!up)
        {
            Assert.Equal(AdminRefusal.None, session.Channels.Teleport(low with { Z = low.Z + Rise }, 0));
        }

        Report(60);
        Assert.False(session.Channels.TeleportPending);
        int reseeds = session.Channels.PositionJumps;

        Assert.True(lifts.Hold(s_platform, session.Member.Id, session.Raid.WorldSeconds(at)));
        double worst = 0;
        double fastest = 0;
        for (int tick = 0; tick < (int)((seconds + lag + 3) * 30); tick++)
        {
            Report(1);
            CharacterState character = session.Channels.SimulatedCharacter!.Value;
            worst = Math.Max(worst, Math.Abs(character.Position.Z - Height()));
            fastest = Math.Max(fastest, Math.Abs(character.Velocity.Z));
            Assert.Null(character.Landing);
        }

        Assert.Equal(1, lifts.Moves);
        Assert.True(up ? lifts.IsRaised(0) : lifts.IsLowered(0));
        Assert.Empty(session.Raid.PlayerDamage.Events);
        Assert.Equal(100, session.Member.Vitals.Health);
        Assert.Equal((reseeds, null), (session.Channels.PositionJumps, session.Channels.MovesOverLimit));
        CharacterState end = session.Channels.SimulatedCharacter!.Value;
        Assert.False(end.Body?.Airborne);
        Assert.Equal(low.Z + (up ? Rise : 0), end.Position.Z, PlayerMovement.PositionTolerance);
        Assert.True(worst < 10, $"{worst:F1} cm off the platform");
        Assert.True(fastest < 200, $"falls at {fastest:F0} cm/s");
        return;

        // Where the client's lift is when it writes the frame that arrives now.
        double Height()
        {
            double world = session.Raid.WorldSeconds(at) - lag;
            PlatformState platform = lifts.Get(0).Platform;
            double since = world - platform.ChangedAt;
            double way = Way(platform.Moves ? since : lifts.Moves == 0 ? 0 : seconds + since, seconds);
            return low.Z + (Rise * (up ? way : 1 - way));
        }

        void Report(int frames)
        {
            for (int sent = 0; sent < frames; sent++)
            {
                session.MovingGround[frame + 1] = new ReportedGround(session.Raid.WorldSeconds(at) - lag, 0, 0);
                session.Input(frame, frame + 1, position: low with { Z = Height() });
                session.Service(at);
                (frame, at) = (frame + 1, at + PawnBlackboard.TickSeconds);
            }
        }
    }

    /// <summary>The levels of a map have their lifts with both buttons, and a lift carries at the place it is at.</summary>
    [Fact]
    public void Lift_states_of_empty_list_returns_null()
    {
        Assert.Null(LiftStates.Of([], []));
    }

    [RealDataTheory]
    [InlineData(GameNames.Maps.StellaMontis, 9)]
    [InlineData(GameNames.Maps.Dam, 4)]
    public void The_lifts_of_the_game_read(string name, int count)
    {
        MapData map = RealMaps.Game(name).Map;
        Assert.SkipWhen(map.Lifts.IsEmpty, "the game data is older than the lifts");
        Assert.Equal(count, map.Lifts.Length);
        MapCollision collision = RealMaps.Collision(name);
        Assert.All(map.Lifts, lift =>
        {
            Assert.Contains(lift.Cell, map.StreamingCells.Prepend(map.MapPackage));
            Assert.True(lift.PlatformButton.Raised.Z - lift.PlatformButton.Lowered.Z > 200, lift.Actor);
            Assert.Equal(lift.BaseButton.Lowered, lift.BaseButton.Raised);
            Assert.InRange(lift.MoveSeconds, 2, 60);
            Assert.Equal((0.5, 0.5), (lift.PlatformButton.Interaction.EndsAt(0), lift.BaseButton.Interaction.EndsAt(0)));
            Assert.All((DoorPartKind[])[DoorPartKind.LoweredLift, DoorPartKind.RaisedLift], kind => Assert.Contains(collision.DoorParts,
                part => part.Kind == kind && part.Door == lift.Actor && collision.Cells[collision.Placements[part.Placement].CellIndex].PackageName == lift.Cell));
        });
    }

    /// <summary>Up there is nothing under a raider's feet but the platform, and that only while the lift is up.</summary>
    [RealDataTheory]
    [InlineData(GameNames.Maps.StellaMontis)]
    [InlineData(GameNames.Maps.Dam)]
    public void The_lifts_of_the_game_carry_at_the_top_only_while_they_are_up(string name)
    {
        MapData data = RealMaps.Game(name).Map;
        Assert.SkipWhen(data.Lifts.IsEmpty, "the game data is older than the lifts");
        MapCollision map = RealMaps.Collision(name);
        LiftStates lifts = LiftStates.Of(data.Lifts, [])!;
        CollisionWorld world = new(RealMaps.Trees(name)) { Doors = new DoorCollision(map, data.Doors, new DoorStates(data.Doors, []), lifts: lifts) };
        Assert.All(Enumerable.Range(0, lifts.Lifts.Length), lift =>
        {
            MovableLift placed = lifts.Lifts[lift];
            BodyPlacement platform = map.DoorParts
                .Where(part => part.Kind == DoorPartKind.RaisedLift && part.Door == placed.Actor && map.Cells[map.Placements[part.Placement].CellIndex].PackageName == placed.Cell)
                .Select(part => map.Placements[part.Placement])
                .MaxBy(place => (place.WorldMaximum.X - place.WorldMinimum.X) * (place.WorldMaximum.Y - place.WorldMinimum.Y));
            Vector3D middle = new((platform.WorldMinimum.X + platform.WorldMaximum.X) / 2, (platform.WorldMinimum.Y + platform.WorldMaximum.Y) / 2, platform.WorldMaximum.Z);
            if (lifts.IsLowered(lift))
            {
                Assert.False(Carries(), $"{placed.Actor} down");
                Send(lifts, new LiftButtonId(lift, false), 100);
                Assert.False(Carries(), $"{placed.Actor} going up");
                lifts.Advance(100 + placed.MoveSeconds);
            }

            Assert.True(Carries(), $"{placed.Actor} up");
            Send(lifts, new LiftButtonId(lift, true), 200);
            Assert.False(Carries(), $"{placed.Actor} going down");
            return;

            bool Carries() => world.SweepSphere(middle with { Z = middle.Z + 20 }, middle with { Z = platform.WorldMinimum.Z - 20 }, 5, PlacementFlags.BlocksPawn) is not null;
        });
    }

    // The share of its way a lift has behind it: it gets up to speed within a second and slows down within one.
    private static double Way(double behind, double seconds)
    {
        double full = seconds - 1;
        double time = Math.Clamp(behind, 0, seconds);
        return time < 1 ? time * time / 2 / full
            : time > full ? 1 - ((seconds - time) * (seconds - time) / 2 / full)
            : (time - 0.5) / full;
    }

    private static void Send(LiftStates lifts, LiftButtonId button, double at)
    {
        Assert.True(lifts.Hold(button, 42, at - 0.5));
        lifts.Advance(at);
    }

    private static bool Same(ChannelBunch bunch, ChannelBunch expected) => bunch.Channel == expected.Channel && !bunch.PackageExports && bunch.PayloadBits == expected.PayloadBits
        && bunch.Payload.AsSpan(0, expected.Payload.Length).SequenceEqual(expected.Payload);

    // On the floor beside the lift, at the button there.
    private static Vector3D Foot(ScriptedPlayer player) => player.Member.Spawn.Location with { X = player.Member.Spawn.Location.X - 600 };

    private static ScriptedRaiders Raid() => new(Player());

    // A raid on a map with nothing but a floor and a lift, whose platform is under the spawn while it is down.
    private static ScriptedPlayer Player(MovablePlatformState start = MovablePlatformState.Start, double seconds = Seconds)
    {
        MapData dam = TestGameData.Dam;
        Vector3D spawn = new ScriptedPlayer(gameData: Data(dam, [])).Member.Spawn.Location;
        BunkerInteraction press = new(StandardInteractionType.Press, 0, 0.5, null);
        Vector3D onPlatform = spawn with { X = spawn.X + 80, Z = spawn.Z + 100 };
        Vector3D atBase = spawn with { X = spawn.X - 680, Z = spawn.Z + 100 };
        MovableLift lift = new(Cell, Actor, null, start, seconds, new LiftButton(onPlatform, onPlatform with { Z = onPlatform.Z + Rise }, press, true), new LiftButton(atBase, atBase, press, true));

        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell(Cell, []);
        Place("floor", 5000, spawn.Z - 1 - (3 * HalfThickness));
        int platform = Place("platform", 150, spawn.Z - 1 - HalfThickness);
        builder.MakeDoorPart(Actor, DoorPartKind.LoweredLift);
        builder.AddPlacement(platform, cell, SyntheticMaps.At(spawn.X, spawn.Y, spawn.Z - 1 - HalfThickness + Rise), Solid);
        builder.MakeDoorPart(Actor, DoorPartKind.RaisedLift);
        return new ScriptedPlayer(gameData: Data(dam, [lift]), collision: builder.Build());

        int Place(string name, float half, double z)
        {
            int body = builder.AddBody(SyntheticMaps.Body(name, boxes: [SyntheticMaps.Box(new Vector3(half, half, HalfThickness))]) with { TraceFlag = CollisionTraceFlag.SimpleAsComplex });
            builder.AddPlacement(body, cell, SyntheticMaps.At(spawn.X, spawn.Y, z), Solid);
            return body;
        }
    }

    private static RaidGameData Data(MapData dam, MovableLift[] lifts) => new(TestGameData.Data, new SyntheticGameData().WithMap(content => content with
    {
        World = dam.World,
        GameMode = dam.GameMode,
        DataLayers = dam.DataLayers,
        StreamingCells = [.. content.StreamingCells, Cell],
        PlayerStarts = dam.PlayerStarts,
        PlayableAreas = dam.PlayableAreas,
        Rounds = dam.Rounds,
        LightingScenarios = dam.LightingScenarios,
        RoundLightingGroups = [.. dam.RoundLightingGroups.Select(group => new RoundLightingGroup(group.Key, group.Value))],
        ExtractionHatch = dam.ExtractionHatch,
        LootSocketMeshes = [],
        LootSockets = [],
        LooseItemSockets = [],
        PlacedLoot = [],
        Ladders = [],
        Lifts = [.. lifts],
    }).Build().Maps[0], ShippedContent.Value);
}
