using Ares.Raid.World.Actors;
using Ares.Common.Game.Players;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>Verifies active world actors clear cleanly on teardown with zero orphaned tick callbacks.</summary>
public sealed class WorldActorTeardownTests
{
    private static readonly RoundShooter s_owner = new(1, 100, 1, new Vector3D(0, 0, 100), false);

    private static ThrowableDefinition HeGrenade() => new(
        "DA_Item_HEGrenade",
        "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/HEGrenade/BP_Item_HEGrenade.BP_Item_HEGrenade_C",
        787027311,
        "/Game/Pioneer/Items/_GENERATED_/ExplosionThrowable/HEGrenade/BP_WItem_HEGrenade.BP_WItem_HEGrenade_C",
        RemoteTrigger: false,
        ThrowingDuration: 1,
        MaxLaunchVelocity: 2160,
        LowestLaunchVelocityFactor: 0.05,
        SpawnOnThrow: true,
        TriggerType: "Start",
        FuseSeconds: 3,
        Blast: new JumpMineBlast(
            new BlastArea("GETT_HEGrenade_C", 750, [], true),
            true,
            [],
            new ArcAttackDamage(ArcDamageType.Explosive, 80)));

    [Fact]
    public void Grenades_clear_retires_live_grenades_without_detonating()
    {
        int detonated = 0;
        WorldGrenades grenades = new(null, _ => detonated++);
        RaidGrenade thrown = grenades.Throw(s_owner, HeGrenade(), default, new Vector3D(1, 0, 0), 10, 0);

        grenades.Clear();
        grenades.Tick(100);

        Assert.True(thrown.Expired);
        Assert.False(thrown.Detonated);
        Assert.Equal(default, thrown.Velocity);
        Assert.Equal(0, detonated);
    }

    [Fact]
    public void Flares_clear_drops_active_flares_and_cooldowns()
    {
        ScriptedPlayer session = new();
        WorldFlares flares = session.Raid.Flares;
        Assert.NotNull(flares.Fire(42, 0x1000, new Vector3D(0, 0, 100), 1));

        flares.Clear();
        flares.Advance(100);

        Assert.Empty(flares.All);
        Assert.Empty(flares.Events);
        Assert.NotNull(flares.Fire(42, 0x1000, new Vector3D(0, 0, 100), 2));
    }

    [Fact]
    public void Gas_clouds_clear_prevents_further_doses()
    {
        int doses = 0;
        WorldGasClouds clouds = new(_ => doses++);
        clouds.Spread(GasClouds.GasMine, default, 0);

        clouds.Clear();
        clouds.Advance(0.5);
        clouds.Advance(5);

        Assert.Empty(clouds.Live);
        Assert.Equal(0, doses);
    }

    [Fact]
    public void World_mines_clear_all_prevents_burst_callbacks()
    {
        int bursts = 0;
        JumpMineTrigger trigger = new(3, 500, 160, 0.15, 800, 0.8, 5, true);
        JumpMineDefinition definition = new(
            "Mine",
            "/Game/Test/BP_Item.BP_Item_C",
            "/Game/Test/BP_Mine.BP_Mine_C",
            1,
            0,
            true,
            true,
            true,
            new DeployPlacementRules(400),
            trigger,
            new JumpMineBurst());
        WorldMines mines = new(
            null,
            new MineRules(10, 10000, 1, false, new ArcStunRules(7, 0.3), true),
            () => [new MineVisitor(99, new Vector3D(100, 0, 0), 30, 80, 300)],
            (owner, other) => owner == other,
            (_, _) => true,
            _ => bursts++);
        mines.Place(s_owner, new PlacedMine(definition, new DeployPlacement(default, default), 0), 0);

        mines.Clear(static _ => true, 1);
        mines.Advance(10);

        Assert.Empty(mines.Live);
        Assert.Equal(MinePhase.Removed, mines.All[0].Phase);
        Assert.Equal(0, bursts);
    }

    [Fact]
    public void Buried_mines_clear_drops_mines_and_pending_blasts()
    {
        StepOnMine definition = new(
            "/Game/Synthetic/Mine.Mine_C",
            1,
            20,
            new MineTouch(new Vector3D(0, 0, 60), 55, 100),
            new BunkerInteraction(StandardInteractionType.Hold, 3, 0.5, null),
            new HuskPlace(default, 0),
            new BlastArea("Area", 300, [], Occluded: true),
            default,
            new ArcAttackDamage(ArcDamageType.Explosive, 30));
        BuriedMines mines = new(definition);
        mines.Lay(default, default, 0);

        MineVisitor[] visitors = [new MineVisitor(42, new Vector3D(0, 0, 90), 30, 90, 0)];
        mines.Advance(1, () => visitors);
        mines.Advance(3, () => visitors);

        mines.Clear();

        Assert.Empty(mines.All);
        Assert.False(mines.TryTakeBlast(out _));
        mines.Advance(10, () => visitors);
        Assert.False(mines.TryTakeBlast(out _));
    }
}
