using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>What moves an ARC that can charge at its target (<see cref="ArcRamming"/>).</summary>
internal interface IArcCharger
{
    /// <summary>The charge it is on, which goes before anything else it would do; null for none.</summary>
    ArcCharge? Charge { get; set; }

    /// <summary>Its middle, in world centimetres.</summary>
    Double3 Middle { get; }

    /// <summary>How it moves, in centimetres a second.</summary>
    Double3 Velocity { get; }

    /// <summary>How fast it goes after its target, in centimetres a second.</summary>
    double ChaseSpeed { get; }

    /// <summary>Whether it can move at all.</summary>
    bool Moves { get; }

    /// <summary>Whether nothing is in its way straight to a place on the ground.</summary>
    /// <param name="place">The place, in world centimetres.</param>
    /// <returns>True when it could go straight there, or near enough to it.</returns>
    bool Straight(Vector3D place);
}
