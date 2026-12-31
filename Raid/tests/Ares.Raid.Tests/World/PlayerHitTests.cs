using Ares.Common.Game.Enemies;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Wasp bullets hitting players, and what the hit players' clients and the clients showing them are sent.</summary>
public sealed class PlayerHitTests
{
    private const int PawnChannel = 6;
    private const double Step = 1.0 / 30;
    private const ulong Target = 0x5151;

    private static readonly Vector3D s_wasp = new(100000, 100000, 1000);

    // Four metres ahead of it and lower: within its instant identify radius, so it goes into combat at its first look.
    private static readonly Vector3D s_near = new(100400, 100000, 850);

    private static readonly PropertyCodec s_codec = new(new ValueCodec(GameReplication.Catalog, []));

    private static ArcWeapon Rifle => TestGameData.Arc(Arcs.Wasp).Weapon!;

    private static ArcShootingProfile Profile => TestGameData.Arc(Arcs.Wasp).Profile.Shooting!;

    [Fact]
    public void Bullets_through_the_target_land_on_it_when_they_arrive_on_the_zone_of_their_height_and_leave_no_world_impact()
    {
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players, List<(ArcBulletHit Hit, double At)> landed, Action<double> run) = Raid();
        players.Add(new ArcSensedPlayer(Target, s_near, default, CharacterStance.Stand, false, LocoMode.Still, null));
        run(20);

        ArcShotLogEntry logged = arcs.ShotEvents[0];
        ArcShotMessage[] shots = [.. arcs.FireLog(arc).Since(0).OfType<ArcShotMessage>().Where(shot => shot.Time <= logged.Pattern.EndedAt)];
        Assert.Equal(logged.Pattern.Shots, shots.Length);
        Assert.True(shots.Length > 0);
        Assert.Equal(shots.Length, logged.Pattern.ReachedTarget);
        (ArcBulletHit Hit, double At)[] pattern = [.. landed.Take(shots.Length)];
        Assert.Equal(shots.Length, pattern.Length);
        Vector3D centre = s_near with { Z = s_near.Z + Profile.AimHeight };
        for (int index = 0; index < shots.Length; index++)
        {
            (ArcBulletHit hit, double at) = pattern[index];
            ArcShotMessage shot = shots[index];
            Assert.Equal((arc.Index, arc.Class, arc.Guid, Target, shot.Start), (hit.Arc, hit.Class, hit.ArcGuid, hit.Target, hit.Muzzle));

            // It lands at the first advance once it has flown from the muzzle to the capsule.
            Assert.Equal(shot.Time + (Distance(hit.Muzzle, hit.Impact) / Rifle.Ability.MuzzleSpeed), hit.ArrivesAt, 1e-5);
            Assert.InRange(at, hit.ArrivesAt, hit.ArrivesAt + Step + 1e-9);
            Assert.True(at > shot.Time);

            // On the side of the capsule facing the wasp, at its middle height: the body.
            Assert.Equal(Profile.TargetRadius, Math.Sqrt(Math.Pow(hit.Impact.X - centre.X, 2) + Math.Pow(hit.Impact.Y - centre.Y, 2)), 1e-6);
            Assert.True(hit.Normal.X < -0.9);
            Assert.Equal(1, Math.Sqrt((hit.Normal.X * hit.Normal.X) + (hit.Normal.Y * hit.Normal.Y) + (hit.Normal.Z * hit.Normal.Z)), 1e-9);
            Assert.Equal((hit.Impact.Z - (centre.Z - Profile.TargetHalfHeight)) / (2 * Profile.TargetHalfHeight), hit.HeightFraction, 1e-9);
            Assert.Equal(ArmorZone.Body, TestGameData.Raid.PlayerDamage.ZoneAt(hit.HeightFraction));
        }

        Assert.DoesNotContain(arcs.FireLog(arc).Since(0), message => message is ArcImpactMessage);
        ArcPlayerHitMessage shown = arcs.FireLog(arc).Since(0).OfType<ArcPlayerHitMessage>().First();
        ArcBulletHit first = pattern[0].Hit;
        Assert.Equal((first.ArrivesAt, Target, first.Muzzle, first.Impact, first.Weapon.Ability.ProjectileClass),
            (shown.Time, shown.Target, shown.Muzzle, shown.Impact.Point, shown.ProjectileClass));
        Assert.True(shown.Impact.Direction.X > 0.9);
    }

    [Fact]
    public void A_bullet_hits_whoever_steps_into_its_way()
    {
        const ulong Other = 0x5252;
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players, List<(ArcBulletHit Hit, double At)> landed, Action<double> run) = Raid();
        players.Add(new ArcSensedPlayer(Target, s_near, default, CharacterStance.Stand, false, LocoMode.Still, null));
        Assert.True(arcs.ForceAlertness(arc, new ArcForcedAlertness(ArcAiState.Combat, Target)));
        for (double waited = 0; waited < 20 && !arcs.FireLog(arc).Since(0).OfType<ArcShotMessage>().Any(); waited += Step)
        {
            run(Step);
        }

        // Another player halfway, while the first bullet has just left the muzzle.
        players.Add(new ArcSensedPlayer(Other, s_near with { X = s_near.X - 200 }, default, CharacterStance.Stand, false, LocoMode.Still, null));
        run(1);

        Assert.NotEmpty(landed);
        Assert.All(landed, bullet => Assert.Equal(Other, bullet.Hit.Target));
    }

    [Fact]
    public void Bullets_that_miss_the_target_land_on_no_one()
    {
        ArcShootingProfile narrow = Profile with { TargetRadius = 0.01, TargetHalfHeight = 0.01, SpreadDegrees = 5 };
        (WorldArcs arcs, _, List<ArcSensedPlayer> players, List<(ArcBulletHit Hit, double At)> landed, Action<double> run) = Raid(narrow);
        players.Add(new ArcSensedPlayer(Target, s_near, default, CharacterStance.Stand, false, LocoMode.Still, null));
        run(20);

        ArcShotLogEntry logged = arcs.ShotEvents[0];
        Assert.True(logged.Pattern.Shots > 0);
        Assert.Equal(0, logged.Pattern.ReachedTarget);
        Assert.Empty(landed);
    }

    [Theory]
    [InlineData(PlayerStateStatus.Dbno, ArcAiState.Alert, Target)]
    [InlineData(PlayerStateStatus.Dead, ArcAiState.Idle, 0UL)]
    public void A_wasp_stops_firing_at_its_target_once_it_is_down_and_no_later_bullet_reaches_it(PlayerStateStatus status, int alertness, ulong target)
    {
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players, List<(ArcBulletHit Hit, double At)> landed, Action<double> run) = Raid();
        players.Add(new ArcSensedPlayer(Target, s_near, default, CharacterStance.Stand, false, LocoMode.Still, null));
        run(20);
        Assert.NotEmpty(arcs.ShotEvents);

        // Down at 20 s: the next look drops it, which cuts a running pattern short; bullets already flying may still land.
        players[0] = players[0] with { Stance = CharacterStance.Dbno, Status = status };
        run(1);
        int landedSoon = landed.Count;
        run(20);

        Assert.DoesNotContain(arcs.FireLog(arc).Since(0).OfType<ArcShotMessage>(), shot => shot.Time > 20.5);
        Assert.Equal(landedSoon, landed.Count);
        Assert.Equal((alertness, target), (arcs.AiState(arc).Alertness, arcs.AiState(arc).Target));
        run(25);
        Assert.Equal((ArcAiState.Idle, 0UL), (arcs.AiState(arc).Alertness, arcs.AiState(arc).Target));
    }

    [Fact]
    public void Against_the_arcs_only_a_wasp_goes_on_hitting_a_downed_player_who_crawls_until_they_lie_still()
    {
        (WorldArcs arcs, WorldArc arc, List<ArcSensedPlayer> players, List<(ArcBulletHit Hit, double At)> landed, Action<double> run) = Raid();
        players.Add(new ArcSensedPlayer(Target, s_near, default, CharacterStance.Stand, false, LocoMode.Still, null) { HuntedDowned = true });
        run(20);
        players[0] = players[0] with { Velocity = new Vector3D(0, 100, 0), Stance = CharacterStance.Dbno, Status = PlayerStateStatus.Dbno };
        run(20);
        Assert.Contains(landed, hit => hit.At is > 30 and < 40);

        players[0] = players[0] with { Velocity = default };
        run(20);
        Assert.DoesNotContain(arcs.FireLog(arc).Since(0).OfType<ArcShotMessage>(), shot => shot.Time > 47);
        Assert.Equal((ArcAiState.Alert, Target), (arcs.AiState(arc).Alertness, arcs.AiState(arc).Target));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Arcs_go_on_at_downed_players_only_in_a_raid_against_the_arcs_and_their_bullets_finish_them_off(bool pve)
    {
        ScriptedPlayer session = new(condition: TestGameData.Raid.Map.Rounds[0] with { PvE = pve });
        session.Possess();
        session.Settle(30, 100);
        Assert.True(Sensed().Perceivable);

        PlayerVitals vitals = session.Member.Vitals;
        Assert.True(vitals.Down());
        Assert.Equal((PlayerStateStatus.Dbno, pve), (Sensed().Status, Sensed().Perceivable));

        double health = vitals.DbnoHealth;
        PlayerDamageOutcome outcome = session.Raid.ApplyArcBullet(Bullet(session, 3, 0x7777, default, default, default, 0.5))!;
        Assert.True(outcome.RawDamage > 0);
        Assert.Equal(health - outcome.RawDamage, vitals.DbnoHealth, 6);
        for (int bullets = 0; bullets < 1000 && !vitals.IsDead; bullets++)
        {
            session.Raid.ApplyArcBullet(Bullet(session, 3, 0x7777, default, default, default, 0.5));
        }

        Assert.True(vitals.IsDead);
        Assert.False(Sensed().Perceivable);
        return;

        ArcSensedPlayer Sensed() => Assert.Single(session.Raid.SensedPlayers());
    }

    [Fact]
    public void A_wasp_made_to_fire_at_a_player_damages_them_with_the_bullets_that_reach_them()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Wasp, at with { X = at.X + 800, Z = at.Z + 300 }, default)!;
        (frame, time) = Stand(session, frame, time, at, 3);
        Assert.Equal(AdminRefusal.None, session.Channels.ForceArcFire(arc.Index));
        Stand(session, frame, time, at, 12);

        ArcShotLogEntry logged = Assert.Single(session.Raid.Arcs.ShotEvents);
        Assert.True(logged.Pattern.ReachedTarget > 0);
        Assert.Equal(logged.Pattern.ReachedTarget, session.Member.Hits.End);
        Assert.Equal(logged.Pattern.ReachedTarget, session.Raid.PlayerDamage.Events.Count);
        Assert.All(session.Raid.PlayerDamage.Events, line => Assert.Contains($"hit by wasp {arc.Index} on ", line, StringComparison.Ordinal));
        Assert.True(session.Member.Vitals.Health < session.Member.Vitals.MaxHealth);
    }

    [Theory]
    [InlineData(0.95, ArmorZone.Head)]
    [InlineData(0.5, ArmorZone.Body)]
    [InlineData(0.1, ArmorZone.Legs)]
    public void A_landed_bullet_hits_the_zone_at_its_height_through_the_raid_s_player_damage(double height, ArmorZone zone)
    {
        ScriptedPlayer session = new();
        session.Possess();
        session.Settle(30, 100);
        PlayerHit expected = TestGameData.Raid.PlayerHitZones.ArcWeaponHit(Rifle, height)!;

        PlayerDamageOutcome outcome = session.Raid.ApplyArcBullet(Bullet(session, 3, 0x7777, default, default, default, height))!;

        Assert.Equal(expected.Damage[0].Amount * expected.BoneMultiplier, outcome.HealthDealt, 1e-9);
        Assert.EndsWith($"hit by wasp 3 on {zone} with Blunt 2.5 (dominant Blunt): raw 2.5 health 100 -> {outcome.CurrentHealth:0.###} shield 0 -> 0 durability -0",
            Assert.Single(session.Raid.PlayerDamage.Events), StringComparison.Ordinal);
        PlayerHitReport report = Assert.Single(session.Member.Hits.Since(0));
        Assert.Equal((outcome, zone == ArmorZone.Head, 0x7777UL, (int?)3), (report.Outcome, report.Headshot, report.Source.Instigator, report.Source.Arc));
        Assert.Equal(Rifle.Ability.ProjectileClass, report.Source.ProjectileClass);
    }

    [Fact]
    public void A_bullet_lands_on_no_one_once_its_target_left_the_raid()
    {
        ScriptedPlayer session = new();
        session.Possess();
        session.Settle(30, 100);
        Assert.Null(session.Raid.ApplyArcBullet(Bullet(session, 0, 0x7777, default, default, default, 0.5) with { Target = session.Player.AiTarget + 1 }));

        session.Worlds.Leave(session.Raid.MatchId, [42]);
        Assert.Null(session.Raid.ApplyArcBullet(Bullet(session, 0, 0x7777, default, default, default, 0.5)));
        Assert.Equal(session.Member.Vitals.MaxHealth, session.Member.Vitals.Health);
        Assert.Equal(0, session.Member.Hits.End);
        Assert.Empty(session.Raid.PlayerDamage.Events);
    }

    [Fact]
    public void Each_hit_shows_the_hit_player_its_reaction_damage_health_cue_and_shield_in_order_and_the_breaking_hit_the_shield_break()
    {
        ScriptedPlayer session = new(loadout: ShieldTests.WithShield());
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Wasp, at with { X = at.X + 800, Z = at.Z + 300 }, default)!;
        Assert.Equal(AdminRefusal.None, session.Operator.ForceArcAlertness(arc.Index, ArcAiState.Idle, null));
        // An ARC getting ready near the player names the projectile to the client.
        session.Raid.Arcs.FireLog(arc).Add(new ArcActivationMessage(time, new ProceduralActivationCall(WaspRifle.CapabilityId, 5, 1)));
        (frame, time) = Stand(session, frame, time, at, 3);
        Assert.True(session.Channels.HasArc(arc.Index));
        WorldPlayer player = session.Player;
        NetObjectReference wasp = new(arc.Guid);
        NetObjectReference causer = new(session.Raid.ArcProjectiles.Default(Rifle.Ability.ProjectileClass));
        Vector3D muzzle = new(at.X + 760, at.Y + 20, at.Z + 290);
        Vector3D impact = new(at.X + 35, at.Y, at.Z + 100);
        Vector3D normal = new(1, 0, 0);

        session.Sent.Clear();
        PlayerDamageOutcome first = session.Raid.ApplyArcBullet(Bullet(session, arc.Index, arc.Guid, muzzle, impact, normal, 0.5))!;
        Assert.Equal((2.5, 1.5, 98.5, 37.5), (first.RawDamage, first.HealthDealt, first.CurrentHealth, first.CurrentShieldHealth));
        (frame, time) = Stand(session, frame, time, at, 0.3);

        List<(ChannelBunch Bunch, StableSubobjectContent Content)> sent = VitalsBunches(session);
        Assert.Equal([player.Health, CharacterSet(player), player.AbilitySystem, player.Health], sent.Select(entry => entry.Content.Guid));
        Assert.Equal([true, true, false, true], sent.Select(entry => entry.Bunch.Sequence is not null));
        HitReactCall react = new(HitReactCall.HitNormalOf(new Vector3D(impact.X - muzzle.X, impact.Y - muzzle.Y, impact.Z - muzzle.Z)), causer, 1.5, false,
            TestGameData.Raid.Data.Names.BulletDamageTag, true);
        DamageTakenCall damage = new(wasp, causer, 2.5f, 1.5f, ArcDamageType.Blunt, 98.5f, 100f, muzzle, impact, normal);
        Assert.Equal(Hex(HealthComponentCalls.Block([react.ToPayload(), damage.ToPayload()])), Hex(sent[0].Content.Content));
        Assert.Equal(Hex(Health(98.5f)), Hex(sent[1].Content.Content));
        Assert.Equal(89, sent[1].Content.Content.PayloadBits);
        GameplayCueExecutedCall cue = new(TestGameData.Raid.Data.Names.BulletDamageTag, new GameplayCueParameters(0.015f, 0, impact, default, wasp, [0]));
        Assert.Equal(Hex(cue.ToBlock()), Hex(sent[2].Content.Content));
        Assert.Equal(Hex(ShieldHealth(37.5)), Hex(sent[3].Content.Content));
        Assert.Equal(81, sent[3].Content.Content.PayloadBits);

        // Fourteen hits between two services go out together; the sixteenth breaks the shield.
        for (int hit = 0; hit < 14; hit++)
        {
            session.Raid.ApplyArcBullet(Bullet(session, arc.Index, arc.Guid, muzzle, impact, normal, 0.5));
        }

        (frame, time) = Stand(session, frame, time, at, 0.3);
        session.Sent.Clear();
        PlayerDamageOutcome breaking = session.Raid.ApplyArcBullet(Bullet(session, arc.Index, arc.Guid, muzzle, impact, normal, 0.5))!;
        Assert.True(breaking.ShieldBroke);
        Stand(session, frame, time, at, 0.3);
        sent = VitalsBunches(session);
        Assert.Equal([player.Health, CharacterSet(player), player.AbilitySystem, player.Health], sent.Select(entry => entry.Content.Guid));
        Assert.Equal(Hex(Health(76f)), Hex(sent[1].Content.Content));
        ActorContentBlock broke = WorldState.Merge(ShieldHealth(0), HealthComponentCalls.Block([new ArmorBreakCall(wasp).ToPayload()]));
        Assert.Equal(Hex(broke), Hex(sent[3].Content.Content));
        Assert.Equal(76, session.Member.Vitals.Health, 1e-9);
    }

    [Fact]
    public void A_hit_that_takes_the_shields_last_durability_breaks_it_with_the_charge_it_had_left()
    {
        ScriptedPlayer session = new(loadout: ShieldTests.WithShield());
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        PlayerVitals vitals = session.Member.Vitals;
        Assert.True(vitals.WearShield(session.Member.Inventory.Shield!.Durability - 0.005));
        (frame, time) = Stand(session, frame, time, at, 0.3);
        Assert.Equal(40, vitals.Shield.Health);

        session.Sent.Clear();
        Assert.Equal(AdminRefusal.None, session.Channels.Damage(5, ArcDamageType.Blunt, out PlayerDamageOutcome? outcome));
        Assert.True(outcome!.ShieldBroke);
        // The charge that goes with the shield is no damage of the hit.
        Assert.Equal((40.0, 0.0, 35.0, 5.0), (outcome.PreviousShieldHealth, outcome.CurrentShieldHealth, outcome.ShieldHealthForfeited, outcome.ShieldDamage));
        Assert.Equal(0.005, outcome.DurabilityLost, 1e-9);
        Assert.Equal(default, vitals.Shield);
        Stand(session, frame, time, at, 0.3);

        ActorContentBlock gone = s_codec.Encode(new PropertyLayout(GameReplication.Catalog, ClassPaths.HealthComponent), new Dictionary<string, object?>
        {
            [$"{PropertyNames.Armor}.{PropertyNames.Health}"] = 0.0,
            [$"{PropertyNames.Armor}.{PropertyNames.CurrentMaxArmor}"] = 0.0,
        });
        ActorContentBlock broke = WorldState.Merge(gone, HealthComponentCalls.Block([new ArmorBreakCall(NetObjectReference.None).ToPayload()]));
        Assert.Equal(Hex(broke), Hex(VitalsBunches(session)[^1].Content.Content));

        // Broken already, it does not break again.
        Assert.Equal(AdminRefusal.None, session.Channels.Damage(5, ArcDamageType.Blunt, out outcome));
        Assert.False(outcome!.ShieldBroke);
    }

    [Fact]
    public void Operator_damage_shows_a_hit_from_no_one_and_healing_only_the_health()
    {
        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout());
        Vector3D at = session.Member.Spawn.Location;
        (uint frame, double time) = Ready(session, at);
        WorldPlayer player = session.Player;

        session.Sent.Clear();
        Assert.Equal(AdminRefusal.None, session.Channels.Damage(99, ArcDamageType.ArmorBypass, out PlayerDamageOutcome? outcome));
        Assert.Equal(1, outcome!.CurrentHealth);
        (frame, time) = Stand(session, frame, time, at, 0.3);

        List<(ChannelBunch Bunch, StableSubobjectContent Content)> sent = VitalsBunches(session);
        Assert.Equal([player.Health, CharacterSet(player), player.AbilitySystem], sent.Select(entry => entry.Content.Guid));
        IReadOnlyList<ActorFieldPayload> calls = HealthComponentCalls.ReadBlock(sent[0].Content.Content);
        HitReactCall react = HitReactCall.Read(calls[0], TestGameData.Raid.Data.GameplayTags.NetIndexBits);
        DamageTakenCall damage = DamageTakenCall.Read(calls[1]);
        Assert.Equal((0UL, 99.0, (sbyte)0), (react.CausedBy.Guid, react.Damage, react.HitNormal.X));
        Assert.Equal((0UL, 0UL, 1f, 100f, 99f, ArcDamageType.ArmorBypass), (damage.DamageInstigatorActor.Guid, damage.DamageCauserActor.Guid, damage.CurrentHealth,
            damage.PreviousHealth, damage.PhysicalDamageDealt, damage.DamageType));
        Assert.True(Distance(at, damage.AttackOrigin) < 1);
        Assert.Equal(damage.AttackOrigin, damage.ImpactLocation);
        Assert.Equal(Hex(Health(1f)), Hex(sent[1].Content.Content));
        BitReader cues = new(sent[2].Content.Content.Payload, sent[2].Content.Content.PayloadBits);
        GameplayCueExecutedCall cue = GameplayCueExecutedCall.Read(ActorFieldPayload.Read(cues, GameplayCueExecutedCall.FieldCount), TestGameData.Raid.Data.GameplayTags.NetIndexBits);
        Assert.Equal(0, cues.Remaining);
        Assert.Equal((0UL, 0.99f), (cue.Parameters.Instigator.Guid, cue.Parameters.NormalizedMagnitude));

        // Healing sends the health alone.
        session.Sent.Clear();
        Assert.Equal(AdminRefusal.None, session.Channels.Heal(null, out double healed, out _));
        Assert.Equal(99, healed);
        Stand(session, frame, time, at, 0.3);
        sent = VitalsBunches(session);
        Assert.Equal([CharacterSet(player)], sent.Select(entry => entry.Content.Guid));
        Assert.Equal(Hex(Health(100f)), Hex(sent[0].Content.Content));
    }

    [Fact]
    public void Other_players_see_the_hit_reaction_on_the_character_once_its_health_component_is_named()
    {
        ScriptedPlayer first = new();
        ScriptedPlayer second = new(first, 43);
        first.Possess();
        second.Possess();
        (_, double at) = first.Settle(30, 101);
        (uint frame, at) = second.Settle(30, at);
        second.Input(frame, frame + 3, position: second.Member.Spawn.Location with { X = second.Member.Spawn.Location.X + 50 });
        at += 20;
        for (int step = 0; step < 10; step++)
        {
            first.Service(at += 0.1);
        }

        int pawnChannel = first.Sent.Single(bunch => bunch is { Opened: true, MustBeMapped: true } && Spawned(bunch) == second.Player.Pawn).Channel;
        first.Sent.Clear();
        Assert.Equal(AdminRefusal.None, second.Channels.Damage(10, ArcDamageType.Blunt, out _));
        for (int step = 0; step < 3; step++)
        {
            first.Service(at += 0.1);
        }

        ChannelBunch naming = Assert.Single(first.Sent, bunch => bunch.PackageExports && ObjectExports.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Roots.Contains(second.Player.Health));
        // Besides the hit reaction, the character's health goes to every client in its attribute set.
        ChannelBunch reaction = Assert.Single(first.Sent, bunch => bunch.Channel == pawnChannel && !bunch.Opened && (bunch.Payload[0] & 2) == 0
            && StableSubobjectContent.Read(new BitReader(bunch.Payload, bunch.PayloadBits)).Guid == second.Player.Health);
        Assert.True(first.Sent.IndexOf(naming) < first.Sent.IndexOf(reaction));
        Assert.NotNull(reaction.Sequence);
        StableSubobjectContent content = StableSubobjectContent.Read(new BitReader(reaction.Payload, reaction.PayloadBits));
        Assert.Contains(first.Sent, bunch => bunch.Channel == pawnChannel
            && bunch.Payload.AsSpan().SequenceEqual(Bunches.Actor(pawnChannel, second.Raid.State.ObservedAttributesContent(second.Player, HealthAttributes.Of(second.Member.Vitals),
                HealthAttributes.Of(second.Member.Vitals) with { Health = (float)second.Member.Vitals.MaxHealth }).Write).Payload));
        HitReactCall react = HitReactCall.Read(Assert.Single(HealthComponentCalls.ReadBlock(content.Content)), TestGameData.Raid.Data.GameplayTags.NetIndexBits);
        Assert.Equal((10.0, 0UL, true, (NetGameplayTag?)TestGameData.Raid.Data.Names.BulletDamageTag), (react.Damage, react.CausedBy.Guid, react.SkipLocalCauser, react.DamageTypeTag));
    }

    // The raid's ARCs perceiving the listed players, with a wasp placed by hand facing along X; bullets that land are kept
    // with the raid clock they landed at; run advances the clock a frame at a time for some seconds.
    private static (WorldArcs Arcs, WorldArc Arc, List<ArcSensedPlayer> Players, List<(ArcBulletHit Hit, double At)> Landed, Action<double> Run) Raid(
        ArcShootingProfile? profile = null)
    {
        List<ArcSensedPlayer> players = [];
        List<(ArcBulletHit, double)> landed = [];
        double now = 0;
        WorldArcs arcs = new ArcYard
        {
            Moves = false,
            Players = () => players,
            Change = shipped => shipped with { Profile = shipped.Profile with { Shooting = profile ?? shipped.Profile.Shooting } },
            BulletLanded = hit => landed.Add((hit, now)),
        }.Build();
        WorldArc arc = arcs.Spawn(Arcs.Wasp, s_wasp, default)!;
        int frame = 0;
        return (arcs, arc, players, landed, Run);

        void Run(double seconds)
        {
            for (int end = frame + (int)Math.Round(seconds / Step); frame < end;)
            {
                frame++;
                now = frame * Step;
                arcs.Advance(now);
            }
        }
    }

    private static ArcBulletHit Bullet(ScriptedPlayer session, int arc, ulong guid, Vector3D muzzle, Vector3D impact, Vector3D normal, double height) =>
        new(arc, Arcs.Wasp, guid, session.Player.AiTarget, Rifle, muzzle, impact, normal, height, 0);

    // The vitals bunches sent on the character's channel: those on its health component, its character attribute set and its
    // ability system.
    private static List<(ChannelBunch Bunch, StableSubobjectContent Content)> VitalsBunches(ScriptedPlayer session)
    {
        WorldPlayer player = session.Player;
        ulong[] vitals = [player.Health, CharacterSet(player), player.AbilitySystem];
        return
        [
            .. session.Sent
                .Where(bunch => bunch is { Channel: PawnChannel, Opened: false, PackageExports: false } && (bunch.Payload[0] & 2) == 0)
                .Select(bunch => (Bunch: bunch, Content: StableSubobjectContent.Read(new BitReader(bunch.Payload, bunch.PayloadBits))))
                .Where(found => vitals.Contains(found.Content.Guid)),
        ];
    }

    private static ulong CharacterSet(WorldPlayer player) =>
        player.AttributeSets[CharacterDefaults.AttributeSets.Select(set => set.Class).ToList().IndexOf(ClassPaths.PioneerCharacterAttributeSet)];

    private static ActorContentBlock Health(float health) => s_codec.Encode(new PropertyLayout(GameReplication.Catalog, ClassPaths.PioneerCharacterAttributeSet),
        new Dictionary<string, object?>
        {
            [$"{PropertyNames.Health}.{PropertyNames.BaseValue}"] = health,
            [$"{PropertyNames.Health}.{PropertyNames.CurrentValue}"] = health,
        });

    private static ActorContentBlock ShieldHealth(double health) => s_codec.Encode(new PropertyLayout(GameReplication.Catalog, ClassPaths.HealthComponent),
        new Dictionary<string, object?> { [$"{PropertyNames.Armor}.{PropertyNames.Health}"] = health });

    private static (string Hex, long Bits, bool Layout) Hex(ActorContentBlock block) => (Convert.ToHexStringLower(block.Payload), block.PayloadBits, block.HasRepLayout);

    private static ulong Spawned(ChannelBunch bunch)
    {
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        MustMapGuids.Read(reader);
        return NetGuid.Read(reader);
    }

    private static double Distance(Vector3D a, Vector3D b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2));

    private static (uint Frame, double At) Ready(ScriptedPlayer session, Vector3D at)
    {
        session.Possess();
        (uint frame, double time) = session.Settle(30, 100, at);
        return Stand(session, frame, time, at, 16);
    }

    // Standing inputs at a place, each followed by a service 0.3 s later, for some seconds.
    private static (uint Frame, double At) Stand(ScriptedPlayer session, uint frame, double at, Vector3D position, double seconds)
    {
        for (double end = at + seconds; at < end; at += 0.3)
        {
            session.Input(frame, frame + 3, position: position);
            session.Service(at);
            frame += 3;
        }

        return (frame, at);
    }
}
