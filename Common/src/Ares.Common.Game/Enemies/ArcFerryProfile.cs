namespace Ares.Common.Game.Enemies;

/// <summary>
/// What an ARC that floats does when it carries raiders to a ship: when it goes there, how it docks and leaves, and how it is
/// thrown off once it is dead. It has no legs; it sinks to the ground and rests there.
/// </summary>
/// <param name="Docking">How it comes to its place aboard.</param>
/// <param name="Habits">What it does when.</param>
/// <param name="Touch">When it feels a player.</param>
/// <param name="Throw">How its wreck leaves the ship.</param>
/// <param name="Arrivals">How many of them come, and when.</param>
public sealed record ArcFerryProfile(ArcDockingProfile Docking, ArcFerryHabits Habits, ArcTouchProfile Touch, ArcThrowProfile Throw, ArcFerryArrivals Arrivals);

/// <summary>How an ARC comes to its place at a ship.</summary>
/// <param name="ApproachSeconds">It goes as fast as would take it there in this time, in seconds, so it slows down on its way.</param>
/// <param name="Speed">Its greatest speed, in centimetres per second.</param>
/// <param name="TurnSpeed">How fast it turns at most, in degrees per second.</param>
/// <param name="BehindDistance">How far behind its place it stops first, in centimetres.</param>
/// <param name="AboveDistance">How far above its place that is.</param>
/// <param name="EntryDistance">It asks for a place once it is this near to where ARCs fly in, in centimetres.</param>
/// <param name="AwayDistance">It comes there from this far away from the ship, in centimetres.</param>
/// <param name="SettledDistance">It is docked this near to its place, in centimetres.</param>
/// <param name="SettledAngle">And turned this little beside it, in degrees.</param>
/// <param name="ShipRadius">It lands nowhere this near to the middle of the ship, as seen from above, in centimetres.</param>
public sealed record ArcDockingProfile(double ApproachSeconds, double Speed, double TurnSpeed, double BehindDistance, double AboveDistance, double EntryDistance, double AwayDistance,
    double SettledDistance, double SettledAngle, double ShipRadius);

/// <summary>What an ARC that carries raiders to a ship does when. While it fights nobody it weighs floating about, landing and the ship against each other.</summary>
/// <param name="RoamScore">How much it likes to float about.</param>
/// <param name="LandScore">How much it likes to land, once it has not for <paramref name="LandSeconds"/>; before, much less.</param>
/// <param name="LandSeconds">The time for that, in seconds.</param>
/// <param name="ShipScore">How much it likes to dock, once it has not for <paramref name="ShipSeconds"/>, or never did.</param>
/// <param name="ShipSeconds">The time for that, in seconds.</param>
/// <param name="ShipCrowd">With this many others at the ship it likes that less.</param>
/// <param name="ShipFull">With this many others at the ship it stays away.</param>
/// <param name="StandSpread">It stands this much longer or shorter than its take-off says, in seconds.</param>
/// <param name="FightAirSeconds">In a fight it lands once it was in the air for this long, in seconds.</param>
/// <param name="FightStandSeconds">In a fight it takes off in a hurry once it stood for this long, in seconds.</param>
/// <param name="DockedSeconds">It stays at the ship for this long, in seconds; in a fight until the fight is over.</param>
/// <param name="LeastDockedSeconds">It leaves it after this long at the earliest, in seconds.</param>
/// <param name="WaitSeconds">It gives up when it waits for a place at a ship for this long, in seconds.</param>
public sealed record ArcFerryHabits(double RoamScore, double LandScore, double LandSeconds, double ShipScore, double ShipSeconds, int ShipCrowd, int ShipFull, double StandSpread,
    double FightAirSeconds, double FightStandSeconds, double DockedSeconds, double LeastDockedSeconds, double WaitSeconds);

/// <summary>When an ARC feels a player.</summary>
/// <param name="Distance">A player this near to it, in centimetres.</param>
/// <param name="Height">How far above its middle that is measured from, in centimetres.</param>
/// <param name="StandDistance">A player who stands on it is this near to there at most, in centimetres.</param>
public sealed record ArcTouchProfile(double Distance, double Height, double StandDistance);

/// <summary>How the wreck of an ARC leaves a ship it is docked at, so that it does not stay aboard.</summary>
/// <param name="Within">It is thrown off when it dies this near to its place, in centimetres.</param>
/// <param name="Speed">How fast away from the ship, in centimetres per second.</param>
/// <param name="Rise">How fast up, in centimetres per second.</param>
/// <param name="Turn">How fast it turns, in degrees per second.</param>
public sealed record ArcThrowProfile(double Within, double Speed, double Rise, double Turn);

/// <summary>How many of an ARC come to a ship, and when.</summary>
/// <param name="Most">How many of them live at once.</param>
/// <param name="EverySeconds">How long after one the next one comes, in seconds.</param>
/// <param name="Distance">How far from the ship they come, as seen from above, in centimetres.</param>
/// <param name="Apart">How far from each other they come at least, in centimetres.</param>
/// <param name="FromPlayers">How far from every player they come at least, in centimetres.</param>
public sealed record ArcFerryArrivals(int Most, double EverySeconds, double Distance, double Apart, double FromPlayers);
