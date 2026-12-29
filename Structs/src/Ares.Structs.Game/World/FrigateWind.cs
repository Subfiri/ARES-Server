using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;

namespace Ares.Structs.Game.World;

/// <summary>
/// A box behind one of the Frigate's exhausts (<c>AFrigateExhaust</c>) in which its wind blows, in turns, along the box from
/// its back to its front. Everything is relative to the ship.
/// </summary>
/// <param name="Actor">Name of the exhaust's actor.</param>
/// <param name="Location">Centre of the box.</param>
/// <param name="Yaw">Which way the wind blows, in degrees.</param>
/// <param name="Extent">Half the size of the box, the first along the wind.</param>
/// <param name="Speed">Speed of the wind at its strongest, in world units per second.</param>
/// <param name="StartsAfterSeconds">World time at which its turns start; it does not blow before.</param>
/// <param name="Cycle">Its strength over a turn, from 0 to 1; the next turn starts after the last key.</param>
/// <param name="Falloff">Its strength along the box, from 0 at its back to 1 at its front.</param>
public sealed record FrigateWind(string Actor, Vector3D Location, double Yaw, Vector3D Extent, double Speed, double StartsAfterSeconds,
    IReadOnlyList<FloatCurveKey> Cycle, IReadOnlyList<FloatCurveKey> Falloff);

/// <summary>What the wind of the Frigate does to a character's movement, and what shelters from it.</summary>
public static class FrigateWindParameters
{
    /// <summary>Factor on the wind's speed for a character off the ground.</summary>
    public const double AirFactor = 1.5;

    /// <summary>Seconds in which the wind brings a character that nothing slows to its own speed.</summary>
    public const double SecondsToSpeed = 0.45;

    /// <summary>Speed of the wind from which on it has its full effect on a character's grip, in world units per second.</summary>
    public const double FullEffectSpeed = 100;

    /// <summary>The most ground friction a character keeps in the full wind.</summary>
    public const double Friction = 2;

    /// <summary>The most braking friction a character keeps in the full wind.</summary>
    public const double BrakingFriction = 0.75;

    /// <summary>Part of a character's own acceleration against the wind that the wind takes away.</summary>
    public const double AgainstInputShare = 0.4;

    /// <summary>Component size up to which a wind counts as none.</summary>
    public const double NoWind = 1e-4;

    /// <summary>Distance from the back of the box within which nothing shelters a character, in world units; nor does what is that near to it.</summary>
    public const double UnshelteredReach = 200;

    /// <summary>Distance to something in the wind's way up to which it shelters a character fully, in world units.</summary>
    public const double FullShelter = 200;

    /// <summary>Distance beyond <see cref="FullShelter"/> over which the shelter fades, in world units.</summary>
    public const double ShelterFade = 200;
}

/// <summary>The exhausts of the Frigate and their members, by script member name.</summary>
public static class FrigateExhaustMembers
{
    /// <summary>Script path of an exhaust (<c>AFrigateExhaust</c>).</summary>
    public const string ActorClass = "/Script/Angelscript.FrigateExhaust";

    /// <summary>Name of an exhaust's root component.</summary>
    public const string Root = "Root";

    /// <summary>Name of the box its wind blows in.</summary>
    public const string Box = "BoxCollision";

    /// <summary><c>MaxWindSpeed</c>.</summary>
    public const string Speed = "MaxWindSpeed";

    /// <summary><c>MaxWindSpeed</c> of an exhaust that stores none.</summary>
    public const double DefaultSpeed = 400;

    /// <summary><c>StartCycleOffset</c>, 0 by default.</summary>
    public const string StartsAfter = "StartCycleOffset";

    /// <summary><c>WindCycleCurve</c>.</summary>
    public const string Cycle = "WindCycleCurve";

    /// <summary><c>WindDistanceFalloffCurve</c>.</summary>
    public const string Falloff = "WindDistanceFalloffCurve";
}
