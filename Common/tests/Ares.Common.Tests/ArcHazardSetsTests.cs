using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.Common.Tests;

public sealed class ArcHazardSetsTests
{
    private static readonly ArcDamageModel s_model = ArcDamageCalculatorTests.Wasp;

    [RealDataFact]
    public void The_turbine_lays_thirty_mines_that_feel_who_moves_near_them()
    {
        ArcMineLayer? layer = Turbine.Mines;
        Assert.NotNull(layer);
        Assert.Equal((Arcs.Turbine.Landing!.Mines.CapabilityId, 30, 0.5, 0.05, 1080.0), (layer.Capability.CapabilityId, layer.Count, layer.DelaySeconds, layer.ShotSeconds, layer.TurnDegrees));
        Assert.Equal((-60.0, 0.0, 2.5, 2000.0, 2500.0), (layer.MinPitch, layer.MaxPitch, layer.SpreadDegrees, layer.MinSpeed, layer.MaxSpeed));
        ArcMine mine = layer.Mine;
        Assert.Equal((10.0, 1100.0, 300.0, 500.0, 0.1, 2.0, 3.0), (mine.Health, mine.Radius, mine.MinSpeed, mine.MaxSpeed, mine.MinRate, mine.MaxRate, mine.Exponent));
        Assert.Equal((0.7, 2.0, 0.1, 0.001, 0.6, 1.0, 20.0, 40.0),
            (mine.FarFactor, mine.NearFactor, mine.DecayRate, mine.LowThreshold, mine.HighThreshold, mine.FuseSeconds, mine.MinTimeoutSeconds, mine.MaxTimeoutSeconds));
        Assert.Equal((1200.0, true, 30.0), (mine.Area.Radius, mine.Area.Occluded, mine.Damage.Amount));
    }

    [RealDataFact]
    public void The_turbine_throws_a_pod_of_four_seekers_whose_trails_ignite()
    {
        ArcTrailStrike? strike = Turbine.Strike;
        Assert.NotNull(strike);
        Assert.Equal((2.0, 3.0), (strike.Capability.WindUpSeconds, strike.Capability.WindDownSeconds));
        Assert.Equal((10.0, 2500.0, 2.0, 4, 4000.0), (strike.TiltDegrees, strike.PodSpeed, strike.BurstSeconds, strike.Seekers, strike.SeekerSpeed));
        Assert.Equal((1500.0, 15000.0, 10.0, 2000.0, 3000.0), (strike.MinDistance, strike.MaxDistance, strike.StartDegrees, strike.MinAside, strike.MaxAside));
        ArcTrailSeeker seeker = strike.Seeker;
        Assert.Equal((0.75, 1.5, 2.5), (seeker.TrackingSpeed, seeker.LeadSeconds, seeker.AvoidanceStrength));
        Assert.Equal((300.0, 0.3, 50.0, 40, 2.5, 15000.0, false), (seeker.PointDistance, seeker.PointSeconds, seeker.MinPointDistance, seeker.MaxPoints, seeker.IgnitionSeconds, seeker.IgnitionSpeed, seeker.Backwards));
        Assert.Equal((220.0, 50.0, 50.0, 1.5, 500.0, 1.5), (seeker.Radius, seeker.CharacterDamage, seeker.ArcDamage, seeker.EndFactor, seeker.EndArea!.Radius, seeker.StunSeconds));
    }

    [RealDataFact]
    public void The_turbine_shakes_the_ground_takes_off_calls_others_and_has_a_hot_hull()
    {
        ArcHazardSet set = Turbine;
        Assert.Equal((10.0, 10.0, 2000.0), (set.Thump!.Capability.WindUpSeconds, set.Thump.Capability.WindDownSeconds, set.Thump.Push.Radius));
        Assert.Equal([(false, 10.0), (true, 3.0)], set.Takeoffs.Select(takeoff => (takeoff.Emergency, takeoff.Capability.WindUpSeconds)));
        Assert.Equal(25000, set.Alert!.Range);
        Assert.Equal((3.0, 20.0, 12.0, 0.5, 800.0, 200.0), (set.Hull!.BuildUpSeconds, set.Hull.ActiveSeconds, set.Hull.CooldownSeconds, set.Hull.TickSeconds, set.Hull.Reach, set.Hull.MiddleHeight));
        Assert.Equal(3, set.ActorClasses().Distinct().Count());
        Assert.Equal(6, set.Capabilities().Select(capability => capability.CapabilityId).Distinct().Count());
        Assert.Null(set.Breach);
        Assert.Empty(RealGameData.Data.ArcHazards.ByClass.Keys.Except([Arcs.Turbine.Class.Class, Arcs.Reclaimer.Class.Class]));
    }

    [RealDataFact]
    public void The_reclaimer_lands_docks_takes_off_calls_others_and_is_breached()
    {
        ArcHazardSet? set = RealGameData.Data.ArcHazards.ByClass.GetValueOrDefault(Arcs.Reclaimer.Class.Class);
        Assert.SkipWhen(set is null, "The game data was extracted before it had the Reclaimer");
        Assert.Equal((null, null, null, null), (set.Mines, set.Strike, set.Thump, set.Hull));
        Assert.Equal([(true, 2.0), (false, 2.0)], set.Takeoffs.OrderByDescending(takeoff => takeoff.Emergency).Select(takeoff => (takeoff.Emergency, takeoff.Capability.WindUpSeconds)));
        Assert.Equal((10000.0, 2.0, 3.0), (set.Alert!.Range, set.Alert.Capability.WindUpSeconds, set.Alert.Capability.WindDownSeconds));
        Assert.Equal((0.0, 0.5), (set.Land!.WindUpSeconds, set.Dock!.WindUpSeconds));
        Assert.Equal((3.0, 0.5, 20.0, 100.0), (set.Breach!.Interaction.HoldSeconds, set.Breach.Interaction.AlignmentSeconds, set.Breach.Seconds, set.Breach.Place.Z));
        Assert.Equal(5, set.Capabilities().Select(capability => capability.CapabilityId).Distinct().Count());
    }

    [RealDataTheory]
    [InlineData("class")]
    [InlineData("id")]
    [InlineData("part")]
    [InlineData("time")]
    [InlineData("mines")]
    [InlineData("pitch")]
    [InlineData("mine health")]
    [InlineData("mine speed")]
    [InlineData("seekers")]
    [InlineData("muzzle")]
    [InlineData("distance")]
    [InlineData("points")]
    [InlineData("trail")]
    [InlineData("shock")]
    [InlineData("call")]
    [InlineData("hull")]
    [InlineData("breach")]
    public void Hazards_that_cannot_belong_to_their_arc_are_refused(string fault)
    {
        ArcHazardSet set = OnPart(Turbine with { ArcClass = s_model.ArcClass }, 0);
        Assert.Same(set, Assert.Single(Build(set).All));
        (ArcMineLayer mines, ArcTrailStrike strike) = (set.Mines!, set.Strike!);
        ArcHazardSet faulty = fault switch
        {
            "class" => set with { ArcClass = "/Game/Other.Other_C" },
            "id" => set with { Alert = set.Alert! with { Capability = mines.Capability } },
            "part" => OnPart(set, s_model.Parts.Count),
            "time" => set with { Mines = mines with { Capability = mines.Capability with { WindUpSeconds = double.NaN } } },
            "mines" => set with { Mines = mines with { Count = 0 } },
            "pitch" => set with { Mines = mines with { MinPitch = 10 } },
            "mine health" => set with { Mines = mines with { Mine = mines.Mine with { Health = 0 } } },
            "mine speed" => set with { Mines = mines with { Mine = mines.Mine with { MinSpeed = 600 } } },
            "seekers" => set with { Strike = strike with { Seekers = 0 } },
            "muzzle" => set with { Strike = strike with { Muzzles = [] } },
            "distance" => set with { Strike = strike with { MinDistance = 20000 } },
            "points" => set with { Strike = strike with { Seeker = strike.Seeker with { MaxPoints = 1 } } },
            "trail" => set with { Strike = strike with { Seeker = strike.Seeker with { Radius = 0 } } },
            "shock" => set with { Thump = set.Thump! with { Push = BlastPush.Even(0, ForceMagnitude.Medium, ForceMagnitude.Small) } },
            "call" => set with { Alert = set.Alert! with { Range = -1 } },
            "breach" => set with { Breach = new ArcBreach(new BunkerInteraction(StandardInteractionType.Hold, 0, 0.5, "/Game/Breach"), default, 20) },
            _ => set with { Hull = set.Hull! with { TickSeconds = 0 } },
        };
        Assert.Throws<GameDataException>(() => Build(faulty));
    }

    private static ArcHazardSet Turbine
    {
        get
        {
            ArcHazardSet? set = RealGameData.Data.ArcHazards.ByClass.GetValueOrDefault(Arcs.Turbine.Class.Class);
            Assert.SkipWhen(set is null, "The game data was extracted before it had the Turbine");
            return set;
        }
    }

    // Everything of it on one part.
    private static ArcHazardSet OnPart(ArcHazardSet set, int part)
    {
        return set with
        {
            Mines = set.Mines! with { Capability = On(set.Mines.Capability) },
            Strike = set.Strike! with { Capability = On(set.Strike.Capability), Muzzles = [.. set.Strike.Muzzles.Select(muzzle => muzzle with { PartId = part })] },
            Thump = set.Thump! with { Capability = On(set.Thump.Capability) },
            Takeoffs = [.. set.Takeoffs.Select(takeoff => takeoff with { Capability = On(takeoff.Capability) })],
            Alert = set.Alert! with { Capability = On(set.Alert.Capability) },
            Hull = set.Hull! with { PartIds = [part] },
        };

        ArcTimedCapability On(ArcTimedCapability capability) => capability with { PartIds = [part] };
    }

    private static ArcHazardSets Build(ArcHazardSet set) =>
        new([set], new SyntheticGameData().With(content => content with { ArcDamageModels = [s_model] }).Build().ArcDamage);
}
