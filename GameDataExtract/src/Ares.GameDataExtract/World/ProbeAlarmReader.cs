using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>Reads what happens around an ARC Probe once a raider starts to breach it (<see cref="ProbeAlarm"/>) from its Blueprint.</summary>
internal static class ProbeAlarmReader
{
    /// <summary>The alarm of the Blueprint in <paramref name="blueprint"/>.</summary>
    /// <param name="sources">The packages and script layouts.</param>
    /// <param name="blueprint">The Blueprint's package.</param>
    /// <returns>The alarm, or null for a Blueprint that neither makes noise nor calls ARCs.</returns>
    /// <exception cref="InvalidDataException">It has only one of the two, or does not decode as expected.</exception>
    public static ProbeAlarm? Read(MapRuleSources sources, CookedPackage blueprint)
    {
        if (!blueprint.Exports.Any(export => export.Name.StartsWith(ProbeAlarmClasses.NoiseComponent, StringComparison.Ordinal)))
        {
            return null;
        }

        PropertyBag noise = sources.Members(BeaconContainerReader.Component(blueprint, ProbeAlarmClasses.NoiseComponent), BunkerDownloadClasses.Noise, ProbeAlarmClasses.NoisePlace);
        ExportRef call = BeaconContainerReader.Component(blueprint, ProbeAlarmClasses.CallComponent);
        PropertyBag settings = sources.Members(call, BunkerDownloadClasses.EnemyCooldown, ProbeAlarmClasses.CallChance, HiddenBunkerClasses.WaveSettings);

        // A Blueprint calls either waves or a single group, by which class it names. One that names no waves may still store their settings.
        bool waves = sources.Nearest(call, HiddenBunkerClasses.WaveSequence) is not null;
        PropertyBag config = settings.Get<PropertyBag>(HiddenBunkerClasses.WaveSettings);
        return new ProbeAlarm(
            noise.Get<PropertyBag>(BunkerDownloadClasses.Noise).Get(BunkerDownloadClasses.NoiseSeconds, BunkerDownloadClasses.DefaultNoiseSeconds),
            noise.Get(ProbeAlarmClasses.NoisePlace, default(Vector3D)),
            settings.Get(ProbeAlarmClasses.CallChance, ProbeAlarmClasses.DefaultCallChance),
            settings.Get(BunkerDownloadClasses.EnemyCooldown, BunkerDownloadClasses.DefaultEnemyCooldownSeconds),
            BunkerEnemyTable.Name(sources, call, waves ? HiddenBunkerClasses.WaveSequence : BunkerDownloadClasses.EnemySequence),
            waves ? config.Get<int>(HiddenBunkerClasses.WaveCount) : 1,
            waves ? config.Get<double>(HiddenBunkerClasses.WaveDelay) : 0);
    }
}
