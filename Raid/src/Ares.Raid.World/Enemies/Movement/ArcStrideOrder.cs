using Ares.Raid.World.Collision;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Enemies.Movement;

/// <summary>Where a walking ARC is to go in a step.</summary>
/// <param name="Place">The place to walk toward, or null to stand.</param>
/// <param name="Speed">Its top speed, in centimetres per second.</param>
/// <param name="Left">How far it still has to walk before it is to stand, in centimetres.</param>
/// <param name="Face">Where it is to turn to, or null to face where it walks. One that only walks ahead turns there while it stands.</param>
internal readonly record struct ArcStrideOrder(Double3? Place, double Speed, double Left, Double3? Face)
{
    /// <summary>How sharply its way turns ahead, from 0 (straight) to 1.</summary>
    public double Bend { get; init; }

    /// <summary>Whether it has no strength: it sinks down over its feet until it has it again.</summary>
    public bool Weak { get; init; }

    /// <summary>Whether nobody is near who could see it: once it stands it may stop moving altogether.</summary>
    public bool Rests { get; init; }

    /// <summary>To stand, turned toward a place or as it is.</summary>
    /// <param name="face">The place, or null.</param>
    /// <returns>The order.</returns>
    public static ArcStrideOrder Stand(Double3? face = null) => new(null, 0, 0, face);
}

/// <summary>The ground a foot stands on.</summary>
/// <param name="Place">Where, in world centimetres.</param>
internal readonly record struct ArcFooting(Double3 Place)
{
    /// <summary>The way up from it (unit).</summary>
    public Double3 Normal { get; init; } = ArcHoverMath.Up;

    /// <summary>What it is made of.</summary>
    public PhysicalSurfaceType Surface { get; init; }
}
