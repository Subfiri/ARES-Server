using Ares.Structs.Core.Geometry;

namespace Ares.Raid.World.Players;

/// <summary>
/// Clamps extreme client-reported velocity deltas while allowing higher impulse headroom
/// during grapple, zipline, and capsule knockback states to avoid false rubberbanding.
/// </summary>
public static class ClientVelocityClamp
{
    /// <summary>Default maximum velocity change per second during normal movement (cm/s²).</summary>
    public const double DefaultMaxDeltaPerSecond = 2500.0;

    /// <summary>Multiplier applied to <see cref="DefaultMaxDeltaPerSecond"/> during grapple, zipline, or knockback.</summary>
    public const double ImpulseHeadroomMultiplier = 4.0;

    /// <summary>
    /// Clamps <paramref name="reported"/> so its change from <paramref name="previous"/> does not exceed
    /// the allowed delta for <paramref name="deltaSeconds"/> and movement mode.
    /// </summary>
    public static Vector3D ClampDelta(
        Vector3D previous,
        Vector3D reported,
        double deltaSeconds,
        bool isGrappling = false,
        bool isZiplining = false,
        bool isKnockback = false,
        double maxDeltaPerSecond = DefaultMaxDeltaPerSecond)
    {
        double prevX = FiniteOrZero(previous.X);
        double prevY = FiniteOrZero(previous.Y);
        double prevZ = FiniteOrZero(previous.Z);

        double repX = FiniteOrZero(reported.X);
        double repY = FiniteOrZero(reported.Y);
        double repZ = FiniteOrZero(reported.Z);

        if (!double.IsFinite(deltaSeconds) || deltaSeconds <= 0 || !double.IsFinite(maxDeltaPerSecond) || maxDeltaPerSecond <= 0)
        {
            return new Vector3D(prevX, prevY, prevZ);
        }

        double rate = isGrappling || isZiplining || isKnockback
            ? maxDeltaPerSecond * ImpulseHeadroomMultiplier
            : maxDeltaPerSecond;
        double maxDelta = rate * deltaSeconds;

        double dx = repX - prevX;
        double dy = repY - prevY;
        double dz = repZ - prevZ;
        double magnitude = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
        if (magnitude <= maxDelta || magnitude <= 0)
        {
            return new Vector3D(repX, repY, repZ);
        }

        double scale = maxDelta / magnitude;
        return new Vector3D(
            prevX + (dx * scale),
            prevY + (dy * scale),
            prevZ + (dz * scale));
    }

    private static double FiniteOrZero(double value) => double.IsFinite(value) ? value : 0.0;
}
