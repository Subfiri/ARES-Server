using Ares.Common.Game.Inventory;
using Ares.Common.Game.Players;
using Ares.Common.Testing;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.World;

/// <summary>The smoke grenade that falls from a raider with the skill Emergency Smoke when their shield breaks.</summary>
public sealed class EmergencySmokeTests
{
    private const long Self = 42;
    private const long Other = 43;
    private const double Step = 0.05;

    [Fact]
    public void Only_a_raider_with_the_skill_has_smoke()
    {
        Assert.Null(new ScriptedPlayer(loadout: InventoryTests.StandardLoadout()).Member.ShieldBreakSmoke);
        Assert.NotNull(new ScriptedPlayer(loadout: Skilled(InventoryTests.StandardLoadout())).Member.ShieldBreakSmoke);
    }

    [RealDataTheory]
    [InlineData("DA_Item_Augment_Utility_T2")]
    [InlineData("DA_Item_Augment_Utility_T3_Smoke")]
    public void Both_augments_with_the_skill_have_smoke(string augment)
    {
        long id = TestGameData.Data.Items.Augments.Single(item => item.TechnicalName == augment).AssetId;

        Assert.NotNull(new ScriptedPlayer(loadout: InventoryTests.StandardLoadout(id)).Member.ShieldBreakSmoke);
    }

    [RealDataFact]
    public void Smoke_spreads_at_the_feet_of_a_raider_whose_shield_breaks_for_everyone_to_see()
    {
        ScriptedPlayer session = Shielded(out double at);
        ScriptedPlayer other = new(session, Other);
        other.Possess();
        (_, at) = other.Settle(30, at);
        session.Sent.Clear();
        other.Sent.Clear();
        Vector3D feet = session.Member.Motion!.Motion.Position;

        Hit(session, 1);
        Run(session, other, ref at, 1);
        Assert.Empty(session.Raid.Grenades.All);

        Break(session);
        Run(session, other, ref at, 1);

        RaidGrenade smoke = Assert.Single(session.Raid.Grenades.All);
        Assert.Equal((ThrownItems.SmallSmoke.TechnicalName, Self, true), (smoke.Definition.TechnicalName, smoke.Owner.Id, smoke.Detonated));
        RaidGasCloud cloud = Assert.Single(session.Raid.Gas.Live);
        Assert.Equal(GasClouds.SmallSmokeGrenade, cloud.Kind);
        Assert.Equal((feet.X, feet.Y), (cloud.Location.X, cloud.Location.Y));
        Assert.InRange(cloud.Location.Z - feet.Z, 0, 20);
        foreach (ScriptedPlayer client in (ScriptedPlayer[])[session, other])
        {
            Assert.Single(client.Sent, bunch => bunch.Opened && session.Raid.Channels.Grenades.Contains(bunch.Channel));
            Assert.Single(client.Sent, bunch => bunch.Opened && session.Raid.Channels.GasClouds.Contains(bunch.Channel));
        }
    }

    [RealDataFact]
    public void The_next_break_gives_smoke_only_after_the_cooldown()
    {
        ScriptedPlayer session = Shielded(out double at);
        double cooldown = TestGameData.Raid.AugmentSkills.EmergencySmokeCooldownSeconds;

        // The time of a hit is that of the last tick.
        session.Service(at);
        double broken = session.Raid.WorldSeconds(at);
        Break(session);
        session.Service(at += Step);
        Assert.Single(session.Raid.Grenades.All);
        while (session.Raid.WorldSeconds(at + Step) < broken + cooldown - 1)
        {
            session.Service(at += Step);
        }

        Break(session);
        session.Service(at += Step);
        Assert.Single(session.Raid.Grenades.All);

        while (session.Raid.WorldSeconds(at) < broken + cooldown + 0.5)
        {
            session.Service(at += Step);
        }

        Break(session);
        session.Service(at + Step);
        Assert.Equal(2, session.Raid.Grenades.All.Count);
    }

    [RealDataFact]
    public void A_hit_that_also_downs_the_raider_leaves_smoke_too()
    {
        ScriptedPlayer session = Shielded(out double at);

        Hit(session, 500);
        session.Service(at + Step);

        Assert.NotEqual(PlayerStateStatus.Alive, session.Member.Vitals.Status);
        Assert.Single(session.Raid.Grenades.All);
    }

    private static PlayerLoadout Skilled(PlayerLoadout loadout) =>
        loadout with { Skills = [PlayerSkillTests.Highest(PlayerSkillTests.Skill(GameNames.SkillTags.EmergencySmoke))] };

    private static ScriptedPlayer Shielded(out double at) => RaiderFireTests.OnFloor(null, out at, Skilled(ShieldTests.WithShield()));

    private static PlayerDamageOutcome Hit(ScriptedPlayer session, double damage) =>
        session.Member.Vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, damage, ArmorZone.Body));

    // Breaks the raider's shield, which is whole before, without hurting them much.
    private static void Break(ScriptedPlayer session)
    {
        RaidPlayer raider = session.Member;
        raider.Inventory.SetShieldHealth(raider.Inventory.ShieldType!.MaxArmorHealth);
        raider.Vitals.SetHealth(raider.Vitals.MaxHealth);
        Assert.True(Hit(session, raider.Inventory.ShieldHealth).ShieldBroke);
    }

    private static void Run(ScriptedPlayer session, ScriptedPlayer other, ref double at, double seconds)
    {
        for (double until = at + seconds; at < until;)
        {
            at += Step;
            session.Service(at);
            other.Service(at);
        }
    }
}
