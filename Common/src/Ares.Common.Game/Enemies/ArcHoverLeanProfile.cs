namespace Ares.Common.Game.Enemies;

/// <summary>How far the body of a hovering ARC leans ahead as it moves; at rest it is upright.</summary>
/// <param name="Slowest">How far it leans on its way at its roaming speed, in degrees.</param>
/// <param name="Fastest">How far it leans on its way at its combat speed, in degrees; in between for a speed in between.</param>
/// <param name="SettleSeconds">Within how long it aims to make good what is left to lean, in seconds.</param>
/// <param name="Rate">Fastest it leans over or comes upright, in degrees per second.</param>
public sealed record ArcHoverLeanProfile(double Slowest, double Fastest, double SettleSeconds, double Rate);
