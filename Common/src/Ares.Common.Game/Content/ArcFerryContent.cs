using System.Text.Json.Serialization;
using Ares.Common.Game.Enemies;

namespace Ares.Common.Game.Content;

/// <summary>The <c>ferry</c> of an ARC that floats (see <see cref="ArcFerryProfile"/>).</summary>
internal sealed record ArcFerryDocument(
    [property: JsonPropertyName("docking")] ArcDockingDocument Docking,
    [property: JsonPropertyName("habits")] ArcFerryHabitsDocument Habits,
    [property: JsonPropertyName("touch")] ArcTouchDocument Touch,
    [property: JsonPropertyName("throw")] ArcThrowDocument Throw,
    [property: JsonPropertyName("arrivals")] ArcFerryArrivalsDocument Arrivals);

/// <summary>How an ARC docks (see <see cref="ArcDockingProfile"/>).</summary>
internal sealed record ArcDockingDocument(
    [property: JsonPropertyName("approachSeconds")] double ApproachSeconds,
    [property: JsonPropertyName("speed")] double Speed,
    [property: JsonPropertyName("turnSpeed")] double TurnSpeed,
    [property: JsonPropertyName("behindDistance")] double BehindDistance,
    [property: JsonPropertyName("aboveDistance")] double AboveDistance,
    [property: JsonPropertyName("entryDistance")] double EntryDistance,
    [property: JsonPropertyName("awayDistance")] double AwayDistance,
    [property: JsonPropertyName("settledDistance")] double SettledDistance,
    [property: JsonPropertyName("settledAngle")] double SettledAngle,
    [property: JsonPropertyName("shipRadius")] double ShipRadius);

/// <summary>What an ARC that docks does when (see <see cref="ArcFerryHabits"/>).</summary>
internal sealed record ArcFerryHabitsDocument(
    [property: JsonPropertyName("roamScore")] double RoamScore,
    [property: JsonPropertyName("landScore")] double LandScore,
    [property: JsonPropertyName("landSeconds")] double LandSeconds,
    [property: JsonPropertyName("shipScore")] double ShipScore,
    [property: JsonPropertyName("shipSeconds")] double ShipSeconds,
    [property: JsonPropertyName("shipCrowd")] int ShipCrowd,
    [property: JsonPropertyName("shipFull")] int ShipFull,
    [property: JsonPropertyName("standSpread")] double StandSpread,
    [property: JsonPropertyName("fightAirSeconds")] double FightAirSeconds,
    [property: JsonPropertyName("fightStandSeconds")] double FightStandSeconds,
    [property: JsonPropertyName("dockedSeconds")] double DockedSeconds,
    [property: JsonPropertyName("leastDockedSeconds")] double LeastDockedSeconds,
    [property: JsonPropertyName("waitSeconds")] double WaitSeconds);

/// <summary>When an ARC feels a player (see <see cref="ArcTouchProfile"/>).</summary>
internal sealed record ArcTouchDocument(
    [property: JsonPropertyName("distance")] double Distance,
    [property: JsonPropertyName("height")] double Height,
    [property: JsonPropertyName("standDistance")] double StandDistance);

/// <summary>How a wreck leaves the ship (see <see cref="ArcThrowProfile"/>).</summary>
internal sealed record ArcThrowDocument(
    [property: JsonPropertyName("within")] double Within,
    [property: JsonPropertyName("speed")] double Speed,
    [property: JsonPropertyName("rise")] double Rise,
    [property: JsonPropertyName("turn")] double Turn);

/// <summary>How many come (see <see cref="ArcFerryArrivals"/>).</summary>
internal sealed record ArcFerryArrivalsDocument(
    [property: JsonPropertyName("most")] int Most,
    [property: JsonPropertyName("everySeconds")] double EverySeconds,
    [property: JsonPropertyName("distance")] double Distance,
    [property: JsonPropertyName("apart")] double Apart,
    [property: JsonPropertyName("fromPlayers")] double FromPlayers);

/// <summary>Turns the <c>ferry</c> of an ARC that floats into its profile.</summary>
internal static class ArcFerryContent
{
    /// <summary>Checks the block: times, speeds and distances of the docking and the arrivals positive, everything else zero or more.</summary>
    /// <param name="name">The ARC's name.</param>
    /// <param name="row">Its ferry block.</param>
    /// <param name="invalid">Makes the error for a problem.</param>
    /// <returns>The profile.</returns>
    public static ArcFerryProfile Profile(string name, ArcFerryDocument row, Func<string, AresContentException> invalid)
    {
        if (row is not { Docking: { } docking, Habits: { } habits, Touch: { } touch, Throw: { } thrown, Arrivals: { } arrivals })
        {
            throw invalid($"{name} floating.ferry needs docking, habits, touch, throw and arrivals");
        }

        double[] positive =
        [
            docking.ApproachSeconds, docking.Speed, docking.TurnSpeed, docking.EntryDistance, docking.SettledDistance, docking.SettledAngle,
            habits.LandSeconds, habits.ShipSeconds, habits.WaitSeconds, arrivals.EverySeconds, arrivals.Distance,
        ];
        double[] zeroOrMore =
        [
            docking.BehindDistance, docking.AboveDistance, docking.AwayDistance, docking.ShipRadius, habits.RoamScore, habits.LandScore, habits.ShipScore, habits.ShipCrowd, habits.StandSpread,
            habits.FightAirSeconds, habits.FightStandSeconds, habits.DockedSeconds, habits.LeastDockedSeconds, touch.Distance, touch.Height, touch.StandDistance,
            thrown.Within, thrown.Speed, thrown.Rise, thrown.Turn, arrivals.Most, arrivals.Apart, arrivals.FromPlayers,
        ];
        if (!positive.All(value => value > 0 && double.IsFinite(value)) || !zeroOrMore.All(value => value >= 0 && double.IsFinite(value)))
        {
            throw invalid($"{name} floating.ferry: approachSeconds, speed, turnSpeed, entryDistance, settledDistance, settledAngle, landSeconds, shipSeconds, waitSeconds, everySeconds and arrivals.distance must be positive, and everything else zero or more");
        }

        return habits.ShipFull > habits.ShipCrowd
            ? new ArcFerryProfile(
                new ArcDockingProfile(docking.ApproachSeconds, docking.Speed, docking.TurnSpeed, docking.BehindDistance, docking.AboveDistance, docking.EntryDistance, docking.AwayDistance,
                    docking.SettledDistance, docking.SettledAngle, docking.ShipRadius),
                new ArcFerryHabits(habits.RoamScore, habits.LandScore, habits.LandSeconds, habits.ShipScore, habits.ShipSeconds, habits.ShipCrowd, habits.ShipFull, habits.StandSpread,
                    habits.FightAirSeconds, habits.FightStandSeconds, habits.DockedSeconds, habits.LeastDockedSeconds, habits.WaitSeconds),
                new ArcTouchProfile(touch.Distance, touch.Height, touch.StandDistance),
                new ArcThrowProfile(thrown.Within, thrown.Speed, thrown.Rise, thrown.Turn),
                new ArcFerryArrivals(arrivals.Most, arrivals.EverySeconds, arrivals.Distance, arrivals.Apart, arrivals.FromPlayers))
            : throw invalid($"{name} floating.ferry: shipFull must be more than shipCrowd");
    }
}
