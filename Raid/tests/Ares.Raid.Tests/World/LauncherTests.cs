using Ares.Common.Game.Enemies;
using Ares.Common.Game.Inventory;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using static Ares.Raid.Tests.World.FirearmRig;

namespace Ares.Raid.Tests.World;

/// <summary>The launchers, whose rounds the raid flies itself: they explode on ARCs and hit anything else as duds.</summary>
public sealed class LauncherTests
{
    internal const string Hullcracker = "DA_Item_Launcher_AntiArc_Medium_01";
    private const string Rascal = "DA_Item_Launcher_AntiArc_SingleShot_01";
    private const uint Press = Drawn + 1;
    private const int ControllerChannel = 2;

    /// <summary>Launcher ammunition carried: a stack holds 24.</summary>
    private const int Rounds = 24;

    private static readonly NetFieldTable s_proxy = new(GameReplication.Catalog, BulletProxyCall.ComponentClass);

    [Theory]
    [InlineData(Hullcracker, 5)]
    [InlineData(Rascal, 1)]
    public void A_press_launches_one_round_the_way_the_client_aims(string name, int clip)
    {
        (RaidInventory inventory, RaidWeapons weapons, ContainerItem gun) = Armed(name, Rounds);
        Assert.Equal(clip, Loaded(inventory, gun).AmmoInClip);
        List<(FiredShot Shot, WeaponAim Aim)> launched = [];
        weapons.Launched = (shot, aim) => launched.Add((shot, aim));
        WeaponAim aim = new(new Vector3D(1, 2, 3), new Vector3D(1000, 2, 3), new Vector3D(1, 0, 0));

        weapons.Apply(new WeaponInput(Press, Fire, 0, 0), aim: aim);
        weapons.Apply(new WeaponInput(Press + 1, Fire, 0, 0), aim: aim);

        Assert.Equal((name, aim), (Assert.Single(launched).Shot.Firearm, launched[0].Aim));
        Assert.Equal(clip - 1, Loaded(inventory, gun).AmmoInClip);
    }

    [Fact]
    public void A_launcher_reloads_from_its_own_ammunition()
    {
        (RaidInventory inventory, RaidWeapons weapons, ContainerItem gun) = Armed(Hullcracker, Rounds);
        FirearmStats stats = Stats(inventory, gun);
        Assert.True(inventory.SetChamber(gun.Id, 0));
        int reserve = inventory.Reserve(gun);
        LoopingReload looping = stats.Firearm.LoopingReload!;

        Run(weapons, Press, Press, Reload);
        Run(weapons, Press + 1, Press + (uint)Ceiling(Units(looping.EntrySeconds + (looping.LoopSeconds * stats.ClipSize) + looping.ExitSeconds)) + 10, 0);

        Assert.Equal((stats.ClipSize, reserve - stats.ClipSize), (Loaded(inventory, gun).AmmoInClip, inventory.Reserve(gun)));
        Assert.Equal(1, weapons.ReloadsCompleted);
    }

    [Theory]
    [InlineData(Rascal, 0.5, 200)]
    [InlineData(Hullcracker, 0.5, 200)]
    public void A_round_falls_as_it_flies(string name, double seconds, double tolerance)
    {
        ScriptedPlayer session = Raid();
        FiredShot shot = Shot(name);
        LaunchedProjectile launched = shot.Stats.Firearm.Projectile!.Launched!;
        Vector3D from = High(session);
        double at = session.Raid.Clock();
        BulletPath path = new(from, new System.Numerics.Vector3((float)shot.Stats.LaunchSpeed, 0, 0), launched.MaxRange, launched.GravityScale, null);
        while (path.Fly(seconds, out _))
        {
            Assert.False(path.Ended);
        }

        Assert.Equal(shot.Stats.LaunchSpeed * seconds, path.Location.X - from.X, tolerance);
        Assert.Equal(-980 * launched.GravityScale * seconds * seconds / 2, path.Location.Z - from.Z, 1.0);

        session.Raid.Rounds.Launch(Shooter(session), shot, new WeaponAim(from, from, new Vector3D(1, 0, 0)), at);
        session.Raid.Rounds.Advance(at + 0.01);
        Assert.Equal(1, session.Raid.Rounds.Flying);
    }

    [Fact]
    public void A_round_explodes_on_an_arc_for_the_shooter()
    {
        ScriptedPlayer session = Raid();
        FiredShot shot = Shot(Hullcracker);
        Vector3D muzzle = High(session);
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Rocketeer, muzzle with { X = muzzle.X + 3000 }, default)!;
        ArcHealth health = session.Raid.Arcs.Health(arc)!;
        double full = health.Health[health.Model.FramePartId];

        Land(session, shot, muzzle);

        ProjectileEffect effect = Assert.Single(shot.Stats.Firearm.Projectile!.Effects);
        ArcDamageRules rules = TestGameData.Raid.ArcDamage;
        double resistance = rules.Resistance(health.Model.Parts[health.Model.FramePartId].ResistanceGroup, ArcDamageType.Explosive);
        double taken = effect.ExplosiveDamage * (1 - resistance) * rules.LargeArcBlastShare;
        Assert.Equal(taken, full - health.Health[health.Model.FramePartId], 1e-3);
        Assert.Equal(10, Math.Ceiling(full / taken));
        Assert.Equal(checked((uint)session.Player.Pawn), health.LastInstigator);
        Assert.Contains("arc #0", Assert.Single(session.Raid.Rounds.Events), StringComparison.Ordinal);
        Assert.Equal(session.Player.AiTarget, session.Raid.Arcs.Target(arc));
    }

    [Fact]
    public void One_round_breaks_every_part_of_a_wasp_in_its_blast()
    {
        ScriptedPlayer session = Raid();
        Vector3D muzzle = High(session);
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Wasp, muzzle with { X = muzzle.X + 2000 }, default)!;

        Land(session, Shot(Hullcracker), muzzle);

        Assert.True(session.Raid.Arcs.IsWreck(arc));
    }

    [Theory]
    [InlineData(Hullcracker, "_IncendiaryRounds")]
    [InlineData(Hullcracker, "_IncendiaryRounds_MagReload")]
    [InlineData(Rascal, "_IncendiaryRounds")]
    [InlineData(Rascal, "_HighVelocity_IncendiaryRounds")]
    [InlineData(Rascal, "_SprintShooting_IncendiaryRounds")]
    [InlineData(Rascal, "_HighVelocity_SprintShooting_IncendiaryRounds")]
    public void An_incendiary_round_leaves_a_fire_where_it_explodes(string launcher, string upgrades)
    {
        Assert.SkipWhen(TestGameData.Data.Items.GroundFiresByClass.Count == 0, "The game data was extracted before it held the fires on the ground.");
        ScriptedPlayer session = RaiderFireTests.OnFloor(null, out double at);
        Vector3D muzzle = High(session);
        ScriptedPlayer victim = new(session, 43);
        victim.Possess();
        victim.Settle(30, at, new Vector3D(muzzle.X + 500, muzzle.Y + 5000, muzzle.Z - 100));
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Rocketeer, muzzle with { X = muzzle.X + 3000 }, default)!;

        Land(session, Shot(launcher), muzzle);
        Assert.Empty(session.Raid.Arcs.Fires);

        FiredShot shot = Shot(launcher + upgrades);
        Land(session, shot, muzzle);
        WorldFirePatch fire = Assert.IsType<WorldFirePatch>(Assert.Single(session.Raid.Arcs.Fires));
        Assert.Equal(shot.Stats.Firearm.Projectile!.ImpactItem, fire.Definition.FireClass);
        Assert.Equal((session.Member.Id, launcher + upgrades), (fire.Raider!.By.Id, fire.Raider.Item));
        Assert.InRange(Math.Abs(fire.Location.X - session.Raid.Arcs.Pose(arc).Location.X), 0, 1500);

        // None where a dud hits a raider.
        Land(session, shot, muzzle with { Y = muzzle.Y + 5000 });
        Assert.Contains(session.Raid.Rounds.Events, line => line.Contains("player 0x", StringComparison.Ordinal));
        Assert.Single(session.Raid.Arcs.Fires);
    }

    [Fact]
    public void A_round_is_a_dud_on_a_player_and_passes_the_shooter()
    {
        ScriptedPlayer shooter = Raid();
        Vector3D muzzle = High(shooter);
        ScriptedPlayer victim = new(shooter, 43);
        victim.Possess();
        victim.Settle(30, 100, muzzle with { X = muzzle.X + 500, Z = muzzle.Z - 100 });
        shooter.Settle(30, 100, muzzle with { X = muzzle.X + 100, Z = muzzle.Z - 100 });
        FiredShot shot = Shot(Hullcracker);

        Land(shooter, shot, muzzle);

        Assert.Contains("player 0x", Assert.Single(shooter.Raid.Rounds.Events), StringComparison.Ordinal);
        Assert.Equal(0, shooter.Member.Hits.End);
        Assert.Equal(shot.Stats.Firearm.Projectile!.Launched!.DudDamage, Assert.Single(victim.Member.Hits.Since(0)).Outcome.RawDamage);
    }

    [Fact]
    public void Each_round_says_once_where_it_ended_even_when_nothing_was_there()
    {
        ScriptedPlayer session = Raid();
        FiredShot shot = Shot(Hullcracker);
        Vector3D muzzle = High(session);
        LaunchedRounds rounds = new(session.Raid.Arcs, null, PlayerStartCapsule.Group, TestGameData.Raid.PlayerHitZones, () => [], static _ => { });

        rounds.Launch(Shooter(session), shot, new WeaponAim(muzzle, muzzle, new Vector3D(1, 0, 0)), 0);
        rounds.Advance(1);
        Assert.Empty(rounds.Events);
        rounds.Advance(1000);
        rounds.Advance(1001);

        Assert.Contains("met nothing within its range", Assert.Single(rounds.Events.Take()), StringComparison.Ordinal);
        Assert.Empty(rounds.Events);
        Assert.DoesNotContain(rounds.Feed.Since(0), message => message is ArcImpactMessage);
    }

    [Fact]
    public void A_round_shows_the_others_its_flight_and_everyone_where_it_hit()
    {
        ScriptedPlayer shooter = Raid();
        Vector3D muzzle = High(shooter);
        ScriptedPlayer other = new(shooter, 43);
        other.Possess();
        shooter.Settle(30, 100, muzzle with { Y = muzzle.Y + 1000 });
        (_, double at) = other.Settle(30, 100, muzzle with { Y = muzzle.Y - 1000 });
        shooter.Service(at);
        shooter.Raid.Arcs.Spawn(Arcs.Rocketeer, muzzle with { X = muzzle.X + 2000 }, default);
        FiredShot shot = Shot(Rascal);

        shooter.Raid.Rounds.Launch(Shooter(shooter), shot, new WeaponAim(muzzle, muzzle, new Vector3D(1, 0, 0)), at);
        for (int step = 0; step < 20; step++)
        {
            at += 0.03;
            shooter.Raid.Rounds.Advance(at);
            shooter.Service(at);
            other.Service(at);
        }

        FirearmProjectile projectile = shot.Stats.Firearm.Projectile!;
        ulong named = shooter.Raid.FirearmProjectiles.Class(projectile.ProjectileClass);
        BulletSpawnEffect flight = BulletSpawnEffect.Read(Assert.Single(Calls(other, BulletSpawnEffect.Function)));
        Assert.Equal((named, (float)projectile.Launched!.GravityScale), (flight.ProjectileClass.Guid, flight.GravityMod));
        Assert.Empty(Calls(shooter, BulletSpawnEffect.Function));
        Assert.Equal(named, BulletHitEffect.Read(Assert.Single(Calls(other, BulletHitEffect.Function))).Data.ProjectileClass.Guid);
        Assert.Equal(named, BulletHitEffect.Read(Assert.Single(Calls(shooter, BulletHitEffect.Function))).Data.ProjectileClass.Guid);
    }

    private static ScriptedPlayer Raid()
    {
        ScriptedPlayer session = new();
        session.Possess();
        return session;
    }

    // Well above the map, so that nothing of it is in the way.
    private static Vector3D High(ScriptedPlayer session)
    {
        Vector3D feet = session.Member.Spawn.Location;
        return new Vector3D(Math.Round(feet.X), Math.Round(feet.Y), 30000);
    }

    private static RoundShooter Shooter(ScriptedPlayer session) =>
        new(session.Member.Id, checked((uint)session.Player.Pawn), session.Player.AiTarget, session.Member.Spawn.Location, Vanished: false);

    // A shot fired from the launcher in hand.
    internal static FiredShot Shot(string name)
    {
        (_, RaidWeapons weapons, _) = Armed(name, Rounds);
        FiredShot? shot = null;
        weapons.Fired = fired => shot = fired;
        Run(weapons, Press, Press, Fire);
        return shot!;
    }

    // Launches a round along +X and flies it for a second.
    private static void Land(ScriptedPlayer session, FiredShot shot, Vector3D from)
    {
        double at = session.Raid.Clock();
        session.Raid.Rounds.Launch(Shooter(session), shot, new WeaponAim(from, from, new Vector3D(1, 0, 0)), at);
        for (int step = 1; step <= 30; step++)
        {
            session.Raid.Rounds.Advance(at + (step / 30.0));
        }

        Assert.Equal(0, session.Raid.Rounds.Flying);
    }

    // The calls of a function on the player's bullet proxy, sent unreliably on its controller's channel.
    private static List<ActorFieldPayload> Calls(ScriptedPlayer session, string function) =>
    [
        .. session.Sent.Where(bunch => bunch is { Channel: ControllerChannel, Sequence: null } && !new BitReader(bunch.Payload, bunch.PayloadBits).ReadBit())
            .Select(bunch => StableSubobjectContent.Read(new BitReader(bunch.Payload, bunch.PayloadBits)))
            .Where(content => content.Guid == session.Player.BulletProxy)
            .Select(content => ActorFieldPayload.Read(new BitReader(content.Content.Payload, content.Content.PayloadBits), s_proxy.Count))
            .Where(payload => payload.Index == s_proxy.Field(function).Index),
    ];
}
