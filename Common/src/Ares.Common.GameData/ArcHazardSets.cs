using System.Collections.Immutable;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.GameData;

/// <summary>The hazards of the ARC classes that land, checked for consistency with their damage models: capability ids, parts and value ranges.</summary>
public sealed class ArcHazardSets
{
    /// <summary>Checks and indexes hazards.</summary>
    /// <param name="sets">The hazards of each ARC class that has any.</param>
    /// <param name="damage">The damage models of the ARC classes.</param>
    /// <exception cref="GameDataException">A hazard cannot belong to its ARC or has a value out of range.</exception>
    public ArcHazardSets(ImmutableArray<ArcHazardSet> sets, ArcDamageModels damage)
    {
        ArgumentNullException.ThrowIfNull(damage);
        All = sets;
        foreach (ArcHazardSet set in All)
        {
            Check(set, damage);
        }

        ByClass = GameDataIndex.Unique(All.Select(set => (set.ArcClass, set)), "ARC hazard set of class", StringComparer.Ordinal);
    }

    /// <summary>Every ARC class with hazards, ordered by class path.</summary>
    public ImmutableArray<ArcHazardSet> All { get; }

    /// <summary>The hazards by ARC class path (<see cref="ArcHazardSet.ArcClass"/>); a class without any has none.</summary>
    public IReadOnlyDictionary<string, ArcHazardSet> ByClass { get; }

    private static void Check(ArcHazardSet set, ArcDamageModels damage)
    {
        string where = $"The ARC hazards of {set.ArcClass}";
        if (!damage.ByClass.TryGetValue(set.ArcClass, out ArcDamageModel? model))
        {
            throw Invalid($"{where} belong to a class without a damage model");
        }

        ArcTimedCapability[] capabilities = [.. set.Capabilities()];
        if (capabilities.Select(capability => capability.CapabilityId).Distinct().Count() != capabilities.Length || !Array.TrueForAll(capabilities, capability => Valid(capability, model.Parts.Count)))
        {
            throw Invalid($"{where} need distinct capability ids up to {byte.MaxValue}, parts of the ARC and finite times");
        }

        if (set.Mines is { } mines && !(Valid(mines) && Valid(mines.Mine)))
        {
            throw Invalid($"{where}: the mines need a number of them, ranges from their smallest to their largest and an explosion with a radius");
        }

        if (set.Strike is { } strike && !(Valid(strike, model.Parts.Count) && Valid(strike.Seeker)))
        {
            throw Invalid($"{where}: the trails need muzzles on the ARC's parts, seekers, speeds, ranges from their smallest to their largest and a radius");
        }

        if (set.Thump is { } thump && !(Positive(thump.Push.Radius) && thump.Push.Steps.Count > 0))
        {
            throw Invalid($"{where}: the shock needs a radius and a strength");
        }

        if (set.Alert is { } alert && !Positive(alert.Range))
        {
            throw Invalid($"{where}: the call needs a range");
        }

        if (set.Breach is { } breach && !(Positive(breach.Interaction.HoldSeconds) && NonNegative(breach.Interaction.AlignmentSeconds)
            && breach.Interaction.AnimationContainer is not null && Positive(breach.Seconds)))
        {
            throw Invalid($"{where}: the breach needs a hold with an animation and a duration");
        }

        if (set.Hull is { } hull && !(NonNegative(hull.BuildUpSeconds) && NonNegative(hull.ActiveSeconds) && NonNegative(hull.CooldownSeconds) && Positive(hull.TickSeconds)
            && Positive(hull.Reach) && double.IsFinite(hull.MiddleHeight) && AreParts(hull.PartIds, model.Parts.Count)))
        {
            throw Invalid($"{where}: the hull needs finite times, a tick, a reach and parts of the ARC");
        }
    }

    private static bool Valid(ArcTimedCapability capability, int parts) =>
        capability.CapabilityId is >= 0 and <= byte.MaxValue && AreParts(capability.PartIds, parts) && capability.RequiredIntactness is >= 0 and <= 1
        && NonNegative(capability.WindUpSeconds) && NonNegative(capability.ReadySeconds) && NonNegative(capability.WindDownSeconds);

    private static bool Valid(ArcMineLayer mines) =>
        mines.Count > 0 && NonNegative(mines.DelaySeconds) && NonNegative(mines.ShotSeconds) && NonNegative(mines.SpreadDegrees)
        && double.IsFinite(mines.TurnDegrees) && mines is { MinPitch: >= -90, MaxPitch: <= 90 } && mines.MinPitch <= mines.MaxPitch
        && Positive(mines.MinSpeed) && Range(mines.MinSpeed, mines.MaxSpeed);

    private static bool Valid(ArcMine mine) =>
        Positive(mine.Health) && Positive(mine.Radius) && Range(mine.MinSpeed, mine.MaxSpeed) && Range(mine.MinRate, mine.MaxRate) && Positive(mine.Exponent)
        && NonNegative(mine.FarFactor) && NonNegative(mine.NearFactor) && NonNegative(mine.DecayRate) && Range(mine.LowThreshold, mine.HighThreshold)
        && NonNegative(mine.FuseSeconds) && Range(mine.MinTimeoutSeconds, mine.MaxTimeoutSeconds) && ArcExplosionSets.Valid(mine.Area) && Valid(mine.Damage);

    private static bool Valid(ArcTrailStrike strike, int parts) =>
        strike is { Seekers: > 0, Muzzles.Count: > 0 } && AreParts([.. strike.Muzzles.Select(muzzle => muzzle.PartId)], parts) && NonNegative(strike.TiltDegrees)
        && Positive(strike.PodSpeed) && double.IsFinite(strike.OutOffset) && NonNegative(strike.BurstSeconds) && Positive(strike.SeekerSpeed)
        && Range(strike.MinDistance, strike.MaxDistance) && NonNegative(strike.StartDegrees) && NonNegative(strike.SensedSeconds) && Range(strike.MinAside, strike.MaxAside);

    private static bool Valid(ArcTrailSeeker seeker) =>
        seeker.MaxPoints > 1 && NonNegative(seeker.TrackingSpeed) && Positive(seeker.MaxSpeed) && NonNegative(seeker.LeadSeconds) && NonNegative(seeker.AvoidanceStrength)
        && Positive(seeker.PointSeconds) && Range(seeker.MinPointDistance, seeker.PointDistance) && NonNegative(seeker.IgnitionSeconds) && Positive(seeker.IgnitionSpeed)
        && Positive(seeker.Radius) && NonNegative(seeker.CharacterDamage) && NonNegative(seeker.ArcDamage) && NonNegative(seeker.EndFactor) && NonNegative(seeker.StunSeconds)
        && (seeker.EndArea is null || ArcExplosionSets.Valid(seeker.EndArea));

    private static bool Valid(ArcAttackDamage damage) => Enum.IsDefined(damage.Type) && NonNegative(damage.Amount);

    private static bool AreParts(IReadOnlyList<int> ids, int parts) => ids.Count > 0 && ids.All(id => id >= 0 && id < parts);

    private static bool Range(double least, double most) => NonNegative(least) && double.IsFinite(most) && least <= most;

    private static bool Positive(double value) => double.IsFinite(value) && value > 0;

    private static bool NonNegative(double value) => double.IsFinite(value) && value >= 0;

    private static GameDataException Invalid(string problem) => new($"{problem}. Run the ARES-GameDataExtract of this ARES version again.");
}
