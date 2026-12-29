using System.Collections.Immutable;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>Reads the kinds of ARCs that lie crashed on the maps (<see cref="CrashedArc"/>) from their Blueprints.</summary>
/// <param name="sources">The packages and script layouts.</param>
internal sealed class CrashedArcReader(MapRuleSources sources)
{
    private readonly HuskModelReader _models = new(sources, new ComponentReader(sources.Packages).Scenes);

    /// <summary>The kinds, in the order of <see cref="CrashedArcClasses.Blueprints"/>.</summary>
    /// <exception cref="InvalidDataException">A Blueprint does not decode as expected.</exception>
    public ImmutableArray<CrashedArc> Read() => [.. CrashedArcClasses.Blueprints.Select(path => Read(sources.Load(path)))];

    /// <summary>The kind a Blueprint is.</summary>
    /// <param name="blueprint">The Blueprint's package.</param>
    /// <param name="breach">Where its hatch is breached, or null for where its interaction is. A wreck that is searched right away has none.</param>
    /// <exception cref="InvalidDataException">The Blueprint does not decode as expected.</exception>
    public CrashedArc Read(CookedPackage blueprint, HuskPlace? breach = null)
    {
        HuskModel model = _models.Read(blueprint);
        ImmutableArray<HuskPlace> searches = [.. model.Containers.Select(container => Place(container.Container.Interaction))];

        // An alarm is what a breach sets off, so a wreck without a breach has none, whatever components its Blueprint has.
        return model.Breach is null
            ? new CrashedArc(model, null, searches)
            : new CrashedArc(model, breach ?? Place(HuskClasses.BreachInteraction), searches) { Alarm = ProbeAlarmReader.Read(sources, blueprint) };

        HuskPlace Place(string component) => _models.Place(BeaconContainerReader.Component(blueprint, component));
    }
}
