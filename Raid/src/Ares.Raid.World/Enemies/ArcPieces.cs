using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// The parts of one ARC that came off it (<see cref="ArcClass.Pieces"/>): a part broken off while the ARC lives falls from
/// where it sat, and when the ARC dies the others come off its wreck and fall apart from it. Each falls by itself until it
/// lies still or is the clients' to move (<see cref="ArcPiece.Held"/>), and the ARC's debris list says where it is.
/// </summary>
internal sealed class ArcPieces
{
    // How fast (cm/s) the parts of a wreck are thrown off it, out from its middle and up, and how fast they turn (radians per second).
    private const double ThrownOut = 250;
    private const double ThrownUp = 100;
    private const double ThrownSpin = 2;

    private readonly IReadOnlyList<ArcPiece> _pieces;
    private readonly CollisionWorld? _collision;
    private readonly Random _random;
    private readonly List<LoosePart> _brokenOff = [];
    private readonly List<LoosePart> _fromWreck = [];

    /// <summary>The pieces of an ARC still whole.</summary>
    /// <param name="pieces">The parts that can come off it.</param>
    /// <param name="collision">The map's collision, or null to fall through everything.</param>
    /// <param name="seed">Seed of how long its parts are held.</param>
    public ArcPieces(IReadOnlyList<ArcPiece> pieces, CollisionWorld? collision, int seed) => (_pieces, _collision, _random) = (pieces, collision, new Random(seed));

    /// <summary>The debris entries of the parts broken off before the ARC died, in the order they broke.</summary>
    public IReadOnlyList<ArcDebrisEntry> BrokenOff => Entries(_brokenOff);

    /// <summary>The debris entries of the parts that came off its wreck.</summary>
    public IReadOnlyList<ArcDebrisEntry> FromWreck => Entries(_fromWreck);

    /// <summary>Whether any of the parts that came off is still falling or held.</summary>
    public bool Moving => _brokenOff.Exists(static part => part.Moving) || _fromWreck.Exists(static part => part.Moving);

    /// <summary>The middle of a part that came off.</summary>
    /// <param name="partId">The part.</param>
    /// <returns>Its middle, in world centimetres; null while it is on the ARC, and for a part the server never moves.</returns>
    public Vector3D? Middle(int partId) => (_brokenOff.Find(part => part.Piece.PartId == partId) ?? _fromWreck.Find(part => part.Piece.PartId == partId))?.Middle;

    /// <summary>Breaks a part off a living ARC: it drops from where it sits.</summary>
    /// <param name="partId">The part.</param>
    /// <param name="pose">Where the ARC is and how it moves.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Break(int partId, ArcPose pose, double now)
    {
        if (_pieces.FirstOrDefault(part => part.PartId == partId) is { } piece && !Off(partId))
        {
            _brokenOff.Add(Loosen(piece, pose, thrown: false, now));
        }
    }

    /// <summary>Takes a dead ARC apart: every part still on it that goes with the wreck comes off.</summary>
    /// <param name="pose">Where the ARC is and how it moves.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public void FallApart(ArcPose pose, double now)
    {
        foreach (ArcPiece piece in _pieces.Where(piece => piece.WithWreck && !Off(piece.PartId) && !(piece.Carries is { } carried && Off(carried))))
        {
            _fromWreck.Add(Loosen(piece, pose, thrown: piece.Held is null, now));
        }
    }

    /// <summary>Moves the pieces on to a time.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>Whether any of them was still falling, or held until now.</returns>
    public bool Advance(double now) => _brokenOff.Concat(_fromWreck).Aggregate(false, (moved, part) => part.Advance(now) | moved);

    /// <summary>Lets the pieces fall again that lay on placed bodies that are gone.</summary>
    /// <param name="gone">The bodies, by index in the map's placements.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>Whether any of them falls.</returns>
    public bool DropFrom(IReadOnlyList<int> gone, double now) => _brokenOff.Concat(_fromWreck).Aggregate(false, (falls, part) => part.DropFrom(gone, now) | falls);

    private bool Off(int partId) => _brokenOff.Concat(_fromWreck).Any(part => part.Piece.PartId == partId);

    // Lets a part go: the server moves one with a body, unless nothing holds a part that would have to be held.
    private LoosePart Loosen(ArcPiece piece, ArcPose pose, bool thrown, double now)
    {
        double? held = piece.Held?.Draw(_random);
        if (piece.Body is not { } body || (piece.Held is not null && held is null))
        {
            return new LoosePart(piece, null, null);
        }

        Double3 outward = thrown ? ArcHoverMath.SafeNormal2D(ArcHoverMath.Rotate(ArcFallingPiece.Orientation(pose), Double3.From(body.Offset))) : default;
        Double3 velocity = thrown ? (outward * ThrownOut) + new Double3(0, 0, ThrownUp) : default;
        Double3 spin = Double3.Cross(ArcHoverMath.Up, outward) * ThrownSpin;
        return new LoosePart(piece, new ArcFallingPiece(body, pose, velocity, spin, _collision, now), held is { } seconds ? now + seconds : null);
    }

    private static ArcDebrisEntry[] Entries(List<LoosePart> parts) => [.. parts.Select(static part => part.Entry)];

    // A part that came off: its fall (none for a part the server never moves), and until when the server moves it, or null for
    // as long as it falls.
    private sealed class LoosePart(ArcPiece piece, ArcFallingPiece? fall, double? until)
    {
        private bool _left = fall is null;

        public ArcPiece Piece => piece;

        public bool Moving => !_left && (until is not null || fall is { AtRest: false });

        public Vector3D? Middle => fall?.Middle;

        // A part the server never moved is named with no place and no turn, one it no longer moves with its last ones.
        public ArcDebrisEntry Entry =>
            fall?.Entry(piece.PartId) is not { } entry
            ? new ArcDebrisEntry(ArcDebrisEntry.RotationField.Default, default, ArcDebrisEntry.OfPart(piece.PartId), ArcDebrisEntry.ClientState)
            : _left ? entry with { UnknownState = ArcDebrisEntry.ClientState } : entry;

        public bool Advance(double now)
        {
            if (_left || fall is null)
            {
                return false;
            }

            bool moved = fall.Advance(Math.Min(now, until ?? now));
            _left = now > until;
            return moved || _left;
        }

        public bool DropFrom(IReadOnlyList<int> gone, double now) => !_left && fall?.DropFrom(gone, now) == true;
    }
}

/// <summary>
/// One part falling by itself: a ball around the part's middle under gravity that slides and rubs along what it hits, its
/// turning dying down on the ground, until it lies still.
/// </summary>
internal sealed class ArcFallingPiece
{
    private const double StepSeconds = 1.0 / 60;
    private const int MaxStepsPerAdvance = 30;
    private const double ToDegrees = 180 / Math.PI;

    // How fast (per second) its turning dies down while it touches something.
    private const double SpinLoss = 5;

    // It lies still once it touched something slower than this (cm/s) for this long (seconds), or fell for the last time.
    private const double RestSpeed = 10;
    private const double RestSeconds = 0.5;
    private const double MostSeconds = 20;

    private readonly CollisionWorld? _collision;
    private readonly ArcRigidBody _body;
    private readonly Double3 _center;
    private readonly double _radius;
    private double _clock;
    private double _fallen;
    private double _resting;

    /// <summary>Lets a part go from where it sits on an ARC.</summary>
    /// <param name="part">The part's body.</param>
    /// <param name="pose">Where the ARC is and how it moves; the part keeps that movement.</param>
    /// <param name="thrown">The velocity it is thrown off with, in cm/s.</param>
    /// <param name="spin">How it is set turning, in radians per second.</param>
    /// <param name="collision">The map's collision, or null to fall through everything.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    public ArcFallingPiece(ArcPieceBody part, ArcPose pose, Double3 thrown, Double3 spin, CollisionWorld? collision, double now)
    {
        (Quaternion orientation, Double3 at) = Seat(part, pose.Location, Orientation(pose));
        (_center, _radius, _collision, _clock) = (Double3.From(part.Center), part.Radius, part.Radius > 0 ? collision : null, now);
        double inertia = _radius > 0 ? 0.4 * _radius * _radius : 1;
        _body = new ArcRigidBody(1, new Vector3D(inertia, inertia, inertia), 0, 0, ArcHoverTuning.GravityZ, at.ToVector3D(), orientation)
        {
            Velocity = (Double3.From(pose.Velocity) + thrown).ToVector3D(),
            AngularVelocity = (Double3.From(pose.AngularVelocity) + spin).ToVector3D(),
        };
    }

    /// <summary>Whether it lies still.</summary>
    public bool AtRest => _resting >= RestSeconds || _fallen >= MostSeconds;

    /// <summary>Where the part is, by its own origin, in world centimetres.</summary>
    public Vector3D Location => (Double3.From(_body.Position) - ArcHoverMath.Rotate(_body.Orientation, _center)).ToVector3D();

    /// <summary>The part's middle, in world centimetres.</summary>
    public Vector3D Middle => _body.Position;

    /// <summary>How the part is turned.</summary>
    public Quaternion Turned => _body.Orientation;

    /// <summary>An ARC's orientation in a pose.</summary>
    /// <param name="pose">The pose.</param>
    public static Quaternion Orientation(ArcPose pose) =>
        ArcHoverMath.FromRotator(new Rotator(pose.Pitch * ToDegrees, pose.Yaw * ToDegrees, pose.Roll * ToDegrees));

    /// <summary>How a part is turned that still sits on an ARC, and where its middle is.</summary>
    /// <param name="part">The part's body.</param>
    /// <param name="location">Where the ARC is.</param>
    /// <param name="frame">How the ARC is turned.</param>
    public static (Quaternion Turned, Double3 Middle) Seat(ArcPieceBody part, Vector3D location, Quaternion frame)
    {
        Quaternion turned = ArcHoverMath.Normalize(ArcHoverMath.Multiply(frame, part.Rotation));
        return (turned, Double3.From(location) + ArcHoverMath.Rotate(frame, Double3.From(part.Offset)) + ArcHoverMath.Rotate(turned, Double3.From(part.Center)));
    }

    /// <summary>Its debris entry now.</summary>
    /// <param name="partId">The part.</param>
    public ArcDebrisEntry Entry(int partId)
    {
        Quaternion turn = Turned;
        return new ArcDebrisEntry(PendulumRotations.FromComponents(turn.X, turn.Y, turn.Z, turn.W, ArcDebrisEntry.RotationField), Location,
            ArcDebrisEntry.OfPart(partId), ArcDebrisEntry.WreckState);
    }

    /// <summary>Lets it fall again, when it lies still and lay on placed bodies that are gone.</summary>
    /// <param name="gone">The bodies, by index in the map's placements.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>Whether it falls.</returns>
    public bool DropFrom(IReadOnlyList<int> gone, double now)
    {
        if (!AtRest || !ArcSliding.LayOn(_collision, gone, _body.PositionVector, _body.PositionVector, _radius))
        {
            return false;
        }

        (_fallen, _resting, _clock) = (0, 0, now);
        return true;
    }

    /// <summary>Moves it on to a time.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>Whether it was still falling.</returns>
    public bool Advance(double now)
    {
        if (AtRest)
        {
            return false;
        }

        for (int step = 0; step < MaxStepsPerAdvance && !AtRest && _clock + StepSeconds <= now; step++)
        {
            _clock += StepSeconds;
            Step();
        }

        return true;
    }

    private void Step()
    {
        Double3 before = Double3.From(_body.Position);
        _body.Step(StepSeconds);
        _fallen += StepSeconds;
        bool touching = Collide(before);
        if (touching)
        {
            _body.AngularVelocity = (Double3.From(_body.AngularVelocity) * (1 - (SpinLoss * StepSeconds))).ToVector3D();
        }

        _resting = touching && Double3.From(_body.Velocity).Length() < RestSpeed ? _resting + StepSeconds : 0;
    }

    // Takes back what of the step's move went into the world, and the velocity into what it touched, with friction.
    private bool Collide(Double3 before)
    {
        Double3 at = before;
        Double3 velocity = Double3.From(_body.Velocity);
        if (_collision is null || !ArcSliding.Move(_collision, _radius, ref at, Double3.From(_body.Position) - before, ref velocity))
        {
            return false;
        }

        _body.Position = at.ToVector3D();
        _body.Velocity = velocity.ToVector3D();
        return true;
    }
}
