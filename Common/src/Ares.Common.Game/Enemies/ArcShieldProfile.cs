namespace Ares.Common.Game.Enemies;

/// <summary>When an ARC puts up its shield, a dome around it that stops what is fired into it from outside.</summary>
/// <param name="WindUpSeconds">Seconds it winds up before the dome is there.</param>
/// <param name="WindDownSeconds">Seconds it winds down after the dome is gone, before it may put it up again.</param>
/// <param name="Seconds">Seconds the dome stays.</param>
/// <param name="CombatSeconds">Seconds it fights before it puts it up for the first time.</param>
/// <param name="SensedSeconds">It puts it up only within this many seconds after it last sensed its target.</param>
/// <param name="Radius">Radius of the dome's sphere, in centimetres.</param>
/// <param name="Height">How far above the ARC's frame the sphere's middle is, in centimetres; negative for below.</param>
public sealed record ArcShieldProfile(double WindUpSeconds, double WindDownSeconds, double Seconds, double CombatSeconds, double SensedSeconds, double Radius, double Height);
