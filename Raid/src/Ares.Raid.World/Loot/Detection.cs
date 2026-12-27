namespace Ares.Raid.World.Loot;

/// <summary>What a metal detector finds.</summary>
/// <param name="Amount">How near the nearest buried container is: 0 for none in range, 1 once it is found.</param>
/// <param name="Direction">How well the detector points at it: 1 straight at it, 0 the other way.</param>
/// <param name="Container">Index of that container, or null for none in range.</param>
public readonly record struct Detection(double Amount, double Direction, int? Container);
