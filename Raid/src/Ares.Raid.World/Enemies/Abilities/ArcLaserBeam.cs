using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>What a beam does at one moment.</summary>
/// <param name="Target">The player it touches; 0 for none.</param>
/// <param name="Entry">Where it touches them.</param>
/// <param name="Doses">How many times it hurts them now.</param>
/// <param name="World">Where it meets the world, when no player is in its way.</param>
internal readonly record struct ArcLaserTouch(ulong Target, ArcCapsuleEntry Entry, int Doses, CollisionHit? World);

/// <summary>
/// The beam of an ARC's laser: a straight line that ends at the first player or the world. Whom it touches takes its damage
/// again and again until it touches them no more.
/// </summary>
/// <param name="laser">The laser (game data).</param>
/// <param name="body">The players' bodies.</param>
internal sealed class ArcLaserBeam(ArcLaser laser, ArcTargetBody body)
{
    // An update this little before a dose is due counts.
    private const double TimeTolerance = 0.0005;

    // Whom it touched already, when it hurts nobody a second time.
    private readonly List<ulong> _touched = [];

    // Whom it touches, since when, how often it hurt them, and whether it may.
    private ulong _target;
    private double _since;
    private int _doses;
    private bool _hurts;

    /// <summary>Starts a new beam.</summary>
    public void Start()
    {
        (_target, _hurts) = (0, false);
        _touched.Clear();
    }

    /// <summary>Where the beam is now.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="muzzle">Where it starts, in world centimetres.</param>
    /// <param name="place">The place it is aimed at; it goes on past it.</param>
    /// <param name="players">The players it can touch.</param>
    /// <param name="collision">The map's collision, null for none.</param>
    /// <returns>What it touches.</returns>
    public ArcLaserTouch Advance(double now, Double3 muzzle, Double3 place, IReadOnlyList<ArcSensedPlayer> players, CollisionWorld? collision)
    {
        Double3 way = place - muzzle;
        Double3 direction = way.Normalized();
        double length = way.Length() + laser.Beyond;
        CollisionHit? world = way.LengthSquared() > 0
            ? collision?.Raycast(muzzle.ToVector3D(), direction.ToVector3(), length, GameCollisionChannels.AiTraceProjectile, CollisionComplexity.Simple)
            : null;
        Double3 end = muzzle + (direction * (world?.Distance ?? length));
        (ulong target, ArcCapsuleEntry entry) = Nearest(muzzle, end, players);
        if (target != _target)
        {
            (_target, _since, _doses) = (target, now, 0);
            _hurts = target != 0 && (!laser.OncePerBeam || !_touched.Contains(target));
            _touched.Add(target);
        }

        if (!_hurts)
        {
            return new ArcLaserTouch(target, entry, 0, target == 0 ? world : null);
        }

        int due = (int)((now - _since + TimeTolerance) / laser.DamageGapSeconds) + (laser.DamageOnTouch ? 1 : 0);
        int doses = due - _doses;
        _doses = due;
        return new ArcLaserTouch(target, entry, doses, null);
    }

    // The player nearest the muzzle that the beam touches.
    private (ulong Target, ArcCapsuleEntry Entry) Nearest(Double3 muzzle, Double3 end, IReadOnlyList<ArcSensedPlayer> players)
    {
        (ulong Target, ArcCapsuleEntry Entry) nearest = default;
        double least = double.PositiveInfinity;
        foreach (ArcSensedPlayer player in players)
        {
            if (!player.Perceivable || ArcGunnery.CapsuleEntry(muzzle.ToVector3D(), end.ToVector3D(), player.Location with { Z = player.Location.Z + body.MiddleHeight },
                    body.Radius + laser.Radius, body.HalfHeight + laser.Radius) is not { } entry)
            {
                continue;
            }

            double distance = (Double3.From(entry.Point) - muzzle).LengthSquared();
            if (distance < least)
            {
                (nearest, least) = ((player.Target, entry), distance);
            }
        }

        return nearest;
    }
}
