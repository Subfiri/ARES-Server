using System.Collections.Immutable;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.GameData;

/// <summary>
/// The weapons of the ARC classes, checked for consistency with their damage models: capability ids, parts, muzzles and
/// value ranges.
/// </summary>
public sealed class ArcWeapons
{
    internal ArcWeapons(GameDataContent content, ArcDamageModels damage)
    {
        All = content.ArcWeapons;
        foreach (ArcWeaponSet set in All)
        {
            Check(set, damage);
        }

        ByClass = GameDataIndex.Unique(All.Select(set => (set.ArcClass, set)), "ARC weapon set of class", StringComparer.Ordinal);
    }

    /// <summary>Every ARC class that has weapons, ordered by class path.</summary>
    public ImmutableArray<ArcWeaponSet> All { get; }

    /// <summary>The weapon sets by ARC class path (<see cref="ArcWeaponSet.ArcClass"/>); a class without weapons has none.</summary>
    public IReadOnlyDictionary<string, ArcWeaponSet> ByClass { get; }

    private static void Check(ArcWeaponSet set, ArcDamageModels damage)
    {
        if (!damage.ByClass.TryGetValue(set.ArcClass, out ArcDamageModel? model))
        {
            throw Invalid($"The ARC weapons of {set.ArcClass} belong to a class without a damage model");
        }

        if (set.Weapons.Count == 0 || set.Weapons.Select(weapon => weapon.CapabilityId).Distinct().Count() != set.Weapons.Count)
        {
            throw Invalid($"The ARC weapons of {set.ArcClass} need at least one weapon and distinct capability ids");
        }

        foreach (ArcWeapon weapon in set.Weapons)
        {
            Check($"The ARC weapon {weapon.CapabilityId} of {set.ArcClass}", weapon, model.Parts.Count);
        }
    }

    /// <summary>Checks a weapon, or a fragment described as one.</summary>
    /// <param name="where">What it is, for the message.</param>
    /// <param name="weapon">The weapon.</param>
    /// <param name="parts">How many parts its ARC has.</param>
    /// <exception cref="GameDataException">It cannot belong to its ARC or has a value out of range.</exception>
    internal static void Check(string where, ArcWeapon weapon, int parts)
    {
        if (weapon.CapabilityId < 0 || weapon.PartIds.Count == 0 || weapon.PartIds.Any(part => part < 0 || part >= parts)
            || (weapon.Barrage is null && !weapon.Muzzles.Select(muzzle => muzzle.PartId).SequenceEqual(weapon.PartIds)))
        {
            throw Invalid($"{where} needs a capability id of zero or more, parts among its ARC's parts and a muzzle per part, in part order");
        }

        ArcProjectileAbility ability = weapon.Ability;
        bool valid = weapon.RequiredIntactness is >= 0 and <= 1
            && Valid(weapon.Pattern) && NonNegative(weapon.WindUpSeconds) && NonNegative(weapon.WindDownSeconds)
            && Positive(ability.MuzzleSpeed) && Positive(ability.BulletRangeMultiplier) && double.IsFinite(ability.GravityScale)
            && double.IsFinite(ability.PredictionWeight) && NonNegative(ability.MaxMuzzleDeviationDegrees) && double.IsFinite(ability.SpawnLocationOutOffset)
            && weapon.Muzzles.All(muzzle => Finite(muzzle.Transform.Translation) && Finite(muzzle.Transform.Scale3D))
            && Enum.IsDefined(weapon.Damage.Type) && NonNegative(weapon.Damage.Amount);
        if (weapon.Missile is { } missile && !ArcExplosionSets.Valid(missile.Area))
        {
            throw Invalid($"{where} needs a missile blast with a radius and falloff keys in order");
        }

        if (weapon.Missile?.Homing is { } homing && !Valid(homing, weapon.PartIds))
        {
            throw Invalid($"{where} needs homing missiles with sockets on its parts, angles below 90 degrees, a push, a speed and no negative time or distance");
        }

        if (weapon.Mortar is { } mortar && !Valid(mortar))
        {
            throw Invalid($"{where} needs a shell blast with a radius and falloff keys in order, angles with the steepest below 90 degrees, a shell radius, no negative count of traces, and grenades, if any, with times, angles and speeds in order");
        }

        // A barrage comes from other parts than those that find its places.
        if (weapon.Barrage is { } barrage && (!Valid(barrage) || weapon.Muzzles.Count == 0 || weapon.Muzzles.Any(muzzle => muzzle.PartId < 0 || muzzle.PartId >= parts)))
        {
            throw Invalid($"{where} needs a shell blast with a radius and falloff keys in order, muzzles on its ARC's parts, a grid with rows, columns and a size, no negative time or distance, and players in reach");
        }

        if (weapon.Pellets is { Valid: false })
        {
            throw Invalid($"{where} needs pellets with a count, times, angles below 90 degrees and shares of hits in order");
        }

        double within = 0;
        foreach (ArcRangeMode nearer in weapon.Nearer ?? [])
        {
            valid &= nearer.Within > within && Positive(nearer.Within) && Valid(nearer.Pattern) && NonNegative(nearer.WindUpSeconds) && NonNegative(nearer.WindDownSeconds);
            within = nearer.Within;
        }

        if (weapon.Crowded is { } crowded)
        {
            valid &= crowded.Targets > 1 && Valid(crowded.Pattern) && NonNegative(crowded.WindUpSeconds) && NonNegative(crowded.WindDownSeconds) && weapon.Nearer is null;
        }

        if (!valid)
        {
            throw Invalid($"{where} needs an intactness share from 0 to 1, positive pattern times, muzzle speed and range, finite timings, angles and muzzles, and a known damage type with a damage of zero or more");
        }
    }

    private static bool Valid(ArcActivationPattern pattern) =>
        Positive(pattern.TimeBetweenActivations) && Positive(pattern.DesiredPatternDuration) && NonNegative(pattern.TimeBetweenActivationsRandomness)
        && pattern.NumberOfActivations >= 0 && Enum.IsDefined(pattern.Kind) && Enum.IsDefined(pattern.BurstType);

    private static bool Valid(ArcHoming homing, IReadOnlyList<int> parts) =>
        homing.Muzzles.Count > 0 && homing.Muzzles.All(muzzle => parts.Contains(muzzle.PartId) && Finite(muzzle.Transform.Translation) && Finite(muzzle.Transform.Scale3D))
        && homing is { TiltDegrees: >= 0 and < 90, SpreadDegrees: >= 0 and < 90 } && Positive(homing.Acceleration) && NonNegative(homing.ReachedDistance)
        && NonNegative(homing.LockSeconds) && Positive(homing.LockSpeed) && Positive(homing.LockAcceleration) && NonNegative(homing.LockHeight)
        && NonNegative(homing.LockHeightOverTarget) && NonNegative(homing.FinalSeconds);

    private static bool Valid(ArcMortar mortar) =>
        ArcExplosionSets.Valid(mortar.Area) && Positive(mortar.ShellRadius) && mortar is { Traces: >= 0, Angles.Count: > 0, MaxDegrees: > 0 and < 90 }
        && mortar.Angles.All(double.IsFinite) && (mortar.Scatter is null || Valid(mortar.Scatter)) && (mortar.Lob is null || Valid(mortar.Lob));

    private static bool Valid(ArcBarrage barrage) =>
        ArcExplosionSets.Valid(barrage.Area) && barrage is { Columns: > 0, Rows: > 0, Players: { MinDownDegrees: >= 0, MaxDownDegrees: <= 90 } players }
        && Positive(barrage.CellSize) && NonNegative(barrage.Jitter) && NonNegative(barrage.ClusterRadius) && NonNegative(barrage.CentreOffset)
        && NonNegative(barrage.WarningInterval) && NonNegative(barrage.WarningSeconds) && NonNegative(barrage.ShotInterval) && NonNegative(barrage.RowInterval)
        && Positive(players.Radius) && players.MaxDownDegrees > players.MinDownDegrees && NonNegative(players.Lift) && NonNegative(players.CoverDistance)
        && Positive(players.Interval) && NonNegative(players.AgainSeconds);

    private static bool Valid(ArcLob lob) =>
        lob.IndoorAngles.Count > 0 && lob.IndoorAngles.All(static angle => angle is > 0 and < 90) && NonNegative(lob.FlightBias) && Positive(lob.LeadSpeed)
        && NonNegative(lob.DispersionPerShot) && NonNegative(lob.MinDistance);

    private static bool Valid(ArcScatter scatter) =>
        NonNegative(scatter.MinSeconds) && double.IsFinite(scatter.MaxSeconds) && scatter.MaxSeconds >= scatter.MinSeconds && NonNegative(scatter.Distance)
        && scatter.Count > 0 && Positive(scatter.MinSpeed) && NonNegative(scatter.MinDegrees) && scatter.MaxDegrees >= scatter.MinDegrees && scatter.MaxDegrees <= 180
        && NonNegative(scatter.StartOffset) && scatter.Grenade is { ProjectileClass.Length: > 0 } grenade && NonNegative(grenade.HopSeconds)
        && NonNegative(grenade.ExplodeSeconds) && NonNegative(grenade.RandomSeconds) && Finite(grenade.Hop) && NonNegative(grenade.MinKeptSpeed)
        && double.IsFinite(grenade.MaxKeptSpeed) && grenade.MaxKeptSpeed >= grenade.MinKeptSpeed
        && NonNegative(grenade.RepelForce) && NonNegative(grenade.RepelDistance);

    private static bool Positive(double value) => double.IsFinite(value) && value > 0;

    private static bool NonNegative(double value) => double.IsFinite(value) && value >= 0;

    private static bool Finite(Vector3D value) => double.IsFinite(value.X) && double.IsFinite(value.Y) && double.IsFinite(value.Z);

    private static GameDataException Invalid(string problem) => new($"{problem}. Run the ARES-GameDataExtract of this ARES version again.");
}
