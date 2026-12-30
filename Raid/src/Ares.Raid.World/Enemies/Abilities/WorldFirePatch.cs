using Ares.Common.Game.Enemies;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// The fire a dead ARC leaves on the ground (see <see cref="ArcFirePatches"/>). It throws its balls all around at once; they
/// fly, bounce and roll in fixed steps, so the same throw spreads the same way however often the raid advances it.
/// </summary>
public sealed class WorldFirePatch : WorldArcFire
{
    private const double Still = 1e-6;

    private readonly ArcGroundFireProfile _fire;
    private readonly ArcFireLook _look;
    private readonly double _seconds;
    private readonly double _burnInterval;
    private readonly List<BouncingBall> _balls = [];
    private int _steps;
    private int _burns;

    /// <summary>Throws the fire.</summary>
    /// <param name="number">Its number in the raid, from 0.</param>
    /// <param name="arc">The ARC that left it (or was struck by an incendiary round).</param>
    /// <param name="location">Where the fire started, in world centimetres.</param>
    /// <param name="rotation">How the actor lies.</param>
    /// <param name="litAt">Raid clock at that moment.</param>
    /// <param name="body">The players' bodies.</param>
    /// <param name="fire">How the balls fly.</param>
    /// <param name="collision">The map's collision.</param>
    /// <param name="random">Draws the throw.</param>
    /// <param name="look">What the actor is to clients; defaults to <see cref="ArcFireLook.Patch"/>.</param>
    /// <param name="maxFlames">Most flames to throw; defaults to <see cref="ArcFirePatches.MaxFlames"/>.</param>
    /// <param name="seconds">How long the patch burns; defaults to <see cref="ArcFirePatches.Seconds"/>.</param>
    /// <param name="burnInterval">Seconds between burns; defaults to <see cref="ArcFirePatches.BurnInterval"/>.</param>
    internal WorldFirePatch(int number, WorldArc arc, Vector3D location, Rotator rotation, double litAt, ArcTargetBody body, ArcGroundFireProfile fire,
        CollisionWorld collision, Random random, ArcFireLook? look = null, int maxFlames = ArcFirePatches.MaxFlames,
        double seconds = ArcFirePatches.Seconds, double burnInterval = ArcFirePatches.BurnInterval)
        : base(number, arc, location, rotation, litAt, body)
    {
        _fire = fire;
        _look = look ?? ArcFireLook.Patch;
        _seconds = seconds;
        _burnInterval = burnInterval;
        for (int ball = 0; ball < maxFlames; ball++)
        {
            double speed = Between(random, ArcFirePatches.MinThrowSpeed, ArcFirePatches.MaxThrowSpeed);
            double pitch = Between(random, fire.MinPitchDegrees, fire.MaxPitchDegrees) * Math.PI / 180;
            double heading = Between(random, 0, 2 * Math.PI);
            _balls.Add(new BouncingBall(location,
                new Vector3D(Math.Cos(heading) * Math.Cos(pitch) * speed, Math.Sin(heading) * Math.Cos(pitch) * speed, Math.Sin(pitch) * speed), fire.BallRadius, collision));
        }
    }

    internal WorldFirePatch(int number, WorldArc arc, Vector3D location, Rotator rotation, double litAt, ArcFlameProfile profile, ArcGroundFireProfile fire,
        CollisionWorld collision, Random random)
        : this(number, arc, location, rotation, litAt, new ArcTargetBody(profile.TargetHalfHeight, profile.TargetRadius, profile.TargetHalfHeight), fire, collision, random)
    {
    }

    /// <inheritdoc/>
    public override double EndsAt => LitAt + _seconds;

    /// <inheritdoc/>
    public override ArcFireLook Look => _look;

    /// <inheritdoc/>
    public override BurningEffect Burn => BurningEffects.Fire;

    /// <inheritdoc/>
    public override string Name => "ground fire";

    /// <inheritdoc/>
    protected override double FlameRadius => ArcFirePatches.FlameRadius;

    /// <inheritdoc/>
    protected override double FlameHeight => ArcFirePatches.FlameHeight;

    /// <summary>Always: a flame burns until the whole fire is out.</summary>
    /// <param name="flame">Index of the flame.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>True.</returns>
    public override bool Shows(int flame, double now) => true;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object?> Parameters(int flame) => ArcFirePatches.FlameAt(Flames[flame]);

    /// <inheritdoc/>
    internal override IReadOnlyList<ArcGroundFireHit> Advance(double now, IReadOnlyList<ArcSensedPlayer> players)
    {
        double age = Math.Min(now, EndsAt) - LitAt;
        for (int due = BouncingBall.Steps(age); _steps < due; _steps++)
        {
            _balls.RemoveAll(ball => ball.Step(normal => Settles(ball) ? null : Rolling(BouncingBall.Bounced(ball.Velocity, normal, _fire.Bounciness))));
        }

        // It burns whoever is in it every so often, but not again as it goes out; advances that skipped one burn once.
        int burns = Math.Min((int)Math.Floor((age / _burnInterval) + Still), (int)Math.Ceiling(_seconds / _burnInterval) - 1);
        if (burns <= _burns)
        {
            return [];
        }

        _burns = burns;
        return Touched(now, players);
    }

    /// <inheritdoc/>
    protected override bool Hurts(int flame, double now) => true;

    // A ball that touches something far enough from every flame becomes one.
    private bool Settles(BouncingBall ball)
    {
        if (Flames.Any(flame => ArcRoutes.Distance(flame, ball.Location) < ArcFirePatches.Spacing))
        {
            return false;
        }

        Light(ball.Location);
        return true;
    }

    // A slow ball that does not rise is pushed on the way it goes.
    private static Vector3D Rolling(Vector3D velocity)
    {
        double speed = ArcRoutes.Distance(velocity, default);
        if (speed >= ArcFirePatches.MinRollSpeed || velocity.Z > Still)
        {
            return velocity;
        }

        double flat = Math.Sqrt((velocity.X * velocity.X) + (velocity.Y * velocity.Y));
        (double x, double y) = flat > Still ? (velocity.X / flat, velocity.Y / flat) : (1, 0);
        double push = ArcFirePatches.MinRollSpeed - speed;
        return velocity with { X = velocity.X + (x * push), Y = velocity.Y + (y * push) };
    }

    private static double Between(Random random, double min, double max) => min + (random.NextDouble() * (max - min));
}
