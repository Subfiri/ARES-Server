using System.Collections.Immutable;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.GameData;

/// <summary>
/// The lasers of the ARC classes, checked for consistency with their damage models: capability ids, parts and value ranges.
/// </summary>
public sealed class ArcLaserSets
{
    // Far more beams than any laser fires.
    private const int MaxBeams = 100;

    /// <summary>Checks and indexes lasers.</summary>
    /// <param name="sets">The lasers of each ARC class that has any.</param>
    /// <param name="damage">The damage models of the ARC classes.</param>
    /// <exception cref="GameDataException">A laser cannot belong to its ARC or has a value out of range.</exception>
    public ArcLaserSets(ImmutableArray<ArcLaserSet> sets, ArcDamageModels damage)
    {
        ArgumentNullException.ThrowIfNull(damage);
        All = sets;
        foreach (ArcLaserSet set in All)
        {
            Check(set, damage);
        }

        ByClass = GameDataIndex.Unique(All.Select(set => (set.ArcClass, set)), "ARC laser set of class", StringComparer.Ordinal);
    }

    /// <summary>Every ARC class with lasers, ordered by class path.</summary>
    public ImmutableArray<ArcLaserSet> All { get; }

    /// <summary>The laser sets by ARC class path (<see cref="ArcLaserSet.ArcClass"/>); a class without lasers has none.</summary>
    public IReadOnlyDictionary<string, ArcLaserSet> ByClass { get; }

    private static void Check(ArcLaserSet set, ArcDamageModels damage)
    {
        if (!damage.ByClass.TryGetValue(set.ArcClass, out ArcDamageModel? model))
        {
            throw Invalid($"The ARC lasers of {set.ArcClass} belong to a class without a damage model");
        }

        if (set.Lasers.Count == 0 || set.Lasers.Select(laser => laser.CapabilityId).Distinct().Count() != set.Lasers.Count)
        {
            throw Invalid($"The ARC lasers of {set.ArcClass} need at least one laser and distinct capability ids");
        }

        foreach (ArcLaser laser in set.Lasers)
        {
            Check($"The ARC laser {laser.CapabilityId} of {set.ArcClass}", laser, model.Parts.Count);
        }
    }

    private static void Check(string where, ArcLaser laser, int parts)
    {
        if (laser.CapabilityId is < 0 or > byte.MaxValue || laser.PartIds.Count == 0 || laser.PartIds.Any(part => part < 0 || part >= parts)
            || !laser.PartIds.SequenceEqual(laser.Muzzles.Select(muzzle => muzzle.PartId)))
        {
            throw Invalid($"{where} needs a capability id from 0 to {byte.MaxValue}, parts among its ARC's parts and a muzzle for each");
        }

        double[] notNegative = [laser.WindUpSeconds, laser.WindDownSeconds, laser.BeamGapSeconds, laser.Beyond, laser.ShootPast];
        bool valid = laser.RequiredIntactness is >= 0 and <= 1
            && notNegative.All(value => double.IsFinite(value) && value >= 0)
            && Positive(laser.BeamSeconds) && Positive(laser.Radius) && Positive(laser.DamageGapSeconds)
            && laser.Beams is > 0 and <= MaxBeams && (laser.Beams == 1 || laser.BeamGapSeconds >= laser.BeamSeconds)
            && laser.Damage.Count > 0
            && laser.Damage.All(damage => Enum.IsDefined(damage.Type) && double.IsFinite(damage.Amount) && damage.Amount >= 0);
        if (!valid)
        {
            throw Invalid($"{where} needs an intactness share from 0 to 1, finite timings and distances, beams that do not overlap and damage of known types");
        }

        if (laser is { Chase: not null, Swipe: not null } || !Fits(laser.Chase) || laser.Swipe?.Any(leg => !Positive(leg.Seconds) || !double.IsFinite(leg.From) || !double.IsFinite(leg.To)) == true
            || laser.Swipe is { Count: 0 }
            || laser.Scorch is { } scorch && !(Positive(scorch.Radius) && Positive(scorch.Seconds) && scorch.MaxSlope is >= 0 and <= 90)
            || laser.Pattern is { } pattern && !(pattern.Kind == ArcActivationPatternKind.Procedural && Positive(pattern.TimeBetweenActivations)
                && Positive(pattern.DesiredPatternDuration) && double.IsFinite(pattern.TimeBetweenActivationsRandomness) && pattern.TimeBetweenActivationsRandomness >= 0
                && Enum.IsDefined(pattern.BurstType))
            || !Fits(laser.MultiTarget))
        {
            throw Invalid($"{where} needs either a chase or a sweep of positive speeds and times, scorched ground of a positive size, a procedural pattern of positive times and valid multi-target timings");
        }
    }

    private static bool Fits(ArcLaserChase? chase) =>
        chase is null || (Positive(chase.NearSpeed) && Positive(chase.FarSpeed) && Positive(chase.MaxDistance) && chase.NearDistance >= 0 && chase.FarDistance >= chase.NearDistance);

    private static bool Fits(ArcLaserMultiTarget? multiTarget) =>
        multiTarget is null || (multiTarget.MaxNumTargets is null or > 0
            && NonNegativeOrNull(multiTarget.TargetConeAngleDegrees)
            && NonNegativeOrNull(multiTarget.TimeBetweenWindups)
            && NonNegativeOrNull(multiTarget.TimeBetweenLastWindupAndFirstActivation)
            && NonNegativeOrNull(multiTarget.TimeBetweenShots)
            && NonNegativeOrNull(multiTarget.MinTargetClearShot));

    private static bool NonNegativeOrNull(double? value) => value is null || (double.IsFinite(value.Value) && value.Value >= 0);

    private static bool Positive(double value) => value > 0 && double.IsFinite(value);

    private static GameDataException Invalid(string problem) => new($"{problem}. Run the ARES-GameDataExtract of this ARES version again.");
}
