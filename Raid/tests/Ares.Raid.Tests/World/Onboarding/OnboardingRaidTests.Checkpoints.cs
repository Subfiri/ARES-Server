using Ares.Common.Game;
using Ares.Common.Game.Inventory;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Raid.World;
using Ares.Raid.World.Onboarding;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World.Onboarding;

/// <summary>Going down in the first raid: the player comes back at the last checkpoint.</summary>
public sealed partial class OnboardingRaidTests
{
    private const double CheckpointDistance = 2000;

    // Four checkpoints along the way, each with its place a bit before it, like the map's.
    private static OnboardingCheckpoint[] Checkpoints =>
    [
        .. Enumerable.Range(1, 4).Select(number => new OnboardingCheckpoint($"Checkpoint_{number}",
            new TriggerBox(Along(number), new Rotator(0, 45, 0), new Vector3D(300, 124, 200)), true, Along(number - 0.25), new Rotator(0, -20 * number, 0))),
    ];

    private static readonly Lazy<RaidGameData> s_withCheckpoints = new(() => Game(RaidSettings.Default, change: raid => raid with { Checkpoints = [.. Checkpoints] }));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void A_player_who_goes_down_comes_back_at_the_last_checkpoint_with_full_health(int reached)
    {
        Walker walker = new(Join(s_withCheckpoints.Value));
        for (int number = 1; number <= reached; number++)
        {
            walker.Stand(Along(number));
        }

        walker.Stand(Along(reached + 0.5));
        ScriptedPlayer session = walker.Session;
        PlayerVitals vitals = session.Member.Vitals;
        Assert.True(vitals.Down());
        double down = walker.At;
        walker.StandUntil(down + 3.4);
        Assert.Equal((PlayerStateStatus.Dbno, 0), (vitals.Status, session.Channels.Teleports));

        session.Sent.Clear();
        walker.StandUntil(down + 4);
        Assert.Equal((PlayerStateStatus.Alive, vitals.MaxHealth, 1), (vitals.Status, vitals.Health, session.Channels.Teleports));
        (Vector3D middle, double yaw) = reached == 0 ? (s_start, StartYaw) : (Along(reached - 0.25), -20.0 * reached);
        Vector3D feet = middle with { Z = middle.Z - PlayerStartCapsule.Group.HalfHeight };
        Assert.Equal(feet, session.Channels.CharacterPosition);
        Assert.Equal(yaw, session.Channels.CharacterYaw!.Value * 180 / Math.PI, 6);
        (string name, Dictionary<string, object?> parameters) = Assert.Single(DepartureTests.Calls(session));
        Assert.Equal((FunctionNames.ClientSetRotation, false), (name, parameters[PropertyNames.ResetCamera]));
        Assert.Equal((yaw + 360) % 360, Assert.IsType<Rotator>(parameters[PropertyNames.NewRotation]).Yaw, 1);

        // Until their client stands there, a new connection would send them there again.
        Assert.True(session.Member.Checkpoints!.Returning);

        // They go on from there, and the raid with them.
        walker.Stand(feet);
        walker.StandUntil(walker.At + 1);
        Assert.False(session.Member.Checkpoints.Returning);
        walker.StandUntil(walker.At + 4);
        Assert.Equal((1, false), (session.Channels.Teleports, session.Channels.TeleportPending));
        Assert.False(session.Raid.Ended);
        Assert.Null(session.Member.End);
    }

    [Fact]
    public void A_checkpoint_counts_the_first_time_only()
    {
        Walker walker = new(Join(s_withCheckpoints.Value));
        foreach (int number in (int[])[1, 2, 1])
        {
            walker.Stand(Along(number));
        }

        Assert.Equal(Checkpoints[1].RespawnLocation, walker.Session.Member.Checkpoints!.Location);
    }

    [Fact]
    public void A_player_can_go_down_more_than_once()
    {
        Walker walker = new(Join(s_withCheckpoints.Value));
        for (int time = 1; time < 4; time++)
        {
            Assert.True(walker.Session.Member.Vitals.Down());
            walker.StandUntil(walker.At + 4);
            Assert.Equal((PlayerStateStatus.Alive, time), (walker.Session.Member.Vitals.Status, walker.Session.Channels.Teleports));
            walker.Stand(walker.Session.Channels.CharacterPosition!.Value);
            walker.Stand(Along(0.5));
        }
    }

    [Fact]
    public void A_player_who_went_down_where_they_come_back_moves_again_at_once()
    {
        Walker walker = new(Join(s_withCheckpoints.Value));
        PlayerVitals vitals = walker.Session.Member.Vitals;
        walker.Stand(s_start with { Z = s_start.Z - PlayerStartCapsule.Group.HalfHeight });
        Assert.True(vitals.Down());

        walker.StandUntil(walker.At + 5);

        Assert.Equal((PlayerStateStatus.Alive, 1, false), (vitals.Status, walker.Session.Channels.Teleports, walker.Session.Channels.TeleportPending));
    }

    [Theory]
    [InlineData(PlayerDeathCause.GaveUp)]
    [InlineData(PlayerDeathCause.Surrendered)]
    public void Giving_up_still_ends_the_raid(PlayerDeathCause cause)
    {
        Walker walker = new(Join(s_withCheckpoints.Value));
        ScriptedPlayer session = walker.Session;
        walker.Stand(Along(1));
        Assert.True(session.Member.Vitals.Down());
        walker.StandUntil(walker.At + 1);
        session.Sent.Clear();

        Assert.True(session.Member.Vitals.Kill(cause));
        walker.StandUntil(walker.At + 5);

        AssertSentBack(session, 0, OnboardingExit.Lost);
        Assert.Equal((0, RaidOutcomes.Lost), (session.Channels.Teleports, session.Member.End?.Outcome));
    }

    [Fact]
    public void Other_raids_have_no_checkpoints() => Assert.Null(new ScriptedPlayer().Member.Checkpoints);

    [RealDataFact]
    public void The_way_of_the_real_map_leads_through_its_checkpoints()
    {
        Assert.SkipUnless(File.Exists(Path.Combine(RealGameData.Directory!, MapTables.LevelCopies(GameNames.Maps.Onboarding))), "The game data was extracted without the onboarding raid.");
        MapData map = GameDataSet.Load(RealGameData.Directory!, MapSelection.Only(GameNames.Maps.Onboarding)).Map(GameNames.Maps.Onboarding);
        OnboardingCheckpoint[] way = [.. map.Onboarding!.Checkpoints.OrderByDescending(checkpoint => checkpoint.Box.Center.Y)];
        RaidPlayer player = new ScriptedPlayer(gameData: s_game.Value).Member;
        PlayerCheckpoints checkpoints = new(map.Onboarding, player.Spawn, player.Vitals);

        // Who comes back stands in no box further on, so nobody skips a part of the way.
        foreach (OnboardingCheckpoint checkpoint in way)
        {
            checkpoints.Advance(checkpoint.Box.Center, 0);
            Assert.Equal(checkpoint.RespawnLocation, checkpoints.Location);
            checkpoints.Advance(checkpoint.RespawnLocation with { Z = checkpoint.RespawnLocation.Z - PlayerStartCapsule.Group.HalfHeight }, 0);
            Assert.Equal(checkpoint.RespawnLocation, checkpoints.Location);
        }
    }

    private static Vector3D Along(double number) => s_start with { Y = s_start.Y - (CheckpointDistance * number) };

    /// <summary>A player whose client tells where they stand, a few frames at a time, while the raid runs.</summary>
    private sealed class Walker(ScriptedPlayer session)
    {
        private const double Step = 0.1;

        private uint _frame = 30;
        private Vector3D _feet = s_start;

        public ScriptedPlayer Session { get; } = session;

        public double At { get; private set; } = session.Now;

        public void Stand(Vector3D feet)
        {
            _feet = feet;
            StandUntil(At + (3 * Step));
        }

        public void StandUntil(double time)
        {
            while (At < time - (Step / 2))
            {
                Session.Input(_frame, _frame += 3, position: _feet);
                Session.Raid.Tick(At += Step);
                Session.Service(At);
            }
        }
    }
}
