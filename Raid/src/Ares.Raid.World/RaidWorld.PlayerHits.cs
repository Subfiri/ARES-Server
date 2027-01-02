using System.Globalization;
using Ares.Common.Game.Enemies;
using Ares.Common.Game.Players;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Raid.World.Plugins;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World;

/// <content>What the shots of players do to the ARCs and players around them.</content>
public sealed partial class RaidWorld
{
    /// <summary>
    /// Lands a player's bullet on another player's character (<see cref="BulletHitTarget.Player"/>): the damage of the
    /// shot over the distance from the shooter's character, on the zone and multiplier of the hit bone
    /// (<see cref="PlayerHitZones.ShotHit"/>), through the victim's shield and the player damage rules
    /// (<see cref="PlayerDamage"/>). Squadmates hurt each other like anyone else. A victim who left the raid, left it with an
    /// elevator or vanished takes nothing, and neither does anyone from a shooter without a firearm or a gun that deals no
    /// damage. A shot that hits the item in its victim's hands hurts nobody, and takes power from a Powered Descender in use
    /// (<see cref="RaidWeapons.HitDescender"/>).
    /// </summary>
    /// <param name="hit">The accepted bullet hit on a player.</param>
    /// <returns>What the hit did; null when it landed on no one or its gun deals no damage.</returns>
    public PlayerDamageOutcome? ApplyPlayerBullet(BulletHit hit)
    {
        ArgumentNullException.ThrowIfNull(hit);
        if (Player(hit.Victim) is not { Left: false, Departed: false, Vanished: false } victim || Shooter(hit) is not { } who
            || hit.Shot is not { Damage: { Damage.Physical: > 0 } damage } shot)
        {
            return null;
        }

        Vector3D origin = who.Location ?? hit.TraceStart;
        double distance = (Double3.From(hit.ImpactPoint) - Double3.From(origin)).Length();
        double falloff = ArcDamageCalculator.Falloff(GameData.ArcDamage, damage, distance);
        if (IsItem(hit.Hit.BoneName.Text))
        {
            // On the shooter's screen the item may still be in use for a moment after it is not.
            if (victim is { Sheltered: false, Invulnerable: false } && CanHurt(hit.Shooter, victim))
            {
                victim.Weapons.HitDescender(damage.Damage.Physical * falloff);
            }

            return null;
        }

        PlayerHit playerHit = GameData.PlayerHitZones.ShotHit(damage, hit.Hit.BoneName.Text, falloff);
        PlayerHitSource shown = new(who.Pawn, null, null, origin, hit.ImpactPoint, hit.Hit.ImpactNormal, GameData.Data.Names.BulletDamageTag) { Item = shot.Firearm };
        Ignite(victim, hit.Shooter, shot, shown);
        MarkTagged(victim, hit.Shooter, shot, hit);
        return PlayerDamage.Apply(victim, playerHit, string.Create(CultureInfo.InvariantCulture, $"player {hit.Shooter} ({shot.Firearm})"), shown,
            attacker: hit.Shooter, bone: hit.Hit.BoneName.Text);
    }

    // Whether a hit on a player's character is one on the item they use.
    private static bool IsItem(string bone) => bone.Equals(PoweredDescender.ItemBone, StringComparison.OrdinalIgnoreCase);

    // Lands a bullet that hit neither an ARC nor a player on what else can take damage: a mine, a trap, a barricade, a lure, a weak point, a
    // missile, a wall of ice, a shield or the raider on the roof.
    private void HitDevice(BulletHit hit)
    {
        // A missile has a single point of health, so any shot that hurts will do.
        if (hit.Shot is { Damage.Damage.Physical: > 0 })
        {
            Arcs.ShootableMissile(hit.Actor)?.Shoot();
        }

        HitMine(hit);
        HitArcMine(hit);
        HitTrap(hit);
        HurtBarricade(hit);
        HurtLure(hit);
        HitBuriedMine(hit);
        HurtWeakPoint(hit);
        HurtWall(hit);
        HurtShield(hit);
        HurtShipWeakPoint(hit);
        HurtRoofRaider(hit);
    }

    /// <summary>What a client's hit on an object landed on.</summary>
    /// <param name="shooter">The shooting player's id, who cannot hit themself.</param>
    /// <param name="actor">The object's network id; 0 for none.</param>
    /// <returns>The ARC, or the user id of the other player whose character it is; neither when it is anything else.</returns>
    internal (WorldArc? Arc, long Victim) HitBody(long shooter, ulong actor)
    {
        WorldArc? arc = actor == 0 ? null : Arcs.All.FirstOrDefault(candidate => candidate.Guid == actor);
        return (arc, arc is not null || actor == 0 ? 0 : Players.FirstOrDefault(other => other.Id != shooter && State.FindPlayer(other.Id)?.Pawn == actor)?.Id ?? 0);
    }

    // What the bullet hits' reactions know of the shooter: the character's id, where the character is and the component
    // ARCs target.
    private ArcShooter? Shooter(BulletHit hit)
    {
        if (Player(hit.Shooter) is not { } player)
        {
            return null;
        }

        WorldPlayer? world = State.FindPlayer(player.Id);
        return new ArcShooter(world?.Pawn ?? 0, player.Motion?.Motion.Position, world?.AiTarget ?? 0, player.Vanished)
        {
            Weapons = player.Weapons,
        };
    }

    /// <summary>
    /// Whether a player may hurt another one, with whatever: hits, fire and knockouts all ask here. A plugin has the say
    /// (<see cref="RaidPlugin.CanHurt"/>), and else nobody may in a ceasefire. Everybody can hurt themselves.
    /// </summary>
    /// <param name="attacker">The user id of the player who would hurt.</param>
    /// <param name="victim">The player who would be hurt.</param>
    /// <returns>Whether they may.</returns>
    internal bool CanHurt(long attacker, RaidPlayer victim) =>
        attacker == victim.Id || ((Player(attacker) is { } by ? Plugins.CanHurt(this, by, victim) : null) ?? !Ceasefire);

    /// <summary>
    /// Whether what a player does may push or stun another one, which does not hurt by itself: only a plugin that does not let
    /// them hurt the other one (<see cref="RaidPlugin.CanHurt"/>) stops it, and a ceasefire does not.
    /// </summary>
    /// <param name="attacker">The user id of the player who would push or stun; 0 for nobody.</param>
    /// <param name="victim">The player who would be pushed or stunned.</param>
    /// <returns>Whether they may.</returns>
    internal bool CanHinder(long attacker, RaidPlayer victim) =>
        attacker == victim.Id || Player(attacker) is not { } by || Plugins.CanHurt(this, by, victim) != false;

    /// <summary>The fire of the players' sprays that burn. Called on the game loop only.</summary>
    public FlameSprays FlameSprays => field ??= new FlameSprays(this);

    // Sets a player on fire when the shot that hit them does.
    private void Ignite(RaidPlayer victim, long shooter, FiredShot shot, PlayerHitSource shown)
    {
        if (shot.Burn is not { } burn || !CanHurt(shooter, victim))
        {
            return;
        }

        string fire = string.Create(CultureInfo.InvariantCulture, $"player {shooter} ({shot.Firearm} fire)");
        BurnSource source = new(fire, shown with { DamageTag = GameData.Data.Names.ThermalDamageTag })
        {
            Attacker = shooter,
        };
        _ = victim.Burning.Apply(burn, source, WorldSeconds(Clock()));
    }

    // Marks a player when hit by a firearm with Tracker Rounds (TaggingTime > 0) and queues Client_AddTag on the shooter's TaggingComponent.
    private void MarkTagged(RaidPlayer victim, long shooterId, FiredShot shot, BulletHit hit)
    {
        if (Ceasefire || shot.Stats.TaggingSeconds <= 0 || !CanHurt(shooterId, victim))
        {
            return;
        }

        double worldNow = WorldSeconds(hit.At);
        _ = victim.MarkTagged(shot.Stats.TaggingSeconds, worldNow);
        if (Player(shooterId) is not { } shooter || State.FindPlayer(victim.Id) is not { } victimWorld)
        {
            return;
        }

        Vector3D location = victim.Motion?.Motion.Position ?? hit.ImpactPoint;
        Rotator facing = new(0, double.RadiansToDegrees(victim.Motion?.Motion.Yaw ?? 0), 0);
        shooter.MarkTargetTagged(victimWorld.Pawn, victim.Id, arc: null, OffsetOn(location, facing, hit), location, shot.Stats.TaggingSeconds, worldNow);
    }

    // Queues Client_AddTag on the shooter's TaggingComponent when an ARC is hit by Tracker Rounds (TaggingTime > 0).
    private void TagArcForShooter(BulletHit hit)
    {
        if (hit is not { Arc: { } arc, Shot: { Stats.TaggingSeconds: > 0 } shot } || Player(hit.Shooter) is not { } shooter)
        {
            return;
        }

        ArcPose pose = Arcs.ShownPose(arc);
        Rotator facing = new(double.RadiansToDegrees(pose.Pitch), double.RadiansToDegrees(pose.Yaw), double.RadiansToDegrees(pose.Roll));
        shooter.MarkTargetTagged(arc.Guid, victimPlayerId: 0, arc, OffsetOn(pose.Location, facing, hit), pose.Location, shot.Stats.TaggingSeconds, WorldSeconds(hit.At));
    }

    // Where a bullet hit a target, seen from the target's place and the way it faces.
    private static Vector3D OffsetOn(Vector3D place, Rotator facing, BulletHit hit) =>
        facing.Unrotate((Double3.From(hit.ImpactPoint) - Double3.From(place)).ToVector3D());

    // The pellets of a player's energy shotgun hit ARCs, players, weak points, walls of ice, traps and shields: a bullet hit for each of them. The client says how
    // far the pellets went, not their directions, so a hit lies on the shot's middle line. The parts of one body it names
    // share the full damage of the shot.
    private void Strike(RaidPlayer player, PelletStrike strike)
    {
        Dictionary<ulong, int> landed = [];
        foreach (PelletTarget target in strike.Hits.Targets)
        {
            (WorldArc? arc, long victim) = HitBody(player.Id, target.Actor);
            int before = landed.GetValueOrDefault(target.Actor);
            BulletHitTarget? body = arc is not null ? BulletHitTarget.Arc
                : victim != 0 ? BulletHitTarget.Player
                : IsWeakPoint(target.Actor) || IsIceWall(target.Actor) || IsShipShield(target.Actor) || IsShipWeakPoint(target.Actor) || IsRoofRaider(target.Actor)
                    || BarricadeOf(target.Actor) is not null || TrapOf(target.Actor, interaction: false) is not null || Arcs.ShootableMissile(target.Actor) is not null || Arcs.MineOf(target.Actor) is not null ? BulletHitTarget.World
                : null;
            if (body is not { } struck || strike.Shot.Together(target.Pellets, before) is not { } shot)
            {
                continue;
            }

            landed[target.Actor] = before + target.Pellets;
            string? bone = target.Part is not { } part ? null
                : arc is not null ? Arcs.Health(arc)?.Model.Parts.ElementAtOrDefault(part)?.Bone
                : part == PelletHits.ItemPart ? PoweredDescender.ItemBone : GameData.PlayerHitZones.BoneName(part);
            Double3 from = Double3.From(strike.Aim.From);
            Double3 direction = Double3.From(strike.Aim.Direction);
            Vector3D at = (from + (direction * (target.Distance * strike.Range))).ToVector3D();
            HitResult hit = new()
            {
                BlockingHit = true,
                Location = at,
                ImpactPoint = at,
                ImpactNormal = (direction * -1).ToVector3D(),
                TraceStart = strike.Aim.From,
                TraceEnd = (from + (direction * strike.Range)).ToVector3D(),
                HitObject = ActorInstanceHandle.Of(target.Actor),
                BoneName = new NetworkName(bone ?? "", 0),
            };
            BulletHits.Add(new BulletHit(player.Id, nameof(PelletHits), strike.Shot.FirstProjectile, struck, target.Actor, arc,
                hit, (float)((1 - target.Distance) * strike.Range), null, Clock(), victim)
            {
                Shot = shot,
            });
        }
    }

    // The ARCs around hear a player's shot, from as far as the gun carries. Nobody hears a vanished player.
    private void HearShot(RaidPlayer player, FiredShot shot)
    {
        if (player is { Vanished: false, Motion.Motion.Position: var from } && State.FindPlayer(player.Id) is { } world)
        {
            Arcs.HearShot(world.AiTarget, from, shot.Reach, Clock());
        }
    }

    // A player's launcher fires a round, which flies from where their client aims it.
    private void Launch(RaidPlayer player, FiredShot shot, WeaponAim aim)
    {
        WorldPlayer? world = State.FindPlayer(player.Id);
        Vector3D from = player.Motion?.Motion.Position ?? aim.From;
        Rounds.Launch(new RoundShooter(player.Id, checked((uint)(world?.Pawn ?? 0)), world?.AiTarget ?? 0, from, player.Vanished), shot, aim, Clock());
    }

    // Lands a launcher's round on the player it hit, straight or with its explosion, through the player damage rules. The
    // shooter's own explosion hurts them like anyone else, without counting as an attack.
    private void ApplyRound(RoundPlayerHit hit)
    {
        if (PlayerOf(hit.Target) is not { } player)
        {
            return;
        }

        PlayerHitSource shown = new(hit.Shooter.Pawn, null, null, hit.Origin, hit.Impact, hit.Normal,
            hit.Exploded ? GameData.Data.Names.ExplosiveDamageTag : GameData.Data.Names.BulletDamageTag)
        {
            Item = hit.Shot.Firearm,
        };
        PlayerDamage.Apply(player, hit.Hit, string.Create(CultureInfo.InvariantCulture, $"player {hit.Shooter.Id} ({hit.Shot.Firearm}{(hit.Exploded ? " explosion" : "")})"), shown,
            attacker: hit.Shooter.Id == player.Id ? null : hit.Shooter.Id);
    }
}
