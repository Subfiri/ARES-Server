using System.Numerics;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The traps with a Smoke, a Blaze or a Lure Grenade: what a foe who walks into the laser sets off.</summary>
public sealed class GrenadeTrapTests
{
    private const long Self = 42;
    private const long Other = 43;

    [RealDataFact]
    public void A_smoke_grenade_trap_hides_who_sets_it_off()
    {
        ScriptedRaiders raid = SetOff(ThrownItems.Smoke, out RaidTrap trap);

        RaidGasCloud cloud = Assert.Single(raid.First.Raid.Gas.Live);
        Assert.Equal(GasClouds.SmokeGrenade, cloud.Kind);
        Assert.InRange(ArcRoutes.Distance(cloud.Location, trap.Location), 0, 30);
    }

    [RealDataFact]
    public void A_blaze_grenade_traps_fire_counts_for_the_trap_and_its_owner()
    {
        ScriptedRaiders raid = SetOff(ThrownItems.Blaze, out RaidTrap trap);

        WorldFirePatch fire = Assert.Single(raid.First.Raid.Arcs.Fires.OfType<WorldFirePatch>());
        Assert.Equal((trap.Trap.TechnicalName, Self), (fire.Raider!.Item, fire.Raider.By.Id));
    }

    [RealDataFact]
    public void A_lure_grenade_trap_drops_a_lure_that_calls_for_as_long_as_a_thrown_one()
    {
        ScriptedRaiders raid = SetOff(ThrownItems.Lure, out RaidTrap trap);

        RaidGrenade lure = Assert.Single(raid.First.Raid.Grenades.Lures);
        Assert.NotNull(lure.StuckAt);
        Assert.Equal((trap.Trap.TechnicalName, 15.0), (lure.Item, lure.FuseSeconds));
        Assert.InRange(ArcRoutes.Distance(lure.Location, trap.Location), 0, 30);
        raid.Run(15);
        Assert.Empty(raid.First.Raid.Grenades.Lures);
    }

    // A raider puts a trap down, and a foe walks into its laser once it is armed.
    private static ScriptedRaiders SetOff(ThrownItem grenade, out RaidTrap placed)
    {
        Vector3D spawn = new ScriptedPlayer().Member.Spawn.Location;
        MapCollisionBuilder ground = SyntheticMaps.Builder();
        ground.AddPlacement(ground.AddBody(SyntheticMaps.Body("ground", boxes: [SyntheticMaps.Box(new Vector3(9000, 9000, 10))])), ground.AddCell("/Game/Cell", []),
            SyntheticMaps.At(spawn.X, spawn.Y, spawn.Z - 11), PlacementFlags.BlocksPawn | CollisionChannelMask.Of(GameCollisionChannels.Minion));
        ScriptedRaiders raid = new(new ScriptedPlayer(collision: ground.Build()));
        ScriptedPlayer foe = raid.Join(Other);
        raid.StandAt(foe, spawn with { X = spawn.X + 2000 });
        raid.Run(SpawnInEffect.Seconds);

        string thrown = TestGameData.Data.Items.ThrowablesByTechnicalName[grenade.TechnicalName].ThrowActorClass;
        DeployableTrapDefinition trap = TestGameData.Data.Items.DeployableTraps.Single(trap => trap.Leaves == thrown);
        RaidWorld world = raid.First.Raid;
        Vector3D place = spawn with { X = spawn.X + 1500 };
        placed = world.Traps.Place(new RoundShooter(Self, 0, 0, place, false), trap, TrapKind.Grenade, place, default, raid.World);
        raid.Run(GrenadeTraps.ArmDelay + 0.5);
        Assert.Empty(world.Grenades.All);
        raid.StandAt(foe, place);
        raid.Run(0.5);
        Assert.Equal(TrapPhase.Gone, world.Traps.All[placed.Index].Phase);
        return raid;
    }
}
