namespace Ares.Common.Game.Enemies;

/// <summary>What every ARC's movement has in common, however it moves (<see cref="ArcMovementProfile"/>, <see cref="ArcRollingProfile"/>).</summary>
public interface IArcMovement
{
    /// <summary>Radius of the sphere that collides with the world, in centimetres.</summary>
    double BodyRadius { get; }

    /// <summary>Its mass, in kilograms.</summary>
    double Mass { get; }

    /// <summary>Fastest idle speed, in centimetres per second.</summary>
    double IdleSpeed { get; }

    /// <summary>How it meets other ARCs.</summary>
    ArcContactProfile Contact { get; }

    /// <summary>How high it is placed above the ground it moves on, in centimetres; null for an ARC that flies.</summary>
    double? GroundHeight { get; }

    /// <summary>Radius of the sphere that must fit through the map between two places for it to be moved from one to the other, in centimetres.</summary>
    double PassRadius => BodyRadius;

    /// <summary>Radius an explosion needs to cover all of it, in centimetres.</summary>
    double CoveringRadius => BodyRadius;
}
