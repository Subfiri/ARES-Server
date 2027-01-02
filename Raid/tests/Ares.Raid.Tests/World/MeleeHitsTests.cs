using System.Numerics;
using Ares.Common.Game.Experience;
using Ares.Common.Game.Skills;
using Ares.Common.Maps;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Skills;

namespace Ares.Raid.Tests.World;

/// <summary>What the Raider Tool's attack hits and does.</summary>
public sealed class MeleeHitsTests
{
    private const double Damage = 25;
    private const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;

    // How far above the attacker's feet a Tick on the same floor is, in centimetres.
    private const double Height = 12;

    public static TheoryData<string> Kinds => [.. Arcs.All.Select(arc => arc.Name)];

    [Fact]
    public void An_attack_hits_an_arc_once_for_the_attacker()
    {
        ScriptedPlayer session = Raid();
        Vector3D feet = High(session);
        (WorldArc arc, ArcHealth health) = Arc(session, feet with { X = feet.X + 150, Z = feet.Z + 100 });
        int frame = health.Model.FramePartId;
        double full = health.Health[frame];
        double taken = Damage * (1 - TestGameData.Raid.ArcDamage.Resistance(health.Model.Parts[frame].ResistanceGroup, ArcDamageType.Melee));

        Strike(session, feet, startedAt: 1000);
        Strike(session, feet, startedAt: 1000);
        Assert.Equal(taken, full - health.Health[frame], 1e-3);
        Assert.Equal(checked((uint)session.Player.Pawn), health.LastInstigator);
        Assert.Equal(session.Player.AiTarget, session.Raid.Arcs.Target(arc));
        Assert.True(Earned(session, ExperienceCategory.DamageArc) > 0);

        // Named by the tool, which some quests ask for.
        Assert.Equal(TestGameData.Items.RaiderTool.AssetId, Assert.Single(session.Member.Journey.ArcHits).ItemAssetId);

        Strike(session, feet, startedAt: 2000);
        Assert.Equal(2 * taken, full - health.Health[frame], 1e-3);
    }

    [Fact]
    public void With_the_skill_for_it_an_attack_hurts_a_flying_arc_more()
    {
        CharacterSkillDefinition skill = PlayerSkillTests.Skill(GameNames.SkillTags.MeleeDamageToDrones);
        double plain = Taken();
        Assert.True(plain > 0);
        Assert.Equal(plain * skill.LevelValues[0], Taken(new SkillRank(skill.AssetId, 1)), 1e-3);
        Assert.Equal(plain * skill.LevelValues[^1], Taken(PlayerSkillTests.Highest(skill)), 1e-3);

        // An ARC on the ground takes no more.
        CharacterSkills skills = Raid(PlayerSkillTests.Highest(skill)).Member.Skills;
        Assert.Equal(Damage, SkilledCharacter.MeleeDamage(skills, Damage, flying: false));
        Assert.Equal(Damage * skill.LevelValues[^1], SkilledCharacter.MeleeDamage(skills, Damage, flying: true), 1e-9);
        return;

        static double Taken(params SkillRank[] skills)
        {
            ScriptedPlayer session = Raid(skills);
            Vector3D feet = High(session);
            (_, ArcHealth health) = Arc(session, feet with { X = feet.X + 150, Z = feet.Z + 100 });
            Assert.True(health.Model.CanFly);
            double full = health.Health[health.Model.FramePartId];
            Strike(session, feet, 1000);
            return full - health.Health[health.Model.FramePartId];
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Attacks_and_bashes_hurt_every_kind_of_arc(string kind)
    {
        ArcClass arc = Arcs.Find(kind)!;
        if ((arc == Arcs.FrigateCannon || arc == Arcs.Turbine || arc == Arcs.Reclaimer) && !TestGameData.Raid.ArcBuilds.ContainsKey(arc))
        {
            Assert.Skip($"The game data was extracted before it had the {arc.Name}");
        }

        SkillRank skill = PlayerSkillTests.Highest(PlayerSkillTests.Skill(GameNames.SkillTags.MeleeDamageToDrones));
        MeleeAttackDefinition bash = TestGameData.Items.Bashes.Values.First();
        (double swung, bool flies) = Taken(Damage, (session, feet) => Strike(session, feet, 1000));
        (double bashed, _) = Taken(bash.Damage, (session, feet) =>
        {
            // From above the character's centre down to the ARC.
            Vector3D way = new(100, 0, Height - 142);
            double length = Math.Sqrt((way.X * way.X) + (way.Z * way.Z));
            Assert.True(session.Raid.MeleeHits.Bash(session.Member, new BashStroke(bash, new Vector3D(way.X / length, 0, way.Z / length)), new MeleePose(feet, false, 0, 0)));
        });
        Assert.True(swung > 0 && bashed > 0);
        // Of those that stand, crawl, roll and walk none counts as flying, even in the air.
        Assert.False(flies && (arc == Arcs.Tick || arc == Arcs.Turret || arc == Arcs.Sentinel || arc == Arcs.Leaper || arc == Arcs.Bastion
            || arc == Arcs.Bombardier || arc == Arcs.Queen || arc == Arcs.Bully || arc == Arcs.Matriarch || arc == Arcs.FrigateCannon));
        return;

        (double Taken, bool Flies) Taken(double damage, Action<ScriptedPlayer, Vector3D> hit)
        {
            ScriptedPlayer session = Raid(skill);
            ArcHealth health = session.Raid.Arcs.Health(session.Raid.Arcs.Spawn(arc, High(session), default)!)!;
            // Some rise as they appear, so the attacker stands where the ARC is.
            ArcBlastBody arcBody = Assert.Single(session.Raid.Arcs.Bodies);
            Vector3D body = arcBody.Centre;
            Vector3D feet = new(body.X - 100, body.Y, body.Z - Height);
            int frame = health.Model.FramePartId;
            double[] before = [.. health.Health];
            hit(session, feet);
            double lost = before.Zip(health.Health, (was, now) => was - now).Sum();
            if (arcBody.Hull is null)
            {
                double full = before[frame];
                double dealt = SkilledCharacter.MeleeDamage(session.Member.Skills, damage, health.Model.CanFly)
                    * (1 - TestGameData.Raid.ArcDamage.Resistance(health.Model.Parts[frame].ResistanceGroup, ArcDamageType.Melee));
                Assert.Equal(Math.Min(full, dealt), full - health.Health[frame], 1e-3);
            }
            else
            {
                Assert.True(lost > 0);
            }

            Assert.Equal(checked((uint)session.Player.Pawn), health.LastInstigator);
            return (lost, health.Model.CanFly);
        }
    }

    [Fact]
    public void An_attack_on_a_hull_arc_damages_the_struck_part()
    {
        ScriptedPlayer session = Raid();
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Bastion, High(session), default)!;
        ArcHealth health = session.Raid.Arcs.Health(arc)!;
        ArcBlastBody arcBody = Assert.Single(session.Raid.Arcs.Bodies);
        Assert.NotNull(arcBody.Hull);
        Vector3D feet = new(arcBody.Centre.X - 100, arcBody.Centre.Y, arcBody.Centre.Z - Height);
        double[] before = [.. health.Health];

        Strike(session, feet, startedAt: 1000);

        int[] hurtParts = [.. Enumerable.Range(0, health.Health.Count).Where(part => health.Health[part] < before[part])];
        Assert.NotEmpty(hurtParts);
        Assert.Contains(hurtParts, part => part != health.Model.FramePartId);
    }

    [Fact]
    public void An_attack_reaches_only_what_is_in_front_and_follows_the_aim_as_far_as_it_allows()
    {
        ScriptedPlayer session = Raid();
        Vector3D feet = High(session);
        // Halfway up in front, a little within reach of an attack turned there.
        Arc(session, feet with { X = feet.X + 10000 });
        double away = (75 + 75 + Assert.Single(session.Raid.Arcs.Bodies).Radius - 10) * Math.Sqrt(0.5);
        (_, ArcHealth health) = Arc(session, feet with { X = feet.X + away, Z = feet.Z + 100 + away });

        // Level, turned around and down.
        Strike(session, feet, 1000);
        Strike(session, feet, 2000, yaw: Math.PI, pitch: Math.PI / 4);
        Strike(session, feet, 3000, pitch: -Math.PI / 4);
        Assert.Equal(health.Model.Parts[health.Model.FramePartId].MaxHealth, health.Health[health.Model.FramePartId]);

        // Aimed straight up, it still turns only halfway up.
        Strike(session, feet, 4000, pitch: Math.PI / 2);
        Assert.True(health.Health[health.Model.FramePartId] < health.Model.Parts[health.Model.FramePartId].MaxHealth);
    }

    [Theory]
    [InlineData(PlacementFlags.BlocksClimbable, 200, false, false)]
    [InlineData(PlacementFlags.BlocksPawn, 200, false, true)]
    // A wall the character looks over while it stands, but not while it crouches.
    [InlineData(PlacementFlags.BlocksClimbable, 75, false, true)]
    [InlineData(PlacementFlags.BlocksClimbable, 75, true, false)]
    public void An_attack_does_not_hit_through_a_wall(PlacementFlags flags, float wall, bool low, bool hits)
    {
        Vector3D feet = new(0, 0, 30000);
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        int cell = builder.AddCell("/Game/Cell", []);
        CollisionBody box = SyntheticMaps.Body("wall", boxes: [SyntheticMaps.Box(new Vector3(2, 1000, wall / 2))]);
        builder.AddPlacement(builder.AddBody(box), cell, SyntheticMaps.At(20, 0, feet.Z + (wall / 2)), flags);
        ScriptedPlayer session = new(collision: builder.Build());
        session.Possess();
        (_, ArcHealth health) = Arc(session, feet with { X = 150, Z = feet.Z + 100 });

        Strike(session, feet, 1000, low: low);

        Assert.Equal(hits, health.Health[health.Model.FramePartId] < health.Model.Parts[health.Model.FramePartId].MaxHealth);
    }

    [Fact]
    public void An_attack_hits_another_player_but_not_the_attacker()
    {
        ScriptedPlayer attacker = Raid();
        Vector3D feet = High(attacker);
        ScriptedPlayer victim = new(attacker, 43);
        victim.Possess();
        victim.Settle(30, 100, feet with { X = feet.X + 120 });
        attacker.Settle(30, 100, feet);

        Strike(attacker, feet, 1000);
        Strike(attacker, feet, 1000);

        PlayerHitReport hit = Assert.Single(victim.Member.Hits.Since(0));
        Assert.Equal(Damage, hit.Outcome.RawDamage);
        Assert.Equal((attacker.Player.Pawn, TestGameData.Data.Names.MeleeDamageTag), (hit.Source.Instigator, hit.Source.DamageTag));
        Assert.InRange(hit.Source.ImpactLocation.X - feet.X, 0, 120);
        Assert.Equal(0, attacker.Member.Hits.End);
    }

    [Fact]
    public void The_tool_s_attack_lands_from_the_client_s_input()
    {
        ScriptedPlayer session = new(loadout: WeaponTests.WithWeapons());
        session.Possess();
        Vector3D feet = session.Member.Spawn.Location;
        double now = 100;
        for (uint latest = 33; latest <= 39; latest += 3)
        {
            Step(latest - 3, latest, 0);
            session.AcknowledgeSent();
            session.Service(now += 0.05);
        }

        RaidInventory inventory = session.Member.Inventory;
        session.Equip(40, session.Player.HeldItems[inventory.Containers[inventory.Loadout].Items[InventoryBlackboard.MeleeSlot]!.Id], 1);
        for (uint latest = 42; latest <= 120; latest += 3)
        {
            Step(latest - 3, latest, Allowed);
        }

        // Around the character, so that the attack meets it whichever way it goes.
        (_, ArcHealth health) = Arc(session, feet with { Z = feet.Z + 150 });
        double full = health.Health[health.Model.FramePartId];
        Step(120, 121, Allowed | (1UL << WeaponProtocol.FirePressedBit) | (1UL << WeaponProtocol.FireDownBit));
        for (uint frame = 122; frame <= 135; frame++)
        {
            Step(frame - 1, frame, Allowed);
            Assert.Equal((GameNames.MeleeAttackTags.Forward, full), (session.Member.Weapons.Swing.Attack, health.Health[health.Model.FramePartId]));
        }

        for (uint frame = 136; frame <= 170; frame++)
        {
            Step(frame - 1, frame, Allowed);
        }

        double resistance = TestGameData.Raid.ArcDamage.Resistance(health.Model.Parts[health.Model.FramePartId].ResistanceGroup, ArcDamageType.Melee);
        Assert.Equal(Damage * (1 - resistance), full - health.Health[health.Model.FramePartId], 1e-3);
        return;

        void Step(uint from, uint to, ulong flags)
        {
            session.AcknowledgeSent();
            session.Input(from, to, position: feet, weaponFlags: flags);
            session.Service(now += 0.05);
        }
    }

    private static ScriptedPlayer Raid(params SkillRank[] skills)
    {
        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout() with { Skills = skills });
        session.Possess();
        return session;
    }

    // Well above the map, so that nothing of it is in the way.
    private static Vector3D High(ScriptedPlayer session)
    {
        Vector3D feet = session.Member.Spawn.Location;
        return new Vector3D(Math.Round(feet.X), Math.Round(feet.Y), 30000);
    }

    private static (WorldArc Arc, ArcHealth Health) Arc(ScriptedPlayer session, Vector3D at)
    {
        WorldArc arc = session.Raid.Arcs.Spawn(Arcs.Wasp, at, default)!;
        return (arc, session.Raid.Arcs.Health(arc)!);
    }

    private static int Earned(ScriptedPlayer session, ExperienceCategory category) =>
        session.Member.Experience.Report.Entries.FirstOrDefault(entry => entry.CategoryId == TestGameData.Raid.Experience.CategoryId(category)).Amount;

    // One tick of an attack that crosses in front of the character, at the height it turns around.
    private static void Strike(ScriptedPlayer session, Vector3D feet, long startedAt, double yaw = 0, double pitch = 0, bool low = false)
    {
        MeleeAttackDefinition attack = TestGameData.Data.Items.MeleeAttacksByClass[TestGameData.Items.RaiderTool.ItemClass].First();
        Assert.Equal((Damage, -45.0, 45.0), (attack.Damage, attack.MinimumPitch, attack.MaximumPitch));
        MeleeStroke stroke = new(attack, startedAt, new Vector3D(75, -40, 100), new Vector3D(75, 40, 100));
        session.Raid.MeleeHits.Land(session.Member, stroke, new MeleePose(feet, low, yaw, pitch));
    }
}
