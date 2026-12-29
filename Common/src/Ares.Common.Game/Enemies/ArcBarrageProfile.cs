namespace Ares.Common.Game.Enemies;

/// <summary>
/// The barrage of an ARC, for what the game data does not hold: its grid, its timing, whom it is fired at and its damage come
/// from the game data (<see cref="Ares.Common.GameData.ArcBarrage"/>).
/// </summary>
/// <param name="Target">The size of a player its shells hit on their way.</param>
public sealed record ArcBarrageProfile(ArcTargetBody Target);
