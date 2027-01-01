using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement.Trained;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>
/// The head of a walking ARC that turns on its body. It hangs from a pivot that stays level while the body tilts, and turns
/// to the sides on it as far as it likes; the guns it carries aim up and down by themselves. A neck between the body and the
/// pivot keeps its shape. A head that sits right on the body tilts with it. Dead, the head is as fixed to the body as any
/// other part. Where physics moves the ARC, all of this is only where the springs of its neck pull the head to.
/// </summary>
internal sealed class ArcHead
{
    // It is still once it points this near to where it is to, in degrees.
    private const double StillAngle = 0.5;

    // How long it takes to hang and to hold itself up again, and how it nods while it hangs: how far, in degrees, and how
    // fast, in radians per second.
    private const double SlumpSeconds = 0.5;
    private const double NodDegrees = 5;
    private const double NodRate = 5;

    private readonly double _turnRate;
    private readonly double _slumpDegrees;
    private readonly ArcWalkerBody _head;
    private readonly ArcNeck? _neck;

    // Where the pivot is on the body and the head on the pivot, in the space of the one it is on, and how the pivot is turned against the body at rest.
    private readonly Double3 _pivotPlace;
    private readonly Double3 _headPlace;
    private readonly Quaternion _pivotRest;

    // Whether it sits right on the body, which is its pivot then.
    private readonly bool _tilts;

    // How far it is turned, in degrees, and whether that is where it is to be.
    private double _yaw;
    private bool _there;

    // Its shake from side to side: how far it leans, how long that takes and since when, in seconds.
    private double _shakeDegrees;
    private double _shakeSeconds;
    private double _shaken;

    // Whether it hangs, how far on it is from holding itself up (0) to hanging (1), and for how long it has hung, in seconds.
    private bool _hangs;
    private double _slump;
    private double _hung;

    // How both are turned against the body, once they are fixed to it.
    private (Quaternion Pivot, Quaternion Head)? _fixed;

    /// <summary>The head of a walking ARC.</summary>
    /// <param name="profile">How it turns.</param>
    /// <param name="walker">The ARC's bodies.</param>
    /// <param name="yaw">Where it looks, in degrees.</param>
    /// <param name="neck">What holds it where physics moves the ARC, or null.</param>
    /// <exception cref="GameDataException">The ARC has no such head on a pivot of its body.</exception>
    public ArcHead(ArcTurningHead profile, ArcWalker walker, double yaw, ArcNeck? neck = null)
    {
        (_turnRate, _yaw, _slumpDegrees, _neck) = (profile.TurnRate, yaw, profile.SlumpDegrees, neck);
        ArcWalkerBody? head = walker.Bodies.FirstOrDefault(body => body.Bone == profile.Bone);
        ArcWalkerBody? pivot = walker.Bodies.FirstOrDefault(body => body.PartId == head?.Joint?.ParentPartId);
        _tilts = pivot is not null && pivot == walker.Bodies[0];
        if (head?.Joint is not { } joint || (pivot?.Joint is null && !_tilts))
        {
            throw new GameDataException($"{walker.ArcClass} has no head {profile.Bone} on a pivot of its body");
        }

        (_head, _headPlace, _pivotRest) = (head, Double3.From(joint.Parent.Location), Quaternion.Identity);
        for (ArcWalkerBody part = pivot!; part.Joint is { } hold; part = walker.Bodies.First(body => body.PartId == hold.ParentPartId))
        {
            // From the space of the part to that of the one it is on.
            _pivotPlace = Double3.From(hold.Parent.Location) + ArcHoverMath.Rotate(part.Rotation, _pivotPlace);
            _pivotRest = ArcHoverMath.Multiply(part.Rotation, _pivotRest);
        }
    }

    /// <summary>The head's part.</summary>
    public int PartId => _head.PartId;

    /// <summary>Whether it looks where it is to, does not shake and does not hang.</summary>
    public bool Still => (_there && _shaken >= _shakeSeconds && _slump <= 0) || _fixed is not null;

    /// <summary>The way it looks, level (unit).</summary>
    public Double3 Gaze => _neck is null
        ? new Double3(Math.Cos(_yaw * Math.PI / 180), Math.Sin(_yaw * Math.PI / 180), 0)
        : ArcHoverMath.SafeNormal2D(ArcHoverMath.Rotate(Whole(_neck.Head.Turn), new Double3(1, 0, 0)));

    /// <summary>Makes it shake: it leans to the body's left and then to its right, with everything on its pivot, while it goes on turning.</summary>
    /// <param name="degrees">How far it leans to each side.</param>
    /// <param name="seconds">How long that takes.</param>
    public void Shake(double degrees, double seconds) => (_shakeDegrees, _shakeSeconds, _shaken) = (degrees, seconds, 0);

    /// <summary>Lets it hang to one side with everything on its pivot, tilting with the body and nodding, or hold itself up again.</summary>
    /// <param name="hangs">Whether it hangs.</param>
    public void Slump(bool hangs)
    {
        if (hangs && !_hangs)
        {
            _hung = 0;
        }

        _hangs = hangs && _slumpDegrees != 0;
    }

    /// <summary>Turns it toward a bearing for a step.</summary>
    /// <param name="yaw">The bearing, in degrees.</param>
    /// <param name="seconds">How long the step is.</param>
    public void Turn(double yaw, double seconds)
    {
        _shaken = Math.Min(_shaken + seconds, _shakeSeconds);
        _slump = Math.Clamp(_slump + ((_hangs ? seconds : -seconds) / SlumpSeconds), 0, 1);
        _hung += seconds;
        double off = Math.IEEERemainder(yaw - _yaw, 360);
        double most = _turnRate * seconds;
        _yaw = Math.IEEERemainder(_yaw + Math.Clamp(off, -most, most), 360);
        _there = Math.Abs(off) <= most + StillAngle;
        _neck?.Turn(PivotTurn(_neck.Body), HeadTurn(_neck.Body));
    }

    /// <summary>Fixes it to the body as it is turned now.</summary>
    /// <param name="body">How the body is turned.</param>
    public void Fix(Quaternion body)
    {
        if (_neck is not null)
        {
            _neck.Hold();
            return;
        }

        Quaternion back = ArcHoverMath.Inverse(body);
        _fixed ??= (ArcHoverMath.Multiply(back, PivotTurn(body)), ArcHoverMath.Multiply(back, HeadTurn(body)));
    }

    /// <summary>Where the head is and how it is turned.</summary>
    /// <param name="location">The body's place, in world centimetres.</param>
    /// <param name="body">How the body is turned.</param>
    /// <returns>The place and the turn.</returns>
    public (Double3 Location, Quaternion Turn) Place(Double3 location, Quaternion body)
    {
        if (_neck is not null)
        {
            (Double3 place, Quaternion turn) = _neck.OnBody;
            return (location + ArcHoverMath.Rotate(body, place), ArcHoverMath.Multiply(body, turn));
        }

        Double3 pivot = location + ArcHoverMath.Rotate(body, _pivotPlace);
        return (pivot + ArcHoverMath.Rotate(PivotTurn(body), _headPlace), HeadTurn(body));
    }

    /// <summary>Where the head is and how it is turned in the body's own space.</summary>
    /// <param name="body">How the body is turned.</param>
    /// <returns>The place and the turn.</returns>
    public (Double3 Location, Quaternion Turn) OnBody(Quaternion body)
    {
        (Double3 place, Quaternion turn) = Place(default, body);
        return (ArcHoverMath.RotateInverse(body, place), ArcHoverMath.Multiply(ArcHoverMath.Inverse(body), turn));
    }

    /// <summary>Where the whole ARC would be with its head as it is now, had the head not turned on it: the pose that what the head carries has.</summary>
    /// <param name="location">The body's place, in world centimetres.</param>
    /// <param name="body">How the body is turned.</param>
    /// <returns>The place and the turn.</returns>
    public (Double3 Location, Quaternion Turn) Carried(Double3 location, Quaternion body)
    {
        (Double3 head, Quaternion turn) = Place(location, body);
        Quaternion whole = Whole(turn);
        return (head - ArcHoverMath.Rotate(whole, _pivotPlace + ArcHoverMath.Rotate(_pivotRest, _headPlace)), whole);
    }

    // How the whole ARC would be turned with its head turned so, had the head not turned on it.
    private Quaternion Whole(Quaternion head) => ArcHoverMath.Multiply(head, ArcHoverMath.Inverse(ArcHoverMath.Multiply(_pivotRest, _head.Rotation)));

    private static Quaternion Level(double yaw) => ArcHoverMath.FromRotator(new Rotator(0, yaw, 0));

    // The pivot faces where the body does, or where it has come to face on its spring.
    private Quaternion PivotTurn(Quaternion body) => _fixed is { } held
        ? ArcHoverMath.Multiply(body, held.Pivot)
        : Slumped(body, Shaken(body, _tilts ? body : _neck?.Level(_pivotRest) ?? ArcHoverMath.Multiply(Level(ArcHoverMath.ToRotator(body).Yaw), _pivotRest)));

    private Quaternion HeadTurn(Quaternion body) => _fixed is { } held
        ? ArcHoverMath.Multiply(body, held.Head)
        : Slumped(body, Shaken(body, ArcHoverMath.Multiply(Turned(body), ArcHoverMath.Multiply(_pivotRest, _head.Rotation))));

    // A turn as far as it hangs: as the body tilts, over to one side, and nodding.
    private Quaternion Slumped(Quaternion body, Quaternion turn)
    {
        if (_slump <= 0)
        {
            return turn;
        }

        double nod = NodDegrees * Math.Sin(_hung * NodRate);
        Quaternion level = Level(ArcHoverMath.ToRotator(body).Yaw);
        Quaternion hanging = ArcHoverMath.Multiply(body, ArcHoverMath.FromRotator(new Rotator(nod, 0, _slumpDegrees)));
        return ArcHoverMath.Multiply(ArcHoverMath.Multiply(ArcHoverMath.Slerp(level, hanging, _slump), ArcHoverMath.Inverse(level)), turn);
    }

    // A turn with the lean of the shake, about the level way the body faces.
    private Quaternion Shaken(Quaternion body, Quaternion turn)
    {
        if (_shaken >= _shakeSeconds)
        {
            return turn;
        }

        double yaw = ArcHoverMath.ToRotator(body).Yaw * Math.PI / 180;
        double half = Math.Sin(_shaken / _shakeSeconds * 2 * Math.PI) * _shakeDegrees * Math.PI / 360;
        return ArcHoverMath.Multiply(new Quaternion(Math.Sin(half) * Math.Cos(yaw), Math.Sin(half) * Math.Sin(yaw), 0, Math.Cos(half)), turn);
    }

    // Turned to where it looks: level, or as far as the body tilts.
    private Quaternion Turned(Quaternion body) => _tilts
        ? ArcHoverMath.Multiply(body, Level(_yaw - ArcHoverMath.ToRotator(body).Yaw))
        : Level(_yaw);
}
