using System.Text.Json.Serialization;
using Ares.Common.Game.Enemies;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Game.Content;

/// <summary>The <c>awareness</c> of an ARC's file (see <see cref="ArcAwarenessProfile"/>).</summary>
internal sealed record ArcAwarenessDocument(
    [property: JsonPropertyName("sightRange")] int SightRange,
    [property: JsonPropertyName("sightHalfAngles")] ArcAlertnessValuesDocument SightHalfAngles,
    [property: JsonPropertyName("sight")] ArcSightDocument Sight,
    [property: JsonPropertyName("hearing")] ArcHearingDocument Hearing,
    [property: JsonPropertyName("alertness")] ArcAlertnessDocument Alertness,
    [property: JsonPropertyName("groupShare")] ArcGroupShareDocument GroupShare,
    [property: JsonPropertyName("distress")] ArcDistressDocument Distress,
    [property: JsonPropertyName("combatSightRange")] int? CombatSightRange = null,
    [property: JsonPropertyName("dormantDistance")] double? DormantDistance = null);

/// <summary>A value for each alertness.</summary>
internal sealed record ArcAlertnessValuesDocument(
    [property: JsonPropertyName("idle")] int Idle,
    [property: JsonPropertyName("alert")] int Alert,
    [property: JsonPropertyName("combat")] int Combat);

/// <summary>An ARC's sight (see <see cref="ArcSightProfile"/>).</summary>
internal sealed record ArcSightDocument(
    [property: JsonPropertyName("interval")] double Interval,
    [property: JsonPropertyName("gains")] IReadOnlyList<ArcSightGainDocument> Gains,
    [property: JsonPropertyName("frontHalfAngle")] double FrontHalfAngle,
    [property: JsonPropertyName("peripheralFactor")] double PeripheralFactor,
    [property: JsonPropertyName("visibility")] ArcVisibilityDocument Visibility,
    [property: JsonPropertyName("concealmentLength")] double ConcealmentLength,
    [property: JsonPropertyName("targetHeights")] ArcTargetHeightsDocument TargetHeights,
    [property: JsonPropertyName("instantIdentifyRadius")] double InstantIdentifyRadius,
    [property: JsonPropertyName("trackRange")] double TrackRange);

/// <summary>One distance band of an ARC's sight.</summary>
internal sealed record ArcSightGainDocument(
    [property: JsonPropertyName("within")] double Within,
    [property: JsonPropertyName("perSecond")] double PerSecond);

/// <summary>How visible a player is (see <see cref="ArcVisibilityProfile"/>).</summary>
internal sealed record ArcVisibilityDocument(
    [property: JsonPropertyName("still")] double Still,
    [property: JsonPropertyName("moving")] double Moving,
    [property: JsonPropertyName("stillSpeed")] double StillSpeed,
    [property: JsonPropertyName("speedRange")] double SpeedRange,
    [property: JsonPropertyName("crouchedStill")] double CrouchedStill,
    [property: JsonPropertyName("crouchedMoving")] double CrouchedMoving,
    [property: JsonPropertyName("spawnRampSeconds")] double SpawnRampSeconds);

/// <summary>Where on a player an ARC looks, by stance.</summary>
internal sealed record ArcTargetHeightsDocument(
    [property: JsonPropertyName("standing")] double Standing,
    [property: JsonPropertyName("crouched")] double Crouched);

/// <summary>An ARC's hearing (see <see cref="ArcHearingProfile"/>).</summary>
internal sealed record ArcHearingDocument(
    [property: JsonPropertyName("ranges")] ArcNoiseRangesDocument Ranges,
    [property: JsonPropertyName("nearMissRadius")] double NearMissRadius,
    [property: JsonPropertyName("gunshotTargetRange")] double GunshotTargetRange,
    [property: JsonPropertyName("stepInterval")] double StepInterval,
    [property: JsonPropertyName("bump")] double Bump,
    [property: JsonPropertyName("maxAwareness")] double MaxAwareness,
    [property: JsonPropertyName("investigateRange")] double InvestigateRange,
    [property: JsonPropertyName("shotAwareness")] double ShotAwareness,
    [property: JsonPropertyName("worldNoises")] ArcWorldNoisesDocument WorldNoises);

/// <summary>How far each loud thing the world does carries (see <see cref="ArcWorldNoiseRanges"/>).</summary>
internal sealed record ArcWorldNoisesDocument(
    [property: JsonPropertyName("elevatorCall")] double ElevatorCall,
    [property: JsonPropertyName("elevatorDeparture")] double ElevatorDeparture,
    [property: JsonPropertyName("doorBreach")] double DoorBreach);

/// <summary>How far each noise carries.</summary>
internal sealed record ArcNoiseRangesDocument(
    [property: JsonPropertyName("crouchWalk")] double CrouchWalk,
    [property: JsonPropertyName("walk")] double Walk,
    [property: JsonPropertyName("run")] double Run,
    [property: JsonPropertyName("sprint")] double Sprint,
    [property: JsonPropertyName("slide")] double Slide,
    [property: JsonPropertyName("landing")] double Landing,
    [property: JsonPropertyName("gunshot")] double Gunshot);

/// <summary>An ARC's alertness rules (see <see cref="ArcAlertnessProfile"/>).</summary>
internal sealed record ArcAlertnessDocument(
    [property: JsonPropertyName("alertAwareness")] double AlertAwareness,
    [property: JsonPropertyName("holdSeconds")] double HoldSeconds,
    [property: JsonPropertyName("decayPerSecond")] double DecayPerSecond,
    [property: JsonPropertyName("targetClearSeconds")] double TargetClearSeconds,
    [property: JsonPropertyName("targetInterval")] double TargetInterval,
    [property: JsonPropertyName("targetStickiness")] double TargetStickiness,
    [property: JsonPropertyName("downed")] ArcDownedDocument? Downed = null);

/// <summary>How an ARC treats a player who goes down (see <see cref="ArcDownedProfile"/>); without it, as every ARC does.</summary>
internal sealed record ArcDownedDocument(
    [property: JsonPropertyName("holdSeconds")] double HoldSeconds,
    [property: JsonPropertyName("decayPerSecond")] double DecayPerSecond,
    [property: JsonPropertyName("speedSeconds")] double SpeedSeconds);

/// <summary>How an ARC alerts its group (see <see cref="ArcGroupShareProfile"/>).</summary>
internal sealed record ArcGroupShareDocument(
    [property: JsonPropertyName("interval")] double Interval,
    [property: JsonPropertyName("range")] double Range,
    [property: JsonPropertyName("fillPerSecond")] double FillPerSecond,
    [property: JsonPropertyName("maxAge")] double MaxAge);

/// <summary>How an ARC answers a distress (see <see cref="ArcDistressProfile"/>).</summary>
internal sealed record ArcDistressDocument(
    [property: JsonPropertyName("range")] double Range,
    [property: JsonPropertyName("awareness")] double Awareness);

/// <summary>Turns the <c>awareness</c> of an ARC's file into its awareness profile.</summary>
internal static class ArcAwarenessContent
{
    // Largest sight range the AI state's field holds either way of its default, and the widest half angle it holds.
    private const int MaxSightRange = 8388607;
    private const int MaxHalfAngle = 180;

    /// <summary>
    /// Checks an ARC's awareness: a sight range the client can be sent, half angles up to 180 degrees, sight bands growing
    /// outward, and every other number finite and in its range.
    /// </summary>
    /// <param name="name">The ARC's name.</param>
    /// <param name="row">Its awareness block.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile.</returns>
    public static ArcAwarenessProfile Profile(string name, ArcAwarenessDocument row, Func<string, AresContentException> invalid)
    {
        ArcAlertnessValuesDocument angles = row.SightHalfAngles ?? throw invalid($"{name} needs sightHalfAngles");
        if (row.DormantDistance is { } dormant && !(double.IsFinite(dormant) && dormant > 0))
        {
            throw invalid($"{name}: dormantDistance must be above 0");
        }

        return row.SightRange is < 0 or > MaxSightRange || row.CombatSightRange is < 0 or > MaxSightRange || new[] { angles.Idle, angles.Alert, angles.Combat }.Any(angle => angle is < 0 or > MaxHalfAngle)
            ? throw invalid($"{name}: sightRange and combatSightRange must be from 0 to {MaxSightRange} and each sight half angle from 0 to {MaxHalfAngle}")
            : new ArcAwarenessProfile(row.SightRange, angles.Idle, angles.Alert, angles.Combat, Sight(name, row.Sight, invalid), Hearing(name, row.Hearing, invalid),
                Alertness(name, row.Alertness, invalid), GroupShare(name, row.GroupShare, invalid), Distress(name, row.Distress, invalid))
            {
                CombatSightRange = row.CombatSightRange,
                DormantDistance = row.DormantDistance,
            };
    }

    private static ArcSightProfile Sight(string name, ArcSightDocument? sight, Func<string, AresContentException> invalid)
    {
        ArcSightDocument row = sight ?? throw invalid($"{name} needs sight");
        ArcVisibilityDocument visibility = row.Visibility ?? throw invalid($"{name} needs sight.visibility");
        ArcTargetHeightsDocument heights = row.TargetHeights ?? throw invalid($"{name} needs sight.targetHeights");
        // The reader keeps null list entries, so the bands are checked for them.
        ArcSightGain?[] bands = [.. (row.Gains ?? throw invalid($"{name} needs sight.gains")).Select(Band)];
        if (bands.Length == 0 || bands.Any(band => band is null) || bands.Zip(bands.Skip(1)).Any(pair => pair.Second!.Value.Within <= pair.First!.Value.Within))
        {
            throw invalid($"{name}: sight.gains needs at least one band, each a positive finite within (growing from band to band) and a finite perSecond of zero or more");
        }

        if (!Positive(row.Interval, visibility.SpeedRange) || !ZeroOrMore(row.ConcealmentLength, row.InstantIdentifyRadius, row.TrackRange, heights.Standing, heights.Crouched,
                visibility.Still, visibility.Moving, visibility.StillSpeed, visibility.CrouchedStill, visibility.CrouchedMoving, visibility.SpawnRampSeconds)
            || row.FrontHalfAngle is not (>= 0 and <= MaxHalfAngle) || row.PeripheralFactor is not (>= 0 and <= 1))
        {
            throw invalid($"{name}: sight.interval and sight.visibility.speedRange must be positive, frontHalfAngle from 0 to {MaxHalfAngle}, peripheralFactor from 0 to 1, "
                + "and the other sight numbers zero or more");
        }

        return new ArcSightProfile(row.Interval, [.. bands.Select(band => band!.Value)], row.FrontHalfAngle, row.PeripheralFactor,
            new ArcVisibilityProfile(visibility.Still, visibility.Moving, visibility.StillSpeed, visibility.SpeedRange, visibility.CrouchedStill, visibility.CrouchedMoving,
                visibility.SpawnRampSeconds),
            row.ConcealmentLength, heights.Standing, heights.Crouched, row.InstantIdentifyRadius, row.TrackRange);
    }

    private static ArcSightGain? Band(ArcSightGainDocument? band) =>
        band is { Within: > 0, PerSecond: >= 0 } && double.IsFinite(band.Within) && double.IsFinite(band.PerSecond) ? new ArcSightGain(band.Within, band.PerSecond) : null;

    private static ArcHearingProfile Hearing(string name, ArcHearingDocument? hearing, Func<string, AresContentException> invalid)
    {
        ArcHearingDocument row = hearing ?? throw invalid($"{name} needs hearing");
        ArcNoiseRangesDocument ranges = row.Ranges ?? throw invalid($"{name} needs hearing.ranges");
        ArcWorldNoisesDocument world = row.WorldNoises ?? throw invalid($"{name} needs hearing.worldNoises");
        if (!ZeroOrMore(ranges.CrouchWalk, ranges.Walk, ranges.Run, ranges.Sprint, ranges.Slide, ranges.Landing, ranges.Gunshot, row.NearMissRadius, row.GunshotTargetRange,
                row.Bump, row.InvestigateRange, world.ElevatorCall, world.ElevatorDeparture, world.DoorBreach) || !Positive(row.StepInterval)
            || row.MaxAwareness is not (>= 0 and <= ArcAiState.FullAwareness) || row.ShotAwareness is not (>= 0 and <= ArcAiState.FullAwareness))
        {
            throw invalid($"{name}: hearing.stepInterval must be positive, maxAwareness and shotAwareness from 0 to {ArcAiState.FullAwareness}, and the other hearing "
                + "numbers (worldNoises included) zero or more");
        }

        return new ArcHearingProfile(ranges.CrouchWalk, ranges.Walk, ranges.Run, ranges.Sprint, ranges.Slide, ranges.Landing, ranges.Gunshot, row.NearMissRadius,
            row.GunshotTargetRange, row.StepInterval, row.Bump, row.MaxAwareness, row.InvestigateRange, row.ShotAwareness,
            new ArcWorldNoiseRanges(world.ElevatorCall, world.ElevatorDeparture, world.DoorBreach));
    }

    private static ArcAlertnessProfile Alertness(string name, ArcAlertnessDocument? alertness, Func<string, AresContentException> invalid)
    {
        ArcAlertnessDocument row = alertness ?? throw invalid($"{name} needs alertness");
        if (row.AlertAwareness is not (> 0 and <= ArcAiState.FullAwareness) || !Positive(row.DecayPerSecond, row.TargetInterval)
            || !ZeroOrMore(row.HoldSeconds, row.TargetClearSeconds) || !(row.TargetStickiness >= 1) || !double.IsFinite(row.TargetStickiness))
        {
            throw invalid($"{name}: alertness.alertAwareness must be above 0 and at most {ArcAiState.FullAwareness}, decayPerSecond and targetInterval positive, "
                + "holdSeconds and targetClearSeconds zero or more, and targetStickiness 1 or more");
        }

        ArcAlertnessProfile profile = new(row.AlertAwareness, row.HoldSeconds, row.DecayPerSecond, row.TargetClearSeconds, row.TargetInterval, row.TargetStickiness);
        return row.Downed is not { } downed ? profile
            : ZeroOrMore(downed.HoldSeconds) && Positive(downed.DecayPerSecond, downed.SpeedSeconds)
                ? profile with { Downed = new ArcDownedProfile(downed.HoldSeconds, downed.DecayPerSecond, downed.SpeedSeconds) }
                : throw invalid($"{name}: alertness.downed.decayPerSecond and speedSeconds must be positive, and holdSeconds zero or more");
    }

    private static ArcGroupShareProfile GroupShare(string name, ArcGroupShareDocument? share, Func<string, AresContentException> invalid)
    {
        ArcGroupShareDocument row = share ?? throw invalid($"{name} needs groupShare");
        if (!Positive(row.Interval) || !ZeroOrMore(row.Range, row.FillPerSecond, row.MaxAge))
        {
            throw invalid($"{name}: groupShare.interval must be positive and its other numbers zero or more");
        }

        return new ArcGroupShareProfile(row.Interval, row.Range, row.FillPerSecond, row.MaxAge);
    }

    private static ArcDistressProfile Distress(string name, ArcDistressDocument? distress, Func<string, AresContentException> invalid)
    {
        ArcDistressDocument row = distress ?? throw invalid($"{name} needs distress");
        if (!ZeroOrMore(row.Range) || row.Awareness is not (>= 0 and <= ArcAiState.FullAwareness))
        {
            throw invalid($"{name}: distress.range must be zero or more and distress.awareness from 0 to {ArcAiState.FullAwareness}");
        }

        return new ArcDistressProfile(row.Range, row.Awareness);
    }

    private static bool Positive(params ReadOnlySpan<double> values)
    {
        foreach (double value in values)
        {
            if (!(value > 0) || !double.IsFinite(value))
            {
                return false;
            }
        }

        return true;
    }

    private static bool ZeroOrMore(params ReadOnlySpan<double> values)
    {
        foreach (double value in values)
        {
            if (!(value >= 0) || !double.IsFinite(value))
            {
                return false;
            }
        }

        return true;
    }
}
