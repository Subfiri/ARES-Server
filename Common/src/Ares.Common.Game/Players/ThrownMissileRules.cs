namespace Ares.Common.Game.Players;

/// <summary>What the game's files leave open about the missiles that throwables such as the Seeker Grenade send at ARCs.</summary>
/// <param name="Lifetime">Seconds after which a missile that hit nothing is gone.</param>
/// <param name="SeekerAimsAfter">Seconds from when a Seeker Grenade's missile leaves until it turns to its ARC and is armed.</param>
/// <param name="WolfpackSpeed">The fastest a Wolfpack's missile flies, in centimetres per second.</param>
public sealed record ThrownMissileRules(double Lifetime, double SeekerAimsAfter, double WolfpackSpeed);
