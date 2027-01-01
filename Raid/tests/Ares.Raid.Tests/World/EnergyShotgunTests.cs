using Ares.Common.Game.Enemies;
using Ares.Common.Game.Inventory;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;
using static Ares.Raid.Tests.World.FirearmRig;

namespace Ares.Raid.Tests.World;

/// <summary>The energy shotgun, whose client says with the input after a shot what its pellets hit.</summary>
public sealed class EnergyShotgunTests
{
    private const string Shotgun = "DA_Item_Shotgun_Energy_Adjustable_01";

    /// <summary>One stack of energy ammunition.</summary>
    private const int Rounds = 5;

    private const uint Press = Drawn + 1;
    private const int NodeShotField = 51;

    private static readonly WeaponAim s_aim = new(new Vector3D(0, 0, 30000), new Vector3D(1000, 0, 30000), new Vector3D(1, 0, 0));

    [Fact]
    public void A_shot_waits_for_the_hits_the_client_sends_with_its_next_input()
    {
        (RaidInventory inventory, RaidWeapons weapons, ContainerItem gun) = Armed(Shotgun, Rounds);
        List<PelletStrike> strikes = [];
        weapons.Struck = strikes.Add;
        int clip = Loaded(inventory, gun).AmmoInClip;
        PelletHits hits = new(0, [], [new PendulumIntegerValue(NodeShotField, 7)]);

        weapons.Apply(new WeaponInput(Press, Fire, 0, 0), aim: s_aim);
        Assert.Equal(PelletHits.AwaitedMask, Read(weapons, WeaponProtocol.WeaponFlagsField, Press) & PelletHits.AwaitedMask);
        Assert.Equal((clip - 1, 0), (Loaded(inventory, gun).AmmoInClip, strikes.Count));

        uint version = weapons.Version;
        weapons.Apply(new WeaponInput(Press + 1, Fire, 0, 0), aim: s_aim, pellets: hits);
        Assert.Equal(0UL, Read(weapons, WeaponProtocol.WeaponFlagsField, Press + 1) & PelletHits.AwaitedMask);
        Assert.Equal(7UL, ReadOwn(weapons, NodeShotField, Press + 1));
        Assert.True(weapons.Version > version);
        Assert.Equal((1, Shotgun), (Assert.Single(strikes).Shot.Number, strikes[0].Shot.Firearm));

        // Hits without a shot are nobody's.
        weapons.Apply(new WeaponInput(Press + 2, 0, 0, 0), aim: s_aim, pellets: hits);
        Assert.Single(strikes);
    }

    [Theory]
    [InlineData(0, 10000)]
    [InlineData(1, 2000)]
    public void The_range_follows_the_spread(double spread, double range)
    {
        (_, RaidWeapons weapons, _) = Armed(Shotgun, Rounds);
        PelletStrike? strike = null;
        weapons.Struck = landed => strike = landed;

        weapons.Apply(new WeaponInput(Press, Fire, 0, 0), aim: s_aim);
        weapons.Apply(new WeaponInput(Press + 1, 0, 0, 0), aim: s_aim, pellets: new PelletHits(spread, [], []));

        Assert.Equal(range, strike!.Range, 1e-6);
    }

    [Fact]
    public void One_round_fills_the_magazine()
    {
        (RaidInventory inventory, RaidWeapons weapons, ContainerItem gun) = Armed(Shotgun, Rounds);
        FirearmStats stats = Stats(inventory, gun);
        Assert.True(inventory.SetChamber(gun.Id, 0));
        int reserve = inventory.Reserve(gun);

        weapons.Apply(new WeaponInput(Press, Reload, 0, 0));
        Run(weapons, Press + 1, Press + (uint)Ceiling(Units(stats.ReloadSeconds)) + 1, 0);

        Assert.Equal((stats.ClipSize, reserve - 1), (Loaded(inventory, gun).AmmoInClip, inventory.Reserve(gun)));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(9, 2)]
    public void The_pellets_on_a_player_deal_their_damage_together_up_to_the_full_one(int pellets, int counted)
    {
        (ScriptedPlayer shooter, ScriptedPlayer victim) = Pair();
        FiredShot shot = Fired(shooter, new PelletTarget(victim.Player.Pawn, 4, pellets, 0.03));

        double damage = Assert.Single(victim.Member.Hits.Since(0)).Outcome.RawDamage;
        double falloff = ArcDamageCalculator.Falloff(TestGameData.Raid.ArcDamage, shot.Damage, 300);
        Assert.Equal(shot.Damage.Damage.Physical * counted * falloff, damage, 1e-3);
    }

    [Fact]
    public void The_parts_of_one_player_share_the_full_damage()
    {
        (ScriptedPlayer shooter, ScriptedPlayer victim) = Pair();
        ulong pawn = victim.Player.Pawn;

        FiredShot shot = Fired(shooter, new PelletTarget(pawn, 4, 1, 0.03), new PelletTarget(pawn, 5, 6, 0.03), new PelletTarget(pawn, 6, 6, 0.03));

        double falloff = ArcDamageCalculator.Falloff(TestGameData.Raid.ArcDamage, shot.Damage, 300);
        double[] damage = [.. victim.Member.Hits.Since(0).Select(hit => hit.Outcome.RawDamage)];
        Assert.Equal(2, damage.Length);
        Assert.Equal(shot.Damage.Damage.Physical * 2 * falloff, damage.Sum(), 1e-3);
    }

    [Fact]
    public void The_pellets_on_the_item_in_a_players_hands_do_not_hurt_them()
    {
        (ScriptedPlayer shooter, ScriptedPlayer victim) = Pair();
        Fired(shooter, new PelletTarget(victim.Player.Pawn, PelletHits.ItemPart, 9, 0.03));

        Assert.Single(shooter.Raid.BulletHits.Events);
        Assert.Empty(victim.Member.Hits.Since(0));
        Assert.True(victim.Member.Vitals.IsFullHealth);
    }

    [Fact]
    public void The_hits_of_a_shot_count_when_the_gun_leaves_the_hand_right_after_it()
    {
        (RaidInventory inventory, RaidWeapons weapons, ContainerItem gun) = Armed(Shotgun, Rounds);
        ContainerItem unarmed = inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.UnarmedSlot]!;
        Dictionary<Guid, ulong> objects = new() { [gun.Id] = 30, [unarmed.Id] = 34 };
        List<PelletStrike> strikes = [];
        weapons.Struck = strikes.Add;

        weapons.Apply(new WeaponInput(Press, Fire, 0, 0), objects, aim: s_aim);
        weapons.Apply(new WeaponInput(Press + 1, 0, 34, 1), objects, aim: s_aim, pellets: new PelletHits(0, [], []));

        Assert.Single(strikes);
    }

    [Fact]
    public void A_shot_whose_hits_never_come_stops_waiting_for_them()
    {
        (_, RaidWeapons weapons, _) = Armed(Shotgun, Rounds);
        List<PelletStrike> strikes = [];
        weapons.Struck = strikes.Add;

        weapons.Apply(new WeaponInput(Press, Fire, 0, 0), aim: s_aim);
        Run(weapons, Press + 1, Press + 70, 0);
        Assert.Equal(0UL, Read(weapons, WeaponProtocol.WeaponFlagsField, Press + 70) & PelletHits.AwaitedMask);
        weapons.Apply(new WeaponInput(Press + 71, 0, 0, 0), aim: s_aim, pellets: new PelletHits(0, [], []));

        Assert.Empty(strikes);
    }

    [Fact]
    public void Delayed_pellets_land_within_the_widened_window_using_the_last_aim_fallback()
    {
        (_, RaidWeapons weapons, _) = Armed(Shotgun, Rounds);
        List<PelletStrike> strikes = [];
        weapons.Struck = strikes.Add;

        // Fire with aim; pellet report arrives 30 ticks later (past the old 10-tick cutoff) with aim: null.
        weapons.Apply(new WeaponInput(Press, Fire, 0, 0), aim: s_aim);
        Run(weapons, Press + 1, Press + 29, 0);
        Assert.Equal(PelletHits.AwaitedMask, Read(weapons, WeaponProtocol.WeaponFlagsField, Press + 29) & PelletHits.AwaitedMask);
        weapons.Apply(new WeaponInput(Press + 30, 0, 0, 0), aim: null, pellets: new PelletHits(0, [], []));

        PelletStrike strike = Assert.Single(strikes);
        Assert.Equal((1, s_aim), (strike.Shot.Number, strike.Aim));
    }

    [Fact]
    public void The_pellets_on_an_arc_hit_the_part_the_client_names()
    {
        (ScriptedPlayer shooter, _) = Pair();
        WorldArc arc = shooter.Raid.Arcs.Spawn(Arcs.Hornet, s_aim.From with { X = 300 }, default)!;
        ArcHealth health = shooter.Raid.Arcs.Health(arc)!;
        double full = health.Health[health.Model.FramePartId];

        Fired(shooter, new PelletTarget(arc.Guid, health.Model.FramePartId, 3, 0.03), new PelletTarget(arc.Guid + 1000, 0, 3, 0.03));

        Assert.True(health.Health[health.Model.FramePartId] < full);
        Assert.Contains("arc #0", Assert.Single(shooter.Raid.BulletHits.Events), StringComparison.Ordinal);
    }

    private static (ScriptedPlayer Shooter, ScriptedPlayer Victim) Pair()
    {
        ScriptedPlayer shooter = new(loadout: Loadout(Shotgun, Rounds));
        shooter.Possess();
        ScriptedPlayer victim = new(shooter, 43);
        victim.Possess();
        return (shooter, victim);
    }

    // Fires one shot whose pellets hit the targets.
    private static FiredShot Fired(ScriptedPlayer shooter, params PelletTarget[] targets)
    {
        RaidWeapons weapons = shooter.Member.Weapons;
        FiredShot? fired = null;
        weapons.Fired += shot => fired = shot;
        WeaponAim aim = s_aim with { From = s_aim.From };
        weapons.Apply(new WeaponInput(Press + 100, 0, 0, 0), aim: aim);
        weapons.Apply(new WeaponInput(Press + 101, Fire, 0, 0), aim: aim);
        weapons.Apply(new WeaponInput(Press + 102, 0, 0, 0), aim: aim, pellets: new PelletHits(0, targets, []));
        Assert.Equal(1, weapons.ShotsFired);
        return fired!;
    }
}
