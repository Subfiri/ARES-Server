namespace Ares.Common.Game.Players;

/// <summary>The rules of the throwables raiders throw that the game files do not hold, loaded from <c>throwables.json</c>.</summary>
/// <param name="MaxLive">Most live throwables in a raid at once: one more takes the oldest away.</param>
/// <param name="Radius">Default sphere collision radius for throwables, in centimetres.</param>
/// <param name="Bounciness">Default share of normal speed reflected on bounce, from 0 to 1.</param>
/// <param name="Friction">Default tangential friction applied on bounce, from 0 up.</param>
public sealed record ThrowableRules(int MaxLive, double Radius, double Bounciness, double Friction);
