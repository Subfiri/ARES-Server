using System.Collections.Immutable;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>Reads the kinds of ARC Probes that land during raids (<see cref="LandedProbe"/>) from their Blueprints.</summary>
/// <param name="sources">The packages and script layouts.</param>
internal sealed class LandedProbeReader(MapRuleSources sources)
{
    // The mesh the probe is, and its socket the construction script puts the breach at.
    private const string Body = "Root";
    private const string BreachSocket = "InteractionPoint";
    private const int Digits = 4;

    private readonly CrashedArcReader _wrecks = new(sources);
    private readonly SceneResolver _scenes = new ComponentReader(sources.Packages).Scenes;

    /// <summary>The kinds, in the order of <see cref="LandedProbeClasses.Blueprints"/>.</summary>
    /// <exception cref="InvalidDataException">A Blueprint does not decode as expected.</exception>
    public ImmutableArray<LandedProbe> Read()
    {
        double landing = LaunchMotionReader.Seconds(sources, LandedProbeClasses.Descent, ExtractorClasses.Landing);
        double liftoff = LaunchMotionReader.Seconds(sources, LandedProbeClasses.Descent, LandedProbeClasses.Liftoff);
        return [.. LandedProbeClasses.Blueprints.Select(path => new LandedProbe(Probe(sources.Load(path)), landing, liftoff))];
    }

    private CrashedArc Probe(CookedPackage blueprint)
    {
        Transform socket = _scenes.SocketTransform(blueprint, BeaconContainerReader.Component(blueprint, Body).Export, BreachSocket)
            ?? throw new InvalidDataException($"{blueprint.Name} has no {BreachSocket}");
        CrashedArc probe = _wrecks.Read(blueprint, new HuskPlace(DecimalRounding.Round(socket.Translation, Digits), DecimalRounding.Round(TransformMath.ToRotator(socket.Rotation), Digits).Yaw));
        return probe.Alarm is null ? throw new InvalidDataException($"{blueprint.Name} has no alarm") : probe;
    }
}
