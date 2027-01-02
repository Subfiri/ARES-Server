using System.Text.Json.Serialization;
using Ares.Common.Game.Enemies;
using Ares.Structs.Game.Enemies;

namespace Ares.Common.Game.Content;

/// <summary>The <c>shield</c> of an ARC's file (see <see cref="ArcShieldProfile"/>).</summary>
internal sealed record ArcShieldDocument(
    [property: JsonPropertyName("windUpSeconds")] double WindUpSeconds,
    [property: JsonPropertyName("windDownSeconds")] double WindDownSeconds,
    [property: JsonPropertyName("seconds")] double Seconds,
    [property: JsonPropertyName("combatSeconds")] double CombatSeconds,
    [property: JsonPropertyName("sensedSeconds")] double SensedSeconds,
    [property: JsonPropertyName("radius")] double Radius,
    [property: JsonPropertyName("height")] double Height);

/// <summary>The <c>reactiveShield</c> of an ARC's file (see <see cref="ArcReactiveShieldProfile"/>).</summary>
internal sealed record ArcReactiveShieldDocument(
    [property: JsonPropertyName("hits")] int Hits,
    [property: JsonPropertyName("leastHits")] int LeastHits,
    [property: JsonPropertyName("refillSeconds")] double RefillSeconds,
    [property: JsonPropertyName("timeOutHits")] int TimeOutHits,
    [property: JsonPropertyName("seconds")] double Seconds,
    [property: JsonPropertyName("hitSeconds")] double HitSeconds,
    [property: JsonPropertyName("mostSeconds")] double MostSeconds,
    [property: JsonPropertyName("cooldownSeconds")] double CooldownSeconds,
    [property: JsonPropertyName("damageShare")] double DamageShare,
    [property: JsonPropertyName("damageSeconds")] double DamageSeconds,
    [property: JsonPropertyName("objectDistance")] double ObjectDistance,
    [property: JsonPropertyName("objectSpeed")] double ObjectSpeed,
    [property: JsonPropertyName("radius")] double Radius,
    [property: JsonPropertyName("height")] double Height = 0);

/// <summary>Turns the <c>shield</c> or <c>reactiveShield</c> of an ARC's file into its profile.</summary>
internal static class ArcShieldContent
{
    /// <summary>Checks when an ARC puts up its shield.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="row">Its shield block.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile.</returns>
    public static ArcShieldProfile Profile(ArcClass arc, ArcShieldDocument row, Func<string, AresContentException> invalid)
    {
        if (arc.Shield is null)
        {
            throw invalid($"{arc.Name} has shield, but is no ARC with one");
        }

        double[] times = [row.WindUpSeconds, row.WindDownSeconds, row.CombatSeconds, row.SensedSeconds];
        return times.All(static time => time >= 0 && double.IsFinite(time)) && row.Seconds > 0 && double.IsFinite(row.Seconds) && row.Radius > 0 && double.IsFinite(row.Radius)
            && double.IsFinite(row.Height)
                ? new ArcShieldProfile(row.WindUpSeconds, row.WindDownSeconds, row.Seconds, row.CombatSeconds, row.SensedSeconds, row.Radius, row.Height)
                : throw invalid($"{arc.Name} shield: seconds and radius must be positive, and wind-up, wind-down, combatSeconds and sensedSeconds zero or more");
    }

    /// <summary>Checks how the shield of an ARC works that goes up by itself.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="row">Its reactiveShield block.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile.</returns>
    public static ArcReactiveShieldProfile Reactive(ArcClass arc, ArcReactiveShieldDocument row, Func<string, AresContentException> invalid)
    {
        if (!arc.ShieldsByItself)
        {
            throw invalid($"{arc.Name} has reactiveShield, but is no ARC with one");
        }

        double[] positive = [row.RefillSeconds, row.Seconds, row.DamageSeconds, row.Radius];
        double[] rest = [row.HitSeconds, row.CooldownSeconds, row.ObjectDistance, row.ObjectSpeed];
        return positive.All(static value => value > 0 && double.IsFinite(value)) && rest.All(static value => value >= 0 && double.IsFinite(value))
            && row is { LeastHits: >= 1, TimeOutHits: >= 0, DamageShare: > 0 and <= 1 } && row.MostSeconds >= row.Seconds && double.IsFinite(row.MostSeconds) && row.LeastHits <= row.Hits && double.IsFinite(row.Height)
                ? new ArcReactiveShieldProfile(row.Hits, row.LeastHits, row.RefillSeconds, row.TimeOutHits, row.Seconds, row.HitSeconds, row.MostSeconds, row.CooldownSeconds, row.DamageShare,
                    row.DamageSeconds, row.ObjectDistance, row.ObjectSpeed, row.Radius)
                { Height = row.Height }
                : throw invalid($"{arc.Name} reactiveShield: needs leastHits from 1 to hits, positive seconds, refillSeconds, damageSeconds and radius, mostSeconds of at least seconds, a damageShare up to 1 and the rest zero or more");
    }
}
