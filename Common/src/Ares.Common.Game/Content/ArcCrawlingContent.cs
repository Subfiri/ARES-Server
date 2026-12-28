using System.Text.Json.Serialization;
using Ares.Common.Game.Enemies;

namespace Ares.Common.Game.Content;

/// <summary>The <c>crawling</c> of an ARC's file (see <see cref="ArcCrawlingProfile"/>).</summary>
internal sealed record ArcCrawlingDocument(
    [property: JsonPropertyName("bodyRadius")] double BodyRadius,
    [property: JsonPropertyName("mass")] double Mass,
    [property: JsonPropertyName("height")] double Height,
    [property: JsonPropertyName("idleSpeed")] double IdleSpeed,
    [property: JsonPropertyName("alertSpeed")] double AlertSpeed,
    [property: JsonPropertyName("chaseSpeed")] double ChaseSpeed,
    [property: JsonPropertyName("acceleration")] double Acceleration,
    [property: JsonPropertyName("turnRate")] double TurnRate,
    [property: JsonPropertyName("maxSlope")] double MaxSlope,
    [property: JsonPropertyName("stepHeight")] double StepHeight,
    [property: JsonPropertyName("maxDrop")] double MaxDrop,
    [property: JsonPropertyName("stopDistance")] double StopDistance,
    [property: JsonPropertyName("replanSeconds")] double ReplanSeconds,
    [property: JsonPropertyName("gravity")] double Gravity,
    [property: JsonPropertyName("uprightSeconds")] double UprightSeconds,
    [property: JsonPropertyName("roam")] ArcRoamDocument Roam,
    [property: JsonPropertyName("perch")] ArcPerchDocument? Perch = null,
    [property: JsonPropertyName("hovers")] bool Hovers = false,
    [property: JsonPropertyName("brokenThrusterMultipliers")] IReadOnlyList<ArcCrawlingMultipliersDocument>? BrokenThrusterMultipliers = null,
    [property: JsonPropertyName("eyeHeight")] double EyeHeight = 0,
    [property: JsonPropertyName("skirmish")] ArcSkirmishDocument? Skirmish = null,
    [property: JsonPropertyName("tilt")] ArcHoverTiltDocument? Tilt = null,
    [property: JsonPropertyName("lean")] ArcHoverLeanDocument? Lean = null);

/// <summary>How a hovering ARC leans ahead as it moves (see <see cref="ArcHoverLeanProfile"/>).</summary>
internal sealed record ArcHoverLeanDocument(
    [property: JsonPropertyName("slowest")] double Slowest,
    [property: JsonPropertyName("fastest")] double Fastest,
    [property: JsonPropertyName("settleSeconds")] double SettleSeconds,
    [property: JsonPropertyName("rate")] double Rate);

/// <summary>How the body of a hovering ARC tilts (see <see cref="ArcHoverTiltProfile"/>).</summary>
internal sealed record ArcHoverTiltDocument(
    [property: JsonPropertyName("thrusters")] IReadOnlyList<ArcThrusterPlaceDocument>? Thrusters,
    [property: JsonPropertyName("reach")] double Reach,
    [property: JsonPropertyName("settleSeconds")] double SettleSeconds,
    [property: JsonPropertyName("rate")] double Rate,
    [property: JsonPropertyName("play")] double Play,
    [property: JsonPropertyName("lostThrusterLeans")] IReadOnlyList<double>? LostThrusterLeans,
    [property: JsonPropertyName("groundedHeight")] double GroundedHeight);

/// <summary>Where a thruster is (see <see cref="ArcThrusterPlace"/>).</summary>
internal sealed record ArcThrusterPlaceDocument(
    [property: JsonPropertyName("ahead")] double Ahead,
    [property: JsonPropertyName("right")] double Right);

/// <summary>How a hovering ARC slows down with broken thrusters (see <see cref="ArcCrawlingMultipliers"/>).</summary>
internal sealed record ArcCrawlingMultipliersDocument(
    [property: JsonPropertyName("speed")] double Speed,
    [property: JsonPropertyName("turnRate")] double TurnRate);

/// <summary>Where a crawling ARC waits (see <see cref="ArcPerchProfile"/>).</summary>
internal sealed record ArcPerchDocument(
    [property: JsonPropertyName("radius")] double Radius,
    [property: JsonPropertyName("minHeight")] double MinHeight,
    [property: JsonPropertyName("maxHeight")] double MaxHeight,
    [property: JsonPropertyName("maxTilt")] double MaxTilt,
    [property: JsonPropertyName("climbSpeed")] double ClimbSpeed,
    [property: JsonPropertyName("turnSeconds")] double TurnSeconds,
    [property: JsonPropertyName("giveUpSeconds")] double GiveUpSeconds);

/// <summary>The <c>pounce</c> of an ARC's file (see <see cref="ArcPounceProfile"/>).</summary>
internal sealed record ArcPounceDocument(
    [property: JsonPropertyName("minDistance")] double MinDistance,
    [property: JsonPropertyName("maxDistance")] double MaxDistance,
    [property: JsonPropertyName("sensedSeconds")] double SensedSeconds,
    [property: JsonPropertyName("windUpSeconds")] double WindUpSeconds,
    [property: JsonPropertyName("windDownSeconds")] double WindDownSeconds,
    [property: JsonPropertyName("climbWindDownSeconds")] double ClimbWindDownSeconds,
    [property: JsonPropertyName("dropSeconds")] double DropSeconds,
    [property: JsonPropertyName("flightSeconds")] double FlightSeconds,
    [property: JsonPropertyName("minSpeed")] double MinSpeed,
    [property: JsonPropertyName("maxSpeed")] double MaxSpeed,
    [property: JsonPropertyName("maxAngle")] double MaxAngle,
    [property: JsonPropertyName("targetHeight")] double TargetHeight,
    [property: JsonPropertyName("grab")] ArcGrabDocument Grab);

/// <summary>How a crawling ARC holds on to a player (see <see cref="ArcGrabProfile"/>).</summary>
internal sealed record ArcGrabDocument(
    [property: JsonPropertyName("reach")] double Reach,
    [property: JsonPropertyName("playerRadius")] double PlayerRadius,
    [property: JsonPropertyName("playerHeight")] double PlayerHeight,
    [property: JsonPropertyName("holdHeight")] double HoldHeight,
    [property: JsonPropertyName("holdDistance")] double HoldDistance,
    [property: JsonPropertyName("maxSeconds")] double MaxSeconds,
    [property: JsonPropertyName("letGoSpeed")] double LetGoSpeed);

/// <summary>Turns the <c>crawling</c> and <c>pounce</c> of an ARC's file into its profiles.</summary>
internal static class ArcCrawlingContent
{
    /// <summary>Checks how a crawling ARC moves.</summary>
    /// <param name="name">The ARC's name.</param>
    /// <param name="row">Its crawling block.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile.</returns>
    public static ArcCrawlingProfile Crawling(string name, ArcCrawlingDocument row, Func<string, AresContentException> invalid)
    {
        ArcRoamDocument roam = row.Roam ?? throw invalid($"{name} needs crawling.roam");
        double[] positive =
        [
            row.BodyRadius, row.Mass, row.Height, row.IdleSpeed, row.AlertSpeed, row.ChaseSpeed, row.Acceleration, row.TurnRate, row.ReplanSeconds, row.Gravity,
            row.UprightSeconds, roam.Radius, roam.MaxSeconds,
        ];
        double[] zeroOrMore = [row.StepHeight, row.MaxDrop, row.StopDistance, row.EyeHeight, roam.MinDistance, roam.MinPauseSeconds, roam.MaxPauseSeconds];
        if (!Positive(positive) || !ZeroOrMore(zeroOrMore) || row.MaxSlope is not (> 0 and < 90))
        {
            throw invalid($"{name} crawling: speeds, acceleration, turnRate, sizes, mass, gravity and times must be positive, steps, drops, distances, eyeHeight and pauses zero or more, "
                + "and maxSlope between 0 and 90");
        }

        if (roam.MinDistance >= roam.Radius || roam.MaxPauseSeconds < roam.MinPauseSeconds)
        {
            throw invalid($"{name} roam: minDistance must be below radius, and maxPauseSeconds at least minPauseSeconds");
        }

        IReadOnlyList<ArcCrawlingMultipliersDocument> slower = row.BrokenThrusterMultipliers ?? [];
        if (slower.Any(entry => entry.Speed is not (>= 0 and <= 1) || entry.TurnRate is not (>= 0 and <= 1)) || (slower.Count > 0 && !row.Hovers))
        {
            throw invalid($"{name} crawling: brokenThrusterMultipliers needs hovers, and a speed and turnRate from 0 to 1 in each entry");
        }

        return new ArcCrawlingProfile(row.BodyRadius, row.Mass, row.Height, row.IdleSpeed, row.AlertSpeed, row.ChaseSpeed, row.Acceleration, row.TurnRate, row.MaxSlope,
            row.StepHeight, row.MaxDrop, row.StopDistance, row.ReplanSeconds, row.Gravity, row.UprightSeconds,
            new ArcRoamProfile(roam.Radius, roam.MinDistance, roam.MaxSeconds, roam.MinPauseSeconds, roam.MaxPauseSeconds),
            row.Perch is { } perch ? Perch(name, perch, row.Height, invalid) : ArcPerchProfile.None)
        {
            Hovers = row.Hovers,
            BrokenThrusterMultipliers = [.. slower.Select(entry => new ArcCrawlingMultipliers(entry.Speed, entry.TurnRate))],
            EyeHeight = row.EyeHeight,
            Skirmish = row.Skirmish is { } skirmish ? ArcSkirmishContent.Skirmish(name, skirmish, invalid) : null,
            Tilt = row.Tilt is { } tilt ? Tilt(name, tilt, row, invalid) : null,
            Lean = row.Lean is { } lean ? Lean(name, lean, row, invalid) : null,
        };
    }

    private static ArcHoverLeanProfile Lean(string name, ArcHoverLeanDocument lean, ArcCrawlingDocument row, Func<string, AresContentException> invalid) =>
        row is { Hovers: true, Tilt: null } && lean is { Slowest: >= 0 and <= 45, Fastest: >= 0 and <= 45 } && Positive([lean.SettleSeconds, lean.Rate])
            ? new ArcHoverLeanProfile(lean.Slowest, lean.Fastest, lean.SettleSeconds, lean.Rate)
            : throw invalid($"{name} lean needs hovers and no tilt, slowest and fastest from 0 to 45, and settleSeconds and rate positive");

    private static ArcHoverTiltProfile Tilt(string name, ArcHoverTiltDocument tilt, ArcCrawlingDocument row, Func<string, AresContentException> invalid)
    {
        IReadOnlyList<ArcThrusterPlaceDocument> thrusters = tilt.Thrusters ?? [];
        IReadOnlyList<double> leans = tilt.LostThrusterLeans ?? [];
        bool spread = thrusters.Any(place => place is { Ahead: > 0, Right: > 0 }) && thrusters.Any(place => place is { Ahead: < 0, Right: > 0 })
            && thrusters.Any(place => place is { Ahead: > 0, Right: < 0 }) && thrusters.Any(place => place is { Ahead: < 0, Right: < 0 });
        if (!row.Hovers || !spread || !thrusters.All(place => double.IsFinite(place.Ahead) && double.IsFinite(place.Right)))
        {
            throw invalid($"{name} tilt needs hovers, and a thruster at each corner of the ARC");
        }

        return Positive([tilt.Reach, tilt.SettleSeconds, tilt.Rate]) && ZeroOrMore([tilt.Play]) && leans.All(lean => lean is >= 0 and <= 45)
            && double.IsFinite(tilt.GroundedHeight) && tilt.GroundedHeight <= row.Height
            ? new ArcHoverTiltProfile([.. thrusters.Select(place => new ArcThrusterPlace(place.Ahead, place.Right))], tilt.Reach, tilt.SettleSeconds, tilt.Rate, tilt.Play,
                [.. leans], tilt.GroundedHeight)
            : throw invalid($"{name} tilt: reach, settleSeconds and rate must be positive, play zero or more, lostThrusterLeans from 0 to 45, and groundedHeight at most height");
    }

    private static ArcPerchProfile Perch(string name, ArcPerchDocument perch, double height, Func<string, AresContentException> invalid)
    {
        if (!Positive([perch.MinHeight, perch.ClimbSpeed, perch.TurnSeconds, perch.GiveUpSeconds]) || !ZeroOrMore([perch.Radius, perch.MaxHeight])
            || perch.MaxTilt is not (>= 0 and < 90))
        {
            throw invalid($"{name} perch: minHeight, climbSpeed and times must be positive, radius and maxHeight zero or more and maxTilt from 0 to below 90");
        }

        return perch.MaxHeight >= perch.MinHeight && perch.MinHeight > 2 * height
            ? new ArcPerchProfile(perch.Radius, perch.MinHeight, perch.MaxHeight, perch.MaxTilt, perch.ClimbSpeed, perch.TurnSeconds, perch.GiveUpSeconds)
            : throw invalid($"{name} perch: maxHeight must be at least minHeight, and minHeight more than twice height");
    }

    /// <summary>Checks when and how a crawling ARC jumps at its target and holds on to it.</summary>
    /// <param name="name">The ARC's name.</param>
    /// <param name="row">Its pounce block.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile.</returns>
    public static ArcPounceProfile Pounce(string name, ArcPounceDocument row, Func<string, AresContentException> invalid)
    {
        ArcGrabDocument grab = row.Grab ?? throw invalid($"{name} needs pounce.grab");
        double[] positive = [row.MaxDistance, row.FlightSeconds, row.MinSpeed, row.MaxSpeed, row.MaxAngle, grab.PlayerRadius, grab.PlayerHeight, grab.MaxSeconds];
        double[] zeroOrMore =
        [
            row.MinDistance, row.SensedSeconds, row.WindUpSeconds, row.WindDownSeconds, row.ClimbWindDownSeconds, row.DropSeconds, row.TargetHeight, grab.Reach,
            grab.HoldHeight, grab.HoldDistance, grab.LetGoSpeed,
        ];
        return Positive(positive) && ZeroOrMore(zeroOrMore) && row.MinDistance < row.MaxDistance && row.MinSpeed <= row.MaxSpeed && row.MaxAngle <= 180
            ? new ArcPounceProfile(row.MinDistance, row.MaxDistance, row.SensedSeconds, row.WindUpSeconds, row.WindDownSeconds, row.ClimbWindDownSeconds, row.DropSeconds,
                row.FlightSeconds, row.MinSpeed, row.MaxSpeed, row.MaxAngle, row.TargetHeight,
                new ArcGrabProfile(grab.Reach, grab.PlayerRadius, grab.PlayerHeight, grab.HoldHeight, grab.HoldDistance, grab.MaxSeconds, grab.LetGoSpeed))
            : throw invalid($"{name} pounce: maxDistance, flightSeconds, speeds, maxAngle, the player's size and the grab's maxSeconds must be positive, the rest zero or more, "
                + "minDistance below maxDistance, minSpeed at most maxSpeed and maxAngle at most 180");
    }

    private static bool Positive(double[] values) => values.All(value => value > 0 && double.IsFinite(value));

    private static bool ZeroOrMore(double[] values) => values.All(value => value >= 0 && double.IsFinite(value));
}
