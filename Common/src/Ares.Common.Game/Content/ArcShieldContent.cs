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

/// <summary>Turns the <c>shield</c> of an ARC's file into its profile.</summary>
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
}
