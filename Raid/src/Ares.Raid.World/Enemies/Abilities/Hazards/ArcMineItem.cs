using System.Numerics;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities.Hazards;

/// <summary>How an ARC's mine flies until it lands, for the server and for clients alike.</summary>
public static class ArcMineFlight
{
    /// <summary>How far it can fly, in centimetres.</summary>
    public const float Range = 1400000;

    /// <summary>The share of gravity that pulls it down.</summary>
    public const float GravityScale = 1;
}

/// <summary>
/// A mine an ARC threw, where it landed. It feels people near it move: the faster and the nearer, the sooner it is full, and
/// a moment later it blows up. Left alone, it calms down again, unless it is almost full already. A hit blows it up too, and
/// so does an ARC that walks into it. Once its ARC is gone, it blows up by itself some time later.
/// </summary>
/// <param name="number">Its number in the raid.</param>
/// <param name="arc">The ARC that threw it.</param>
/// <param name="layer">The mines (game data).</param>
/// <param name="location">Where it lies, in world centimetres.</param>
/// <param name="normal">The normal of the surface it lies on, of unit length.</param>
/// <param name="since">Raid clock when it landed.</param>
public sealed class ArcMineItem(int number, WorldArc arc, ArcMineLayer layer, Vector3D location, Vector3 normal, double since) : WorldArcHazard(number, arc, layer.MineClass, since)
{
    private readonly ArcMine _mine = layer.Mine;
    private double _clock = since;
    private double _health = layer.Mine.Health;

    // How full it is, 0 to 1, and when it blows up once it is.
    private double _full;
    private double _blowsAt = double.PositiveInfinity;

    /// <summary>What it is part of.</summary>
    internal ArcMineLayer Layer { get; } = layer;

    /// <inheritdoc/>
    public override Vector3D Location { get; } = location;

    /// <inheritdoc/>
    public override Rotator Rotation { get; } = Upright(Double3.From(normal));

    /// <inheritdoc/>
    public override bool Flies => false;

    /// <summary>Where its explosion goes off: a little off the surface it lies on.</summary>
    internal Vector3D Origin { get; } = (Double3.From(location) + (Double3.From(normal) * 5)).ToVector3D();

    /// <summary>How much it feels, which clients show.</summary>
    public ArcMineState State => EndedAt is not null || _full >= _mine.HighThreshold ? ArcMineState.High : _full >= _mine.LowThreshold ? ArcMineState.Low : ArcMineState.Inactive;

    /// <summary>When it blows up because its ARC is gone; infinity while it stays.</summary>
    internal double TimesOutAt { get; set; } = double.PositiveInfinity;

    /// <summary>A hit on it.</summary>
    /// <param name="damage">How much it takes.</param>
    internal void Hit(double damage) => _health -= damage;

    /// <summary>Feels who is near it since the last time.</summary>
    /// <param name="now">Raid clock.</param>
    /// <param name="players">The players.</param>
    /// <returns>Whether it blows up now.</returns>
    internal bool Feel(double now, IReadOnlyList<ArcSensedPlayer> players)
    {
        double seconds = Math.Max(now - _clock, 0);
        _clock = now;
        if (_health <= 0 || now >= _blowsAt || now >= TimesOutAt)
        {
            return true;
        }

        if (!double.IsPositiveInfinity(_blowsAt))
        {
            return false;
        }

        double rate = 0;
        foreach (ArcSensedPlayer player in players)
        {
            double distance = ArcRoutes.Distance(player.Location, Location);
            double speed = ArcRoutes.Distance(player.Velocity, default);
            if (player.Status is not (PlayerStateStatus.Alive or PlayerStateStatus.Dbno) || distance > _mine.Radius || speed < _mine.MinSpeed)
            {
                continue;
            }

            rate = Math.Max(rate, Rate(speed, distance));
        }

        _full = Math.Clamp(_full + ((rate > 0 ? rate : -_mine.DecayRate) * seconds), 0, 1);
        _blowsAt = _full >= 1 ? now + _mine.FuseSeconds : _blowsAt;
        return false;
    }

    // How fast a player fills it, per second.
    private double Rate(double speed, double distance)
    {
        double quick = Math.Clamp((speed - _mine.MinSpeed) / Math.Max(_mine.MaxSpeed - _mine.MinSpeed, 1), 0, 1);
        return ArcHoverMath.Lerp(_mine.MinRate, _mine.MaxRate, Math.Pow(quick, _mine.Exponent)) * ArcHoverMath.Lerp(_mine.NearFactor, _mine.FarFactor, distance / _mine.Radius);
    }
}
