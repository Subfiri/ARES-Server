namespace Ares.Common.Game.Raids;

/// <summary>The operator's choices for a new player's first raid (<c>onboarding.json</c>), which the game files do not hold.</summary>
/// <param name="RaiderShotSeconds">Seconds from one shot of the raider on the roof to the next.</param>
/// <param name="Waves">How the ARCs arrive that the raid sends: the Wasp in the mire and the Snitch at the elevator.</param>
public sealed record OnboardingRules(double RaiderShotSeconds, ArcWaveRules Waves);
