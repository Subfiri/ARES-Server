using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;
using M = Ares.Structs.Game.World.FrigateDoorMembers;

namespace Ares.GameDataExtract.World;

/// <summary>Reads the doors in the Frigate's level that open for who comes near them, and those its relay opens (<see cref="FrigateArrival.Doors"/>).</summary>
internal static class FrigateDoorReader
{
    private const string LevelPrefix = "PersistentLevel.";

    // The script class gives its boxes no size of their own.
    private static readonly ComponentShape s_box =
        new(new Vector3D(BoxComponentMembers.DefaultBoxExtent, BoxComponentMembers.DefaultBoxExtent, BoxComponentMembers.DefaultBoxExtent), 0, 0);

    /// <summary>The doors in <paramref name="level"/>, ordered by actor name (ordinal).</summary>
    /// <param name="sources">The packages and script layouts.</param>
    /// <param name="level">The ship's level.</param>
    /// <param name="powered">Names of the actors the relay powers.</param>
    /// <exception cref="InvalidDataException">A door does not decode as expected.</exception>
    public static IReadOnlyList<FrigateDoor> Read(MapRuleSources sources, CookedPackage level, IReadOnlyList<string> powered)
    {
        ComponentReader components = new(sources.Packages);
        PoweredActors power = new(sources);
        return
        [
            .. PlacedActors.Actors(level)
                .Where(actor => actor.Class.Kind == PackageObjectKind.PackageImport)
                .OrderBy(actor => actor.Name, StringComparer.Ordinal)
                .Select(actor => sources.NativeClassOf(level, actor.Class, level.Name) == M.ActorClass ? SensorDoor(actor) : PoweredDoor(actor))
                .OfType<FrigateDoor>(),
        ];

        FrigateDoor SensorDoor(ZenExport actor)
        {
            ExportRef door = new(level, actor);
            IReadOnlyDictionary<string, bool> flags = sources.Flags(door, [M.NeedsWeakPoints, .. M.Sides.Select(side => side.Allowed)]);
            ZenExport stop = level.Child(actor.Index, DoorClasses.StopClosingComponent) ?? throw new InvalidDataException($"{door.Path} closes on anyone");
            return new FrigateDoor(
                Door(actor) with { StopsClosing = DoorReader.Stop(components, level, stop) },
                [.. M.Sides.Where(side => flags.GetValueOrDefault(side.Allowed)).Select(side => TriggerBoxReader.Read(components, level, Box(actor, side.Box), s_box))],
                flags.GetValueOrDefault(M.NeedsWeakPoints) ? WeakPoints(door) : [],
                StaysOpen(door));
        }

        // Nothing closes a door that the relay opened.
        FrigateDoor? PoweredDoor(ZenExport actor) =>
            powered.Contains(actor.Name, StringComparer.Ordinal) && power.TryDoor(new ExportRef(level, actor)) is { OpensWithPower: true }
                ? new FrigateDoor(Door(actor), [], [], StaysOpen: true) { OpensWithPower = true }
                : null;

        DoorPlacement Door(ZenExport actor)
        {
            ExportRef door = new(level, actor);
            IReadOnlyDictionary<string, bool> starts = sources.Flags(door, [.. DoorStartFlagMembers.Defaults.Select(flag => flag.Member)]);
            double seconds = DoorPartReader.MoveSeconds(sources, level, actor) ?? throw new InvalidDataException($"{door.Path} does not move");
            return new DoorPlacement(level.Name, actor.Name)
            {
                StartAsOpened = Start(DoorStartFlagMembers.StartAsOpened),
                StartAsLocked = Start(DoorStartFlagMembers.StartAsLocked),
                StartAsSealed = Start(DoorStartFlagMembers.StartAsSealed),
                StartAsPowered = Start(DoorStartFlagMembers.StartAsPowered),
                OpeningSeconds = DecimalRounding.Round(seconds, DoorReader.SecondsDigits),
            };

            bool Start(string member) => starts.GetValueOrDefault(member, DoorStartFlagMembers.Defaults.Single(flag => flag.Member == member).Default);
        }

        // Both sides of a door agree on it.
        bool StaysOpen(ExportRef door)
        {
            ExportRef signal = PoweredActors.Component(level, door.Export, M.Signal);
            bool[] stays =
            [
                .. level.Exports.Where(export => export.Outer.Kind == PackageObjectKind.Export && export.Outer.ExportIndex == signal.Export.Index
                        && sources.Packages.ScriptPath(export.Class) == M.SensorClass)
                    .Select(sensor => !sources.Flags(new ExportRef(level, sensor), [M.CountsLeaving]).GetValueOrDefault(M.CountsLeaving, true))
                    .Distinct(),
            ];
            return stays is [var only] ? only : throw new InvalidDataException($"{door.Path} does not say when it closes");
        }

        ZenExport Box(ZenExport actor, string name) => level.Child(actor.Index, name) ?? throw new InvalidDataException($"{actor.Name} has no {name}");

        // A door that waits for weak points but names none never opens in the game either; no door of the ship is like that.
        IReadOnlyList<string> WeakPoints(ExportRef door)
        {
            SoftObjectPath[] paths = [.. sources.Own(door, [M.WeakPoints]).Get<object[]>(M.WeakPoints, []).Cast<SoftObjectPath>()];
            return paths.Length > 0 && paths.All(path => path.PackageName == level.Name && path.SubPath.StartsWith(LevelPrefix, StringComparison.Ordinal))
                ? [.. paths.Select(path => path.SubPath[LevelPrefix.Length..])]
                : throw new InvalidDataException($"{door.Path} does not name the weak points it waits for");
        }
    }
}
