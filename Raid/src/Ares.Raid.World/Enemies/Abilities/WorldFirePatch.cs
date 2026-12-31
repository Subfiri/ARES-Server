using System.Collections.ObjectModel;
using Ares.Common.Game.Enemies;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>A kind of fire on the ground as the raid lights it.</summary>
/// <param name="Definition">The kind.</param>
/// <param name="Look">What it is to clients.</param>
/// <param name="Burn">The burn it sets others on fire with.</param>
/// <param name="Balls">How the balls it throws fly.</param>
/// <param name="Body">The players' bodies.</param>
internal sealed record GroundFireKind(GroundFireDefinition Definition, ArcFireLook Look, BurningEffect Burn, ArcGroundFireProfile Balls, ArcTargetBody Body);

/// <summary>
/// The fire a dead ARC, a grenade or a launcher's round leaves on the ground (see <see cref="GroundFireDefinition"/>). It throws its
/// balls all around at once; they fly, bounce and roll in fixed steps, so the same throw spreads the same way however often the raid
/// advances it.
/// </summary>
public sealed class WorldFirePatch : WorldArcFire
{
    private const double Still = 1e-6;

    private readonly GroundFireKind _kind;
    private readonly List<BouncingBall> _balls = [];
    private int _steps;
    private int _burns;

    /// <summary>Throws the fire.</summary>
    /// <param name="number">Its number in the raid, from 0.</param>
    /// <param name="arc">The ARC that left it; null for the fire of a raider.</param>
    /// <param name="location">Where the ARC died or the grenade went off, in world centimetres.</param>
    /// <param name="rotation">How the ARC lay.</param>
    /// <param name="litAt">Raid clock at that moment.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="collision">The map's collision.</param>
    /// <param name="random">Draws the throw.</param>
    internal WorldFirePatch(int number, WorldArc? arc, Vector3D location, Rotator rotation, double litAt, GroundFireKind kind, CollisionWorld collision, Random random)
        : base(number, arc, location, rotation, litAt, kind.Body)
    {
        _kind = kind;
        (GroundFireDefinition fire, _, _, ArcGroundFireProfile balls, _) = kind;
        for (int ball = 0; ball < fire.MaxFlames; ball++)
        {
            double speed = Between(random, fire.MinThrowSpeed, fire.MaxThrowSpeed);
            double pitch = Between(random, balls.MinPitchDegrees, balls.MaxPitchDegrees) * Math.PI / 180;
            double heading = Between(random, 0, 2 * Math.PI);
            _balls.Add(new BouncingBall(location,
                new Vector3D(Math.Cos(heading) * Math.Cos(pitch) * speed, Math.Sin(heading) * Math.Cos(pitch) * speed, Math.Sin(pitch) * speed), balls.BallRadius, collision));
        }
    }

    internal WorldFirePatch(int number, WorldArc arc, Vector3D location, Rotator rotation, double litAt, ArcTargetBody body, ArcGroundFireProfile fire,
        CollisionWorld collision, Random random, ArcFireLook? look = null, int maxFlames = ArcFirePatches.MaxFlames,
        double seconds = ArcFirePatches.Seconds, double burnInterval = ArcFirePatches.BurnInterval)
        : this(number, arc, location, rotation, litAt,
            new GroundFireKind(ArcFirePatches.Kind with { MaxFlames = maxFlames, Seconds = seconds, BurnInterval = burnInterval }, look ?? ArcFireLook.Patch, BurningEffects.Fire, fire, body),
            collision, random)
    {
    }

    internal WorldFirePatch(int number, WorldArc arc, Vector3D location, Rotator rotation, double litAt, ArcFlameProfile profile, ArcGroundFireProfile fire,
        CollisionWorld collision, Random random)
        : this(number, arc, location, rotation, litAt, new ArcTargetBody(profile.TargetHalfHeight, profile.TargetRadius, profile.TargetHalfHeight), fire, collision, random)
    {
    }

    /// <summary>What it is.</summary>
    public GroundFireDefinition Definition => _kind.Definition;

    /// <inheritdoc/>
    public override double EndsAt => LitAt + Definition.Seconds;

    /// <inheritdoc/>
    public override ArcFireLook Look => _kind.Look;

    /// <inheritdoc/>
    public override BurningEffect Burn => _kind.Burn;

    /// <inheritdoc/>
    public override string Name => "ground fire";

    /// <summary>Whether it burned whoever is in it when it last advanced.</summary>
    internal bool Burned { get; private set; }

    /// <inheritdoc/>
    protected override double FlameRadius => Definition.FlameRadius;

    /// <inheritdoc/>
    protected override double FlameHeight => Definition.FlameRadius * 0.5;

    /// <summary>
    /// The share of its burn each part of an ARC takes that is in its flames (<see cref="GroundFires.Shares"/>). One whose parts' places
    /// are not known takes it on all that are left as soon as a flame touches the ball around it.
    /// </summary>
    /// <param name="body">The ARC.</param>
    /// <param name="health">The health of its parts, by part id.</param>
    /// <returns>The shares by part id; empty when no flame touches it.</returns>
    internal IReadOnlyDictionary<int, double> Shares(ArcBlastBody body, IReadOnlyList<double> health)
    {
        Vector3D[] near = [.. Flames.Select(Middle).Where(middle => ArcRoutes.Distance(middle, body.Centre) <= FlameRadius + body.Radius)];
        return near.Length == 0 ? ReadOnlyDictionary<int, double>.Empty : GroundFires.Shares(near.Select(Touching));

        IReadOnlyCollection<int> Touching(Vector3D middle) => body.Hull is { } hull
            ? [.. hull.Within(Double3.From(middle), FlameRadius).Select(part => part.PartId).Where(Stands)]
            : [.. Enumerable.Range(0, health.Count).Where(Stands)];

        bool Stands(int part) => health[part] > 0;
    }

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
            _balls.RemoveAll(ball => ball.Step(normal => Settles(ball) ? null : Rolling(BouncingBall.Bounced(ball.Velocity, normal, _kind.Balls.Bounciness))));
        }

        // It burns whoever is in it every so often, but not again as it goes out; advances that skipped one burn once.
        int burns = Math.Min((int)Math.Floor((age / Definition.BurnInterval) + Still), (int)Math.Ceiling((Definition.Seconds / Definition.BurnInterval) - Still) - 1);
        Burned = burns > _burns;
        if (!Burned)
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
        if (Flames.Any(flame => ArcRoutes.Distance(flame, ball.Location) < GroundFires.Spacing))
        {
            return false;
        }

        Light(ball.Location);
        return true;
    }

    // A slow ball that does not rise is pushed on the way it goes.
    private Vector3D Rolling(Vector3D velocity)
    {
        double speed = ArcRoutes.Distance(velocity, default);
        if (speed >= Definition.MinRollSpeed || velocity.Z > Still)
        {
            return velocity;
        }

        double flat = Math.Sqrt((velocity.X * velocity.X) + (velocity.Y * velocity.Y));
        (double x, double y) = flat > Still ? (velocity.X / flat, velocity.Y / flat) : (1, 0);
        double push = Definition.MinRollSpeed - speed;
        return velocity with { X = velocity.X + (x * push), Y = velocity.Y + (y * push) };
    }

    private static double Between(Random random, double min, double max) => min + (random.NextDouble() * (max - min));
}
