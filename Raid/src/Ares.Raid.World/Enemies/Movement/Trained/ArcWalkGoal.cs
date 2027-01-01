using Ares.Raid.World.Collision;

namespace Ares.Raid.World.Enemies.Movement.Trained;

/// <summary>What an ARC that learned to walk is told.</summary>
/// <param name="Place">Where it goes, in world centimetres.</param>
/// <param name="Focus">What it faces: when it turns on the spot, and as it walks if it learned to walk any way it faces.</param>
/// <param name="Speed">How fast it goes, in cm/s; 0 to stay.</param>
/// <param name="TurnSpeed">How fast it turns on the spot, in degrees per second.</param>
/// <param name="Turning">Whether it turns on the spot.</param>
internal readonly record struct ArcWalkGoal(Double3 Place, Double3 Focus, double Speed, double TurnSpeed, bool Turning);
