using System.Numerics;
using Ares.Raid.World.Collision;
using Quaternion = Ares.Structs.Core.Geometry.Quaternion;

namespace Ares.Raid.World.Enemies.Movement.Trained;

/// <summary>
/// The body and legs of an ARC, moved by physics: gravity pulls every part, drives turn the joints to where they are told, and
/// what touches something is pushed out of it and held by friction. Every part moves by itself, and the joints, drives and
/// grounds push them one after the other, over and over, until little is left to push. A tick is one step, and a joint under
/// load gives by some centimetres: an ARC that learned to walk learned it with exactly that, and steps differently without.
/// </summary>
internal sealed partial class ArcJointedBody
{
    /// <summary>How fast things fall, in cm/s².</summary>
    public const double Gravity = -ArcHoverTuning.GravityZ;

    // How often everything pushes to get the parts to where they belong, and then again for the speeds they keep.
    private const int Sweeps = 32;

    // While the parts are put where they belong, only the last sweeps count with friction.
    private const int SweepsWithFriction = 3;

    // A joint whose ends are farther apart than this is put together again, in centimetres.
    private const double MostGap = 5;

    // Nothing of it ever gets this fast, in centimetres and radians per second.
    private const double MostSpeed = 1e5;
    private const double MostSpin = 1e3;

    // The fastest a part turns, in radians per second.
    private const float FastestSpin = 20 * MathF.PI;

    // The share of its speed a part loses in a second.
    private const double Drag = 0.01;

    private readonly ArcWalkerFrame _frame;
    private readonly ArcSurroundings _surroundings;
    private readonly ArcLimb[] _chains;
    private readonly Double3[] _places;
    private readonly Quaternion[] _turns;

    // Where the middle of each part's mass is, how it moves, and how easily it is moved and turned, in the world's axes.
    private readonly Double3[] _middles;
    private readonly ArcMotion[] _motions;
    private readonly ArcMotion[] _moves;
    private readonly float[] _ease;
    private readonly SymmetricMatrix[] _ownTurnEase;
    private readonly SymmetricMatrix[] _turnEase;
    private readonly ArcPush[] _pushes;
    private int _pushCount;

    /// <summary>Makes the body, as it stands at rest, at a place.</summary>
    /// <param name="frame">How it is built.</param>
    /// <param name="surroundings">What it stands on and bumps into.</param>
    public ArcJointedBody(ArcWalkerFrame frame, ArcSurroundings surroundings)
    {
        _frame = frame;
        _surroundings = surroundings;
        _places = new Double3[frame.Bodies];
        _turns = new Quaternion[frame.Bodies];
        _middles = new Double3[frame.Bodies];
        _motions = new ArcMotion[frame.Bodies];
        _moves = new ArcMotion[frame.Bodies];
        _ease = [.. frame.Masses.Select(mass => (float)(1 / mass.Mass))];
        _ownTurnEase = [.. frame.Masses.Select(mass => mass.Inertia.Inverse())];
        _turnEase = new SymmetricMatrix[frame.Bodies];
        _touches = new ArcTouch[frame.Bodies];
        _planes = new (int, Double3, Double3)[frame.Feelers.Length * ArcSurroundings.MostSurfaces];
        _chains = [.. frame.Chains.Select(chain => new ArcLimb(chain))];
        Limbs = _chains[..frame.Limbs.Length];
        Neck = frame.Neck is null ? null : _chains[^1];
        _joints = new Joint[2 * _chains.Length];
        _pushes = new ArcPush[(_joints.Length * MostJointPushes) + (MostPatches * MostPatchPushes)];
        Reset(default, Quaternion.Identity);
    }

    /// <summary>The legs.</summary>
    public ArcLimb[] Limbs { get; }

    /// <summary>The head on its pivot, which moves as a leg does; null for an ARC whose head is part of its body.</summary>
    public ArcLimb? Neck { get; }

    /// <summary>Where the body is.</summary>
    public Double3 Place => _places[0];

    /// <summary>How the body is turned.</summary>
    public Quaternion Turn => _turns[0];

    /// <summary>How fast the body's place moves, in cm/s. To change it changes the speed of every part.</summary>
    public Double3 Velocity
    {
        get => SpeedAt(0, Place);
        set
        {
            Vector3 change = (value - Velocity).ToVector3();
            foreach (ref ArcMotion motion in _motions.AsSpan())
            {
                motion.Along += change;
            }
        }
    }

    /// <summary>How fast the body turns, in radians per second about the world's axes.</summary>
    public Double3 Spin => SpinOf(0);

    /// <summary>What speeds up every part, in cm/s².</summary>
    public Double3 Pull { get; set; } = new(0, 0, -Gravity);

    /// <summary>How the drives of the joints pull.</summary>
    public ArcJointDrives Drives { get; set; }

    /// <summary>What turns the body besides, each tick (kg·cm²/s).</summary>
    public Double3 Twist { get; set; }

    /// <summary>Where each body is.</summary>
    public ReadOnlySpan<Double3> Places => _places;

    /// <summary>How each body is turned.</summary>
    public ReadOnlySpan<Quaternion> Turns => _turns;

    /// <summary>Where a foot is.</summary>
    /// <param name="limb">The leg.</param>
    /// <returns>The place.</returns>
    public Double3 FootOf(int limb) => PlaceOf(ArcWalkerFrame.LowerOf(limb), Limbs[limb].Frame.Foot);

    /// <summary>Where a place in a body's own space is in the world.</summary>
    /// <param name="body">The body.</param>
    /// <param name="own">The place, in the body's space.</param>
    /// <returns>The place in the world.</returns>
    public Double3 PlaceOf(int body, Double3 own) => _places[body] + ArcHoverMath.Rotate(_turns[body], own);

    /// <summary>Whether a body has not broken off.</summary>
    /// <param name="body">The body.</param>
    /// <returns>Whether it is there.</returns>
    public bool Has(int body) => body == 0 || (ArcWalkerFrame.IsLower(body) ? _chains[ArcWalkerFrame.LimbOf(body)].HasLower : _chains[ArcWalkerFrame.LimbOf(body)].HasUpper);

    /// <summary>How fast a place on a body moves.</summary>
    /// <param name="body">The body.</param>
    /// <param name="place">The place, in the world.</param>
    /// <returns>The speed, in cm/s.</returns>
    public Double3 SpeedAt(int body, Double3 place) => Double3.From(_motions[body].Along) + Double3.Cross(SpinOf(body), place - _middles[body]);

    /// <summary>How fast a body turns.</summary>
    /// <param name="body">The body.</param>
    /// <returns>The speed, in radians per second about the world's axes.</returns>
    public Double3 SpinOf(int body) => Double3.From(_motions[body].Around);

    /// <summary>Puts the whole ARC somewhere at rest, with its legs as they stand by themselves.</summary>
    /// <param name="place">Where the body goes.</param>
    /// <param name="turn">How it is turned.</param>
    public void Reset(Double3 place, Quaternion turn)
    {
        (_places[0], _turns[0], _gripCount) = (place, turn, 0);
        Stop();
        foreach (ArcLimb limb in _chains)
        {
            (limb.HipTarget, limb.KneeTarget) = (limb.Frame.HipAtRest, limb.Frame.KneeAtRest);
        }

        _middles[0] = PlaceOf(0, _frame.Masses[0].Middle);
        for (int body = 1; body < _places.Length; body++)
        {
            Hang(body);
        }
    }

    /// <summary>Changes how fast the body turns; the legs are carried along and keep turning as they do.</summary>
    /// <param name="spin">The new speed, in radians per second.</param>
    public void TurnAt(Double3 spin)
    {
        Double3 change = spin - Spin;
        _motions[0].Along += Double3.Cross(change, _middles[0] - Place).ToVector3();
        _motions[0].Around = spin.ToVector3();
        for (int limb = 0; limb < _chains.Length; limb++)
        {
            (int upper, int lower) = (ArcWalkerFrame.UpperOf(limb), ArcWalkerFrame.LowerOf(limb));
            Vector3 carried = Double3.Cross(change, _places[upper] - Place).ToVector3();
            _motions[upper].Along += carried;
            _motions[lower].Along += carried;
        }
    }

    /// <summary>Takes all speed from it.</summary>
    public void Stop() => Array.Clear(_motions);

    /// <summary>
    /// Moves everything on. Should the forces ever get out of hand, it stands again, without any speed, where it was before.
    /// </summary>
    /// <param name="seconds">The time of a tick.</param>
    public void Tick(double seconds)
    {
        (Double3 place, Quaternion turn) = (Place, Turn);
        Array.Clear(_touches);
        Accelerate(seconds);
        if (IsSound())
        {
            FindSurfaces(seconds);
            AddJoints(seconds);
            AddContacts(seconds);
            Push();
            KeepTouches();
            Move(seconds);
            if (IsSound())
            {
                return;
            }
        }

        Reset(place, turn);
        Array.Clear(_touches);
    }

    private static int ParentOf(int body) => ArcWalkerFrame.IsLower(body) ? body - 1 : 0;

    // What is no number fails every comparison.
    private bool IsSound()
    {
        foreach (ref readonly ArcMotion motion in _motions.AsSpan())
        {
            if (!(motion.Along.LengthSquared() < MostSpeed * MostSpeed && motion.Around.LengthSquared() < MostSpin * MostSpin))
            {
                return false;
            }
        }

        return Place.Length() < double.PositiveInfinity;
    }

    private void Accelerate(double seconds)
    {
        Vector3 pull = (Pull * seconds).ToVector3();
        float kept = (float)(1 - (Drag * seconds));
        for (int body = 0; body < _motions.Length; body++)
        {
            Quaternion turn = _turns[body];
            _turnEase[body] = _ownTurnEase[body].Turned(
                ArcHoverMath.Rotate(turn, new Double3(1, 0, 0)), ArcHoverMath.Rotate(turn, new Double3(0, 1, 0)), ArcHoverMath.Rotate(turn, new Double3(0, 0, 1)));
            _motions[body].Along = (_motions[body].Along + pull) * kept;
        }

        _motions[0].Around += (_turnEase[0] * Twist).ToVector3();
    }

    private void Push()
    {
        foreach (ref ArcMotion motion in _motions.AsSpan())
        {
            float spin = motion.Around.Length();
            motion.Around *= spin > FastestSpin ? FastestSpin / spin : 1;
        }

        for (int sweep = 1; sweep <= Sweeps; sweep++)
        {
            Sweep(settle: sweep == Sweeps, friction: sweep > Sweeps - SweepsWithFriction);
        }

        // The parts go where the first sweeps want them, but keep only the speeds of the others: what was pushed out of the ground
        // would fly off otherwise.
        _motions.CopyTo(_moves, 0);
        for (int sweep = 0; sweep < Sweeps; sweep++)
        {
            Sweep(settle: false, friction: true);
        }
    }

    private void Sweep(bool settle, bool friction)
    {
        foreach (ref readonly Joint joint in _joints.AsSpan(0, _jointCount))
        {
            Solve(joint, settle);
        }

        foreach (ref readonly Patch patch in _patches.AsSpan(0, _patchCount))
        {
            Solve(patch, settle, friction);
        }
    }

    private void Move(double seconds)
    {
        for (int body = 0; body < _moves.Length; body++)
        {
            _turns[body] = ArcHoverMath.Normalize(ArcHoverMath.Multiply(ArcTurns.Rotation(Double3.From(_moves[body].Around) * seconds), _turns[body]));
            _middles[body] += Double3.From(_moves[body].Along) * seconds;
            _places[body] = _middles[body] - ArcHoverMath.Rotate(_turns[body], _frame.Masses[body].Middle);
        }

        for (int body = 1; body < _places.Length; body++)
        {
            if (Has(body))
            {
                Join(body);
                continue;
            }

            Hang(body);
            _motions[body] = _motions[ParentOf(body)];
        }
    }

    // A joint only comes this far apart when something hits it hard. What hangs on the part is put together after it.
    private void Join(int body)
    {
        Double3 gap = _places[body] - HingeOf(body);
        double apart = gap.Length();
        if (apart <= MostGap)
        {
            return;
        }

        Double3 back = gap * ((MostGap / apart) - 1);
        _places[body] += back;
        _middles[body] += back;
    }

    // Puts a part as it is at rest against the one it hangs on.
    private void Hang(int body)
    {
        ArcLimbFrame frame = _frame.Chains[ArcWalkerFrame.LimbOf(body)];
        Quaternion parent = _turns[ParentOf(body)];
        _places[body] = HingeOf(body);
        _turns[body] = ArcHoverMath.Normalize(ArcWalkerFrame.IsLower(body)
            ? Joined(parent, frame.KneeAtUpper, new Quaternion(Math.Sin(frame.KneeAtRest / 2), 0, 0, Math.Cos(frame.KneeAtRest / 2)), frame.KneeAtLower)
            : Joined(parent, frame.HipAtBody, frame.HipAtRest, frame.HipAtUpper));
        _middles[body] = PlaceOf(body, _frame.Masses[body].Middle);
        return;

        static Quaternion Joined(Quaternion parent, Quaternion atParent, Quaternion joint, Quaternion atChild) =>
            ArcHoverMath.Multiply(ArcHoverMath.Multiply(ArcHoverMath.Multiply(parent, atParent), joint), ArcHoverMath.Inverse(atChild));
    }

    // Where the part that a part hangs on has its end of the joint.
    private Double3 HingeOf(int body)
    {
        ArcLimbFrame frame = _frame.Chains[ArcWalkerFrame.LimbOf(body)];
        return PlaceOf(ParentOf(body), ArcWalkerFrame.IsLower(body) ? frame.Knee : frame.Hip);
    }
}
