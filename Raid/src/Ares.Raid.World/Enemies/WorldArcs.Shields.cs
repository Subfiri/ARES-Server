using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// The domes ARCs shield themselves with (<see cref="IArcShield"/>). What players fire into one from outside ends there; who is
/// inside shoots freely.
/// </summary>
public sealed partial class WorldArcs
{
    // A client sees the dome move a little later than it does here: a hit on it lies this near to it, in centimetres.
    private const double DomeTolerance = 100;

    // A client learns a little later that a dome broke, and may send hits on it for this long, in seconds.
    private const double BrokenSeconds = 0.5;

    // The ARCs that have a dome, up or not, by index.
    private readonly List<int> _domed = [];

    // Where the middle of each dome that was up was before the ARCs last moved, by the index of its ARC.
    private readonly Dictionary<int, Vector3D> _domesBefore = [];

    // What flies as the abilities of the kind that is moved on found it.
    private IReadOnlyList<(Vector3D Place, double Speed)>? _abilityThrown;

    /// <summary>What players threw or launched that flies now: where, in world centimetres, and how fast, in centimetres per second; without, nothing does.</summary>
    public Func<IReadOnlyList<(Vector3D Place, double Speed)>>? Thrown { get; init; }

    /// <summary>The dome of an ARC as its clients see it, or null for an ARC without one.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The dome.</returns>
    public ArcShieldView? Shield(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].Shield?.View;
    }

    /// <summary>
    /// Where a way enters a dome that is up, the first one if there are several. A way of no length is a place that stayed where
    /// it is while the ARCs last moved: a dome that came over it meanwhile counts as entered.
    /// </summary>
    /// <param name="from">Where the way starts, in world centimetres.</param>
    /// <param name="to">Where it ends.</param>
    /// <returns>The dome's ARC, the place and the normal of the dome there; null when the way enters none, or starts inside.</returns>
    public (WorldArc Arc, Vector3D Place, Vector3D Normal)? EntersDome(Vector3D from, Vector3D to)
    {
        (WorldArc Arc, Vector3D Place, Vector3D Normal)? first = null;
        double distance = double.PositiveInfinity;
        foreach (int index in _domed)
        {
            if (Dome(_arcs[index]) is { } dome && Entry(dome, from == to ? Before(index, dome.Middle, from) : from, to) is { } entry && entry.Distance < distance)
            {
                (first, distance) = ((_arcs[index], entry.Place, entry.Normal), entry.Distance);
            }
        }

        return first;
    }

    /// <summary>
    /// A player's bullet hit something: whether a dome between them stopped it, which clients are then shown. Normally the
    /// client saw the dome too, and its bullet ended there.
    /// </summary>
    /// <param name="from">Where the shooter is, in world centimetres.</param>
    /// <param name="to">Where the bullet hit.</param>
    /// <param name="hit">The ARC it hit, or null for something else.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>True when a dome stopped it.</returns>
    public bool Deflects(Vector3D from, Vector3D to, WorldArc? hit, double now)
    {
        if (EntersDome(from, to) is { } entry)
        {
            Deflect(entry.Arc, entry.Place, now);
            return true;
        }

        // A hit on the dome itself names its ARC, and may lie a little outside.
        if (hit is null || hit.Destroyed || Sphere(hit) is not { } dome || ArcRoutes.Distance(from, dome.Middle) <= dome.Radius)
        {
            return false;
        }

        double off = ArcRoutes.Distance(to, dome.Middle) - dome.Radius;
        if (Dome(hit) is null)
        {
            // Its dome broke, but not yet for the shooter: what ended there did not hit the ARC.
            return now - _motions[hit.Index].Shield!.BrokeAt <= BrokenSeconds && Math.Abs(off) <= DomeTolerance;
        }

        if (off > DomeTolerance)
        {
            return false;
        }

        Deflect(hit, to, now);
        return true;
    }

    /// <summary>Whether a dome stops something a player threw, which is gone there; clients are then shown where. Some let it through.</summary>
    /// <param name="from">Where it was, in world centimetres.</param>
    /// <param name="to">Where it is; the same place for whether a dome came over it (<see cref="EntersDome"/>).</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>True when a dome stopped it.</returns>
    public bool StopsThrown(Vector3D from, Vector3D to, double now)
    {
        if (EntersDome(from, to) is not { } entry || _motions[entry.Arc.Index].Shield is not { StopsThrown: true })
        {
            return false;
        }

        Deflect(entry.Arc, entry.Place, now);
        return true;
    }

    /// <summary>A dome stopped something, which some domes take only so often: shows clients where.</summary>
    /// <param name="arc">The dome's ARC.</param>
    /// <param name="place">Where, in world centimetres.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Deflect(WorldArc arc, Vector3D place, double now)
    {
        ArgumentNullException.ThrowIfNull(arc);
        ArcMotion motion = _motions[arc.Index];
        motion.FireLog.Add(new ArcDeflectionMessage(now, place));
        motion.Shield?.Struck(now);
    }

    bool IArcSurroundings.ThrownNear(WorldArc arc, double distance, double speed)
    {
        _abilityThrown ??= Thrown?.Invoke() ?? [];
        if (_abilityThrown.Count == 0 || _motions[arc.Index].Health is not { } health)
        {
            return false;
        }

        Vector3D frame = PartPlace(arc, health.Model.FramePartId);
        return _abilityThrown.Any(thrown => thrown.Speed >= speed && ArcRoutes.Distance(thrown.Place, frame) <= distance);
    }

    /// <summary>Tells a client that an ARC's dome went up or down.</summary>
    /// <param name="arc">The ARC, one with a dome.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="view">The dome (<see cref="Shield"/>).</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch ShieldBunch(WorldArc arc, int channel, ArcShieldView view) => ArcDomeBunches.ViewBunch(_replication, arc, channel, view, DomeSeconds(arc));

    /// <summary>Attaches an ARC to the character it holds on to, or takes it off.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="hold">The hold; null once it let go.</param>
    /// <param name="now">World time, in seconds.</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch HoldBunch(WorldArc arc, int channel, ArcHold? hold, double now) => ArcHoldBunches.Bunch(_replication, arc, channel, hold, now);

    /// <summary>The calls of one moment of an ARC's fire (<see cref="ArcFireLog"/>), in order.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="messages">The messages, all of them calls (<see cref="IsCall"/>).</param>
    /// <returns>The bunch.</returns>
    public ChannelBunch CallBunch(WorldArc arc, int channel, IReadOnlyList<ArcFireMessage> messages)
    {
        ArgumentNullException.ThrowIfNull(messages);
        return Bunches.Actor(channel, writer =>
        {
            foreach (ArcFireMessage message in messages)
            {
                IEnumerable<StableSubobjectContent> contents = message switch
                {
                    ArcDeflectionMessage deflection => [ArcDomeBunches.Deflection(_replication, arc, deflection.Place)],
                    ArcPartStunMessage stun => ArcStunCalls.Contents(_replication, arc, stun),
                    ArcJumpEffectMessage jump => [ArcJumpCalls.Content(_builds[arc.Class], arc, jump)],
                    _ => [ArcCapabilityService.CallContent(arc, message)],
                };
                foreach (StableSubobjectContent content in contents)
                {
                    content.Write(writer);
                }
            }
        });
    }

    /// <summary>Whether a message is a call on one of the ARC's components (the shots go as bullet effects instead).</summary>
    /// <param name="message">The message.</param>
    /// <returns>True for a call on its capability service, its health service, its ability system or its dome.</returns>
    public static bool IsCall(ArcFireMessage message) => message is ArcDeflectionMessage or ArcPartStunMessage or ArcJumpEffectMessage || ArcCapabilityService.IsCall(message);

    // Where the sphere of an ARC's dome is; null while it is not up.
    private (Vector3D Middle, double Radius)? Dome(WorldArc arc) => _motions[arc.Index].Shield is { View.Up: true } && !arc.Destroyed ? Sphere(arc) : null;

    // Notes where the domes are that are up, before their ARCs move.
    private void RememberDomes()
    {
        _domesBefore.Clear();
        foreach (int index in _domed)
        {
            if (Dome(_arcs[index]) is { } dome)
            {
                _domesBefore[index] = dome.Middle;
            }
        }
    }

    // Where a place was as seen from a dome before its ARC last moved; the place itself for a dome that was not up yet.
    private Vector3D Before(int index, Vector3D middle, Vector3D place) => _domesBefore.TryGetValue(index, out Vector3D before)
        ? new Vector3D(place.X + middle.X - before.X, place.Y + middle.Y - before.Y, place.Z + middle.Z - before.Z)
        : place;

    // Where the sphere of an ARC's dome is or would be; null for an ARC without one.
    private (Vector3D Middle, double Radius)? Sphere(WorldArc arc)
    {
        if (_motions[arc.Index] is not { Shield: { } shield, Health: { } health })
        {
            return null;
        }

        Vector3D frame = PartPlace(arc, health.Model.FramePartId);
        return (frame with { Z = frame.Z + shield.Height }, shield.Radius);
    }

    private double DomeSeconds(WorldArc arc) => _motions[arc.Index].Shield?.Seconds ?? 0;

    // Where a way comes into a sphere from outside.
    private static (Vector3D Place, Vector3D Normal, double Distance)? Entry((Vector3D Middle, double Radius) dome, Vector3D from, Vector3D to)
    {
        Double3 start = Double3.From(from);
        Double3 middle = Double3.From(dome.Middle);
        Double3 way = Double3.From(to) - start;
        double length = way.Length();
        Double3 offset = start - middle;
        double outside = offset.LengthSquared() - (dome.Radius * dome.Radius);
        if (outside <= 0 || length <= 0)
        {
            return null;
        }

        Double3 direction = way * (1 / length);
        double along = -Double3.Dot(offset, direction);
        double depth = (along * along) - outside;
        if (along <= 0 || depth < 0)
        {
            return null;
        }

        double distance = along - Math.Sqrt(depth);
        Double3 place = start + (direction * distance);
        return distance <= length ? (place.ToVector3D(), ((place - middle) * (1 / dome.Radius)).ToVector3D(), distance) : null;
    }
}
