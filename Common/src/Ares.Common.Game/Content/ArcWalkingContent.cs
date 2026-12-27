using System.Text.Json.Serialization;
using Ares.Common.Game.Enemies;

namespace Ares.Common.Game.Content;

/// <summary>The <c>walking</c> of an ARC's file (see <see cref="ArcWalkingProfile"/>).</summary>
internal sealed record ArcWalkingDocument(
    [property: JsonPropertyName("bodyRadius")] double BodyRadius,
    [property: JsonPropertyName("mass")] double Mass,
    [property: JsonPropertyName("height")] double Height,
    [property: JsonPropertyName("idleSpeed")] double IdleSpeed,
    [property: JsonPropertyName("alertSpeed")] double AlertSpeed,
    [property: JsonPropertyName("chaseSpeed")] double ChaseSpeed,
    [property: JsonPropertyName("acceleration")] double Acceleration,
    [property: JsonPropertyName("turnRate")] double TurnRate,
    [property: JsonPropertyName("stopDistance")] double StopDistance,
    [property: JsonPropertyName("replanSeconds")] double ReplanSeconds,
    [property: JsonPropertyName("stance")] IReadOnlyList<ArcFootStanceDocument> Stance,
    [property: JsonPropertyName("strides")] IReadOnlyList<ArcStrideStepDocument> Strides,
    [property: JsonPropertyName("climbs")] IReadOnlyList<ArcClimbDocument> Climbs,
    [property: JsonPropertyName("limps")] IReadOnlyList<ArcLimpDocument> Limps,
    [property: JsonPropertyName("head")] ArcTurningHeadDocument? Head = null,
    [property: JsonPropertyName("belly")] double Belly = 60,
    [property: JsonPropertyName("ankleHeight")] double AnkleHeight = 0,
    [property: JsonPropertyName("wandering")] ArcWanderingDocument? Wandering = null,
    [property: JsonPropertyName("rise")] double Rise = 0,
    [property: JsonPropertyName("lean")] double Lean = 0,
    [property: JsonPropertyName("maneuvers")] ArcManeuverDocument? Maneuvers = null);

/// <summary>How a walking ARC wanders about without a route (see <see cref="ArcWandering"/>).</summary>
internal sealed record ArcWanderingDocument(
    [property: JsonPropertyName("radius")] double Radius,
    [property: JsonPropertyName("least")] double Least,
    [property: JsonPropertyName("restSeconds")] double RestSeconds);

/// <summary>The head of a walking ARC that turns on its body (see <see cref="ArcTurningHead"/>).</summary>
internal sealed record ArcTurningHeadDocument(
    [property: JsonPropertyName("bone")] string Bone,
    [property: JsonPropertyName("turnRate")] double TurnRate,
    [property: JsonPropertyName("gunTilt")] double GunTilt,
    [property: JsonPropertyName("slumpDegrees")] double SlumpDegrees = 0);

/// <summary>Where one foot of a walking ARC stands (see <see cref="ArcFootStance"/>).</summary>
internal sealed record ArcFootStanceDocument(
    [property: JsonPropertyName("bone")] string Bone,
    [property: JsonPropertyName("forward")] double Forward,
    [property: JsonPropertyName("right")] double Right,
    [property: JsonPropertyName("phase")] double Phase);

/// <summary>How a walking ARC steps at a speed (see <see cref="ArcStrideStep"/>).</summary>
internal sealed record ArcStrideStepDocument(
    [property: JsonPropertyName("speed")] double Speed,
    [property: JsonPropertyName("seconds")] double Seconds,
    [property: JsonPropertyName("standing")] double Standing,
    [property: JsonPropertyName("lift")] double Lift,
    [property: JsonPropertyName("bob")] double Bob,
    [property: JsonPropertyName("sway")] double Sway);

/// <summary>How fast a walking ARC is on a slope (see <see cref="ArcClimb"/>).</summary>
internal sealed record ArcClimbDocument([property: JsonPropertyName("slope")] double Slope, [property: JsonPropertyName("share")] double Share);

/// <summary>How a walking ARC walks with fewer legs (see <see cref="ArcLimp"/>).</summary>
internal sealed record ArcLimpDocument([property: JsonPropertyName("speed")] double Speed, [property: JsonPropertyName("height")] double Height, [property: JsonPropertyName("sag")] double Sag);

/// <summary>Turns the <c>walking</c> of an ARC's file into its profile.</summary>
internal static class ArcWalkingContent
{
    /// <summary>Checks how a walking ARC moves.</summary>
    /// <param name="name">The ARC's name.</param>
    /// <param name="row">Its walking block.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile.</returns>
    public static ArcWalkingProfile Profile(string name, ArcWalkingDocument row, Func<string, AresContentException> invalid)
    {
        double[] positive =
            [row.BodyRadius, row.Mass, row.Height, row.IdleSpeed, row.AlertSpeed, row.ChaseSpeed, row.Acceleration, row.TurnRate, row.StopDistance, row.ReplanSeconds];
        if (!Array.TrueForAll(positive, value => value > 0 && double.IsFinite(value)))
        {
            throw invalid($"{name} walking: sizes, mass, speeds, acceleration, turnRate, stopDistance and replanSeconds must be positive");
        }

        if (row.Stance is not { Count: >= 2 } stance || stance.Any(foot => foot is not { Bone.Length: > 0, Phase: >= 0 and < 1 } || !double.IsFinite(foot.Forward + foot.Right))
            || stance.Select(foot => foot.Bone).Distinct(StringComparer.Ordinal).Count() != stance.Count)
        {
            throw invalid($"{name} walking.stance: needs two feet or more, each with a bone of its own and a phase from 0 to below 1");
        }

        if (row.Strides is not { Count: > 0 } strides
            || strides.Any(step => step is not { Speed: > 0, Seconds: > 0, Standing: > 0 and < 1, Lift: >= 0, Bob: >= 0, Sway: > -45 and < 45 })
            || !Rises(strides.Select(step => step.Speed)))
        {
            throw invalid($"{name} walking.strides: speeds must be positive and rise, seconds positive, standing between 0 and 1, lift and bob zero or more and sway between -45 and 45");
        }

        if (row is not { Rise: >= 0 and < double.PositiveInfinity, Lean: >= 0 } || !(row.Lean * row.TurnRate < 45))
        {
            throw invalid($"{name} walking: rise and lean must be zero or more, and lean times turnRate below 45");
        }

        if (row.Climbs is not { Count: > 0 } climbs || climbs.Any(climb => climb is not { Slope: > -90 and < 90, Share: >= 0 }) || !Rises(climbs.Select(climb => climb.Slope)))
        {
            throw invalid($"{name} walking.climbs: slopes must be between -90 and 90 and rise, and shares zero or more");
        }

        if (row.Limps is not { Count: > 0 } limps || limps.Any(limp => limp is not { Speed: >= 0 and <= 1, Height: > 0 and <= 1, Sag: >= 0 } || !double.IsFinite(limp.Sag)))
        {
            throw invalid($"{name} walking.limps: needs one or more, each with a speed from 0 to 1, a height above 0 up to 1 and a sag of zero or more");
        }

        if (row.Head is not null and not { Bone.Length: > 0, TurnRate: > 0 and < double.PositiveInfinity, GunTilt: >= 0 and <= 90, SlumpDegrees: >= -90 and <= 90 })
        {
            throw invalid($"{name} walking.head: needs a bone, a positive turnRate, a gunTilt from 0 to 90 and a slumpDegrees from -90 to 90");
        }

        if (row is not { Belly: > 0, AnkleHeight: >= 0 } || row.Belly >= row.Height || row.AnkleHeight >= row.Height)
        {
            throw invalid($"{name} walking: belly must be positive, ankleHeight zero or more, and both below height");
        }

        if (row.Wandering is { } about && !(about is { Least: > 0, RestSeconds: >= 0 and < double.PositiveInfinity } && about.Radius > about.Least && double.IsFinite(about.Radius)))
        {
            throw invalid($"{name} walking.wandering: needs a radius above a positive least, and a restSeconds of zero or more");
        }

        return new ArcWalkingProfile(row.BodyRadius, row.Mass, row.Height, row.IdleSpeed, row.AlertSpeed, row.ChaseSpeed, row.Acceleration, row.TurnRate, row.StopDistance, row.ReplanSeconds,
            [.. stance.Select(foot => new ArcFootStance(foot.Bone, foot.Forward, foot.Right, foot.Phase))],
            [.. strides.Select(step => new ArcStrideStep(step.Speed, step.Seconds, step.Standing, step.Lift, step.Bob, step.Sway))],
            [.. climbs.Select(climb => new ArcClimb(climb.Slope, climb.Share))],
            [.. limps.Select(limp => new ArcLimp(limp.Speed, limp.Height, limp.Sag))])
        {
            Belly = row.Belly,
            AnkleHeight = row.AnkleHeight,
            Rise = row.Rise,
            Lean = row.Lean,
            Wandering = row.Wandering is { } wandering ? new ArcWandering(wandering.Radius, wandering.Least, wandering.RestSeconds) : null,
            Head = row.Head is { } head ? new ArcTurningHead(head.Bone, head.TurnRate, head.GunTilt) { SlumpDegrees = head.SlumpDegrees } : null,
            Maneuvers = row.Maneuvers is { } maneuvers ? ArcManeuverContent.Profile(name, maneuvers, row.StopDistance, invalid) : null,
        };
    }

    private static bool Rises(IEnumerable<double> values)
    {
        double[] all = [.. values];
        return all.Zip(all.Skip(1)).All(pair => pair.First < pair.Second);
    }
}
