using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Incendiary launcher rounds (<c>BP_WItem_IncendiarySpread_Ascended</c>) leave burning fire patches on ARC impacts.</summary>
public sealed class IncendiaryLauncherSpreadTests
{
    private const string Hullcracker = "DA_Item_Launcher_AntiArc_Medium_01";
    private const string HullcrackerIncendiary = "DA_Item_Launcher_AntiArc_Medium_01_IncendiaryRounds";
    private const string HullcrackerIncendiaryMagReload = "DA_Item_Launcher_AntiArc_Medium_01_IncendiaryRounds_MagReload";
    private const string RascalIncendiary = "DA_Item_Launcher_AntiArc_SingleShot_01_IncendiaryRounds";
    private const string RascalHighVelocityIncendiary = "DA_Item_Launcher_AntiArc_SingleShot_01_HighVelocity_IncendiaryRounds";
    private const string RascalHighVelocitySprintIncendiary = "DA_Item_Launcher_AntiArc_SingleShot_01_HighVelocity_SprintShooting_IncendiaryRounds";
    private const string RascalSprintIncendiary = "DA_Item_Launcher_AntiArc_SingleShot_01_SprintShooting_IncendiaryRounds";

    [Theory]
    [InlineData(HullcrackerIncendiary)]
    [InlineData(HullcrackerIncendiaryMagReload)]
    [InlineData(RascalIncendiary)]
    [InlineData(RascalHighVelocityIncendiary)]
    [InlineData(RascalHighVelocitySprintIncendiary)]
    [InlineData(RascalSprintIncendiary)]
    public void Incendiary_launcher_round_leaves_ascended_fire_patch_on_arc_hit(string name)
    {
        ScriptedPlayer session = Raid();
        Vector3D muzzle = High(session);
        session.Raid.Arcs.Spawn(Arcs.Rocketeer, muzzle with { X = muzzle.X + 2000 }, default);
        FiredShot shot = LauncherTests.Shot(name);

        Land(session, shot, muzzle);

        WorldFirePatch patch = Assert.IsType<WorldFirePatch>(Assert.Single(session.Raid.Arcs.Fires));
        Assert.Equal(ArcFireLook.IncendiarySpreadAscended, patch.Look);
        Assert.Equal(BurningEffects.Fire, patch.Burn);
        Assert.Equal(IncendiaryFireSpread.IncendiarySpreadAscended.Lifetime!.Value, patch.EndsAt - patch.LitAt, 6);
        Assert.Equal(IncendiaryFireSpread.IncendiarySpreadAscended.ArchetypePath, patch.Look.ArchetypePath);
    }

    [Fact]
    public void Non_incendiary_launcher_round_leaves_no_fire_patch_on_arc_hit()
    {
        ScriptedPlayer session = Raid();
        Vector3D muzzle = High(session);
        session.Raid.Arcs.Spawn(Arcs.Rocketeer, muzzle with { X = muzzle.X + 2000 }, default);
        FiredShot shot = LauncherTests.Shot(Hullcracker);

        Land(session, shot, muzzle);

        Assert.Empty(session.Raid.Arcs.Fires);
    }

    [Fact]
    public void Incendiary_launcher_dud_on_player_leaves_no_fire_patch()
    {
        ScriptedPlayer shooter = Raid();
        Vector3D muzzle = High(shooter);
        ScriptedPlayer victim = new(shooter, 43);
        victim.Possess();
        victim.Settle(30, 100, muzzle with { X = muzzle.X + 500, Z = muzzle.Z - 100 });
        shooter.Settle(30, 100, muzzle with { X = muzzle.X + 100, Z = muzzle.Z - 100 });
        FiredShot shot = LauncherTests.Shot(HullcrackerIncendiary);

        Land(shooter, shot, muzzle);

        Assert.Empty(shooter.Raid.Arcs.Fires);
    }

    [Fact]
    public void Incendiary_launcher_fire_patch_caps_flames_and_expires_after_lifetime()
    {
        ScriptedPlayer session = Raid();
        Vector3D origin = session.Member.Spawn.Location;
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Rocketeer, origin with { X = origin.X + 1000 }, default)!;
        double start = session.Raid.Clock();

        Assert.True(session.Raid.Arcs.IgniteImpact(arc.Index, origin with { Z = origin.Z + 50 }, IncendiaryFireSpread.IncendiarySpreadAscended.ClassPath, start));
        WorldFirePatch patch = Assert.IsType<WorldFirePatch>(Assert.Single(session.Raid.Arcs.Fires));

        for (int step = 1; step <= 60; step++)
        {
            session.Raid.Arcs.Advance(start + (step * 0.05));
        }

        Assert.InRange(patch.Flames.Count, 0, IncendiaryFireSpread.IncendiarySpreadAscended.MaxParticles!.Value);
        Assert.NotEmpty(session.Raid.Arcs.Fires);

        session.Raid.Arcs.Advance(start + IncendiaryFireSpread.IncendiarySpreadAscended.Lifetime!.Value + 0.1);
        Assert.Empty(session.Raid.Arcs.Fires);
    }

    [Fact]
    public void Ignite_impact_rejects_unknown_item_and_out_of_range_arc()
    {
        ScriptedPlayer session = Raid();
        Vector3D where = High(session);

        Assert.False(session.Raid.Arcs.IgniteImpact(0, where, IncendiaryFireSpread.IncendiarySpreadAscended.ClassPath, 0));
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Rocketeer, where, default)!;
        Assert.False(session.Raid.Arcs.IgniteImpact(arc.Index, where, "/Game/Pioneer/DoesNotExist.DoesNotExist_C", 0));
        Assert.False(session.Raid.Arcs.IgniteImpact(arc.Index, where, null, 0));
        Assert.Empty(session.Raid.Arcs.Fires);
    }

    private static ScriptedPlayer Raid()
    {
        ScriptedPlayer session = new();
        session.Possess();
        return session;
    }

    private static Vector3D High(ScriptedPlayer session)
    {
        Vector3D feet = session.Member.Spawn.Location;
        return new Vector3D(Math.Round(feet.X), Math.Round(feet.Y), 30000);
    }

    private static RoundShooter Shooter(ScriptedPlayer session) =>
        new(session.Member.Id, checked((uint)session.Player.Pawn), session.Player.AiTarget, session.Member.Spawn.Location, Vanished: false);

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
}
