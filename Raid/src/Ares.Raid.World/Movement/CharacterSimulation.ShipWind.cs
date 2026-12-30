using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Movement;

/// <summary>
/// The wind of the Frigate on the character (<see cref="ShipWindMovement"/>): it pushes a character that walks, slides, crawls,
/// falls, is thrown, is pulled by a Snap Hook or is moved by an animation. A ram, a vault, a wall run, a ladder, a zipline and
/// a rope move it as without wind.
/// </summary>
public sealed partial class CharacterSimulation
{
    private Vector3D ShipWindNow => State.ShipWind ?? default;

    /// <summary>Sets the wind the next step moves the character in.</summary>
    /// <param name="storm">The wind of a storm, or null in a raid without one.</param>
    /// <param name="ship">The velocity of the wind on the Frigate, or null in a raid without one that has come down.</param>
    public void Blow(CharacterWind? storm, Vector3D? ship = null) => State = State with { Wind = storm, ShipWind = ship };

    // The velocity an animation gives the character, in the wind.
    private Vector3D InShipWind(Vector3D animated, bool airborne, double seconds) => ShipWindMovement.Animated(animated, State.Velocity, ShipWindNow, airborne, seconds);
}
