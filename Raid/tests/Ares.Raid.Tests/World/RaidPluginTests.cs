using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Plugins;
using Ares.Common.GameData;
using Ares.Common.Logging;
using Ares.Raid.World;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Players;
using Ares.Raid.World.Plugins;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;
using PveOnly;
using static Ares.Raid.Tests.World.FirearmRig;

namespace Ares.Raid.Tests.World;

/// <summary>What the code of plugins can do in a raid, and that a raid without a say of theirs stays as it is.</summary>
public sealed class RaidPluginTests : IDisposable
{
    private const string Incendiary = "DA_Item_AssaultRifle_LowTier_01_IncendiaryRounds";

    private readonly StringWriter _log = new();

    public void Dispose() => _log.Dispose();

    [Fact]
    public void A_plugin_that_overrides_every_hook_and_changes_nothing_leaves_a_raid_as_it_is()
    {
        ChangesNothing plugin = new();

        Assert.Equal(RaidSessionTests.ReferenceTrace, RaidSessionTests.PlayReference(new ScriptedPlayer(plugins: Plugins(plugin))));
        Assert.Equal(RaidSessionTests.PlayReference(new ScriptedPlayer(), ticks: true), RaidSessionTests.PlayReference(new ScriptedPlayer(plugins: Plugins(plugin)), ticks: true));

        // A hook that is added belongs into the plugin above too.
        MethodInfo[] hooks = [.. typeof(RaidPlugin).GetMethods().Where(method => method.IsVirtual && method.DeclaringType == typeof(RaidPlugin))];
        Assert.NotEmpty(hooks);
        Assert.All(hooks, hook => Assert.Equal(typeof(ChangesNothing), typeof(ChangesNothing).GetMethod(hook.Name)!.DeclaringType));
        Assert.Equal((1, 11), (plugin.Started, plugin.Ticks));
        Assert.Empty(_log.ToString());
    }

    [Fact]
    public void The_sample_is_loaded_and_keeps_players_from_hurting_each_other()
    {
        string folder = Path.Combine(Path.GetTempPath(), "ares-raid-plugins-" + Guid.NewGuid().ToString("N"));
        try
        {
            string installed = Path.Combine(folder, "pve-only");
            Directory.CreateDirectory(installed);
            foreach (string file in new[] { Path.GetFileName(typeof(PveOnlyPlugin).Assembly.Location), PluginManifest.FileName })
            {
                File.Copy(Path.Combine(AppContext.BaseDirectory, file), Path.Combine(installed, file));
            }

            RaidPlugins plugins = RaidPlugins.Load(InstalledPlugins.Load(folder, []), new JsonEventLog(_log));
            plugins.Start(TestGameData.Raid);
            Assert.Equal(["pve-only"], plugins.Ids);

            (ScriptedPlayer shooter, ScriptedPlayer victim) = Pair(plugins);
            Assert.Equal(0, shooter.Raid.ApplyPlayerBullet(Shot(shooter, victim))!.RawDamage);
            Assert.Empty(victim.Member.Burning.Burns);
            Assert.True(victim.Member.Vitals.IsFullHealth);

            // Not even with their own hands on a downed raider, and what they do to themselves still counts.
            Assert.False(KnocksOut(plugins));
            Assert.True(victim.Raid.CanHurt(victim.Member.Id, victim.Member));

            shooter.Worlds.Tick(shooter.Now);
            Assert.Contains("\"plugin\":\"pve-only\"", _log.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    public void Players_hurt_each_other_without_a_plugin_that_says_no(bool? answer)
    {
        RaidPlugins? plugins = answer is null ? null : Plugins(new Says(answer));
        (ScriptedPlayer shooter, ScriptedPlayer victim) = Pair(plugins);

        Assert.True(shooter.Raid.ApplyPlayerBullet(Shot(shooter, victim))!.RawDamage > 0);
        Assert.Single(victim.Member.Burning.Burns);
        Assert.True(KnocksOut(plugins));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void In_a_ceasefire_only_a_plugin_can_let_players_hurt_each_other(bool? answer, bool hurts)
    {
        // A query for any of one tag.
        GameplayTagQuery query = new([RoundConfigurationAssets.CeasefireContentTag], [0, 1, 1, 1, 0]);
        RoundConfiguration ceasefire = TestGameData.Raid.Map.Rounds[0] with { ContentQuery = query };
        (ScriptedPlayer shooter, ScriptedPlayer victim) = Pair(Plugins(new Says(answer)), ceasefire);
        Assert.True(shooter.Raid.Ceasefire);

        Assert.Equal(hurts, shooter.Raid.ApplyPlayerBullet(Shot(shooter, victim))!.RawDamage > 0);
        Assert.Equal(hurts, victim.Member.Burning.IsBurning);
        Assert.Equal(hurts, shooter.Raid.CanHurt(shooter.Member.Id, victim.Member));
        Assert.True(shooter.Raid.CanHurt(victim.Member.Id, victim.Member));

        // One who is not of the raid cannot be asked about.
        Assert.False(shooter.Raid.CanHurt(99, victim.Member));

        // The ceasefire alone keeps nobody from pushing another.
        Assert.Equal(answer != false, shooter.Raid.CanHinder(shooter.Member.Id, victim.Member));
    }

    [Theory]
    [InlineData(null, false, true)]
    [InlineData(false, false, false)]
    [InlineData(null, true, false)]
    [InlineData(true, true, true)]
    public void Tracker_Rounds_mark_only_whom_their_shooter_may_hurt(bool? answer, bool ceasefire, bool marks)
    {
        GameplayTagQuery query = new([RoundConfigurationAssets.CeasefireContentTag], [0, 1, 1, 1, 0]);
        RoundConfiguration? condition = ceasefire ? TestGameData.Raid.Map.Rounds[0] with { ContentQuery = query } : null;
        (ScriptedPlayer shooter, ScriptedPlayer victim) = Pair(Plugins(new Says(answer)), condition);
        BulletHit hit = TrackerRoundsTests.TrackerHit(shooter, BulletHitTarget.Player, victim.Player.Pawn, victim.Member.Spawn.Location, "spine_03", 10);

        Assert.NotNull(shooter.Raid.ApplyPlayerBullet(hit with { Victim = victim.Member.Id }));
        Assert.Equal(marks, victim.Member.IsTagged(shooter.Raid.WorldSeconds(hit.At)));
    }

    [Fact]
    public void PlaceArc_sets_and_holds_pose_and_rejects_invalid_calls()
    {
        (ScriptedPlayer player, _) = Pair(null);
        WorldArc arc = Assert.IsType<WorldArc>(player.Raid.Arcs.Spawn(Arcs.Wasp, new Vector3D(100, 200, 300), default));
        _ = player.Raid.Arcs.State(arc);

        Assert.False(player.Raid.PlaceArc(arc, new Vector3D(double.NaN, 0, 0), default));
        Assert.False(player.Raid.PlaceArc(arc, new Vector3D(0, 0, 0), new Rotator(0, double.PositiveInfinity, 0)));
        Assert.False(player.Raid.PlaceArc(arc with { Guid = arc.Guid + 1 }, new Vector3D(0, 0, 0), default));

        Vector3D target = new(1500, -2500, 800);
        Rotator rotation = new(15, 90, -30);
        Assert.True(player.Raid.PlaceArc(arc, target, rotation));

        ArcPose pose = player.Raid.Arcs.Pose(arc);
        Assert.Equal(target, pose.Location);
        Assert.Equal(rotation.Yaw * Math.PI / 180, pose.Yaw, 6);
        Assert.Equal(rotation.Pitch * Math.PI / 180, pose.Pitch, 6);
        Assert.Equal(rotation.Roll * Math.PI / 180, pose.Roll, 6);
        Assert.True(pose.Flying);

        player.Raid.Arcs.Advance(player.Raid.WorldSeconds(player.Now) + 1.0);
        Assert.Equal(target, player.Raid.Arcs.Pose(arc).Location);

        Vector3D nextTarget = new(1800, -2200, 950);
        Assert.True(player.Raid.PlaceArc(arc, nextTarget, new Rotator(0, 180, 0)));
        Assert.Equal(nextTarget, player.Raid.Arcs.Pose(arc).Location);

        Assert.Equal(1, player.Raid.Arcs.DespawnAll());
        Assert.False(player.Raid.PlaceArc(arc, target, rotation));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Mines_push_and_stun_others_unless_a_plugin_says_no(bool? answer, bool hinders)
    {
        JumpMineDefinition? pushing = TestGameData.Data.Items.JumpMines.FirstOrDefault(mine => mine.Burst.Push is not null);
        JumpMineDefinition? stunning = TestGameData.Data.Items.JumpMines.FirstOrDefault(mine => mine.Burst.Blast is { Damage: null, Effects.Count: > 0 });
        Assert.SkipWhen(pushing is null || stunning is null, "The game data has no mine that pushes or none that stuns.");
        (ScriptedPlayer shooter, ScriptedPlayer victim) = Pair(Plugins(new Says(answer)));
        (_, double at) = victim.Settle(30, 100);
        Vector3D feet = victim.Member.Spawn.Location;
        foreach (JumpMineDefinition kind in new[] { pushing, stunning })
        {
            Vector3D place = feet with { X = feet.X + 200 };
            RoundShooter owner = new(shooter.Member.Id, checked((uint)shooter.Player.Pawn), 0, place, false);
            RaidMine mine = shooter.Raid.Mines.Place(owner, new PlacedMine(kind, new DeployPlacement(place, default), 0), shooter.Raid.WorldSeconds(at));
            Pass(8, () => false);
            Assert.True(shooter.Raid.Mines.Hit(mine.Index, 1000, shooter.Member.Id, shooter.Raid.WorldSeconds(at)));
            Pass(40, () => shooter.Raid.Mines.All[mine.Index].Gone);
            Assert.True(shooter.Raid.Mines.All[mine.Index].Gone);
        }

        Assert.Equal(hinders, victim.Member.TakePush().Counts);
        Assert.Equal(hinders, victim.Member.Electrification.IsStunned(shooter.Raid.WorldSeconds(at)));
        Assert.True(shooter.Raid.CanHinder(victim.Member.Id, victim.Member));
        return;

        // Only the shooter's client is served, so that the push stays with the victim.
        void Pass(int steps, Func<bool> done)
        {
            for (int step = 0; step < steps && !done(); step++)
            {
                shooter.Service(at += 0.05);
            }
        }
    }

    [Fact]
    public void The_last_plugin_with_an_answer_wins_and_the_log_says_so_once()
    {
        (ScriptedPlayer shooter, ScriptedPlayer victim) = Pair(Plugins(new Says(false), new Says(true), new Says(null), new Throws()));

        Assert.True(shooter.Raid.CanHurt(shooter.Member.Id, victim.Member));
        Assert.True(shooter.Raid.CanHurt(shooter.Member.Id, victim.Member));

        string[] lines = _log.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.Contains("\"plugin\":\"Says-1\",\"hook\":\"CanHurt\",\"overruled_plugin\":\"Says-0\"", lines[0], StringComparison.Ordinal);
        Assert.Contains("\"plugin\":\"Throws-3\",\"hook\":\"CanHurt\"", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void Plugins_are_told_of_deaths_and_damaged_arcs()
    {
        ChangesNothing plugin = new();
        ScriptedPlayer session = new(plugins: Plugins(new Throws(), plugin));
        WorldArcs arcs = session.Raid.Arcs;
        WorldArc arc = arcs.Spawn(Arcs.Rocketeer, new Vector3D(0, 0, 30000), default)!;
        Assert.True(arcs.Kill(arc));
        Assert.True(session.Member.Vitals.Kill(PlayerDeathCause.Damage));

        Assert.True(Assert.Single(plugin.Damaged).Destroyed);
        Assert.Equal((session.Member, PlayerDeathCause.Damage), (Assert.Single(plugin.Died).Player, plugin.Died[0].Death.Cause));
        Assert.True(session.Member.Vitals.IsDead);
    }

    [Fact]
    public void Plugins_add_to_a_result_once_the_character_is_dead_and_never_change_the_rest_of_it()
    {
        ChangesNothing counts = new();
        JsonObject sent = new() { ["kills"] = 3 };
        JsonValue tooLarge = JsonValue.Create(new string('x', PluginResults.MaximumBytes));
        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout(), plugins: Plugins(new Throws(), new Sends(tooLarge), new Sends(sent), counts));
        session.Possess();
        string matchId = session.Raid.MatchId;
        session.Raid.Tick(session.Now);
        Assert.Empty(counts.Results);

        session.Worlds.Leave(matchId, [42]);
        PlayerRaidEnd without = session.Worlds.Result(matchId, 42)!;
        Assert.False(session.Worlds.HasFinalResult(matchId, 42));
        session.Raid.Tick(session.Now + 0.1);
        session.Raid.Tick(session.Now + 0.2);

        Assert.True(session.Worlds.HasFinalResult(matchId, 42));
        Assert.Equal([(session.Member, true)], counts.Results);
        PlayerRaidEnd result = session.Worlds.Result(matchId, 42)!;
        Assert.Equal(without, result with { Plugins = null });
        KeyValuePair<string, JsonElement> added = Assert.Single(result.Plugins!);
        Assert.Equal(("Sends-2", """{"kills":3}"""), (added.Key, added.Value.GetRawText()));
        Assert.Contains("\"plugin\":\"Sends-1\",\"hook\":\"ResultFor\"", _log.ToString(), StringComparison.Ordinal);
        Assert.Contains("the most is 4096", _log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_result_does_not_wait_long_for_plugins_and_not_at_all_without_them()
    {
        ScriptedPlayer hangs = new(plugins: Plugins(new ChangesNothing()));
        ScriptedPlayer without = new();
        Assert.All([hangs, without], session =>
        {
            session.Possess();
            session.Worlds.Leave(session.Raid.MatchId, [42]);
        });

        Assert.True(without.Worlds.HasFinalResult(without.Raid.MatchId, 42));
        Assert.False(hangs.Worlds.HasFinalResult(hangs.Raid.MatchId, 42));
        hangs.Now += 6;
        Assert.True(hangs.Worlds.HasFinalResult(hangs.Raid.MatchId, 42));
        Assert.Equal(RaidOutcomes.Lost, hangs.Worlds.Result(hangs.Raid.MatchId, 42)!.Outcome);
    }

    [Fact]
    public void What_a_plugin_throws_while_the_server_starts_names_it() =>
        Assert.StartsWith("plugin Throws-0: OnStarted threw InvalidOperationException: on purpose",
            Assert.Throws<PluginException>(() => Plugins(new Throws()).Start(TestGameData.Raid)).Message, StringComparison.Ordinal);

    [Fact]
    public void Damage_multiplier_scales_player_damage_and_ignores_invalid_values()
    {
        (ScriptedPlayer baseShooter, ScriptedPlayer baseVictim) = Pair(null);
        double baseline = baseShooter.Raid.ApplyPlayerBullet(Shot(baseShooter, baseVictim))!.RawDamage;
        Assert.True(baseline > 0);

        (ScriptedPlayer halfShooter, ScriptedPlayer halfVictim) = Pair(Plugins(new ScalesPlayerDamage(0.5)));
        Assert.Equal(baseline * 0.5, halfShooter.Raid.ApplyPlayerBullet(Shot(halfShooter, halfVictim))!.RawDamage, 6);

        (ScriptedPlayer zeroShooter, ScriptedPlayer zeroVictim) = Pair(Plugins(new ScalesPlayerDamage(0)));
        Assert.Equal(0, zeroShooter.Raid.ApplyPlayerBullet(Shot(zeroShooter, zeroVictim))!.RawDamage);
        Assert.True(zeroVictim.Member.Vitals.IsFullHealth);

        (ScriptedPlayer negShooter, ScriptedPlayer negVictim) = Pair(Plugins(new ScalesPlayerDamage(-1)));
        Assert.Equal(baseline, negShooter.Raid.ApplyPlayerBullet(Shot(negShooter, negVictim))!.RawDamage, 6);

        (ScriptedPlayer nanShooter, ScriptedPlayer nanVictim) = Pair(Plugins(new ScalesPlayerDamage(double.NaN)));
        Assert.Equal(baseline, nanShooter.Raid.ApplyPlayerBullet(Shot(nanShooter, nanVictim))!.RawDamage, 6);
    }

    [Fact]
    public void Arc_damage_multiplier_scales_bullet_damage_to_arcs_and_zero_skips_the_hit()
    {
        double baseline = ShotOnArc(null, out int baseHits);
        Assert.Equal(1, baseHits);
        Assert.True(baseline > 0);

        double doubled = ShotOnArc(Plugins(new ScalesArcDamage(2)), out int doubledHits);
        Assert.Equal(1, doubledHits);
        Assert.Equal(baseline * 2, doubled, 6);

        double zero = ShotOnArc(Plugins(new ScalesArcDamage(0)), out int zeroHits);
        Assert.Equal(0, zeroHits);
        Assert.Equal(0, zero);
        return;

        static double ShotOnArc(RaidPlugins? plugins, out int hits)
        {
            ScriptedPlayer session = new(loadout: Loadout(Incendiary, 60), plugins: plugins);
            session.Possess();
            WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Rocketeer, new Vector3D(0, 0, 30000), default)!;
            double before = session.Raid.Arcs.Health(arc)!.FrameHealth;
            FiredShot shot = InHand(Armed(Incendiary, 20).Inventory)!;
            string bone = session.Raid.Arcs.Health(arc)!.Model.Parts[session.Raid.Arcs.Health(arc)!.Model.FramePartId].Bone;
            session.Raid.Arcs.Shoot(arc, bone, shot, 1000, new Vector3D(0, 0, 30000), checked((uint)session.Player.Pawn));
            hits = session.Raid.Arcs.DamageCounts.Hits;
            return before - session.Raid.Arcs.Health(arc)!.FrameHealth;
        }
    }

    [Fact]
    public void Arc_damage_multiplier_scales_blades_and_blasts_and_says_who_attacks()
    {
        (double blade, double blast) = Attacks(null);
        Assert.True(blade > 0);
        Assert.True(blast > 0);

        ScalesArcDamage doubles = new(2);
        (double doubledBlade, double doubledBlast) = Attacks(doubles);
        Assert.Equal(blade * 2, doubledBlade, 6);
        Assert.Equal(blast * 2, doubledBlast, 6);
        Assert.Equal([true, false], doubles.ByPlayer);

        Assert.Equal((0, 0), Attacks(new ScalesArcDamage(0)));
        return;

        // What a player's blade and a blast of nobody's take from a Rocketeer's frame.
        (double Blade, double Blast) Attacks(ScalesArcDamage? plugin)
        {
            ScriptedPlayer session = new(plugins: plugin is null ? null : Plugins(plugin));
            session.Possess();
            WorldArcs arcs = session.Raid.Arcs;
            Vector3D place = new(0, 0, 30000);
            WorldArc arc = arcs.Spawn(Arcs.Rocketeer, place, default)!;
            ArcHealth health = arcs.Health(arc)!;
            double whole = health.FrameHealth;
            arcs.Strike(arc.Index, 10, session.Member.Skills, place, new RoundShooter(session.Member.Id, checked((uint)session.Player.Pawn), 0, place, false), session.Now,
                partId: health.Model.FramePartId);
            double struck = health.FrameHealth;
            _ = arcs.Explode(new ArcExplosion(0, "Test", [], 0, false, "", 0, 0, "", 0, "", [new ArcAttackDamage(ArcDamageType.Explosive, 20)],
                new BlastArea("Area", 1000, [], false), []), place, new RoundShooter(0, 0, 0, place, true), session.Now);
            return (whole - struck, struck - health.FrameHealth);
        }
    }

    [Fact]
    public void Can_arc_target_false_stops_provoke_and_hearing_from_targeting_a_player()
    {
        ScriptedPlayer friendly = new(plugins: Plugins(new IgnoresArcTargets(false)));
        friendly.Possess();
        WorldArc arc = friendly.Raid.Arcs.Spawn(Arcs.Rocketeer, new Vector3D(0, 0, 30000), default)!;
        ulong target = friendly.Raid.State.FindPlayer(friendly.Member.Id)!.AiTarget;
        friendly.Raid.Arcs.Provoke(arc, target, friendly.Member.Spawn.Location, friendly.Now);
        friendly.Raid.Arcs.HearShot(target, new Vector3D(0, 0, 30000), 10, friendly.Now);
        Assert.Equal(0UL, friendly.Raid.Arcs.Target(arc));

        ScriptedPlayer hostile = new(plugins: Plugins(new IgnoresArcTargets(true)));
        hostile.Possess();
        WorldArc hostileArc = hostile.Raid.Arcs.Spawn(Arcs.Rocketeer, new Vector3D(0, 0, 30000), default)!;
        ulong hostileTarget = hostile.Raid.State.FindPlayer(hostile.Member.Id)!.AiTarget;
        hostile.Raid.Arcs.Provoke(hostileArc, hostileTarget, hostile.Member.Spawn.Location, hostile.Now);
        Assert.Equal(hostileTarget, hostile.Raid.Arcs.Target(hostileArc));
    }

    [Fact]
    public void Can_arc_target_arc_lets_an_arc_sense_and_target_another_arc()
    {
        ScriptedPlayer infight = new(plugins: Plugins(new ArcsFightEachOther(true)));
        infight.Possess();
        WorldArcs arcs = infight.Raid.Arcs;
        Vector3D origin = new(0, 0, 30000);
        WorldArc attacker = arcs.Spawn(Arcs.Rocketeer, origin, default)!;
        WorldArc target = arcs.Spawn(Arcs.Rocketeer, origin with { X = origin.X + 500 }, default)!;
        arcs.Advance(infight.Now + 1);
        Assert.Equal(target.Guid, arcs.Target(attacker));

        ScriptedPlayer peaceful = new(plugins: Plugins(new ArcsFightEachOther(false)));
        peaceful.Possess();
        WorldArcs peacefulArcs = peaceful.Raid.Arcs;
        WorldArc calmAttacker = peacefulArcs.Spawn(Arcs.Rocketeer, origin, default)!;
        _ = peacefulArcs.Spawn(Arcs.Rocketeer, origin with { X = origin.X + 500 }, default)!;
        peacefulArcs.Advance(peaceful.Now + 1);
        Assert.Equal(0UL, peacefulArcs.Target(calmAttacker));
    }

    [Fact]
    public void Should_arc_flee_is_called_for_ground_arc_in_combat_against_a_player()
    {
        ArcClass? roller = TestGameData.Raid.ArcBuilds.Keys.FirstOrDefault(arc => arc.Name.Contains("Pop", StringComparison.OrdinalIgnoreCase)
            || arc.Name.Contains("Fireball", StringComparison.OrdinalIgnoreCase)
            || arc.Name.Contains("Roller", StringComparison.OrdinalIgnoreCase));
        Assert.SkipWhen(roller is null, "The game data has no rolling ARC.");

        ArcsFleeFromPlayers fleePlugin = new(true);
        ScriptedPlayer session = new(plugins: Plugins(fleePlugin));
        session.Possess();
        WorldArcs arcs = session.Raid.Arcs;
        Vector3D place = session.Member.Spawn.Location with { X = session.Member.Spawn.Location.X + 400 };
        WorldArc arc = arcs.Spawn(roller, place, default)!;
        ulong playerTarget = session.Raid.State.FindPlayer(session.Member.Id)!.AiTarget;
        arcs.Provoke(arc, playerTarget, session.Member.Spawn.Location, session.Now);
        arcs.Advance(session.Now + 0.1);
        Assert.Contains(arc.Guid, fleePlugin.AskedFor);
    }

    [Fact]
    public void Change_loot_rules_can_disable_world_loot_rolls()
    {
        LootSpawnRules rules = LootSpawnRules.Of(TestGameData.Dam, TestGameData.Raid.LootSpawn);
        RaidWorld looted = new ScriptedPlayer(lootRules: rules, plugins: Plugins(new ScalesPlayerDamage(null))).Raid;
        Assert.NotEmpty(looted.Loot.Containers);
        Assert.NotEmpty(looted.LooseLoot.Placements);

        RaidWorld disabled = new ScriptedPlayer(lootRules: rules, plugins: Plugins(new DisablesLoot())).Raid;
        Assert.Empty(disabled.Loot.Containers);
        Assert.Empty(disabled.LooseLoot.Placements);
    }

    private RaidPlugins Plugins(params RaidPlugin[] plugins)
    {
        for (int place = 0; place < plugins.Length; place++)
        {
            plugins[place].Plugin = new NamedContext($"{plugins[place].GetType().Name}-{place}");
        }

        return new RaidPlugins(plugins, new JsonEventLog(_log));
    }

    private static (ScriptedPlayer Shooter, ScriptedPlayer Victim) Pair(RaidPlugins? plugins, RoundConfiguration? condition = null)
    {
        ScriptedPlayer shooter = new(loadout: Loadout(Incendiary, 60), condition: condition, plugins: plugins);
        shooter.Possess();
        ScriptedPlayer victim = new(shooter, 43);
        victim.Possess();
        return (shooter, victim);
    }

    // An incendiary round, which hurts and burns.
    private static BulletHit Shot(ScriptedPlayer shooter, ScriptedPlayer victim)
    {
        Vector3D at = victim.Member.Spawn.Location;
        HitResult result = new()
        {
            BlockingHit = true,
            Location = at,
            ImpactPoint = at,
            TraceStart = at with { X = at.X - 300 },
            TraceEnd = at with { X = at.X + 1000 },
            BoneName = new NetworkName("spine_03", 0),
        };
        return new BulletHit(shooter.Member.Id, FunctionNames.ServerHandleClientHitOnPawn, 1, BulletHitTarget.Player, victim.Player.Pawn, null, result, 19000, at, 0, victim.Member.Id)
        {
            Shot = InHand(Armed(Incendiary, 20).Inventory),
        };
    }

    // Whether a raider can start to knock out a downed one of another squad.
    private static bool KnocksOut(RaidPlugins? plugins)
    {
        (ScriptedPlayer victim, ScriptedPlayer attacker, double at) = KnockoutTests.Downed(plugins);
        ulong knockout = victim.Raid.State.DownedInteractionsOf(victim.Player).Knockout;
        uint frame = attacker.Channels.InputFrame!.Value;
        attacker.Input(frame, frame + 1, knockout, knockout, victim.Member.Motion!.Motion.Position);
        frame++;
        _ = KnockoutTests.Hold(victim, attacker, ref frame, at, 2);
        return victim.Member.Vitals.Knockout is not null;
    }

    private sealed class ChangesNothing : RaidPlugin
    {
        public int Started { get; private set; }

        public int Ticks { get; private set; }

        public List<(RaidPlayer Player, PlayerDeath Death)> Died { get; } = [];

        public List<ArcDamageTaken> Damaged { get; } = [];

        public override void OnStarted(RaidGameData gameData)
        {
        }

        public override void OnRaidStarted(RaidWorld raid) => Started++;

        public override void OnTick(RaidWorld raid, double now) => Ticks++;

        public override bool? CanHurt(RaidWorld raid, RaidPlayer attacker, RaidPlayer victim) => null;

        public override bool? CanArcTarget(RaidWorld raid, WorldArc arc, RaidPlayer player) => null;

        public override bool? CanArcTargetArc(RaidWorld raid, WorldArc attacker, WorldArc target) => null;

        public override bool? ShouldArcFlee(RaidWorld raid, WorldArc arc, RaidPlayer threat) => null;

        public override double? DamageMultiplier(RaidWorld raid, RaidPlayer? attacker, RaidPlayer victim) => null;

        public override double? ArcDamageMultiplier(RaidWorld raid, WorldArc arc, RaidPlayer? attacker) => null;

        public override LootSpawnRules ChangeLootRules(RaidWorld raid, LootSpawnRules rules) => rules;

        public override void OnPlayerDied(RaidWorld raid, RaidPlayer player, PlayerDeath death) => Died.Add((player, death));

        public override void OnArcDamaged(RaidWorld raid, ArcDamageTaken damage) => Damaged.Add(damage);

        public List<(RaidPlayer Player, bool Dead)> Results { get; } = [];

        public override JsonNode? ResultFor(RaidWorld raid, RaidPlayer player)
        {
            Results.Add((player, player.Vitals.IsDead));
            return null;
        }
    }

    private sealed class Sends(JsonNode value) : RaidPlugin
    {
        public override JsonNode ResultFor(RaidWorld raid, RaidPlayer player) => value;
    }

    private sealed class Says(bool? answer) : RaidPlugin
    {
        public override bool? CanHurt(RaidWorld raid, RaidPlayer attacker, RaidPlayer victim) => answer;
    }

    private sealed class IgnoresArcTargets(bool? answer) : RaidPlugin
    {
        public override bool? CanArcTarget(RaidWorld raid, WorldArc arc, RaidPlayer player) => answer;
    }

    private sealed class ArcsFightEachOther(bool? answer) : RaidPlugin
    {
        public override bool? CanArcTargetArc(RaidWorld raid, WorldArc attacker, WorldArc target) => answer;
    }

    private sealed class ArcsFleeFromPlayers(bool? answer) : RaidPlugin
    {
        public List<ulong> AskedFor { get; } = [];

        public override bool? ShouldArcFlee(RaidWorld raid, WorldArc arc, RaidPlayer threat)
        {
            AskedFor.Add(arc.Guid);
            return answer;
        }
    }

    private sealed class ScalesPlayerDamage(double? multiplier) : RaidPlugin
    {
        public override double? DamageMultiplier(RaidWorld raid, RaidPlayer? attacker, RaidPlayer victim) => multiplier;
    }

    private sealed class ScalesArcDamage(double? multiplier) : RaidPlugin
    {
        public List<bool> ByPlayer { get; } = [];

        public override double? ArcDamageMultiplier(RaidWorld raid, WorldArc arc, RaidPlayer? attacker)
        {
            ByPlayer.Add(attacker is not null);
            return multiplier;
        }
    }

    private sealed class DisablesLoot : RaidPlugin
    {
        public override LootSpawnRules ChangeLootRules(RaidWorld raid, LootSpawnRules rules) => rules.WithoutLoot();
    }

    private sealed class Throws : RaidPlugin
    {
        public override void OnStarted(RaidGameData gameData) => throw new InvalidOperationException("on purpose");

        public override bool? CanHurt(RaidWorld raid, RaidPlayer attacker, RaidPlayer victim) => throw new InvalidOperationException("on purpose");

        public override bool? CanArcTarget(RaidWorld raid, WorldArc arc, RaidPlayer player) => throw new InvalidOperationException("on purpose");

        public override bool? CanArcTargetArc(RaidWorld raid, WorldArc attacker, WorldArc target) => throw new InvalidOperationException("on purpose");

        public override bool? ShouldArcFlee(RaidWorld raid, WorldArc arc, RaidPlayer threat) => throw new InvalidOperationException("on purpose");

        public override double? DamageMultiplier(RaidWorld raid, RaidPlayer? attacker, RaidPlayer victim) => throw new InvalidOperationException("on purpose");

        public override double? ArcDamageMultiplier(RaidWorld raid, WorldArc arc, RaidPlayer? attacker) => throw new InvalidOperationException("on purpose");

        public override LootSpawnRules ChangeLootRules(RaidWorld raid, LootSpawnRules rules) => throw new InvalidOperationException("on purpose");

        public override void OnPlayerDied(RaidWorld raid, RaidPlayer player, PlayerDeath death) => throw new InvalidOperationException("on purpose");

        public override void OnArcDamaged(RaidWorld raid, ArcDamageTaken damage) => throw new InvalidOperationException("on purpose");

        public override JsonNode ResultFor(RaidWorld raid, RaidPlayer player) => throw new InvalidOperationException("on purpose");
    }

    private sealed class NamedContext(string id) : IPluginContext
    {
        public string Id => id;

        public void Log(string message)
        {
        }

        public T Settings<T>()
            where T : class => throw new NotSupportedException();
    }
}
