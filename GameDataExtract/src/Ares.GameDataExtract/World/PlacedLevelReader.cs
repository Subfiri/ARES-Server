using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>A level the map places as a whole.</summary>
/// <param name="Level">The level, as the tables name it.</param>
/// <param name="Place">Where the map puts it: what is at the level's origin is there.</param>
internal sealed record LevelInstance(PlacedLevel Level, Transform Place)
{
    /// <summary>The level as a cell of the base map: every raid has it.</summary>
    public MapCell Cell => new(Level.Package, []);
}

/// <summary>
/// Reads the levels a map places with level instance actors (<see cref="LevelInstanceMembers"/>): those of its persistent
/// level with where they are, and those of its cells, which bring the Frigate, without: a raid moves the ship elsewhere.
/// </summary>
internal static class PlacedLevelReader
{
    private static readonly PackageObjectIndex s_levelInstance = PackageObjectIndex.FromScriptPath(LevelInstanceMembers.ClassPath);

    /// <summary>The levels <paramref name="persistent"/> places, ordered by package (ordinal).</summary>
    /// <param name="packages">The game's packages.</param>
    /// <param name="persistent">The level that places them.</param>
    /// <param name="itself">That level as another one places it, or null for one that is at the world's origin.</param>
    /// <exception cref="InvalidDataException">An actor does not decode, names no world or is scaled, or two place the same level.</exception>
    public static ImmutableArray<LevelInstance> Read(PackageCache packages, CookedPackage persistent, LevelInstance? itself = null)
    {
        SceneResolver scenes = new ComponentReader(packages, itself is null ? [] : [itself]).Scenes;
        ImmutableArray<LevelInstance> levels =
        [
            .. PlacedActors.Actors(persistent).Where(actor => actor.Class == s_levelInstance)
                .Select(actor => ReadLevel(persistent, actor, scenes))
                .OrderBy(level => level.Level.Package, StringComparer.Ordinal),
        ];

        // The tables name an actor by its level's package, which would then stand for two actors.
        return levels.GroupBy(level => level.Level.Package, StringComparer.Ordinal).FirstOrDefault(same => same.Skip(1).Any()) is { } twice
            ? throw new InvalidDataException($"{persistent.Name} places the level {twice.Key} more than once")
            : levels;
    }

    /// <summary>The levels the cells <paramref name="cells"/> place, each once, ordered by package (ordinal).</summary>
    /// <exception cref="InvalidDataException">An actor does not decode or names no world.</exception>
    public static ImmutableArray<PlacedLevel> ReadCells(PackageCache packages, IEnumerable<string> cells) =>
    [
        .. cells.Select(packages.Load).OfType<CookedPackage>()
            .SelectMany(cell => PlacedActors.Actors(cell).Where(actor => actor.Class == s_levelInstance).Select(actor => Read(cell, actor, (level, _) => level)))
            .Distinct().OrderBy(level => level.Package, StringComparer.Ordinal),
    ];

    private static LevelInstance ReadLevel(CookedPackage persistent, ZenExport actor, SceneResolver scenes) =>
        Read(persistent, actor, (level, root) =>
        {
            if (root < 1 || root > persistent.Exports.Count)
            {
                throw new InvalidDataException("The actor has no root component");
            }

            // The engine places the actors of the level without the scale of the instance.
            Transform place = scenes.WorldTransform(persistent, persistent.Exports[root - 1]);
            return place.Scale3D == new Vector3D(1, 1, 1)
                ? new LevelInstance(level, place)
                : throw new InvalidDataException("The placed level is scaled");
        });

    // Makes something of the level an actor places and of the reference to its root component.
    private static T Read<T>(CookedPackage package, ZenExport actor, Func<PlacedLevel, int, T> make)
    {
        try
        {
            PropertyBag members = SchemaPrefix.Read(package, actor, LevelInstanceMembers.Schema, [LevelInstanceMembers.LevelInstanceComponent, LevelInstanceMembers.CookedWorldAsset]);
            SoftObjectPath world = members.Get(LevelInstanceMembers.CookedWorldAsset, SoftObjectPath.Null);
            return world.IsNull
                ? throw new InvalidDataException("The actor names no world")
                : make(new PlacedLevel(world.PackageName, world.AssetName), members.Get(LevelInstanceMembers.LevelInstanceComponent, new ObjectReference(0)).Value);
        }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException($"{package.Header.ExportPath(actor.Index)}: {error.Message}", error);
        }
    }
}
