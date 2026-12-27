using System.Globalization;
using System.Numerics;
using Ares.Common.Game;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Collision;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;

namespace Ares.Raid.World.Players;

/// <summary>Why a reported bullet hit failed server-side validation.</summary>
public enum ShotRejectionReason
{
    /// <summary>The hit passed all enabled checks.</summary>
    None = 0,

    /// <summary>The hit trace started too far from the shooter's known character position.</summary>
    OriginMismatch = 1,

    /// <summary>The hit exceeded the weapon's allowed distance or world range limit.</summary>
    OutOfRange = 2,

    /// <summary>The shot arrived sooner than the firearm's fire rate allows.</summary>
    FireRateExceeded = 3,

    /// <summary>The impact direction deviated too far from the trace or expected aim direction.</summary>
    InvalidAimCone = 4,

    /// <summary>Static world collision blocks the line from the shot origin to the impact point.</summary>
    WallObstruction = 5,
}

/// <summary>Outcome of validating one reported bullet hit.</summary>
/// <param name="Accepted">Whether the raid should apply the hit's damage and reactions.</param>
/// <param name="Reason">Failure reason, or <see cref="ShotRejectionReason.None"/> when valid.</param>
/// <param name="Detail">Short diagnostic detail for operator logs, or null when valid.</param>
public readonly record struct ShotValidationResult(bool Accepted, ShotRejectionReason Reason, string? Detail)
{
    /// <summary>Valid hit result.</summary>
    public static ShotValidationResult Valid { get; } = new(true, ShotRejectionReason.None, null);
}

/// <summary>
/// Server-side shot validation for distance, origin offset, fire-rate cadence, aim cone/direction sanity,
/// and static wall obstruction against <see cref="CollisionWorld"/>. Safe defaults keep it in
/// <see cref="ValidationMode.LogOnly"/> with generous latency leeway.
/// </summary>
public sealed class ShotValidator
{
    /// <summary>Hard world cap on bullet travel distance, in centimetres (2 km).</summary>
    private const double MaxWorldShotDistance = 200000;

    /// <summary>Base maximum offset between shooter character position and reported trace start, in centimetres.</summary>
    private const double BaseOriginTolerance = 500;

    /// <summary>Gap stopped short of the impact point during line-of-sight wall checks, in centimetres.</summary>
    private const double WallCheckGap = 25;

    private readonly CollisionWorld? _collision;
    private readonly Dictionary<(long Shooter, Guid Gun), (int ShotNumber, double At)> _lastShots = [];

    /// <summary>Initializes a new validator using optional world collision and settings.</summary>
    /// <param name="collision">World collision used for wall obstruction raycasts, or null to skip LOS checks.</param>
    /// <param name="settings">Validation settings; defaults to <see cref="RaidSettings.Default"/>.</param>
    public ShotValidator(CollisionWorld? collision, RaidSettings? settings = null)
    {
        RaidSettings effective = settings ?? RaidSettings.Default;
        _collision = collision;
        Mode = effective.ShotValidation;
        RangeToleranceMultiplier = Math.Max(1.0, effective.ShotRangeToleranceMultiplier);
        AimConeToleranceDegrees = Math.Clamp(effective.ShotAimConeToleranceDegrees, 1.0, 180.0);
        CadenceToleranceRatio = Math.Clamp(effective.ShotCadenceToleranceRatio, 0.0, 0.9);
    }

    /// <summary>Current enforcement mode.</summary>
    private ValidationMode Mode { get; }

    /// <summary>Multiplier applied to allowed range and origin offset.</summary>
    private double RangeToleranceMultiplier { get; }

    /// <summary>Maximum allowed angle in degrees between trace/expected direction and impact direction.</summary>
    private double AimConeToleranceDegrees { get; }

    /// <summary>Fraction subtracted from the firearm's minimum shot interval for jitter leeway.</summary>
    private double CadenceToleranceRatio { get; }

    /// <summary>Total hits flagged as anomalous across all checks.</summary>
    public int FlaggedCount { get; private set; }

    /// <summary>Total hits rejected (only incremented in <see cref="ValidationMode.Enforce"/> mode).</summary>
    public int RejectedCount { get; private set; }

    /// <summary>Diagnostic log lines for flagged or rejected shots.</summary>
    public EventLog<string> Events { get; } = [];

    /// <summary>Validates a reported bullet hit.</summary>
    /// <param name="hit">The bullet hit report.</param>
    /// <param name="shooterLocation">Known server character position of the shooter, or null if unknown.</param>
    /// <param name="expectedAimDirection">Optional server-side expected aim direction (unit vector).</param>
    /// <param name="maxWeaponRange">Optional override for max weapon range in centimetres.</param>
    /// <returns>Validation result; in <see cref="ValidationMode.LogOnly"/> anomalies are logged and still accepted.</returns>
    public ShotValidationResult Validate(BulletHit hit, Vector3D? shooterLocation, Vector3D? expectedAimDirection = null, double? maxWeaponRange = null)
    {
        ArgumentNullException.ThrowIfNull(hit);
        if (Mode == ValidationMode.Off)
        {
            return ShotValidationResult.Valid;
        }

        double rangeMultiplier = Math.Max(1.0, RangeToleranceMultiplier);
        Double3 start = Double3.From(hit.TraceStart);
        Double3 impact = Double3.From(hit.ImpactPoint);
        Double3 traceEnd = Double3.From(hit.TraceEnd);

        // 1. Origin mismatch check
        if (shooterLocation is { } knownLocation)
        {
            double originOffset = (start - Double3.From(knownLocation)).Length();
            double maxOriginOffset = BaseOriginTolerance * rangeMultiplier;
            if (originOffset > maxOriginOffset)
            {
                return Handle(hit, ShotRejectionReason.OriginMismatch,
                    string.Create(CultureInfo.InvariantCulture, $"origin offset {originOffset:F0} cm > {maxOriginOffset:F0} cm"));
            }
        }

        // 2. Distance / range check
        double distance = (impact - start).Length();
        double reportedMax = hit.RangeLeft >= 0 ? (distance + hit.RangeLeft) * rangeMultiplier : MaxWorldShotDistance;
        double effectiveMax = maxWeaponRange is > 0
            ? Math.Min(MaxWorldShotDistance, maxWeaponRange.Value * rangeMultiplier)
            : Math.Min(MaxWorldShotDistance, reportedMax);
        if (distance > effectiveMax)
        {
            return Handle(hit, ShotRejectionReason.OutOfRange,
                string.Create(CultureInfo.InvariantCulture, $"distance {distance:F0} cm > {effectiveMax:F0} cm"));
        }

        // 3. Fire-rate / cadence check (only when a new shot number arrives for this gun)
        if (hit.Shot is { Stats.FireRate: > 0 } shot)
        {
            (long Shooter, Guid Gun) key = (hit.Shooter, shot.Gun);
            if (_lastShots.TryGetValue(key, out (int ShotNumber, double At) previous) && shot.Number != previous.ShotNumber)
            {
                double minInterval = (60.0 / shot.Stats.FireRate) * (1.0 - Math.Clamp(CadenceToleranceRatio, 0.0, 0.9));
                double elapsed = hit.At - previous.At;
                if (elapsed >= 0 && elapsed < minInterval)
                {
                    return Handle(hit, ShotRejectionReason.FireRateExceeded,
                        string.Create(CultureInfo.InvariantCulture, $"interval {elapsed:F3}s < {minInterval:F3}s for {shot.Firearm} ({shot.Stats.FireRate:F0} rpm)"));
                }
            }

            _lastShots[key] = (shot.Number, hit.At);
        }

        // 4. Aim cone / direction sanity check
        if (distance > 1.0)
        {
            Double3 impactDir = (impact - start).Normalized();
            double maxCone = Math.Clamp(AimConeToleranceDegrees, 1.0, 180.0);
            Double3 traceDir = traceEnd - start;
            if (traceDir.LengthSquared() > 1e-6)
            {
                double angle = AngleDegrees(impactDir, traceDir.Normalized());
                if (angle > maxCone)
                {
                    return Handle(hit, ShotRejectionReason.InvalidAimCone,
                        string.Create(CultureInfo.InvariantCulture, $"trace angle {angle:F1} deg > {maxCone:F1} deg"));
                }
            }

            if (expectedAimDirection is { } expected && Double3.From(expected).LengthSquared() > 1e-6)
            {
                double angle = AngleDegrees(impactDir, Double3.From(expected).Normalized());
                if (angle > maxCone)
                {
                    return Handle(hit, ShotRejectionReason.InvalidAimCone,
                        string.Create(CultureInfo.InvariantCulture, $"aim angle {angle:F1} deg > {maxCone:F1} deg"));
                }
            }
        }

        // 5. Line-of-sight / wall obstruction check against static world collision
        if (_collision is null || distance <= WallCheckGap)
        {
            return ShotValidationResult.Valid;
        }

        Double3 toImpact = impact - start;
        Vector3 direction = new((float)toImpact.X, (float)toImpact.Y, (float)toImpact.Z);
        double checkDistance = distance - WallCheckGap;
        CollisionHit? blocker = _collision.Raycast(hit.TraceStart, direction, checkDistance,
            GameCollisionChannels.PlayerTraceProjectile, CollisionComplexity.Simple);
        return blocker is not null
            ? Handle(hit, ShotRejectionReason.WallObstruction,
                string.Create(CultureInfo.InvariantCulture, $"blocked by {_collision.HitName(blocker.Value)} at {blocker.Value.Distance:F0} cm (target {distance:F0} cm)"))
            : ShotValidationResult.Valid;
    }

    private ShotValidationResult Handle(BulletHit hit, ShotRejectionReason reason, string detail)
    {
        FlaggedCount++;
        bool rejected = Mode == ValidationMode.Enforce;
        if (rejected)
        {
            RejectedCount++;
        }

        string tag = rejected ? "enforced" : "log-only";
        Events.Add(string.Create(CultureInfo.InvariantCulture,
            $"player {hit.Shooter} bullet {hit.BulletId} [{tag}] {reason}: {detail}"));
        return new ShotValidationResult(!rejected, reason, detail);
    }

    private static double AngleDegrees(Double3 a, Double3 b)
    {
        double dot = Math.Clamp((a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z), -1.0, 1.0);
        return Math.Acos(dot) * (180.0 / Math.PI);
    }
}
