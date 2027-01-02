using System.Text.Json.Serialization;
using Ares.Common.Game.Enemies;

namespace Ares.Common.Game.Content;

/// <summary>The <c>floating</c> of an ARC's file (see <see cref="ArcFloatingProfile"/>).</summary>
internal sealed record ArcFloatingDocument(
    [property: JsonPropertyName("bodyRadius")] double BodyRadius,
    [property: JsonPropertyName("mass")] double Mass,
    [property: JsonPropertyName("standHeight")] double StandHeight,
    [property: JsonPropertyName("startHeight")] double StartHeight,
    [property: JsonPropertyName("drift")] ArcDriftDocument Drift,
    [property: JsonPropertyName("turn")] ArcSlowTurnDocument Turn,
    [property: JsonPropertyName("lean")] ArcFloatLeanDocument Lean,
    [property: JsonPropertyName("roam")] ArcFloatRoamDocument Roam,
    [property: JsonPropertyName("landing")] ArcLandingDocument Landing,
    [property: JsonPropertyName("takeoff")] ArcTakeoffDocument Takeoff,
    [property: JsonPropertyName("middleHeight")] double MiddleHeight = 0,
    [property: JsonPropertyName("ferry")] ArcFerryDocument? Ferry = null);

/// <summary>How fast an ARC that floats goes (see <see cref="ArcDrift"/>).</summary>
internal sealed record ArcDriftDocument(
    [property: JsonPropertyName("speed")] double Speed,
    [property: JsonPropertyName("hurtSpeed")] double HurtSpeed,
    [property: JsonPropertyName("hurtSeconds")] double HurtSeconds,
    [property: JsonPropertyName("climbSpeed")] double ClimbSpeed,
    [property: JsonPropertyName("easeDistance")] double EaseDistance,
    [property: JsonPropertyName("response")] double Response,
    [property: JsonPropertyName("maxAcceleration")] double MaxAcceleration);

/// <summary>How fast an ARC that floats turns (see <see cref="ArcSlowTurn"/>).</summary>
internal sealed record ArcSlowTurnDocument(
    [property: JsonPropertyName("idle")] double Idle,
    [property: JsonPropertyName("alert")] double Alert,
    [property: JsonPropertyName("combat")] double Combat,
    [property: JsonPropertyName("response")] double Response);

/// <summary>How an ARC that floats leans (see <see cref="ArcFloatLean"/>).</summary>
internal sealed record ArcFloatLeanDocument(
    [property: JsonPropertyName("upShare")] double UpShare,
    [property: JsonPropertyName("stiffness")] double Stiffness,
    [property: JsonPropertyName("damping")] double Damping,
    [property: JsonPropertyName("swayFrequency")] double SwayFrequency,
    [property: JsonPropertyName("restSway")] double RestSway,
    [property: JsonPropertyName("sway")] double Sway);

/// <summary>Where an ARC that floats goes (see <see cref="ArcFloatRoam"/>).</summary>
internal sealed record ArcFloatRoamDocument(
    [property: JsonPropertyName("minHeight")] double MinHeight,
    [property: JsonPropertyName("maxHeight")] double MaxHeight,
    [property: JsonPropertyName("radius")] double Radius,
    [property: JsonPropertyName("combatRadius")] double CombatRadius,
    [property: JsonPropertyName("arriveDistance")] double ArriveDistance,
    [property: JsonPropertyName("waitSeconds")] double WaitSeconds,
    [property: JsonPropertyName("keepAwaySeconds")] double KeepAwaySeconds,
    [property: JsonPropertyName("keepAwayRadius")] double KeepAwayRadius,
    [property: JsonPropertyName("keepAwayHalfAngle")] double KeepAwayHalfAngle);

/// <summary>One point of a curve (see <see cref="ArcCurvePoint"/>).</summary>
internal sealed record ArcCurvePointDocument(
    [property: JsonPropertyName("seconds")] double Seconds,
    [property: JsonPropertyName("value")] double Value,
    [property: JsonPropertyName("tangent")] double Tangent);

/// <summary>How an ARC that floats lands (see <see cref="ArcLandingProfile"/>).</summary>
internal sealed record ArcLandingDocument(
    [property: JsonPropertyName("afterSeconds")] double AfterSeconds,
    [property: JsonPropertyName("radius")] double Radius,
    [property: JsonPropertyName("openRadius")] double OpenRadius,
    [property: JsonPropertyName("maxStep")] double MaxStep,
    [property: JsonPropertyName("legParts")] int LegParts,
    [property: JsonPropertyName("arriveDistance")] double ArriveDistance,
    [property: JsonPropertyName("reach")] double Reach,
    [property: JsonPropertyName("speed")] double Speed,
    [property: JsonPropertyName("settleSeconds")] double SettleSeconds,
    [property: JsonPropertyName("upShare")] double UpShare,
    [property: JsonPropertyName("maxLean")] double MaxLean,
    [property: JsonPropertyName("brokenLegLean")] double BrokenLegLean,
    [property: JsonPropertyName("stuckSeconds")] double StuckSeconds,
    [property: JsonPropertyName("curve")] IReadOnlyList<ArcCurvePointDocument> Curve);

/// <summary>How an ARC that floats takes off (see <see cref="ArcTakeoffProfile"/>).</summary>
internal sealed record ArcTakeoffDocument(
    [property: JsonPropertyName("afterSeconds")] double AfterSeconds,
    [property: JsonPropertyName("damage")] double Damage,
    [property: JsonPropertyName("damageSeconds")] double DamageSeconds,
    [property: JsonPropertyName("touchSeconds")] double TouchSeconds,
    [property: JsonPropertyName("height")] double Height,
    [property: JsonPropertyName("speed")] double Speed,
    [property: JsonPropertyName("curve")] IReadOnlyList<ArcCurvePointDocument> Curve);

/// <summary>Turns the <c>floating</c> of an ARC's file into its floating profile.</summary>
internal static class ArcFloatingContent
{
    /// <summary>Checks the block of an ARC that floats: sizes, speeds and distances positive, shares from 0 to 1, curves that start at 0 and go on in time.</summary>
    /// <param name="name">The ARC's name.</param>
    /// <param name="row">Its floating block.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile.</returns>
    public static ArcFloatingProfile Profile(string name, ArcFloatingDocument row, Func<string, AresContentException> invalid)
    {
        if (row is not { Drift: { } drift, Turn: { } turn, Lean: { } lean, Roam: { } roam, Landing: { Curve: { } sinks } landing, Takeoff: { Curve: { } rises } takeoff })
        {
            throw invalid($"{name} floating needs drift, turn, lean, roam, landing and takeoff, the last two with a curve");
        }

        Check("bodyRadius, mass, standHeight, startHeight, speeds, easeDistance, responses, maxAcceleration, stiffness, heights, radii, arriveDistance, reach and stuckSeconds must be positive",
            value => value > 0,
            row.BodyRadius, row.Mass, row.StandHeight, row.StartHeight, drift.Speed, drift.HurtSpeed, drift.ClimbSpeed, drift.EaseDistance, drift.Response, drift.MaxAcceleration, turn.Response,
            lean.Stiffness,
            roam.MinHeight, roam.Radius, roam.CombatRadius, roam.ArriveDistance, roam.KeepAwayRadius, landing.Radius, landing.OpenRadius, landing.ArriveDistance, landing.Reach, landing.Speed,
            landing.StuckSeconds, takeoff.Height, takeoff.Speed);

        // What a ferry has no use for: it has no legs, and nothing but a fight hurries its take-off.
        Check(row.Ferry is null ? "settleSeconds and damage must be positive" : "settleSeconds and damage must be 0 for a ferry", value => row.Ferry is null ? value > 0 : value is 0,
            landing.SettleSeconds, takeoff.Damage);
        Check("the other seconds, middleHeight, damping, sways, maxStep, leans and keepAwayHalfAngle must be zero or more", value => value >= 0,
            drift.HurtSeconds, lean.Damping, lean.SwayFrequency, lean.RestSway, lean.Sway, roam.WaitSeconds, roam.KeepAwaySeconds, roam.KeepAwayHalfAngle, landing.AfterSeconds, landing.MaxStep,
            landing.MaxLean, landing.BrokenLegLean, landing.LegParts, row.MiddleHeight, takeoff.AfterSeconds, takeoff.DamageSeconds, takeoff.TouchSeconds);
        Check("turns must be finite", _ => true, turn.Idle, turn.Alert, turn.Combat);
        Check("upShare must be from 0 to 1", value => value is >= 0 and <= 1, lean.UpShare, landing.UpShare);
        Check("maxHeight must be at least minHeight", value => value >= roam.MinHeight, roam.MaxHeight);
        return new ArcFloatingProfile(row.BodyRadius, row.Mass, row.StandHeight, row.StartHeight,
            new ArcDrift(drift.Speed, drift.HurtSpeed, drift.HurtSeconds, drift.ClimbSpeed, drift.EaseDistance, drift.Response, drift.MaxAcceleration),
            new ArcSlowTurn(turn.Idle, turn.Alert, turn.Combat, turn.Response),
            new ArcFloatLean(lean.UpShare, lean.Stiffness, lean.Damping, lean.SwayFrequency, lean.RestSway, lean.Sway),
            new ArcFloatRoam(roam.MinHeight, roam.MaxHeight, roam.Radius, roam.CombatRadius, roam.ArriveDistance, roam.WaitSeconds, roam.KeepAwaySeconds, roam.KeepAwayRadius, roam.KeepAwayHalfAngle),
            new ArcLandingProfile(landing.AfterSeconds, landing.Radius, landing.OpenRadius, landing.MaxStep, landing.LegParts, landing.ArriveDistance, landing.Reach, landing.Speed, landing.SettleSeconds,
                landing.UpShare, landing.MaxLean, landing.BrokenLegLean, landing.StuckSeconds, Curve("landing", sinks)),
            new ArcTakeoffProfile(takeoff.AfterSeconds, takeoff.Damage, takeoff.DamageSeconds, takeoff.TouchSeconds, takeoff.Height, takeoff.Speed, Curve("takeoff", rises)))
        {
            MiddleHeight = row.MiddleHeight,
            Ferry = row.Ferry is { } ferry ? ArcFerryContent.Profile(name, ferry, invalid) : null,
        };

        void Check(string rule, Func<double, bool> holds, params double[] values)
        {
            if (!values.All(value => double.IsFinite(value) && holds(value)))
            {
                throw invalid($"{name} floating: {rule}");
            }
        }

        ArcCurvePoint[] Curve(string of, IReadOnlyList<ArcCurvePointDocument> points)
        {
            ArcCurvePoint[] curve = [.. points.Select(point => new ArcCurvePoint(point.Seconds, point.Value, point.Tangent))];
            bool orderly = curve is [{ Seconds: 0, Value: 0 }, _, ..]
                && curve.All(point => double.IsFinite(point.Seconds) && double.IsFinite(point.Value) && double.IsFinite(point.Tangent))
                && curve.Zip(curve.Skip(1)).All(pair => pair.Second.Seconds > pair.First.Seconds);
            return orderly ? curve : throw invalid($"{name} floating: {of}.curve needs at least two points, the first at 0 with the value 0, each later than the one before");
        }
    }
}
