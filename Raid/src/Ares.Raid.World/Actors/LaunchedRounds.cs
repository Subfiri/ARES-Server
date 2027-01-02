using System.Globalization;
using System.Numerics;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Inventory;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Actors;

/// <summary>Who fired a launcher's round, as they were when they fired it.</summary>
/// <param name="Id">The player.</param>
/// <param name="Pawn">Network id of their character.</param>
/// <param name="Target">Its component ARCs target (<see cref="ArcAiState.TargetComponentName"/>), 0 when unknown.</param>
/// <param name="Location">Where it was, in world centimetres.</param>
/// <param name="Vanished">An operator hid them: no ARC is provoked by or hears them.</param>
public sealed record RoundShooter(long Id, uint Pawn, ulong Target, Vector3D Location, bool Vanished);

/// <summary>A launcher's round that hit a player, straight or with its explosion.</summary>
/// <param name="Shooter">Who fired it.</param>
/// <param name="Shot">The shot it comes from.</param>
/// <param name="ProjectileClass">Class path of the projectile.</param>
/// <param name="Target">The hit character's component ARCs target.</param>
/// <param name="Hit">What it deals.</param>
/// <param name="Exploded">Whether it hit them with its explosion.</param>
/// <param name="Origin">Where the shot or the explosion came from, in world centimetres.</param>
/// <param name="Impact">Where it hit, in world centimetres.</param>
/// <param name="Normal">The surface normal there (unit).</param>
public sealed record RoundPlayerHit(RoundShooter Shooter, FiredShot Shot, string ProjectileClass, ulong Target, PlayerHit Hit, bool Exploded, Vector3D Origin, Vector3D Impact, Vector3D Normal);

/// <summary>
/// The rounds of the players' launchers (<see cref="LaunchedProjectile"/>). The raid flies them itself, whatever the
/// shooter's client reports of them: along their curved path until they meet an ARC, a player other than the shooter, or
/// the world. On an ARC a round explodes; on anything else it is a dud, which only hurts the player it hits. Clients are
/// told of each round and of where it hit through <see cref="Feed"/>; the shooter's own shows no explosion before that.
/// </summary>
/// <param name="arcs">The raid's ARCs.</param>
/// <param name="collision">The raid's collision; without, rounds fly through the world.</param>
/// <param name="standing">The capsule of a standing character.</param>
/// <param name="zones">What a hit at a height of a player's capsule does.</param>
/// <param name="players">The players in the raid.</param>
/// <param name="playerHit">Applies a hit on a player.</param>
public sealed class LaunchedRounds(WorldArcs arcs, CollisionWorld? collision, PlayerStartCapsule standing, PlayerHitZones zones, Func<IReadOnlyList<ArcSensedPlayer>> players,
    Action<RoundPlayerHit> playerHit)
{
    // Most rounds in flight; the oldest are dropped.
    private const int MaxFlying = 128;

    // An explosion goes off this far off what the round hit, so that the surface does not shield from it, in centimetres.
    private const double Clearance = 5;

    private readonly List<Round> _flying = [];

    /// <summary>What clients are told of the rounds.</summary>
    public ArcFireLog Feed { get; } = new();

    /// <summary>
    /// A round that explodes leaves something, such as a fire: its class path (<see cref="FirearmProjectile.ImpactItem"/>), where, in
    /// world centimetres, who fired it, and the technical name of the launcher.
    /// </summary>
    public Action<string, Vector3D, RoundShooter, string>? Leaves { get; init; }

    /// <summary>Rounds in flight.</summary>
    public int Flying => _flying.Count;

    /// <summary>Where the rounds in flight are, in world centimetres, and how fast they fly, in centimetres per second.</summary>
    public IEnumerable<(Vector3D Place, double Speed)> InFlight => _flying.Select(static round => (round.Path.Location, Double3.From(round.Path.Velocity).Length()));

    /// <summary>Where each round ended, and what it hit there.</summary>
    public EventLog<string> Events { get; } = [];

    /// <summary>A launcher fires a round.</summary>
    /// <param name="shooter">Who fires it.</param>
    /// <param name="shot">The shot, of a gun whose projectile is launched (<see cref="FirearmProjectile.Launched"/>).</param>
    /// <param name="aim">Where it starts and its direction.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <exception cref="ArgumentException">The gun fires bullets.</exception>
    public void Launch(RoundShooter shooter, FiredShot shot, WeaponAim aim, double now)
    {
        ArgumentNullException.ThrowIfNull(shooter);
        ArgumentNullException.ThrowIfNull(shot);
        if (shot.Stats.Firearm.Projectile is not { Launched: { } launched } projectile)
        {
            throw new ArgumentException($"{shot.Firearm} launches no projectile.", nameof(shot));
        }

        double speed = shot.Stats.LaunchSpeed;
        Vector3 velocity = new((float)(aim.Direction.X * speed), (float)(aim.Direction.Y * speed), (float)(aim.Direction.Z * speed));
        float range = (float)launched.MaxRange;
        float gravity = (float)launched.GravityScale;
        ArcBulletImpact? impact = collision is null ? null : ArcBulletTrace.Trace(collision, aim.From, velocity, range, gravity);
        if (_flying.Count == MaxFlying)
        {
            Note(_flying[0], "was dropped for newer rounds", _flying[0].Path.Location, _flying[0].Path.Seconds);
            _flying.RemoveAt(0);
        }

        _flying.Add(new Round(shooter, shot, projectile, launched, aim.From, now, new BulletPath(aim.From, velocity, range, gravity, impact)));
        Feed.Add(new PlayerShotMessage(now, shooter.Id, shooter.Pawn, new ArcShotMessage(now, aim.From, velocity, range, gravity, projectile.ProjectileClass)));
    }

    /// <summary>Flies the rounds on; those that meet something end there.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Advance(double now)
    {
        if (_flying.Count == 0)
        {
            return;
        }

        IReadOnlyList<ArcSensedPlayer> targets = players();
        ArcBlastBody[] bodies = [.. arcs.Bodies];
        foreach (Round round in _flying)
        {
            Fly(round, targets, bodies, now);
        }

        _flying.RemoveAll(round => round.Path.Ended);
    }

    private void Fly(Round round, IReadOnlyList<ArcSensedPlayer> targets, ArcBlastBody[] bodies, double now)
    {
        // A dome moves along with its ARC and may have come over the round since.
        if (round.Path.Seconds > 0 && Swallowed(round, round.Path.Location, round.Path.Location, now))
        {
            return;
        }

        while (round.Path.Fly(now - round.FiredAt, out (Vector3D From, Vector3D To) stretch))
        {
            RoundEnd? next = Met(round, stretch, targets, bodies);
            if (Swallowed(round, stretch.From, next?.Point ?? stretch.To, now))
            {
                return;
            }

            if (next is not { } met)
            {
                continue;
            }

            Vector3D direction = round.Path.Velocity;
            double at = round.FiredAt + round.Path.Stop(met.Point);
            End(round, at, met with { Direction = direction }, now);
            return;
        }

        if (round.Path is { HitWorld: true, Impact: { } impact })
        {
            End(round, round.FiredAt + impact.Seconds, new RoundEnd(impact.Point, Double3.From(impact.Normal).ToVector3D(), Double3.From(impact.Direction).ToVector3D(), null, null, 0), now);
        }
        else if (round.Path.Ended)
        {
            Note(round, "met nothing within its range and ended", round.Path.Location, round.Path.Seconds);
        }
    }

    // Ends a round where it enters a dome: it is gone there, without going off.
    private bool Swallowed(Round round, Vector3D from, Vector3D to, double now)
    {
        if (arcs.EntersDome(from, to) is not { } dome)
        {
            return false;
        }

        arcs.Deflect(dome.Arc, dome.Place, now);
        End(round, round.FiredAt + round.Path.Stop(dome.Place), new RoundEnd(dome.Place, dome.Normal, round.Path.Velocity, null, null, 0) { Dome = dome.Arc.Index }, now);
        return true;
    }

    // The first ARC or player a round meets on a stretch of its path: an ARC where it touches one of its parts, or the ball
    // around it where the shapes of its parts are not known.
    private RoundEnd? Met(Round round, (Vector3D From, Vector3D To) stretch, IReadOnlyList<ArcSensedPlayer> targets, ArcBlastBody[] bodies)
    {
        RoundEnd? nearest = null;
        double distance = double.PositiveInfinity;
        foreach (ArcBlastBody body in bodies)
        {
            if (body.Hull is not { } hull)
            {
                Take(body.Index, null, body.Centre, body.Radius + round.Launched.Radius, body.Radius + round.Launched.Radius);
            }
            else if (hull.Meet(stretch.From, stretch.To, round.Launched.Radius) is { } part)
            {
                Near(new RoundEnd(part.Point.ToVector3D(), part.Normal.ToVector3D(), default, body.Index, null, 0) { PartId = part.PartId });
            }
        }

        foreach (ArcSensedPlayer player in targets)
        {
            if (player.Status is not (PlayerStateStatus.Alive or PlayerStateStatus.Dbno) || player.Target == round.Shooter.Target)
            {
                continue;
            }

            double halfHeight = ArcBlast.HalfHeight(standing, player);
            Take(null, player.Target, player.Location with { Z = player.Location.Z + halfHeight }, standing.Radius + round.Launched.Radius, halfHeight + round.Launched.Radius);
        }

        return nearest;

        void Take(int? arc, ulong? player, Vector3D centre, double radius, double halfHeight)
        {
            if (ArcGunnery.CapsuleEntry(stretch.From, stretch.To, centre, radius, halfHeight) is { } entry)
            {
                Near(new RoundEnd(entry.Point, entry.Normal, default, arc, player, entry.HeightFraction));
            }
        }

        void Near(RoundEnd end)
        {
            if (ArcRoutes.Distance(stretch.From, end.Point) is var along && along < distance)
            {
                (nearest, distance) = (end, along);
            }
        }
    }

    private void End(Round round, double at, RoundEnd end, double now)
    {
        bool explodes = end.Arc is not null;
        string shown = explodes ? round.Projectile.ProjectileClass : round.Launched.DudClass ?? round.Projectile.ProjectileClass;
        Double3 direction = Double3.From(end.Direction);
        Vector3 unit = direction.LengthSquared() > 0 ? direction.Normalized().ToVector3() : default;
        Feed.Add(new ArcImpactMessage(at, new ArcBulletImpact(end.Point, Double3.From(end.Normal).ToVector3(), unit, at - round.FiredAt), shown));
        Note(round, $"hit {Struck(end)}", end.Point, at - round.FiredAt);
        if (explodes)
        {
            Explode(round, end, now);
        }
        else if (end.Player is { } target && round.Launched.DudDamage > 0)
        {
            PlayerHit hit = zones.CapsuleHit(ArcDamageType.Blunt, round.Launched.DudDamage, end.HeightFraction);
            playerHit(new RoundPlayerHit(round.Shooter, round.Shot, shown, target, hit, false, round.From, end.Point, end.Normal));
        }
    }

    private static string Struck(RoundEnd end) => end switch
    {
        { Arc: { } arc, PartId: { } part } => $"arc #{arc} part {part}",
        { Arc: { } arc } => $"arc #{arc}",
        { Player: { } player } => $"player 0x{player:x}",
        { Dome: { } dome } => $"the shield dome of arc #{dome}",
        _ => "the world",
    };

    private void Note(Round round, string what, Vector3D place, double seconds) => Events.Add(string.Create(CultureInfo.InvariantCulture,
        $"{round.Shot.Firearm} of {round.Shooter.Id} {what} at ({place.X:0}, {place.Y:0}, {place.Z:0}) after {seconds:0.00} s"));

    private void Explode(Round round, RoundEnd end, double now)
    {
        Vector3D origin = new(end.Point.X + (end.Normal.X * Clearance), end.Point.Y + (end.Normal.Y * Clearance), end.Point.Z + (end.Normal.Z * Clearance));
        foreach (ProjectileEffect effect in round.Projectile.Effects)
        {
            if (effect is not { ExplosiveDamage: > 0, Area: { } area })
            {
                continue;
            }

            ArcBlastHits? hits = arcs.Explode(Explosion(round, effect, area), origin, round.Shooter, now);
            foreach ((ulong target, _, PlayerHit hit, Vector3D toward) in hits?.Players ?? [])
            {
                playerHit(new RoundPlayerHit(round.Shooter, round.Shot, round.Projectile.ProjectileClass, target, hit, true, origin, origin,
                    new Vector3D(-toward.X, -toward.Y, -toward.Z)));
            }
        }

        if (round.Projectile.ImpactItem is { } left)
        {
            if (Leaves is not null)
            {
                Leaves(left, origin, round.Shooter, round.Shot.Firearm);
            }
            else if (end.Arc is { } arcIndex)
            {
                _ = arcs.IgniteImpact(arcIndex, origin, left, now);
            }
        }
    }

    // The explosion of a round: its damage in its sphere, at once and breaking no part outright.
    private static ArcExplosion Explosion(Round round, ProjectileEffect effect, BlastArea area) =>
        new(0, round.Shot.Firearm, [], 0, false, "", 0, 0, "", 0, effect.EffectClass, [new ArcAttackDamage(ArcDamageType.Explosive, effect.ExplosiveDamage)], area, []);

    // A round in flight.
    private sealed record Round(RoundShooter Shooter, FiredShot Shot, FirearmProjectile Projectile, LaunchedProjectile Launched, Vector3D From, double FiredAt, BulletPath Path);

    // Where a round ended: on an ARC (its index), a player (their target component) or the world.
    private readonly record struct RoundEnd(Vector3D Point, Vector3D Normal, Vector3D Direction, int? Arc, ulong? Player, double HeightFraction)
    {
        // The part of the ARC it hit, where the shapes of its parts are known.
        public int? PartId { get; init; }

        // The ARC whose shield dome it hit.
        public int? Dome { get; init; }
    }
}
