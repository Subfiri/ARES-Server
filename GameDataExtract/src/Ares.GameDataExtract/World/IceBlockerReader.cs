using System.Collections.Immutable;
using System.Globalization;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Game.World;
using C = Ares.Structs.Game.World.IceBlockerClasses;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the ice walls of a map (<see cref="IceBlocker"/>). Read the persistent level and every cell with
/// <see cref="ReadLevel"/>, then <see cref="Build"/>.
/// </summary>
/// <param name="sources">The packages and script layouts.</param>
/// <param name="scenes">Resolves world transforms.</param>
internal sealed class IceBlockerReader(MapRuleSources sources, SceneResolver scenes)
{
    private readonly List<IceBlocker> _walls = [];

    /// <summary>Reads the walls placed in <paramref name="package"/> for <paramref name="cell"/>.</summary>
    /// <exception cref="InvalidDataException">A wall does not decode, or has values no wall can have.</exception>
    public void ReadLevel(MapCell cell, CookedPackage package)
    {
        foreach (ZenExport actor in PlacedActors.Actors(package).Where(placed => PoweredActors.Is(package, placed.Class, C.Blueprints)))
        {
            _walls.Add(Wall(cell, new ExportRef(package, actor)));
        }
    }

    /// <summary>The walls, ordered by cell and actor name (ordinal).</summary>
    public ImmutableArray<IceBlocker> Build() =>
        [.. _walls.OrderBy(wall => wall.Cell, StringComparer.Ordinal).ThenBy(wall => wall.Actor, StringComparer.Ordinal)];

    private IceBlocker Wall(MapCell cell, ExportRef actor)
    {
        PropertyBag values = sources.Members(actor, C.RefreezeDelay, C.FlashFreezeRefreezeDelay, C.RefreezeAmount, C.RefreezeInterval,
            C.BluntResistAmount, C.FireResistAmount, C.MeleeResistAmount);
        PropertyBag health = sources.Members(PoweredActors.Component(actor.Package, actor.Export, C.HealthComponent), C.MaxHealth);
        IceBlocker wall = new(cell.PackageName, actor.Export.Name,
            PlacedRoot.Read(scenes, PoweredActors.Component(actor.Package, actor.Export, C.RootComponent), tilted: true).Location,
            Number(health, C.MaxHealth, C.DefaultMaxHealth),
            Number(values, C.BluntResistAmount, C.DefaultBluntResistAmount),
            Number(values, C.MeleeResistAmount, C.DefaultMeleeResistAmount),
            Number(values, C.FireResistAmount, C.DefaultFireResistAmount),
            Number(values, C.RefreezeDelay, C.DefaultRefreezeDelay),
            Number(values, C.FlashFreezeRefreezeDelay, C.DefaultFlashFreezeRefreezeDelay),
            Number(values, C.RefreezeAmount, C.DefaultRefreezeAmount),
            Number(values, C.RefreezeInterval, C.DefaultRefreezeInterval));
        return wall is { Health: > 0, RefreezeDelay: >= 0, FlashFreezeRefreezeDelay: >= 0, RefreezeAmount: > 0, RefreezeInterval: > 0 }
            ? wall
            : throw new InvalidDataException($"{actor.Path} has no health, or never freezes again");
    }

    private static double Number(PropertyBag values, string name, double unset) =>
        values.Contains(name) ? Convert.ToDouble(values.Get<object>(name), CultureInfo.InvariantCulture) : unset;
}
