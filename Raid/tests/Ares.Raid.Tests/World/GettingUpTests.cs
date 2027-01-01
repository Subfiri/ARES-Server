using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.Tests.World;

/// <summary>A revived raider gets up before they can do anything: no step, no jump and no shot for a while.</summary>
public sealed class GettingUpTests
{
    private const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Press = Allowed | (1UL << WeaponProtocol.FireDownBit) | (1UL << WeaponProtocol.FirePressedBit);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_revived_raider_moves_jumps_and_fires_only_once_they_are_up(bool defibrillator)
    {
        Vector3D spawn = new ScriptedPlayer().Member.Spawn.Location;
        ScriptedPlayer session = new(loadout: WeaponTests.WithWeapons(), collision: ArcWreckLootTests.Floor(spawn));
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100);
        at = Math.Max(at, 100 + SpawnInEffect.Seconds);
        Steps(60);
        Assert.Equal(0, session.Member.Weapons.ShotsFired);

        Assert.True(session.Member.Vitals.Down());
        Steps(180);
        Assert.Equal(DownedStage.Downed, session.Channels.SimulatedCharacter!.Value.Downed!.Stage);
        Assert.True(defibrillator ? session.Member.Vitals.DefibRevive(50) : session.Member.Vitals.Revive());

        // The player aims, pushes forward and hammers jump and fire from the revive on.
        Vector3D lying = Place();
        for (int step = 0; step < 42; step++)
        {
            Step(FirearmRig.Aim | (step % 2 == 0 ? Press : Allowed), PendulumInput.MovementAxisMaximum, step % 2 == 0 ? MovementButtons.Jump : MovementButtons.None);
            Assert.False(Aiming());
            Assert.Equal((lying.X, lying.Y), (Place().X, Place().Y));
            Assert.False(Jumping());
            Assert.Equal(0, session.Member.Weapons.ShotsFired);
        }

        // A little over two seconds after the revive each of them works again.
        Steps(24);
        Step(Press);
        Steps(3);
        Assert.Equal(1, session.Member.Weapons.ShotsFired);
        Step(Allowed | FirearmRig.Aim);
        Step(Allowed | FirearmRig.Aim);
        Assert.True(Aiming());
        Steps(1);
        bool jumps = false;
        for (int step = 0; step < 6; step++)
        {
            Step(Allowed, buttons: step == 0 ? MovementButtons.Jump : MovementButtons.None);
            jumps |= Jumping();
        }

        Assert.True(jumps);
        for (int step = 0; step < 30; step++)
        {
            Step(Allowed, PendulumInput.MovementAxisMaximum);
        }

        Assert.NotEqual((lying.X, lying.Y), (Place().X, Place().Y));
        return;

        Vector3D Place() => session.Channels.SimulatedCharacter!.Value.Position;

        bool Aiming() => session.Channels.SimulatedCharacter!.Value.HeldItem is { Zoom: true };

        bool Jumping() => session.Channels.SimulatedCharacter!.Value.Body is { Jumping: true } or { JumpRequestedAt: not null };

        void Steps(int count)
        {
            for (int step = 0; step < count; step++)
            {
                Step(Allowed);
            }
        }

        void Step(ulong weaponFlags, sbyte? forward = null, MovementButtons buttons = MovementButtons.None)
        {
            session.Input(frame, frame + 1, position: session.NextPosition, weaponFlags: weaponFlags, forward: forward, buttons: buttons);
            frame++;
            session.Service(at += PawnBlackboard.TickSeconds);
        }
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Their_own_game_is_told_while_they_get_up(bool atOnce, bool told)
    {
        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout());
        session.Possess();
        (_, double at) = session.Settle(30, 100);
        at += SpawnInEffect.Seconds;
        session.Service(at);
        Assert.True(session.Member.Vitals.Down());
        Serve(10);
        ulong effect = PlayerBurningTests.EffectDefault(session, GettingUpEffect.Definition);
        session.Sent.Clear();

        double revivedAt = session.Raid.WorldSeconds(at);
        Assert.True(atOnce ? session.Member.Vitals.ReviveFully() : session.Member.Vitals.Revive());
        Assert.Equal(told, session.Member.Vitals.IsGettingUp(revivedAt));
        Serve(1);

        // Before it, the spawn-in effect was added and removed, going down added two effects, and the revive removed them.
        ActiveEffectKeys before = (ActiveEffectKeys.Initial.Next with { LastId = 1 }).Next.Next.Next with { LastId = 3 };
        (StableSubobjectContent added, ActiveEffectKeys keys, int[] ids) = session.Raid.State.SelfEffectsAdded(
            session.Player, [new SelfEffect(effect, (float)PlayerDownedDefaults.GettingUpSeconds, 0)], revivedAt, before);
        Assert.Equal(told ? 1 : 0, Sent(added));

        Serve(13);
        (StableSubobjectContent removed, _) = session.Raid.State.EffectsRemoved(session.Player, ids, keys);
        Assert.Equal(0, Sent(removed));
        Serve(2);
        Assert.Equal(told ? 1 : 0, Sent(removed));
        return;

        void Serve(int steps)
        {
            for (int step = 0; step < steps; step++)
            {
                session.Service(at += 0.1);
            }
        }

        int Sent(StableSubobjectContent content) => session.Sent.Count(bunch => DefibImmobilizeTests.Same(bunch, content));
    }
}
