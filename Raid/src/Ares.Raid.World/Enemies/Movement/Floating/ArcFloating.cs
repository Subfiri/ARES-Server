using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Movement.Floating;

/// <summary>
/// One ARC that floats high above the ground and lands on its legs: what it does next (<see cref="ArcFloatPilot"/>), its legs
/// and the parts of it that turn without end.
/// </summary>
internal sealed class ArcFloating : ArcDrifting
{
    // The force levels of its thrusters: where it floats, where it rises or slows its fall, and where its legs take its weight.
    private const ulong FloatForces = 0b10101010;
    private const ulong RisingForces = 0b11111111;
    private const ulong SettlingForces = 0b01010101;

    private readonly ArcLandingClass _class;
    private readonly ArcLandingLegs _legs;
    private readonly ArcFloatPilot _pilot;

    /// <summary>An ARC that floats at a place.</summary>
    /// <param name="profile">How it moves.</param>
    /// <param name="landing">Its legs and what turns on it.</param>
    /// <param name="wreckBody">How its body falls once it is dead, or null when it stays.</param>
    /// <param name="location">Its middle, in world centimetres.</param>
    /// <param name="yaw">Where it faces, in radians.</param>
    /// <param name="collision">The map's collision, or null.</param>
    /// <param name="seed">Seed of its choices.</param>
    public ArcFloating(ArcFloatingProfile profile, ArcLandingClass landing, ArcPieceBody? wreckBody, Vector3D location, double yaw, CollisionWorld? collision, int seed)
        : base(profile, wreckBody, location, yaw, collision, seed)
    {
        _class = landing;
        _legs = new ArcLandingLegs(landing, collision);
        _pilot = new ArcFloatPilot(profile, Floater, _legs, new ArcLandingPlaces(profile, collision, Random));
        Spins = new ArcSpins([.. landing.Spinning.Select(static part => new ArcSpin(0, part.CyclesPerSecond, 0))]);
    }

    /// <inheritdoc/>
    public override ArcFloatWish Wish => _pilot.Wish;

    /// <summary>Whether its core is open: from when it lays its mines until it takes off again.</summary>
    public bool OpensCore => Wish == ArcFloatWish.LayMines || Floater.Landing is ArcLandingState.Descending or ArcLandingState.NearlyLanded or ArcLandingState.Landed;

    /// <summary>Its legs, for its blackboard.</summary>
    public ArcLandingGear Gear => new(Floater.Landing, _legs.Targets);

    /// <summary>The parts of it that turn without end, for its blackboard.</summary>
    public ArcSpins Spins { get; private set; }

    /// <inheritdoc/>
    protected override ulong Forces => Floater.Landing switch
    {
        ArcLandingState.Landed => 0,
        ArcLandingState.NearlyLanded => SettlingForces,
        ArcLandingState.Descending or ArcLandingState.TakingOff => RisingForces,
        _ => FloatForces,
    };

    /// <summary>Its mines are laid, or it cannot lay any.</summary>
    public void Laid() => _pilot.Lay();

    /// <inheritdoc/>
    public override void TakeOff() => _pilot.Leave();

    /// <summary>A player touches it.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    public void Touch(double now) => _pilot.Touch(now);

    /// <inheritdoc/>
    public override void Hurt(double now, double damage) => _pilot.Hurt(now, damage);

    /// <summary>Has the parts that turn without end go on as fast as they can with the health they have: the first slows down with it, each stops once it is broken.</summary>
    /// <param name="worldTime">Seconds since the raid's world started, which is what clients are told.</param>
    /// <param name="health">The health of its parts now, as a share of their full health.</param>
    public void Spin(double worldTime, Func<int, double> health)
    {
        ArcSpin[]? changed = null;
        for (int part = 0; part < _class.Spinning.Count; part++)
        {
            (int id, double speed) = _class.Spinning[part];
            double left = health(id);
            double wanted = part == 0 ? speed * left : left > 0 ? speed : 0;
            if (Spins.Spins[part].CyclesPerSecond.Equals(wanted))
            {
                continue;
            }

            changed ??= [.. Spins.Spins];
            changed[part] = changed[part].To(worldTime, wanted);
        }

        Spins = changed is null ? Spins : new ArcSpins(changed);
    }

    /// <inheritdoc/>
    public override void Broke(Func<int, bool> attached, Func<int, bool> broken) => _legs.Look(attached);

    /// <inheritdoc/>
    protected override void Step(double now, double seconds, ArcPerception perception, bool holdsStill) => _pilot.Step(now, seconds, perception, holdsStill);

    /// <inheritdoc/>
    protected override void Serve()
    {
        switch (Wish)
        {
            case ArcFloatWish.LayMines:
                Laid();
                break;
            case ArcFloatWish.Takeoff or ArcFloatWish.EmergencyTakeoff:
                TakeOff();
                break;
        }
    }
}
