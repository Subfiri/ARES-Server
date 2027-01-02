using System.Text.Json.Serialization;
using Ares.Common.Game.Enemies;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Game.Content;

/// <summary>The <c>lasers</c> of an ARC's file (see <see cref="ArcLaserProfile"/>).</summary>
internal sealed record ArcLaserDocument(
    [property: JsonPropertyName("leastScore")] double LeastScore,
    [property: JsonPropertyName("combatSeconds")] double CombatSeconds,
    [property: JsonPropertyName("againSeconds")] double AgainSeconds,
    [property: JsonPropertyName("aimDegrees")] double AimDegrees,
    [property: JsonPropertyName("spreadDegrees")] double SpreadDegrees,
    [property: JsonPropertyName("choices")] IReadOnlyList<ArcLaserChoiceDocument> Choices,
    [property: JsonPropertyName("grenades")] IReadOnlyList<ArcAttackScoreDocument>? Grenades = null,
    [property: JsonPropertyName("deadEye")] ArcDeadEyeDocument? DeadEye = null,
    [property: JsonPropertyName("recoilSpeed")] double RecoilSpeed = 0,
    [property: JsonPropertyName("startSeconds")] double StartSeconds = 0);

/// <summary>The <c>deadEye</c> of an ARC's lasers (see <see cref="ArcDeadEyeProfile"/>).</summary>
internal sealed record ArcDeadEyeDocument(
    [property: JsonPropertyName("againSeconds")] double AgainSeconds,
    [property: JsonPropertyName("scores")] IReadOnlyList<ArcAttackScoreDocument> Scores,
    [property: JsonPropertyName("leastScore")] double? LeastScore = null);

/// <summary>One of the <c>choices</c> of an ARC's lasers.</summary>
internal sealed record ArcLaserChoiceDocument(
    [property: JsonPropertyName("capability")] int Capability,
    [property: JsonPropertyName("scores")] IReadOnlyList<ArcAttackScoreDocument> Scores,
    [property: JsonPropertyName("maxUpAngle")] double? MaxUpAngle = null,
    [property: JsonPropertyName("leastScore")] double? LeastScore = null);

/// <summary>The score of an attack at a distance.</summary>
internal sealed record ArcAttackScoreDocument(
    [property: JsonPropertyName("distance")] double Distance,
    [property: JsonPropertyName("score")] double Score);

/// <summary>Turns the <c>lasers</c> of an ARC's file into its profile.</summary>
internal static class ArcLaserContent
{
    /// <summary>Checks when an ARC fires its lasers.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="row">Its lasers block.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile, its choices by capability.</returns>
    public static ArcLaserProfile Profile(ArcClass arc, ArcLaserDocument row, Func<string, AresContentException> invalid)
    {
        string name = arc.Name;
        if (row.Choices.Any(choice => arc.Lasers.All(laser => laser.CapabilityId != choice.Capability)))
        {
            throw invalid($"{name} lasers: has a choice whose capability is no laser of its");
        }

        if (!(Least(row.LeastScore) && Least(row.DeadEye?.LeastScore) && row.Choices.All(choice => Least(choice.LeastScore)) && ZeroOrMore(row.CombatSeconds) && ZeroOrMore(row.AgainSeconds) && row.AimDegrees is > 0 and <= 180 && row.SpreadDegrees is >= 0 and <= 45))
        {
            throw invalid($"{name} lasers: needs a leastScore above 0 and at most 1, combatSeconds and againSeconds of zero or more, aimDegrees up to 180 and spreadDegrees up to 45");
        }

        if (!ZeroOrMore(row.RecoilSpeed) || !ZeroOrMore(row.StartSeconds) || (row.DeadEye is { } several && (arc.DeadEye is null || !ZeroOrMore(several.AgainSeconds) || !Rises(several.Scores))))
        {
            throw invalid($"{name} lasers: recoilSpeed and startSeconds need zero or more, and deadEye an ARC with a laser for several targets, againSeconds of zero or more and scores from 0 to 1 by rising distance");
        }

        return row.Choices.Count > 0 && row.Choices.Select(choice => choice.Capability).Distinct().Count() == row.Choices.Count
            && row.Choices.All(choice => choice.Capability is >= 0 and <= byte.MaxValue && choice.MaxUpAngle is null or > 0 and <= 90 && Rises(choice.Scores)) && (row.Grenades is null || Rises(row.Grenades))
                ? new ArcLaserProfile(row.CombatSeconds, row.AgainSeconds, row.AimDegrees, row.SpreadDegrees, Scores(row.Grenades ?? []),
                    [.. row.Choices.OrderBy(choice => choice.Capability).Select(choice => new ArcLaserChoice(choice.Capability, Scores(choice.Scores), choice.MaxUpAngle, choice.LeastScore ?? row.LeastScore))])
                {
                    DeadEye = row.DeadEye is { } volley ? new ArcDeadEyeProfile(volley.AgainSeconds, Scores(volley.Scores), volley.LeastScore ?? row.LeastScore) : null,
                    RecoilSpeed = row.RecoilSpeed,
                    StartSeconds = row.StartSeconds,
                }
                : throw invalid($"{name} lasers: needs one or more choices with distinct capabilities and a maxUpAngle up to 90, and scores from 0 to 1 by rising distance");
    }

    private static ArcAttackScore[] Scores(IReadOnlyList<ArcAttackScoreDocument> rows) => [.. rows.Select(row => new ArcAttackScore(row.Distance, row.Score))];

    private static bool Rises(IReadOnlyList<ArcAttackScoreDocument> rows) =>
        rows.Count > 0 && rows.All(row => ZeroOrMore(row.Distance) && row.Score is >= 0 and <= 1) && rows.Zip(rows.Skip(1)).All(pair => pair.First.Distance < pair.Second.Distance);

    // Whether a lowest score can be reached; one that is not given is fine.
    private static bool Least(double? score) => score is null or > 0 and <= 1;

    private static bool ZeroOrMore(double value) => value >= 0 && double.IsFinite(value);
}
