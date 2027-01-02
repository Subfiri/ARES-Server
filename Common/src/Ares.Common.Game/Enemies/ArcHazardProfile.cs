namespace Ares.Common.Game.Enemies;

/// <summary>
/// When an ARC that lands uses what it has against the people around it, and how what it throws meets the level, where the
/// game data does not say. What its attacks do is game data (<c>arc-hazards.json</c>).
/// </summary>
/// <param name="Strike">When it sends its lightning trails, and how they find their way; null for an ARC without.</param>
/// <param name="Alert">When and how strongly it tells other ARCs whom it knows of.</param>
/// <param name="BulletEffectRange">Clients whose character is within this distance of it see the mines it throws fly, in centimetres.</param>
/// <param name="ImpactEffectRange">Clients whose character is within this distance of where a mine lands see it hit the ground, in centimetres.</param>
public sealed record ArcHazardProfile(ArcStrikeProfile? Strike, ArcHazardAlertProfile Alert, double BulletEffectRange, double ImpactEffectRange);

/// <summary>When an ARC sends its lightning trails, and how the pod and its seekers fly.</summary>
/// <param name="SensedSeconds">How long ago it sensed its target at most.</param>
/// <param name="PodRadius">Radius of the sphere its pod flies with, in centimetres.</param>
/// <param name="SeekerRadius">Radius of the sphere a seeker flies with, in centimetres.</param>
/// <param name="AvoidDistance">How far ahead a seeker looks for what is in its way, in centimetres.</param>
/// <param name="ReachedDistance">A seeker this near its target flies straight on, in centimetres.</param>
/// <param name="StopDistance">A seeker that hits something this near its target stays there, in centimetres; farther away it slides on.</param>
/// <param name="TargetHeight">How far above the feet of its target it aims, in centimetres.</param>
public sealed record ArcStrikeProfile(double SensedSeconds, double PodRadius, double SeekerRadius, double AvoidDistance, double ReachedDistance, double StopDistance, double TargetHeight);

/// <summary>When and how strongly an ARC tells other ARCs whom it knows of.</summary>
/// <param name="AgainSeconds">Fewest seconds between two calls.</param>
/// <param name="Awareness">Awareness of the target it raises them to.</param>
public sealed record ArcHazardAlertProfile(double AgainSeconds, double Awareness);
