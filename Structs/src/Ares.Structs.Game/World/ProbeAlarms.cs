using Ares.Structs.Core.Geometry;

namespace Ares.Structs.Game.World;

/// <summary>What happens around an ARC Probe once a raider starts to breach it: ARCs hear it, and it may call some.</summary>
/// <param name="NoiseSeconds">Seconds ARCs hear it, from the start of the breach. It falls silent before that once it is open.</param>
/// <param name="NoisePlace">Where the noise comes from, seen from the probe.</param>
/// <param name="CallChance">Chance that a probe calls ARCs at all, from 0 to 1.</param>
/// <param name="CallCooldownSeconds">Seconds after it called ARCs before a breach that starts again calls more.</param>
/// <param name="EnemyTable">Name of the enemy group table of the ARCs (<see cref="Enemies.EnemyTable"/>).</param>
/// <param name="Waves">Groups a call brings.</param>
/// <param name="WaveSeconds">Seconds between those groups.</param>
public sealed record ProbeAlarm(double NoiseSeconds, Vector3D NoisePlace, double CallChance, double CallCooldownSeconds, string EnemyTable, int Waves, double WaveSeconds);

/// <summary>The components that make up a probe's alarm and the script members the tables read.</summary>
public static class ProbeAlarmClasses
{
    /// <summary>The component that makes ARCs hear a breach.</summary>
    public const string NoiseComponent = "AINoiseEventComponent";

    /// <summary><c>UAINoiseEventComponent.LocationOffset</c>.</summary>
    public const string NoisePlace = "LocationOffset";

    /// <summary>The component that calls ARCs.</summary>
    public const string CallComponent = "SpawnEnemySequenceComponent";

    /// <summary><c>USpawnEnemySequenceComponent.SpawnSequenceActivationChance</c>, drawn once for each probe.</summary>
    public const string CallChance = "SpawnSequenceActivationChance";

    /// <summary><c>USpawnEnemySequenceComponent.SpawnSequenceActivationChance</c> when no Blueprint sets it.</summary>
    public const double DefaultCallChance = 1;
}
