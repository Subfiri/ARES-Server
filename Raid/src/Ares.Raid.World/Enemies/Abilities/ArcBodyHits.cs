using Ares.Common.Game.Enemies;
using Ares.Common.Game.Players;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// The body and the legs of a walking ARC, which hurt and push players they run into. How much goes by how fast the part that
/// touches them moved on average over the last second, so a leg that stands does nothing. While the ARC flies in a jump they
/// do nothing either: what the jump does where it lands is its own. Nor do they to a player who stands on the ARC, which is a
/// guess, or while an operator carries it (<see cref="ArcSituation.Lifted"/>).
/// </summary>
/// <param name="hits">What they do (game data).</param>
/// <param name="profile">When a player counts as touched.</param>
/// <param name="walking">What moves the ARC.</param>
/// <param name="standing">The capsule of a standing character.</param>
internal sealed class ArcBodyHits(ArcBodyHit hits, ArcBodyHitProfile profile, ArcWalking walking, PlayerStartCapsule standing) : IArcAbility
{
    // How long it looks back for how fast a part moved, in seconds.
    private const double LookBack = 1;

    // A player whom a part would no longer touch if they were this much higher (centimetres) stands on it. A guess.
    private const double StepHeight = 30;

    // Closer than this (centimetres) a direction means nothing.
    private const double Tiny = 1e-3;

    private readonly ArcBodyPart[] _parts = ArcBodyPart.Of(hits.Shapes);

    // Where the middles of its parts were in the last second, oldest first.
    private readonly Queue<(double At, Double3[] Middles)> _past = new();

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.BodyHits;

    /// <summary>Always: nothing it does goes on.</summary>
    public bool Idle => true;

    /// <inheritdoc/>
    public bool HoldsStill => false;

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        if (situation.Dead || situation.Lifted || walking.Stride.Airborne)
        {
            _past.Clear();
            return;
        }

        (Double3 Place, Quaternion Turn)[] poses = [.. _parts.Select(part => PoseOf(part.BodyPartId))];
        Double3[] middles = [.. _parts.Select((part, index) => poses[index].Place + ArcHoverMath.Rotate(poses[index].Turn, part.Middle))];
        while (_past.TryPeek(out (double At, Double3[] Middles) past) && now - past.At > LookBack)
        {
            _past.Dequeue();
        }

        foreach (ArcSensedPlayer player in world.Players)
        {
            if (player.Status is PlayerStateStatus.Alive or PlayerStateStatus.Dbno && Touches(player, situation, poses, middles) is { } touch)
            {
                Hit(now, arc, player, touch, middles, world);
            }
        }

        _past.Enqueue((now, middles));
    }

    // The part nearest to a player it touches, where that is and the way from it to them; null when none does. A leg they stand
    // on doesn't count, and nothing does while their feet are higher than the middle of the body, as they are on top of it.
    private (int Part, Double3 At, Double3 Way)? Touches(ArcSensedPlayer player, ArcSituation situation, (Double3 Place, Quaternion Turn)[] poses, Double3[] middles)
    {
        if (ArcHoverMath.RotateInverse(walking.Stride.Turn, Double3.From(player.Location) - walking.Stride.Location).Z > 0)
        {
            return null;
        }

        double halfHeight = ArcBlast.HalfHeight(standing, player);
        Double3 body = Double3.From(player.Location) + new Double3(0, 0, halfHeight);
        Double3 upright = new(0, 0, Math.Max(halfHeight - standing.Radius, 0));
        double touching = standing.Radius + profile.TouchDistance;
        double nearest = touching;
        (int, Double3, Double3)? found = null;
        for (int index = 0; index < _parts.Length; index++)
        {
            ArcBodyPart part = _parts[index];
            if (situation.Health[part.BodyPartId] <= 0 || (middles[index] - body).Length() > part.Reach + halfHeight + touching)
            {
                continue;
            }

            // In the part's own space, where its corners are.
            (Double3 place, Quaternion turn) = poses[index];
            Quaternion back = ArcHoverMath.Inverse(turn);
            Double3 there = ArcHoverMath.Rotate(back, body - place);
            Double3 axis = ArcHoverMath.Rotate(back, upright);
            Double3 raised = there + ArcHoverMath.Rotate(back, new Double3(0, 0, StepHeight));
            foreach ((int id, CornersShape shape) in part.Shapes)
            {
                if (situation.Health[id] <= 0 || Gjk.Distance(there, axis, shape, there - part.Middle, out Double3 on, out Double3 at) is var distance && distance > nearest
                    || Gjk.Distance(raised, axis, shape, raised - part.Middle, out _, out _) > touching)
                {
                    continue;
                }

                // Right inside the part it goes away from the middle of it.
                Double3 way = distance > Tiny ? ArcHoverMath.Rotate(turn, on - at) : (body - middles[index]) with { Z = 0 };
                (nearest, found) = (distance, (index, place + ArcHoverMath.Rotate(turn, at), way.LengthSquared() > Tiny * Tiny ? way.Normalized() : ArcHoverMath.Up));
            }
        }

        return found;
    }

    private void Hit(double now, WorldArc arc, ArcSensedPlayer player, (int Part, Double3 At, Double3 Way) touch, Double3[] middles, IArcSurroundings world)
    {
        double speed = _past.TryPeek(out (double At, Double3[] Middles) past) && now > past.At ? (middles[touch.Part] - past.Middles[touch.Part]).Length() / (now - past.At) : 0;
        ForceMagnitude force = hits.PushAt(speed);
        PlayerHit hit = new([new PlayerDamagePart(hits.Damage.Type, hits.Damage.Amount * hits.Share(speed))], Zone: null);
        world.Land(new ArcBumpLanding(arc, player.Target, walking.Pose.Location, touch.At.ToVector3D(), hit, force == ForceMagnitude.None ? Push.None : new Push(force, touch.Way.ToVector3D()),
            hits.ImmuneSeconds));
    }

    // Where a part of its body is and how it is turned.
    private (Double3 Place, Quaternion Turn) PoseOf(int partId) => walking.Stride.LegPart(partId) ?? (walking.Stride.Location, walking.Stride.Turn);
}
