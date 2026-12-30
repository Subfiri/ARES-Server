using System.Numerics;
using Ares.Common.Game.Skills;
using Ares.Raid.Tests.World.Movement;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Skills;

namespace Ares.Raid.Tests.World;

/// <summary>Heavy landings of a player's simulated character dealing fall damage through the raid's player damage.</summary>
public sealed class PlayerFallDamageTests
{
    [Fact]
    public void A_heavy_landing_hurts_once_by_its_fall_height_and_a_short_drop_does_not()
    {
        (ScriptedPlayer session, uint frame, double at) = Settled();
        (frame, at, HeavyLandingState? none) = Drop(session, frame, at, 300);
        Assert.Null(none);
        Assert.Empty(session.Raid.PlayerDamage.Events);

        (_, _, HeavyLandingState? landing) = Drop(session, frame, at, 2000);
        string line = Assert.Single(session.Raid.PlayerDamage.Events);
        Assert.Contains("hit by fall on area with ArmorBypass", line, StringComparison.Ordinal);
        double damage = FallDamage.Land(landing!.Value.FallHeight, landing.Value.ImpactVerticalSpeed, 100, FallDamageModifiers.None).Damage;
        Assert.InRange(damage, 5, 99);
        Assert.Equal(100 - damage, session.Member.Vitals.Health, 1e-9);
        Assert.Equal(PlayerStateStatus.Alive, session.Member.Vitals.Status);
    }

    [Fact]
    public void The_fall_damage_armor_modifier_and_crash_pad_reduce_landing_damage()
    {
        (ScriptedPlayer plainSession, uint plainFrame, double plainAt) = Settled();
        (_, _, HeavyLandingState? plainLanding) = Drop(plainSession, plainFrame, plainAt, 2000);
        double plainLoss = 100 - plainSession.Member.Vitals.Health;
        Assert.InRange(plainLoss, 5, 99);

        (ScriptedPlayer armorSession, uint armorFrame, double armorAt) = Settled();
        armorSession.Member.FallDamageArmorModifier = true;
        Drop(armorSession, armorFrame, armorAt, 2000);
        double armorLoss = 100 - armorSession.Member.Vitals.Health;
        Assert.True(armorLoss < plainLoss, $"Expected armor modifier loss ({armorLoss}) < plain loss ({plainLoss}).");

        (ScriptedPlayer padSession, uint padFrame, double padAt) = Settled();
        padSession.Member.OnCrashPad = true;
        Drop(padSession, padFrame, padAt, 2000);
        double padLoss = 100 - padSession.Member.Vitals.Health;
        Assert.True(padLoss < plainLoss, $"Expected crash pad loss ({padLoss}) < plain loss ({plainLoss}).");

        (ScriptedPlayer bothSession, uint bothFrame, double bothAt) = Settled();
        bothSession.Member.FallDamageArmorModifier = true;
        bothSession.Member.OnCrashPad = true;
        Drop(bothSession, bothFrame, bothAt, 2000);
        double bothLoss = 100 - bothSession.Member.Vitals.Health;
        double expected = FallDamage.Land(plainLanding!.Value.FallHeight, plainLanding.Value.ImpactVerticalSpeed, 100,
            new FallDamageModifiers(true, true, FallDamageParameters.DefaultHeightAddend, FallDamageParameters.DefaultDamageMultiplier, false)).Damage;
        Assert.Equal(expected, bothLoss, 0.5);
    }

    [Fact]
    public void The_fall_damage_skill_takes_its_share_off_the_same_fall()
    {
        CharacterSkillDefinition skill = PlayerSkillTests.Skill(GameNames.SkillTags.FallDamage);
        double plain = Lost(Settled());
        double skilled = Lost(Settled(PlayerSkillTests.Highest(skill)));
        Assert.InRange(plain, 5, 99);
        Assert.Equal(plain * skill.LevelValues[^1], skilled, 0.01);
        return;

        static double Lost((ScriptedPlayer Session, uint Frame, double At) player)
        {
            double before = player.Session.Member.Vitals.Health;
            Drop(player.Session, player.Frame, player.At, 2000);
            return before - player.Session.Member.Vitals.Health;
        }
    }

    [Fact]
    public void A_fatal_fall_downs_the_player_and_the_landing_hands_the_character_straight_to_the_downed_node()
    {
        (ScriptedPlayer session, uint frame, double at) = Settled();
        (_, _, HeavyLandingState? landing) = Drop(session, frame, at, 3600);

        Assert.True(FallDamage.Land(landing!.Value.FallHeight, landing.Value.ImpactVerticalSpeed, 100, FallDamageModifiers.None).Fatal);
        Assert.Single(session.Raid.PlayerDamage.Events);
        Assert.Equal(PlayerStateStatus.Dbno, session.Member.Vitals.Status);
        Assert.Equal(DownedStage.Downed, session.Channels.SimulatedCharacter?.Downed?.Stage);
        Assert.True(session.Channels.SimulatedCharacter?.Downed?.Node.SkipGoingDown);
    }

    [Fact]
    public void An_invulnerable_player_lands_heavily_from_a_fatal_fall_unhurt()
    {
        (ScriptedPlayer session, uint frame, double at) = Settled();
        session.Member.Invulnerable = true;
        (_, _, HeavyLandingState? landing) = Drop(session, frame, at, 3600);

        Assert.True(FallDamage.Land(landing!.Value.FallHeight, landing.Value.ImpactVerticalSpeed, 100, FallDamageModifiers.None).Fatal);
        Assert.Empty(session.Raid.PlayerDamage.Events);
        Assert.Equal((PlayerStateStatus.Alive, 100.0), (session.Member.Vitals.Status, session.Member.Vitals.Health));
        Assert.Null(session.Channels.SimulatedCharacter?.Downed);
    }

    [Fact]
    public void A_forty_metre_fall_the_client_reports_all_the_way_down_downs_a_player_at_full_health()
    {
        // The client reports every position of the fall: the re-seeds that follow it keep the fall's speed, and the floor
        // that stops the fall within a tick does not take it away.
        (ScriptedPlayer session, uint frame, double at) = Settled();
        Vector3D ground = session.Member.Spawn.Location;
        const double Height = 4000;
        double vertical = 0;
        double z = ground.Z + Height;
        HeavyLandingState? landing = null;
        List<CharacterState> fatal = [];
        bool downedDuringLanding = false;
        for (int tick = 0; tick < 200; tick++)
        {
            session.Input(frame, frame + 1, position: ground with { Z = z });
            session.Service(at);
            (frame, at) = (frame + 1, at + PawnBlackboard.TickSeconds);
            CharacterState? character = session.Channels.SimulatedCharacter;
            landing ??= character?.Landing;
            if (character is { Landing.Fatal: true } playing)
            {
                fatal.Add(playing);
                downedDuringLanding |= playing.Downed is not null;
            }

            vertical -= AirMovementParameters.FallAcceleration * PawnBlackboard.TickSeconds;
            z = Math.Max(ground.Z, z + (vertical * PawnBlackboard.TickSeconds));
        }

        // The landing plays out with the highest level's animation and the character down, then the downed node takes over.
        IReadOnlyList<HeavyLandingLevel> levels = session.Raid.GameData.Data.Movement.HeavyLandingLevels;
        Assert.NotEmpty(fatal);
        Assert.All(fatal, state => Assert.Equal((levels.Count - 1, CharacterStance.Dbno), (state.Landing!.Value.Level, state.Stance)));
        Assert.False(downedDuringLanding);
        Assert.InRange(fatal[^1].Landing!.Value.Ticks, HeavyLandingMovement.Duration(fatal[^1].Landing!.Value.Clip) - 1, int.MaxValue);
        Assert.InRange(landing!.Value.FallHeight, Height - 5, Height + 200);
        Assert.True(FallDamage.Land(landing.Value.FallHeight, landing.Value.ImpactVerticalSpeed, 100, FallDamageModifiers.None).Fatal);
        Assert.Single(session.Raid.PlayerDamage.Events);
        Assert.Equal(PlayerStateStatus.Dbno, session.Member.Vitals.Status);
        Assert.True(session.Channels.SimulatedCharacter?.Downed?.Node.SkipGoingDown);
    }

    [Fact]
    public void A_downed_raider_who_falls_loses_downed_health_and_a_short_drop_costs_nothing()
    {
        (ScriptedPlayer session, uint frame, double at) = Settled();
        PlayerVitals vitals = session.Member.Vitals;
        Assert.True(vitals.Down());
        (frame, at) = Stand(session, frame, at, 120);
        Assert.Equal(DownedStage.Downed, session.Channels.SimulatedCharacter?.Downed?.Stage);

        (frame, at, HeavyLandingState? none) = Drop(session, frame, at, 300);
        Assert.Null(none);
        Assert.Empty(session.Raid.PlayerDamage.Events);

        double before = vitals.DbnoHealth;
        (_, _, HeavyLandingState? fell) = Drop(session, frame, at, 1500);
        Assert.False(fell!.Value.Recovery);
        string line = Assert.Single(session.Raid.PlayerDamage.Events);
        Assert.Contains("hit by fall", line, StringComparison.Ordinal);
        double damage = FallDamage.Land(fell.Value.FallHeight, fell.Value.ImpactVerticalSpeed, 0, FallDamageModifiers.None).Damage;
        Assert.InRange(damage, 5, 99);
        // The raider bleeds meanwhile, slowly.
        Assert.InRange(vitals.DbnoHealth, before - damage - 20, before - damage);
    }

    [Fact]
    public void A_downed_raider_who_falls_far_enough_dies_of_the_fall()
    {
        (ScriptedPlayer session, uint frame, double at) = Settled();
        Assert.True(session.Member.Vitals.Down());
        (frame, at) = Stand(session, frame, at, 120);

        Drop(session, frame, at, 6000);
        Assert.Equal(PlayerStateStatus.Dead, session.Member.Vitals.Status);
        Assert.Equal(PlayerDeathCause.Fall, session.Member.Vitals.Death?.Cause);
        Assert.Single(session.Raid.PlayerDamage.Events);
    }

    [Fact]
    public void Teleports_down_sideways_and_up_deal_no_fall_damage_but_a_fall_after_one_still_hurts()
    {
        // A platform at the spawn, 50 m above wide ground.
        Vector3D spawn = new ScriptedPlayer().Member.Spawn.Location;
        Vector3D low = new(spawn.X + 3000, spawn.Y, spawn.Z - 5000);
        ScriptedPlayer session = new(collision: ScriptedClient.Map((spawn with { Z = spawn.Z - 11 }, new Vector3(500, 500, 10)),
            (low with { Z = low.Z - 11 }, new Vector3(10000, 10000, 10))));
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100, spawn);

        Vector3D aside = low with { X = low.X + 2000 };
        // Each destination is a little above the ground, which the client then drops onto; whether the client's reports
        // come from there before or after the server stops waiting for them, no teleport is a fall.
        foreach (bool late in (bool[])[false, true])
        {
            foreach (double lift in (double[])[0, 25, 150])
            {
                (frame, at) = Teleport(session, frame, at, spawn, low with { Z = low.Z + lift }, low.Z, late);
                (frame, at) = Teleport(session, frame, at, low, aside with { Z = aside.Z + lift }, aside.Z, late);
                (frame, at) = Teleport(session, frame, at, aside, spawn with { Z = spawn.Z + lift }, spawn.Z, late);
            }
        }

        Assert.Empty(session.Raid.PlayerDamage.Events);
        Assert.Equal(100, session.Member.Vitals.Health);

        // Put in the air 40 m above the ground, the client falls: that fall hurts.
        _ = Teleport(session, frame, at, spawn, aside with { Z = aside.Z + 4000 }, aside.Z);
        Assert.Single(session.Raid.PlayerDamage.Events);
        Assert.Equal(PlayerStateStatus.Dbno, session.Member.Vitals.Status);
    }

    // An operator teleport: the client reports from where it was until it takes the teleport's frame, then from the
    // destination, from which it falls freely onto the ground below and stands there.
    private static (uint Frame, double At) Teleport(ScriptedPlayer session, uint frame, double at, Vector3D from, Vector3D to, double ground, bool late = false)
    {
        Assert.Equal(AdminRefusal.None, session.Channels.Teleport(to));
        session.Input(frame, frame + 1, position: from);
        session.Service(at);
        (frame, at) = (frame + 1, at + 0.1);
        session.Input(frame, frame + 3, position: from);
        session.Service(at);
        (frame, at) = (frame + 3, at + 0.1);
        if (late)
        {
            // The client takes the frame only after the server stopped waiting for it: its reports jump to the destination.
            for (int tick = 0; tick < 110; tick++)
            {
                session.Input(frame, frame + 1, position: from);
                session.Service(at);
                (frame, at) = (frame + 1, at + PawnBlackboard.TickSeconds);
            }
        }

        double vertical = 0;
        double z = to.Z;
        for (int tick = 0; tick < 120; tick++)
        {
            session.Input(frame, frame + 1, position: to with { Z = z });
            session.Service(at);
            (frame, at) = (frame + 1, at + PawnBlackboard.TickSeconds);
            vertical -= AirMovementParameters.FallAcceleration * PawnBlackboard.TickSeconds;
            z = Math.Max(ground, z + (vertical * PawnBlackboard.TickSeconds));
        }

        Assert.False(session.Channels.TeleportPending);
        return (frame, at);
    }

    [Fact]
    public void A_fatal_fall_shows_its_owner_the_landing_killed_by_fall_before_the_character_is_down()
    {
        Vector3D spawn = new ScriptedPlayer().Member.Spawn.Location;
        ScriptedPlayer session = new(collision: ScriptedClient.Map((spawn with { Z = spawn.Z - 11 }, new Vector3(5000, 5000, 10))));
        session.Possess();
        session.Sent.Clear();
        foreach (double time in (double[])[100.0, 106.0, 121.0, 121.5, 122.0])
        {
            session.Service(time);
        }

        // The owner's frames, decoded like its client does, from the spawn state on.
        Dictionary<int, PendulumSlot> state = session.SpawnState;
        (uint frame, double at) = (30, 122.5);
        List<(Dictionary<int, PendulumSlot> Frame, PlayerStateStatus Life)> shown = [];
        for (int step = 0; step < 20 && session.Channels.BlackboardFrames < ScriptedPlayer.SettledFrames; step++)
        {
            int frames = session.Channels.BlackboardFrames;
            session.Sent.Clear();
            session.Input(frame, frame + 3, position: spawn);
            session.Service(at);
            if (session.Channels.BlackboardFrames > frames)
            {
                state = session.PawnFrame(state);
            }

            (frame, at) = (frame + 3, at + 0.5);
        }

        Assert.Equal(ScriptedPlayer.SettledFrames, session.Channels.BlackboardFrames);

        // A 40 m fall, reported frame by frame.
        double vertical = 0;
        double z = spawn.Z + 4000;
        for (int tick = 0; tick < 200; tick++)
        {
            ReportAt(spawn with { Z = z });
            vertical -= AirMovementParameters.FallAcceleration * PawnBlackboard.TickSeconds;
            z = Math.Max(spawn.Z, z + (vertical * PawnBlackboard.TickSeconds));
        }

        // The frame that shows the fatal landing (its node flagged killed by fall, the character down in it) goes out before
        // or with the change of life state; no death clip follows, only the downed node.
        int fatal = shown.FindIndex(item => item.Frame.Values.Any(slot => slot.DescriptorId == PawnHeavyLandingState.DescriptorId
            && (PendulumCodec.Integer(PendulumRegistry.Descriptors[PawnHeavyLandingState.DescriptorId].Fields[PawnHeavyLandingState.FlagsField], slot.Value)
                & PawnHeavyLandingState.KilledByFallFlag) != 0));
        Assert.True(fatal >= 0);
        Assert.Equal(PlayerStateStatus.Dbno, shown[fatal].Life);
        PendulumSlot action = shown[fatal].Frame[PawnBlackboard.ActionStateSlot];
        Assert.Equal(CharacterStance.Dbno,
            (CharacterStance)PendulumCodec.Integer(PendulumRegistry.Descriptors[action.DescriptorId!.Value].Fields[PawnBlackboard.ActionStanceField], action.Value));
        Assert.DoesNotContain(shown, item => item.Frame.Values.Any(slot => slot.DescriptorId == PawnDeathClipState.DescriptorId));
        Assert.Equal(PlayerStateStatus.Dbno, session.Member.Vitals.Status);
        Assert.Contains(session.Raid.LifeLog.Events, line => line.Contains(PlayerLifeLog.FatalLanding, StringComparison.Ordinal));
        Assert.Contains(session.Raid.LifeLog.Events, line => line.Contains(nameof(PlayerDeathCause.Fall), StringComparison.Ordinal));
        return;

        void ReportAt(Vector3D position)
        {
            int frames = session.Channels.BlackboardFrames;
            session.Sent.Clear();
            session.Input(frame, frame + 1, position: position);
            session.Service(at);
            if (session.Channels.BlackboardFrames > frames)
            {
                state = session.PawnFrame(state);
                shown.Add((state, session.Member.Vitals.Status));
            }

            (frame, at) = (frame + 1, at + PawnBlackboard.TickSeconds);
        }
    }

    // A possessed player standing on a wide floor.
    private static (ScriptedPlayer Session, uint Frame, double At) Settled(params SkillRank[] skills)
    {
        Vector3D spawn = new ScriptedPlayer().Member.Spawn.Location;
        ScriptedPlayer session = new(collision: ScriptedClient.Map((spawn with { Z = spawn.Z - 11 }, new Vector3(5000, 5000, 10))),
            loadout: InventoryTests.StandardLoadout() with { Skills = skills });
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100, spawn);
        return (session, frame, at);
    }

    // The client reports its character held still in the air above its spawn for a few frames, then reports no position
    // while the simulation lets it fall onto the floor and stand there a while. Returns the heavy landing it made, if any.
    private static (uint Frame, double At, HeavyLandingState? Landing) Drop(ScriptedPlayer session, uint frame, double at, double height) =>
        Report(session, frame, at, 200, tick => tick < 4 ? height : null);

    // The client reports its character at the spawn.
    private static (uint Frame, double At) Stand(ScriptedPlayer session, uint frame, double at, int ticks)
    {
        (frame, at, _) = Report(session, frame, at, ticks, _ => 0);
        return (frame, at);
    }

    // The client reports its character at a height above its spawn on each tick, or nowhere.
    private static (uint Frame, double At, HeavyLandingState? Landing) Report(ScriptedPlayer session, uint frame, double at, int ticks, Func<int, double?> height)
    {
        Vector3D ground = session.Member.Spawn.Location;
        HeavyLandingState? landing = null;
        for (int tick = 0; tick < ticks; tick++)
        {
            session.Input(frame, frame + 1, position: height(tick) is { } above ? ground with { Z = ground.Z + above } : null);
            session.Service(at);
            (frame, at) = (frame + 1, at + PawnBlackboard.TickSeconds);
            landing ??= session.Channels.SimulatedCharacter?.Landing ?? session.Channels.SimulatedCharacter?.Downed?.Fell;
        }

        return (frame, at, landing);
    }
}
