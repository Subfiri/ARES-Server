using System.Numerics;
using Ares.Common.Game;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Onboarding;
using Ares.Raid.World.Sight;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World.Onboarding;

/// <summary>The raider on the roof, between whom and the player shots fly.</summary>
public sealed partial class OnboardingRaidTests
{
    private const string OnRoof = "Raider_1";

    private static Vector3D Roof => Along(1.5) with { Z = s_start.Z + 800 };

    private static readonly Lazy<RaidGameData> s_withRaider = new(() => Game(RaidSettings.Default, change: raid => raid with
    {
        Raider = raid.Raider with { Location = Roof, Triggers = [new TriggerBox(Along(1), default, new Vector3D(300, 124, 200))], Accuracy = 1 },
    }));

    [Fact]
    public void The_raider_on_the_roof_shoots_a_player_who_walked_by_a_few_seconds_later()
    {
        Walker walker = new(Join(s_withRaider.Value));
        ScriptedPlayer session = walker.Session;
        RoofRaider raider = session.Raid.RoofRaider!;
        walker.StandUntil(walker.At + 10);
        Assert.Null(raider.WokenAt);

        walker.Stand(Along(1));
        double woken = Assert.NotNull(raider.WokenAt);

        // Walking on does not help.
        walker.Stand(Along(1.2));
        walker.StandUntil(woken + 3.1);
        Assert.Equal((0, session.Member.Vitals.MaxHealth), (raider.Shots, session.Member.Vitals.Health));
        walker.StandUntil(woken + 3.4);
        Assert.Equal((1, session.Member.Vitals.MaxHealth - 15), (raider.Shots, session.Member.Vitals.Health));
        walker.StandUntil(woken + 11);
        Assert.Equal(session.Member.Vitals.MaxHealth - 45, session.Member.Vitals.Health);
        Assert.InRange(raider.Shots, 8, 9);
        Assert.Contains("raider on the roof", session.Raid.PlayerDamage.Events[0], StringComparison.Ordinal);

        // The client has the raider by their path in its copy of the level, and every shot they fired.
        ulong actor = session.Raid.RoofRaiderCatalog!.Actor;
        int channel = session.Raid.Channels.RoofRaider.Channel(0);
        IReadOnlyDictionary<ulong, ObjectExport> named = session.Sent.Where(bunch => bunch.PackageExports).Select(Records).First(records => records.ContainsKey(actor));
        Assert.Equal($"{LevelCopyNames.Package(s_dynamic)}/{s_dynamic.WorldName}/PersistentLevel/{OnRoof}", PathOf(named, actor));
        _ = Assert.Single(session.Sent, bunch => bunch.Channel == channel && bunch.Opened);
        ChannelBunch shown = session.Raid.RoofRaiderCatalog.UpdateBunch(0, channel, default, new RoofRaiderView(raider.Shots));
        _ = Assert.Single(session.Sent, bunch => bunch.Channel == channel && bunch.Payload.SequenceEqual(shown.Payload));

        int shots = raider.Shots;
        walker.StandUntil(woken + 30);
        Assert.Equal((true, shots), (raider.Dead, raider.Shots));
    }

    [Fact]
    public void A_player_shoots_the_raider_on_the_roof_and_the_client_is_told_of_every_hit()
    {
        Walker walker = new(Join(s_withRaider.Value));
        ScriptedPlayer session = walker.Session;
        RoofRaider raider = session.Raid.RoofRaider!;
        walker.Stand(Along(1.3));
        Assert.Null(raider.WokenAt);

        HitRaider(session, walker.At, 1100);
        Assert.Empty(raider.Taken);
        HitRaider(session, walker.At, 50);
        RoofRaiderHit first = Assert.Single(raider.Taken);
        Assert.Equal((100, session.Player.Pawn, session.Member.Id), (first.Before, first.Shooter, raider.Target));
        Assert.InRange(first.Damage, 1, 50);
        while (!raider.Dead)
        {
            HitRaider(session, walker.At, 50);
        }

        int hits = raider.Taken.Count;
        HitRaider(session, walker.At, 50);
        walker.Stand(Along(1.3));
        walker.StandUntil(walker.At + 10);

        Assert.Equal((hits, 0), (raider.Taken.Count, raider.Shots));
        int channel = session.Raid.Channels.RoofRaider.Channel(0);
        ChannelBunch[] told = [.. session.Sent.Where(bunch => bunch.Channel == channel && !bunch.Opened)];
        Assert.Equal(raider.Taken.Select(hit => Convert.ToHexString(session.Raid.RoofRaiderCatalog!.HitBunch(channel, hit).Payload)), told.Select(bunch => Convert.ToHexString(bunch.Payload)));
    }

    [Fact]
    public void A_raider_on_the_roof_who_does_not_see_the_player_holds_their_fire()
    {
        MapCollisionBuilder shapes = SyntheticMaps.Builder();
        int ceiling = shapes.AddBody(SyntheticMaps.Body("/Game/Test/SM_Wall.SM_Wall", boxes: [SyntheticMaps.Box(new Vector3(3000, 3000, 20))]));
        shapes.AddPlacement(ceiling, shapes.AddCell("/Game/Cell", []), SyntheticMaps.At((float)s_start.X, (float)Along(1.3).Y, (float)s_start.Z + 400),
            CollisionChannelMask.Of(GameCollisionChannels.AiVisibility));
        Walker walker = new(Join(s_withRaider.Value, collision: shapes.Build()));
        walker.Stand(Along(1));
        walker.StandUntil(walker.At + 8);

        RoofRaider raider = walker.Session.Raid.RoofRaider!;
        Assert.NotNull(raider.WokenAt);
        Assert.Equal(0, raider.Shots);
    }

    [Fact]
    public void Other_raids_have_no_raider_on_a_roof()
    {
        RaidWorld raid = new ScriptedPlayer().Raid;

        Assert.Null(raid.RoofRaider);
        Assert.Null(raid.RoofRaiderCatalog);
        Assert.Equal(0, raid.Channels.RoofRaider.Count);
    }

    /// <summary>Nothing of the roof is in the way: who walks up to the gas station gets shot at.</summary>
    [RealDataFact]
    public void The_raider_on_the_roof_of_the_real_map_sees_the_player_come()
    {
        Assert.SkipUnless(File.Exists(Path.Combine(RealGameData.Directory!, MapTables.LevelCopies(GameNames.Maps.Onboarding))), "The game data was extracted without the onboarding raid.");
        MapData map = GameDataSet.Load(RealGameData.Directory!, MapSelection.Only(GameNames.Maps.Onboarding)).Map(GameNames.Maps.Onboarding);
        MapCollision collision = MapCollisionLoader.Load(RealGameData.Directory!, GameNames.Maps.Onboarding, out string? problem)!;
        Assert.Null(problem);
        RoofRaider raider = new(map.Onboarding!.Raider, 1, 1);
        SightLines sight = new(new CollisionWorld(collision), null);

        Assert.All(raider.Design.Triggers, box => Assert.True(sight.Clearness(raider.Muzzle, box.Center, 0) > 0));
    }

    // The player's client says that a bullet hit the raider this far from where they aim.
    private static void HitRaider(ScriptedPlayer session, double now, double away)
    {
        RoofRaider raider = session.Raid.RoofRaider!;
        ulong actor = session.Raid.RoofRaiderCatalog!.Actor;
        Vector3D at = raider.Muzzle with { X = raider.Muzzle.X + away };
        HitResult hit = new()
        {
            BlockingHit = true,
            Location = at,
            ImpactPoint = at,
            ImpactNormal = new Vector3D(0, 1, 0),
            TraceStart = Along(1.3),
            TraceEnd = at,
            HitObject = ActorInstanceHandle.Of(actor),
        };
        session.Raid.BulletHits.Sink!.Hit(new BulletHit(session.Member.Id, "", 1, BulletHitTarget.World, actor, null, hit, 0, null, now) { Shot = FirearmRig.InHand(session.Member.Inventory) });
    }
}
