using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads a map's signal circuits (<see cref="SignalCircuit"/>): <c>BP_SignalDropzone</c> / <c>BP_SignalMultiDropzone</c>
/// actors, the spawners of <c>BP_SignalButton</c> actors and the <c>BP_SignalRelay_*</c> relays connected via
/// <c>USignalComponent</c>. Read the persistent level and every cell with <see cref="ReadLevel"/>, then <see cref="Build"/>.
/// </summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="scenes">Resolves world transforms.</param>
internal sealed class SignalCircuitReader(MapRuleSources sources, SceneResolver scenes)
{
    private const int PromptDigits = 4;

    private static readonly PackageObjectIndex[] s_buttonSpawners = [.. SignalCircuitClasses.ButtonSpawners.Select(PackageObjectIndex.FromScriptPath)];

    private readonly PoweredActors _power = new(sources);
    private readonly DropBoxReader _boxes = new(sources, scenes);
    private readonly List<(SignalDropzonePlacement Dropzone, string? DataLayer, ExportRef[] Targets)> _dropzones = [];
    private readonly List<(SignalRelayPlacement Relay, string? DataLayer, ExportRef[] Sources, ExportRef[] Targets)> _relays = [];

    /// <summary>Reads the signal drop zones and relays placed in <paramref name="package"/>, the level of <paramref name="cell"/>.</summary>
    public void ReadLevel(MapCell cell, CookedPackage package)
    {
        foreach (ZenExport actor in PlacedActors.Actors(package))
        {
            if (PoweredActors.Is(package, actor.Class, SignalCircuitClasses.Dropzones))
            {
                string? layer = MapCells.DataLayer(cell);
                string blueprint = PowerStationReader.BlueprintPath(package, actor.Class);
                ExportRef signal = PoweredActors.Component(package, actor, SignalCircuitClasses.SignalComponent);
                PropertyBag bag = sources.Members(signal, SignalCircuitClasses.InitialRequiredProperty, SignalCircuitClasses.PropagatorProperty);
                ExportRef boxComponent = PoweredActors.Component(package, actor, SignalCircuitClasses.BoxComponent);
                PropertyBag boxBag = sources.Members(boxComponent, SignalCircuitClasses.MeshSlotsProperty);
                int slotCount = boxBag.Get<object[]>(SignalCircuitClasses.MeshSlotsProperty, []).Length;
                int required = slotCount > 0 ? slotCount : bag.Get(SignalCircuitClasses.InitialRequiredProperty, 1);
                if (required < 1)
                {
                    required = 1;
                }

                ExportRef[] targets = ReadTargets(package, bag);
                DropBox box = _boxes.Read(package, actor, SignalCircuitClasses.BoxComponent, SignalCircuitClasses.InteractionComponent);
                _dropzones.Add((new SignalDropzonePlacement(cell.PackageName, actor.Name, blueprint, box, required, PowerStationReader.HatchSeconds(sources, blueprint)),
                    layer, targets));
            }
            else if (PoweredActors.Is(package, actor.Class, SignalCircuitClasses.Relays))
            {
                string? layer = MapCells.DataLayer(cell);
                string blueprint = PowerStationReader.BlueprintPath(package, actor.Class);
                ExportRef signal = PoweredActors.Component(package, actor, SignalCircuitClasses.SignalComponent);
                PropertyBag bag = sources.Members(signal, SignalCircuitClasses.ListenerProperty, SignalCircuitClasses.PropagatorProperty);
                (ExportRef[] listenerSources, bool requireAll, int sourcesRequired) = ReadListener(package, bag);
                ExportRef[] targets = ReadTargets(package, bag);
                int required = requireAll ? listenerSources.Length : sourcesRequired;
                _relays.Add((new SignalRelayPlacement(cell.PackageName, actor.Name, blueprint, required), layer, listenerSources, targets));
            }
        }
    }

    /// <summary>The signal circuits read so far, ordered by cell and actor name (ordinal).</summary>
    /// <exception cref="InvalidDataException">A relay that powers doors counts something ARES does not know, or drop zones and buttons at once.</exception>
    public ImmutableArray<SignalCircuit> Build()
    {
        List<SignalCircuit> circuits = [];
        HashSet<(string Cell, string Actor)> claimed = [];

        foreach ((SignalRelayPlacement relay, string? layer, ExportRef[] listenerSources, ExportRef[] targets) in _relays)
        {
            HashSet<(string Cell, string Actor)> sourceKeys = [.. listenerSources.Select(s => (s.Package.Name, s.Export.Name))];
            SignalDropzonePlacement[] matched =
            [
                .. _dropzones
                    .Where(d => sourceKeys.Contains((d.Dropzone.Cell, d.Dropzone.Actor)))
                    .Select(d => d.Dropzone)
                    .OrderBy(d => d.Cell, StringComparer.Ordinal)
                    .ThenBy(d => d.Actor, StringComparer.Ordinal),
            ];
            PoweredDoor[] doors = [.. targets.Select(_power.TryDoor).OfType<PoweredDoor>()];
            if (doors.Length == 0)
            {
                continue;
            }

            SignalButtonSpawner[] buttons = [.. listenerSources.Where(source => s_buttonSpawners.Contains(source.Export.Class)).Select(ReadButton)];
            if (matched.Length + buttons.Length != sourceKeys.Count || (matched.Length != 0) == (buttons.Length != 0))
            {
                throw new InvalidDataException($"{relay.Cell}: {relay.Actor} counts {sourceKeys.Count} devices, of which {matched.Length} are drop zones and {buttons.Length} buttons");
            }

            foreach (SignalDropzonePlacement d in matched)
            {
                claimed.Add((d.Cell, d.Actor));
            }

            int required = relay.SourcesRequired > 0 ? relay.SourcesRequired : sourceKeys.Count;
            circuits.Add(new SignalCircuit(layer, relay with { SourcesRequired = required }, [.. matched], [.. doors], buttons.Length == 0 ? null : [.. buttons]));
        }

        foreach ((SignalDropzonePlacement dropzone, string? layer, ExportRef[] targets) in _dropzones)
        {
            if (claimed.Contains((dropzone.Cell, dropzone.Actor)))
            {
                continue;
            }

            PoweredDoor[] doors = [.. targets.Select(_power.TryDoor).OfType<PoweredDoor>()];
            if (doors.Length == 0)
            {
                continue;
            }

            circuits.Add(new SignalCircuit(layer, null, [dropzone], [.. doors]));
        }

        return
        [
            .. circuits
                .OrderBy(c => c.Relay?.Cell ?? c.Dropzones[0].Cell, StringComparer.Ordinal)
                .ThenBy(c => c.Relay?.Actor ?? c.Dropzones[0].Actor, StringComparer.Ordinal),
        ];
    }

    // What a spawner puts at one of its places: a button, or something the relay counts that ARES does not know.
    private SignalButtonSpawner ReadButton(ExportRef spawner)
    {
        object[] types = sources.Members(spawner, HiddenBunkerClasses.SpawnedTypes).Get<object[]>(HiddenBunkerClasses.SpawnedTypes, []);
        if (types is not [PropertyBag only]
            || sources.Packages.Reference(spawner.Package, only.Get(HiddenBunkerClasses.SpawnedType, default(ObjectReference)).Value) is not { Package.Name: SignalCircuitClasses.Button } type)
        {
            throw new InvalidDataException($"{spawner.Path}, which a relay counts, does not spawn a signal button alone");
        }

        PropertyBag placement = sources.Members(PoweredActors.Component(spawner.Package, spawner.Export, SignalCircuitClasses.SpawnerComponent),
            SignalCircuitClasses.PlacementMethodProperty, SignalCircuitClasses.PlacementPointsProperty);
        object[] points = placement.Get<object[]>(SignalCircuitClasses.PlacementPointsProperty, []);
        if (placement.Get<byte>(SignalCircuitClasses.PlacementMethodProperty, 0) != SignalCircuitClasses.PointListPlacement || points.Length == 0)
        {
            throw new InvalidDataException($"{spawner.Path} does not put its button at one of its points");
        }

        Transform place = scenes.WorldTransform(spawner.Package, PoweredActors.Component(spawner.Package, spawner.Export, HiddenBunkerClasses.SpawnerRoot).Export);
        ExportRef interaction = sources.Export(SignalCircuitClasses.Button, $".Default__{type.Export.Name}:{SignalCircuitClasses.InteractionComponent}");
        return new SignalButtonSpawner(spawner.Package.Name, spawner.Export.Name, type.Path, BunkerInteractionReader.Read(sources, interaction),
            DecimalRounding.Round(scenes.WorldTransform(interaction.Package, interaction.Export).Translation, PromptDigits),
            [.. points.Cast<PropertyBag>().Select(point => DynamicLootSpawnerReader.ReadPoint(point, place))]);
    }

    private ExportRef[] ReadTargets(CookedPackage package, PropertyBag signalBag)
    {
        ObjectReference propRef = signalBag.Get(SignalCircuitClasses.PropagatorProperty, default(ObjectReference));
        if (propRef.IsNull || sources.Packages.Reference(package, propRef.Value) is not { } propagator)
        {
            return [];
        }

        PropertyBag bag = sources.Members(propagator, SignalCircuitClasses.TargetsProperty);
        return [.. bag.Get<object[]>(SignalCircuitClasses.TargetsProperty, []).Cast<SoftObjectPath>().Select(_power.Placed)];
    }

    private (ExportRef[] Sources, bool RequireAll, int Required) ReadListener(CookedPackage package, PropertyBag signalBag)
    {
        ObjectReference lisRef = signalBag.Get(SignalCircuitClasses.ListenerProperty, default(ObjectReference));
        if (lisRef.IsNull || sources.Packages.Reference(package, lisRef.Value) is not { } listener)
        {
            return ([], true, 0);
        }

        PropertyBag bag = sources.Members(listener, SignalCircuitClasses.SourcesProperty, SignalCircuitClasses.RequireAllSourcesProperty, SignalCircuitClasses.SourcesRequiredProperty);
        ExportRef[] listenerSources = [.. bag.Get<object[]>(SignalCircuitClasses.SourcesProperty, []).Cast<SoftObjectPath>().Select(_power.Placed)];
        bool requireAll = bag.Get(SignalCircuitClasses.RequireAllSourcesProperty, true);
        int required = bag.Get(SignalCircuitClasses.SourcesRequiredProperty, 0);
        return (listenerSources, requireAll, required);
    }
}
