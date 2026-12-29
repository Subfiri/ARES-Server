using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;
using C = Ares.Structs.Game.World.MovableLiftClasses;

namespace Ares.GameDataExtract.World;

/// <summary>The lifts of a map (see <see cref="MovableLiftReader"/>).</summary>
/// <param name="Lifts">The lifts, ordered by level and actor name (ordinal).</param>
/// <param name="Skipped">The lifts left out, in the same order.</param>
internal sealed record MovableLiftData(ImmutableArray<MovableLift> Lifts, ImmutableArray<SkippedLift> Skipped);

/// <summary>A lift the tables do not have.</summary>
/// <param name="Path">Its object path.</param>
/// <param name="Reason">Why it is left out.</param>
internal sealed record SkippedLift(string Path, string Reason);

/// <summary>
/// Reads a map's lifts (<see cref="MovableLift"/>), each with the two buttons that are components of it. A lift that works in
/// another way or does not decode is left out, and the map keeps the others. Read the persistent level and every cell with
/// <see cref="ReadLevel"/>, then <see cref="Build"/>.
/// </summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="scenes">Resolves the buttons' world transforms.</param>
internal sealed class MovableLiftReader(MapRuleSources sources, SceneResolver scenes)
{
    private readonly DoorPartReader _parts = new(sources, scenes);
    private readonly List<MovableLift> _lifts = [];
    private readonly List<SkippedLift> _skipped = [];

    /// <summary>Reads the lifts placed in <paramref name="package"/>, the level of <paramref name="cell"/>.</summary>
    public void ReadLevel(MapCell cell, CookedPackage package)
    {
        foreach (ZenExport actor in PlacedActors.Actors(package))
        {
            ExportRef lift = new(package, actor);
            if (PoweredActors.Is(package, actor.Class, C.OtherLifts))
            {
                _skipped.Add(new SkippedLift(lift.Path, "a lift of its kind is not supported"));
            }
            else if (PoweredActors.Is(package, actor.Class, C.Lifts))
            {
                try
                {
                    _lifts.Add(Read(lift, MapCells.DataLayer(cell)));
                }
                catch (InvalidDataException error)
                {
                    _skipped.Add(new SkippedLift(lift.Path, error.Message));
                }
            }
        }
    }

    /// <summary>The lifts read so far.</summary>
    /// <exception cref="InvalidDataException">The game's states of a platform are not those the table uses.</exception>
    public MovableLiftData Build()
    {
        if (_lifts.Count > 0)
        {
            sources.CheckEnum(C.StateEnum);
        }

        return new MovableLiftData(
            [.. _lifts.OrderBy(lift => lift.Cell, StringComparer.Ordinal).ThenBy(lift => lift.Actor, StringComparer.Ordinal)],
            [.. _skipped.OrderBy(lift => lift.Path, StringComparer.Ordinal)]);
    }

    private MovableLift Read(ExportRef lift, string? dataLayer)
    {
        MovablePlatformState state = (MovablePlatformState)sources.Members(lift, C.StartState).Get(C.StartState, (byte)MovablePlatformState.Start);
        double seconds = DoorPartReader.MoveSeconds(sources, lift.Package, lift.Export, C.Animation) ?? throw new InvalidDataException($"{lift.Path} does not move");
        return state is MovablePlatformState.Start or MovablePlatformState.End
            ? new MovableLift(lift.Package.Name, lift.Export.Name, dataLayer, state, seconds, Button(lift, C.PlatformButton), Button(lift, C.BaseButton))
            : throw new InvalidDataException($"{lift.Path} starts on its way");
    }

    private LiftButton Button(ExportRef lift, string component)
    {
        ExportRef button = PoweredActors.Component(lift.Package, lift.Export, component);
        BunkerInteraction interaction = BunkerInteractionReader.Read(sources, button);
        if (interaction is not { Type: StandardInteractionType.Press, HoldSeconds: 0 } || !InteractionItems.Read(sources, button).IsEmpty)
        {
            throw new InvalidDataException($"{button.Path} is not a plain press");
        }

        (Vector3D lowered, Vector3D raised) = _parts.Places(button, C.Animation);
        return new LiftButton(lowered, raised, interaction, sources.Flags(button, [C.StartsEnabled]).GetValueOrDefault(C.StartsEnabled, C.DefaultStartsEnabled));
    }
}
