using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// The ground one beam of a laser scorches (see <see cref="ArcScorches"/>). Each place burns for a while by itself; the actor
/// is gone with the last one after the beam.
/// </summary>
public sealed class WorldScorch : WorldArcFire
{
    private const double Still = 1e-6;

    private readonly ArcLaserScorch _scorch;
    private readonly List<(Rotator Up, double At)> _places = [];
    private bool _over;
    private int _burns;

    /// <summary>Starts with the first place.</summary>
    /// <param name="number">Its number among the raid's fires, from 0.</param>
    /// <param name="arc">The ARC whose laser it is.</param>
    /// <param name="scorch">What the laser does to the ground (game data).</param>
    /// <param name="burn">The burn it sets players on fire with.</param>
    /// <param name="location">The place, in world centimetres.</param>
    /// <param name="normal">The way out of the ground there (unit).</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="body">The players' bodies.</param>
    internal WorldScorch(int number, WorldArc arc, ArcLaserScorch scorch, BurningEffect burn, Vector3D location, Double3 normal, double now, ArcTargetBody body)
        : base(number, arc, location, default, now, body)
    {
        (_scorch, Burn) = (scorch, burn);
        Add(location, normal, now);
    }

    /// <inheritdoc/>
    public override double EndsAt => _over ? _places[^1].At + _scorch.Seconds : double.PositiveInfinity;

    /// <inheritdoc/>
    public override ArcFireLook Look => Burn == BurningEffects.VaporizerScorch ? ArcFireLook.VaporizerScorch : ArcFireLook.Scorch;

    /// <inheritdoc/>
    public override BurningEffect Burn { get; }

    /// <inheritdoc/>
    public override string Name => "scorched ground";

    /// <inheritdoc/>
    protected override double FlameRadius => _scorch.Radius;

    /// <inheritdoc/>
    protected override double FlameHeight => 0;

    /// <inheritdoc/>
    public override bool Shows(int flame, double now) => now - _places[flame].At < _scorch.Seconds;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object?> Parameters(int flame) => ArcScorches.PlaceAt(Flames[flame], _places[flame].Up);

    /// <summary>Scorches one more place.</summary>
    /// <param name="location">The place, in world centimetres.</param>
    /// <param name="normal">The way out of the ground there (unit).</param>
    /// <param name="now">Raid clock, in seconds.</param>
    internal void Add(Vector3D location, Double3 normal, double now)
    {
        const double Degrees = 180 / Math.PI;
        Light(location);
        _places.Add((new Rotator(Math.Atan2(normal.Z, double.Hypot(normal.X, normal.Y)) * Degrees, Math.Atan2(normal.Y, normal.X) * Degrees, 0), now));
    }

    /// <summary>The beam is over: no place comes any more.</summary>
    internal void Finish() => _over = true;

    /// <inheritdoc/>
    internal override IReadOnlyList<ArcGroundFireHit> Advance(double now, IReadOnlyList<ArcSensedPlayer> players)
    {
        int burns = (int)Math.Floor(((now - LitAt) / ArcScorches.BurnInterval) + Still);
        if (burns <= _burns)
        {
            return [];
        }

        _burns = burns;
        return Touched(now, players);
    }

    /// <inheritdoc/>
    protected override bool Hurts(int flame, double now) => now - _places[flame].At >= ArcScorches.GraceSeconds && Shows(flame, now);
}
