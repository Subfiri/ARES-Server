using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;

namespace Ares.Structs.Game.World;

/// <summary>A kind of gas cloud, as its class defines it.</summary>
/// <param name="CloudClass">Class path.</param>
/// <param name="Radius">How far from its middle it has its effect, in centimetres.</param>
/// <param name="DoseInterval">Time between two moments it applies its effect to whoever is in it, in seconds.</param>
/// <param name="Seconds">How long it stays.</param>
/// <param name="Effect">What it does to a raider; null for smoke, which hides what is in it or behind it from ARCs instead.</param>
public sealed record GasCloudDefinition(string CloudClass, double Radius, double DoseInterval, double Seconds, GameplayEffectDefinition? Effect)
{
    /// <summary>How far above the grenade that turns into it its middle is, in centimetres (<c>EffectLocationOffset</c>).</summary>
    public double Above { get; init; }
}

/// <summary>
/// The clouds of gas and smoke (<c>AGasEffectGrenadeWorldItem</c>). The client shows the cloud once it is told that it spread, for as
/// long as the actor lives. The cloud of a grenade is the grenade itself.
/// </summary>
public static class GasClouds
{
    /// <summary>Class whose replication layout a cloud uses.</summary>
    public const string ActorClass = ClassPaths.GasEffectGrenadeWorldItem;

    /// <summary>The cloud a Gas Mine leaves.</summary>
    public static GasCloudDefinition GasMine { get; } = new(GameNames.GasClouds.GasMine, 1000, 1, 10, GassedEffects.StaminaDrain);

    /// <summary>The small smoke cloud Emergency Smoke drops when a shield breaks (<c>MaxEffectDuration</c> = 6 s).</summary>
    public static GasCloudDefinition EmergencySmoke { get; } = new(GameNames.GasClouds.EmergencySmoke, 0, 6, 6, null);

    /// <summary>The cloud of a Gas Grenade.</summary>
    public static GasCloudDefinition GasGrenade { get; } = new(GameNames.GasClouds.GasGrenade, 1000, 1, 10, GassedEffects.StaminaDrain) { Above = 50 };

    /// <summary>The cloud of a Smoke Grenade.</summary>
    public static GasCloudDefinition SmokeGrenade { get; } = new(GameNames.GasClouds.SmokeGrenade, 350, 1, 20, null);

    /// <summary>The cloud of a Li'l Smoke Grenade.</summary>
    public static GasCloudDefinition SmallSmokeGrenade { get; } = new(GameNames.GasClouds.SmallSmokeGrenade, 250, 1, 6, null);

    /// <summary>The burning zone left by an Incendiary Grenade (<c>GE_Burning</c>, 1.125 thermal damage, 0.5 s dose interval, 750 cm radius, 10 s duration).</summary>
    public static GasCloudDefinition IncendiaryGrenade { get; } = new(GameNames.GasClouds.IncendiaryGrenade, 750, 0.5, 10, BurningEffects.Fire.Definition);

    /// <summary>All kinds.</summary>
    public static IReadOnlyList<GasCloudDefinition> All { get; } = [GasMine, GasGrenade, SmokeGrenade, SmallSmokeGrenade, IncendiaryGrenade];

    /// <summary>The kind of a class.</summary>
    /// <param name="cloudClass">Class path, or null.</param>
    /// <returns>The kind; null for a class that is none of them.</returns>
    public static GasCloudDefinition? Of(string? cloudClass) => All.FirstOrDefault(cloud => cloud.CloudClass.Equals(cloudClass, StringComparison.Ordinal));

    /// <summary>The member that says where a cloud spread: its middle, in world centimetres.</summary>
    public const string Middle = $"{PropertyNames.GasEffectGrenadeData}.{PropertyNames.EffectLocation}";

    /// <summary>The member that says that a cloud spread.</summary>
    public const string HasSpread = $"{PropertyNames.GasEffectGrenadeData}.{PropertyNames.HasTriggeredEffect}";
}
