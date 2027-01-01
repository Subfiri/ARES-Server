using System.Text.Json.Serialization;
using Ares.Common.Game.Enemies;

namespace Ares.Common.Game.Content;

/// <summary>One of the <c>shockwaves</c> of an ARC's file (see <see cref="ArcShockwaveProfile"/>).</summary>
internal sealed record ArcShockwaveDocument(
    [property: JsonPropertyName("capability")] int Capability,
    [property: JsonPropertyName("maxDistance")] double MaxDistance,
    [property: JsonPropertyName("sensedSeconds")] double SensedSeconds,
    [property: JsonPropertyName("againSeconds")] double AgainSeconds = 0,
    [property: JsonPropertyName("windUpExtraSeconds")] double WindUpExtraSeconds = 0,
    [property: JsonPropertyName("windDownExtraSeconds")] double WindDownExtraSeconds = 0);

/// <summary>The <c>jump</c> of an ARC's file (see <see cref="ArcJumpProfile"/>).</summary>
internal sealed record ArcJumpDocument(
    [property: JsonPropertyName("attack")] ArcJumpRangeDocument Attack,
    [property: JsonPropertyName("gap")] ArcJumpRangeDocument Gap,
    [property: JsonPropertyName("gapDetour")] double GapDetour,
    [property: JsonPropertyName("combatSeconds")] double CombatSeconds,
    [property: JsonPropertyName("afterShockwaveSeconds")] double AfterShockwaveSeconds,
    [property: JsonPropertyName("maxTilt")] double MaxTilt,
    [property: JsonPropertyName("stuck")] ArcStuckDocument Stuck,
    [property: JsonPropertyName("windUpExtraSeconds")] double WindUpExtraSeconds = 0,
    [property: JsonPropertyName("windDownExtraSeconds")] double WindDownExtraSeconds = 0);

/// <summary>For which targets an ARC jumps (see <see cref="ArcJumpRange"/>).</summary>
internal sealed record ArcJumpRangeDocument(
    [property: JsonPropertyName("minDistance")] double MinDistance,
    [property: JsonPropertyName("maxDistance")] double MaxDistance,
    [property: JsonPropertyName("sensedSeconds")] double SensedSeconds);

/// <summary>When a walking ARC is stuck (see <see cref="ArcStuckProfile"/>).</summary>
internal sealed record ArcStuckDocument(
    [property: JsonPropertyName("distance")] double Distance,
    [property: JsonPropertyName("seconds")] double Seconds,
    [property: JsonPropertyName("jumps")] int Jumps,
    [property: JsonPropertyName("freeSeconds")] double FreeSeconds);

/// <summary>The <c>stomp</c> of an ARC's file (see <see cref="ArcStompProfile"/>).</summary>
internal sealed record ArcStompDocument(
    [property: JsonPropertyName("maxDistance")] double MaxDistance,
    [property: JsonPropertyName("sensedSeconds")] double SensedSeconds,
    [property: JsonPropertyName("againSeconds")] double AgainSeconds);

/// <summary>The <c>trample</c> of an ARC's file (see <see cref="ArcTrampleProfile"/>).</summary>
internal sealed record ArcTrampleDocument([property: JsonPropertyName("originHeight")] double OriginHeight);

/// <summary>Turns the <c>shockwaves</c>, the <c>jump</c>, the <c>stomp</c> and the <c>trample</c> of an ARC's file into its profiles.</summary>
internal static class ArcAttackContent
{
    /// <summary>Checks when an ARC lets out its shockwaves.</summary>
    /// <param name="name">The ARC's name.</param>
    /// <param name="rows">Its shockwaves.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profiles, by capability.</returns>
    public static IReadOnlyList<ArcShockwaveProfile> Shockwaves(string name, IReadOnlyList<ArcShockwaveDocument> rows, Func<string, AresContentException> invalid)
    {
        return rows.Count > 0 && rows.All(row => row.Capability is >= 0 and <= byte.MaxValue && Positive(row.MaxDistance) && ZeroOrMore(row.SensedSeconds) && ZeroOrMore(row.AgainSeconds)
                && ZeroOrMore(row.WindUpExtraSeconds) && ZeroOrMore(row.WindDownExtraSeconds))
            && rows.Select(row => row.Capability).Distinct().Count() == rows.Count
                ? [.. rows.OrderBy(row => row.Capability).Select(Profile)]
                : throw invalid($"{name} shockwaves: needs one or more with distinct capabilities, a positive maxDistance, and times of zero or more");

        static ArcShockwaveProfile Profile(ArcShockwaveDocument row) => new(row.Capability, row.MaxDistance, row.SensedSeconds, row.AgainSeconds)
        {
            WindUpExtraSeconds = row.WindUpExtraSeconds,
            WindDownExtraSeconds = row.WindDownExtraSeconds,
        };
    }

    /// <summary>Checks when an ARC jumps.</summary>
    /// <param name="name">The ARC's name.</param>
    /// <param name="row">Its jump block.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile.</returns>
    public static ArcJumpProfile Jump(string name, ArcJumpDocument row, Func<string, AresContentException> invalid)
    {
        if (row is not { Attack: { } attack, Gap: { } gap, Stuck: { } stuck })
        {
            throw invalid($"{name} jump needs attack, gap and stuck");
        }

        bool valid = Fits(attack) && Fits(gap) && row.GapDetour >= 1 && double.IsFinite(row.GapDetour)
            && ZeroOrMore(row.CombatSeconds) && ZeroOrMore(row.AfterShockwaveSeconds) && row.MaxTilt is > 0 and <= 90
            && ZeroOrMore(row.WindUpExtraSeconds) && ZeroOrMore(row.WindDownExtraSeconds)
            && Positive(stuck.Distance) && Positive(stuck.Seconds) && stuck.Jumps >= 0 && Positive(stuck.FreeSeconds);
        return valid
            ? new ArcJumpProfile(Range(attack), Range(gap), row.GapDetour, row.CombatSeconds, row.AfterShockwaveSeconds, row.MaxTilt,
                new ArcStuckProfile(stuck.Distance, stuck.Seconds, stuck.Jumps, stuck.FreeSeconds))
            {
                WindUpExtraSeconds = row.WindUpExtraSeconds,
                WindDownExtraSeconds = row.WindDownExtraSeconds,
            }
            : throw invalid($"{name} jump: distances must rise, times be zero or more, gapDetour at least 1, maxTilt above 0 up to 90, and stuck needs a distance, seconds, freeSeconds and jumps");
    }

    /// <summary>Checks when an ARC stomps.</summary>
    /// <param name="name">The ARC's name.</param>
    /// <param name="row">Its stomp block.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile.</returns>
    public static ArcStompProfile Stomp(string name, ArcStompDocument row, Func<string, AresContentException> invalid) =>
        Positive(row.MaxDistance) && ZeroOrMore(row.SensedSeconds) && ZeroOrMore(row.AgainSeconds)
            ? new ArcStompProfile(row.MaxDistance, row.SensedSeconds, row.AgainSeconds)
            : throw invalid($"{name} stomp: needs a positive maxDistance, and sensedSeconds and againSeconds of zero or more");

    /// <summary>Checks how the feet of an ARC hurt.</summary>
    /// <param name="name">The ARC's name.</param>
    /// <param name="row">Its trample block.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile.</returns>
    public static ArcTrampleProfile Trample(string name, ArcTrampleDocument row, Func<string, AresContentException> invalid) =>
        ZeroOrMore(row.OriginHeight) ? new ArcTrampleProfile(row.OriginHeight) : throw invalid($"{name} trample: originHeight must be zero or more");

    private static bool Fits(ArcJumpRangeDocument range) =>
        ZeroOrMore(range.MinDistance) && double.IsFinite(range.MaxDistance) && range.MaxDistance > range.MinDistance && ZeroOrMore(range.SensedSeconds);

    private static ArcJumpRange Range(ArcJumpRangeDocument range) => new(range.MinDistance, range.MaxDistance, range.SensedSeconds);

    private static bool Positive(double value) => value > 0 && double.IsFinite(value);

    private static bool ZeroOrMore(double value) => value >= 0 && double.IsFinite(value);
}
