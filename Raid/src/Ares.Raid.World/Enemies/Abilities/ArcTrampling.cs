using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Physics;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// The feet of a giant, which hurt and push whoever is near one that comes down, and a player one meets on its way. A foot
/// on its way spares a player it hit for a while, and so do the ones that come down. A foot that stomps hurts in its own way
/// (<see cref="ArcStomping"/>), and on its way back from there it hurts no one.
/// </summary>
/// <param name="trample">What they do (game data).</param>
/// <param name="profile">Where it comes from.</param>
/// <param name="stride">The legs.</param>
internal sealed class ArcTrampling(ArcTrample trample, ArcTrampleProfile profile, IArcTreader stride) : IArcAbility
{
    // A foot farther from every player than this many of its radii meets none, so no one asks for more.
    private const double Near = 3;

    // It meets all within its radius alike.
    private static readonly FloatCurveKey[] s_even = [new(0, 1, CurveInterpolation.Linear, 0, 0), new(1, 1, CurveInterpolation.Linear, 0, 0)];

    private readonly ArcExplosion _landing = Blast(trample, trample.Area, trample.Damage.Amount) with { Push = trample.Push };

    // Whom a foot on its way meets: all within its radius alike, but none behind a wall, like those near one that comes down.
    private readonly ArcExplosion _meeting = Blast(trample, new BlastArea(string.Empty, trample.Swing.Radius, s_even, Occluded: true), trample.Swing.MostDamage);

    private readonly Dictionary<ulong, double> _spared = [];

    // Where each foot was, and the fastest it has been on its way; none before the first tick.
    private readonly (Double3 At, double Fastest)?[] _feet = new (Double3, double)?[stride.Legs.Count];

    private double _last;

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Trample;

    /// <summary>Always: nothing it does goes on.</summary>
    public bool Idle => true;

    /// <inheritdoc/>
    public bool HoldsStill => false;

    /// <inheritdoc/>
    public bool HoldsOthers => false;

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        double seconds = now - _last;
        _last = now;
        for (int leg = 0; leg < _feet.Length; leg++)
        {
            Double3 foot = stride.FootAt(leg);
            if (situation.Dead || seconds <= 0 || (stride is IArcStomper stomper && stomper.Stomps(leg)) || !(stride.Stands(leg) || stride.Swings(leg)))
            {
                _feet[leg] = null;
                continue;
            }

            if (stride.Swings(leg))
            {
                Double3 velocity = _feet[leg] is { } before ? (foot - before.At) * (1 / seconds) : default;
                _feet[leg] = (foot, Math.Max(_feet[leg]?.Fastest ?? 0, velocity.Length()));
                Meet(now, arc, foot, velocity, world);
                continue;
            }

            if (_feet[leg] is { } landed && landed.Fastest >= trample.MinimumSpeed)
            {
                Land(now, arc, foot, world);
            }

            _feet[leg] = (foot, 0);
        }
    }

    private void Land(double now, WorldArc arc, Double3 foot, IArcSurroundings world)
    {
        Vector3D origin = Origin(foot);
        if (world.Reach(arc, _landing, origin) is { } hits)
        {
            world.Hurt(arc, _landing, origin, hits with { Players = [.. hits.Players.Where(hit => !Spares(now, hit.Target))] }, now, trample.Damage.Type);
        }
    }

    private void Meet(double now, WorldArc arc, Double3 foot, Double3 velocity, IArcSurroundings world)
    {
        ArcFootSwing swing = trample.Swing;
        if (!world.Players.Any(player => (Double3.From(player.Location) - foot).LengthSquared() < Near * Near * swing.Radius * swing.Radius))
        {
            return;
        }

        Vector3D origin = Origin(foot);
        foreach (ArcBlastPlayerHit hit in world.WouldReach(arc, _meeting, origin)?.Players ?? [])
        {
            Vector3D own = world.Players.First(player => player.Target == hit.Target).Velocity;
            ForceMagnitude force = swing.PushAt((velocity - Double3.From(own)).Length());
            if (force == ForceMagnitude.None || Spares(now, hit.Target))
            {
                continue;
            }

            _spared[hit.Target] = now + swing.ImmuneSeconds;
            ArcExplosion blow = Blast(trample, _meeting.Area, swing.DamageOf(force));
            if (ArcExplosionRules.PlayerHit(blow, 1) is { } damage)
            {
                world.Hurt(arc, blow, origin, new ArcBlastHits([hit with { Hit = damage, Push = new Push(force, hit.Direction) }], []), now, trample.Damage.Type);
            }
        }
    }

    private bool Spares(double now, ulong player) => _spared.TryGetValue(player, out double until) && now < until;

    private Vector3D Origin(Double3 foot) => (foot + (ArcHoverMath.Up * profile.OriginHeight)).ToVector3D();

    // It is no capability, so it has no parts of its own that must be whole.
    private static ArcExplosion Blast(ArcTrample trample, BlastArea area, double damage) =>
        new(0, "Trample", [], 0, false, string.Empty, 0, 0, string.Empty, 0, trample.DamageEffect, [trample.Damage with { Amount = damage }], area, []);
}
