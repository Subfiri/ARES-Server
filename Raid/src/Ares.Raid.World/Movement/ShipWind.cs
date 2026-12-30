using System.Numerics;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Assets;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Movement;

/// <summary>
/// The wind behind the exhausts of a raid's Frigate (<see cref="FrigateWind"/>). Each client works it out from the raid's time
/// and from where its character is, and moves the character by it, so the server does the same. What stands between the
/// character and the exhaust shelters it.
/// </summary>
public sealed class ShipWind
{
    private readonly Zone[] _zones;

    /// <summary>Creates the wind of a ship that has come down.</summary>
    /// <param name="winds">Where it blows on the ship.</param>
    /// <param name="ship">Where the ship is.</param>
    public ShipWind(IReadOnlyList<FrigateWind> winds, FrigatePose ship)
    {
        ArgumentNullException.ThrowIfNull(winds);
        ArgumentNullException.ThrowIfNull(ship);
        Vector3D heading = Heading(ship.Yaw);
        _zones =
        [
            .. winds.Select(wind => new Zone(wind,
                new Vector3D(ship.Location.X + (wind.Location.X * heading.X) - (wind.Location.Y * heading.Y),
                    ship.Location.Y + (wind.Location.X * heading.Y) + (wind.Location.Y * heading.X),
                    ship.Location.Z + wind.Location.Z),
                Heading(ship.Yaw + wind.Yaw))),
        ];
    }

    /// <summary>The wind at a point.</summary>
    /// <param name="point">The middle of a character's body.</param>
    /// <param name="time">World time, in seconds.</param>
    /// <param name="world">What can shelter the character, or null for nothing.</param>
    /// <param name="stopped">The winds that blow no more, a bit for each by its index.</param>
    /// <returns>Its velocity, zero where and when none blows.</returns>
    public Vector3D At(Vector3D point, double time, CollisionWorld? world, uint stopped = 0)
    {
        if (!double.IsFinite(time) || !double.IsFinite(point.X) || !double.IsFinite(point.Y) || !double.IsFinite(point.Z))
        {
            return default;
        }

        Vector3D total = default;
        for (int zone = 0; zone < _zones.Length; zone++)
        {
            if (zone < 32 && (stopped & (1u << zone)) != 0)
            {
                continue;
            }

            (FrigateWind wind, Vector3D centre, Vector3D way) = _zones[zone];
            Vector3D from = new(point.X - centre.X, point.Y - centre.Y, point.Z - centre.Z);
            double along = (from.X * way.X) + (from.Y * way.Y);
            double across = (from.Y * way.X) - (from.X * way.Y);
            if (wind.Extent.X <= Math.Abs(along) || wind.Extent.Y <= Math.Abs(across) || wind.Extent.Z <= Math.Abs(from.Z))
            {
                continue;
            }

            double strength = StrengthAt(wind, time);
            if (!double.IsFinite(strength) || strength <= 0)
            {
                continue;
            }

            double behind = along + wind.Extent.X;
            double speed = wind.Speed * strength * FloatCurve.Evaluate(wind.Falloff, behind / wind.Extent.X * 0.5, 0) * Shelter(world, point, way, behind);
            if (!double.IsFinite(speed))
            {
                continue;
            }

            total = new Vector3D(total.X + (way.X * speed), total.Y + (way.Y * speed), 0);
        }

        return total;
    }

    // How strong the wind is in its turns, from 0 to 1.
    private static double StrengthAt(FrigateWind wind, double time)
    {
        if (time <= wind.StartsAfterSeconds || wind.Cycle.Count == 0)
        {
            return 0;
        }

        double cycleLength = wind.Cycle[^1].Time;
        return !double.IsFinite(cycleLength) || cycleLength <= 0
            ? 0
            : FloatCurve.Evaluate(wind.Cycle, (time - wind.StartsAfterSeconds) % cycleLength, 0);
    }

    // How much of the wind reaches a point that is a distance in front of the back of its box, from 0 to 1.
    private static double Shelter(CollisionWorld? world, Vector3D point, Vector3D way, double behind)
    {
        double reach = Math.Min(behind, FrigateWindParameters.FullShelter + FrigateWindParameters.ShelterFade);
        return behind > FrigateWindParameters.UnshelteredReach
            && world?.Raycast(point, new Vector3((float)-way.X, (float)-way.Y, 0), reach, GameCollisionChannels.PlayerTraceProjectile, CollisionComplexity.Simple) is { } hit
            && behind - hit.Distance > FrigateWindParameters.UnshelteredReach
            ? Math.Clamp((hit.Distance - FrigateWindParameters.FullShelter) / FrigateWindParameters.ShelterFade, 0, 1)
            : 1;
    }

    private static Vector3D Heading(double degrees)
    {
        (double sine, double cosine) = Math.SinCos(degrees * Math.PI / 180);
        return new Vector3D(cosine, sine, 0);
    }

    // A box in the world: its centre and which way its wind blows.
    private readonly record struct Zone(FrigateWind Wind, Vector3D Centre, Vector3D Way);
}
