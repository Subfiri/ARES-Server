using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Abilities;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// The domes ARCs shield themselves with (<see cref="ArcShield"/>). What players fire into one from outside ends there; who is
/// inside shoots freely.
/// </summary>
public sealed partial class WorldArcs
{
    // A client sees the dome move a little later than it does here: a hit on it lies this near to it, in centimetres.
    private const double DomeTolerance = 100;

    // The ARCs that have a dome, up or not, by index.
    private readonly List<int> _domed = [];

    /// <summary>The dome of an ARC as its clients see it, or null for an ARC without one.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The dome.</returns>
    public ArcShieldView? Shield(WorldArc arc)
    {
        ArgumentNullException.ThrowIfNull(arc);
        return _motions[arc.Index].Shield?.View;
    }

    /// <summary>Where a way enters a dome that is up, the first one if there are several.</summary>
    /// <param name="from">Where the way starts, in world centimetres.</param>
    /// <param name="to">Where it ends.</param>
    /// <returns>The dome's ARC, the place and the normal of the dome there; null when the way enters none, or starts inside.</returns>
    public (WorldArc Arc, Vector3D Place, Vector3D Normal)? EntersDome(Vector3D from, Vector3D to)
    {
        (WorldArc Arc, Vector3D Place, Vector3D Normal)? first = null;
        double distance = double.PositiveInfinity;
        foreach (int index in _domed)
        {
            if (Dome(_arcs[index]) is { } dome && Entry(dome, from, to) is { } entry && entry.Distance < distance)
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
        if (hit is null || Dome(hit) is not { } dome || ArcRoutes.Distance(from, dome.Middle) <= dome.Radius || ArcRoutes.Distance(to, dome.Middle) > dome.Radius + DomeTolerance)
        {
            return false;
        }

        Deflect(hit, to, now);
        return true;
    }

    /// <summary>Shows clients where a dome stopped something.</summary>
    /// <param name="arc">The dome's ARC.</param>
    /// <param name="place">Where, in world centimetres.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Deflect(WorldArc arc, Vector3D place, double now)
    {
        ArgumentNullException.ThrowIfNull(arc);
        _motions[arc.Index].FireLog.Add(new ArcDeflectionMessage(now, place));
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
    private (Vector3D Middle, double Radius)? Dome(WorldArc arc)
    {
        if (_motions[arc.Index] is not { Shield: { View.Up: true } shield, Health: { } health } || arc.Destroyed)
        {
            return null;
        }

        Vector3D frame = PartPlace(arc, health.Model.FramePartId);
        return (frame with { Z = frame.Z + shield.Profile.Height }, shield.Profile.Radius);
    }

    private double DomeSeconds(WorldArc arc) => _motions[arc.Index].Shield?.Profile.Seconds ?? 0;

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
