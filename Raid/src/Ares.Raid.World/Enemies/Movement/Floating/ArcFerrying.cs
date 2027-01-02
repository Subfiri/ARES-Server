using Ares.Common.Game.Enemies;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Movement.Floating;

/// <summary>One ARC that floats and carries raiders to a ship: what it does next is up to its <see cref="ArcFerryPilot"/>.</summary>
internal sealed class ArcFerrying : ArcDrifting
{
    // The force levels of its three thrusters: where it floats, where it rises or slows its fall, and where it comes to rest or hangs at the ship.
    private const ulong FloatForces = 0b101010;
    private const ulong RisingForces = 0b111111;
    private const ulong RestingForces = 0b010101;

    private readonly ArcFerryPilot _pilot;
    private double _breachedUntil = double.NegativeInfinity;
    private bool _hurries;

    /// <summary>An ARC that floats at a place.</summary>
    /// <param name="profile">How it moves.</param>
    /// <param name="ferry">What it does at the ship.</param>
    /// <param name="wreckBody">How its body falls once it is dead, or null when it stays.</param>
    /// <param name="location">Its middle, in world centimetres.</param>
    /// <param name="yaw">Where it faces, in radians.</param>
    /// <param name="collision">The map's collision, or null.</param>
    /// <param name="seed">Seed of its choices.</param>
    /// <param name="index">Its number in the raid.</param>
    public ArcFerrying(ArcFloatingProfile profile, ArcFerryProfile ferry, ArcPieceBody? wreckBody, Vector3D location, double yaw, CollisionWorld? collision, int seed, int index)
        : base(profile, wreckBody, location, yaw, collision, seed)
    {
        Ferry = ferry;
        _pilot = new ArcFerryPilot(profile, ferry, Floater, new ArcLandingPlaces(profile, collision, Random), Random, index);
    }

    /// <summary>What it does at the ship.</summary>
    public ArcFerryProfile Ferry { get; }

    /// <inheritdoc/>
    public override ArcFloatWish Wish => _pilot.Wish;

    /// <summary>What it is up to with the ship.</summary>
    public ArcDockingState Status => _pilot.Status;

    /// <inheritdoc/>
    protected override ulong Forces => Floater.Landing switch
    {
        ArcLandingState.Landed => 0,
        ArcLandingState.NearlyLanded => RestingForces,
        ArcLandingState.Descending or ArcLandingState.TakingOff => RisingForces,
        _ => Status == ArcDockingState.Docked ? RestingForces : FloatForces,
    };

    /// <summary>Whether its hatch is open and its shield wants to be up: while it is breached, or takes off in a hurry.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>Whether it is.</returns>
    public bool IsHurried(double now) => !Dead && (now < _breachedUntil || Wish == ArcFloatWish.EmergencyTakeoff || (_hurries && Floater.Landing == ArcLandingState.TakingOff));

    /// <summary>Tells it of the ship it docks at.</summary>
    /// <param name="docks">The ship; null while there is none.</param>
    public void LearnOf(ArcDocks? docks) => _pilot.Docks = docks;

    /// <summary>A raider breached it: it goes to the ship, or leaves it.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="seconds">How long it stays breached, in seconds.</param>
    public void Breach(double now, double seconds)
    {
        _breachedUntil = now + seconds;
        _pilot.Breach(now);
    }

    /// <summary>It sinks to the ground below it now.</summary>
    public void Land()
    {
        // It rises by itself when it finds no ground, which is no hurry.
        _hurries = false;
        _pilot.Land();
    }

    /// <summary>It goes to its place at the ship now.</summary>
    public void Dock() => _pilot.Dock();

    /// <inheritdoc/>
    public override void TakeOff()
    {
        _hurries = Wish == ArcFloatWish.EmergencyTakeoff;
        _pilot.Leave();
    }

    /// <summary>It is gone: somebody else may have its place at the ship.</summary>
    public void Release() => _pilot.Release();

    /// <inheritdoc/>
    public override void Die(double now)
    {
        base.Die(now);
        Release();
    }

    /// <inheritdoc/>
    protected override void Step(double now, double seconds, ArcPerception perception, bool holdsStill) => _pilot.Step(now, seconds, perception, holdsStill);

    /// <inheritdoc/>
    protected override void Serve()
    {
        switch (Wish)
        {
            case ArcFloatWish.Land:
                Land();
                break;
            case ArcFloatWish.Dock:
                Dock();
                break;
            case ArcFloatWish.Takeoff or ArcFloatWish.EmergencyTakeoff:
                TakeOff();
                break;
        }
    }

    /// <summary>Away from the ship when it dies at its place there, so that it does not fall aboard.</summary>
    /// <returns>Its velocity on top of the one it had, and how much faster it topples.</returns>
    protected override (Double3 Velocity, double Spin) Thrown()
    {
        ArcThrowProfile thrown = Ferry.Throw;
        return _pilot is { Place: { } place, Docks: { } docks } && (Floater.At - place).Length() <= thrown.Within
            ? ((docks.Ahead * -thrown.Speed) + (ArcHoverMath.Up * thrown.Rise), thrown.Turn * Math.PI / 180)
            : default;
    }
}
