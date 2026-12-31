using Ares.Common.Maps;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the ground navigation meshes placed in a map's persistent level and generated cells
/// (<see cref="GroundNavigationMesh"/>): one actor per agent size, of the class named after the size, whose properties
/// describe the agent and whose native data holds the mesh (<see cref="RecastMeshData"/>).
/// </summary>
internal static class GroundNavigationReader
{
    // The actor's class is this and the name of the agent size.
    private const string ClassPrefix = "/Script/Angelscript.EmbarkConstructableRecastNavMesh_";

    // Members of the actor's property chain that a cooked mesh stores, the navigation classes' own before the actor's.
    // What the mesh was built with is in the mesh itself, so its settings around the resolutions are only skipped: the tile
    // size and the cell size, cell height and step height of before the resolutions, and from the agent's radius to the
    // limit of tiles, four bytes each.
    private const int TileSize = 28;
    private const int OldStepHeight = 31;
    private const int FirstResolution = 32;
    private const int LastResolution = 34;
    private const int AgentRadius = 35;
    private const int TileLimit = 44;
    private const int Agent = 84;
    private const int SupportedAreas = 94;
    private const int OwnMemberCount = 95;
    private const int RootComponent = OwnMemberCount + ActorMembers.RootComponent;

    // Members of one resolution's settings: its cell size, cell height and step height, each a float.
    private const int ResolutionMemberCount = 3;

    // Members of the agent the mesh is for that a cooked mesh stores, with the sizes of those only skipped.
    private const int AgentMemberCount = 16;
    private const int AgentPropertiesRadius = 4;
    private const int AgentPropertiesHeight = 5;
    private const int AgentPropertiesStepHeight = 6;

    // Members of a supported area: its class name (a string), its number (int32) and its class (a reference).
    private const int AreaMemberCount = 3;
    private const int AreaName = 0;
    private const int MaxAreas = 64;

    /// <summary>The ground navigation meshes for some agent sizes in a map's levels.</summary>
    /// <param name="packages">The game's packages.</param>
    /// <param name="gameBuildId">The game build the meshes are read from.</param>
    /// <param name="levels">The map's levels.</param>
    /// <param name="agents">The names of the agent sizes to read; those the map has no mesh for are left out.</param>
    /// <exception cref="InvalidDataException">A level is missing, an agent size has several meshes, an outdated one only, or a mesh does not decode.</exception>
    public static MapGroundNavigation Read(PackageCache packages, int gameBuildId, MapLevels levels, IReadOnlyCollection<string> agents)
    {
        Dictionary<PackageObjectIndex, string> classes = agents.ToDictionary(agent => PackageObjectIndex.FromScriptPath(ClassPrefix + agent));
        Dictionary<string, GroundNavigationMesh> meshes = new(StringComparer.Ordinal);
        HashSet<string> outdated = new(StringComparer.Ordinal);
        foreach (string path in levels.Packages)
        {
            CookedPackage level = packages.Load(path) ?? throw new InvalidDataException($"{path} is not in the game archives");
            foreach (ZenExport actor in PlacedActors.Actors(level))
            {
                if (!classes.TryGetValue(actor.Class, out string? agent))
                {
                    continue;
                }

                try
                {
                    GroundNavigationMesh? mesh = ReadMesh(level, actor, agent);
                    if (mesh is null)
                    {
                        outdated.Add(agent);
                    }
                    else if (!meshes.TryAdd(agent, mesh))
                    {
                        throw new InvalidDataException($"a second mesh for {agent}");
                    }
                }
                catch (Exception error) when (error is InvalidDataException or ArgumentException)
                {
                    throw new InvalidDataException($"{level.Header.ExportPath(actor.Index)}: {error.Message}", error);
                }
            }
        }

        if (outdated.FirstOrDefault(agent => !meshes.ContainsKey(agent)) is { } missing)
        {
            throw new InvalidDataException($"{levels.MapPackage}: the only mesh for {missing} is an outdated one");
        }

        return new MapGroundNavigation(gameBuildId, levels.MapName, meshes.Values);
    }

    /// <summary>Reads the mesh of one placed actor, null for one an earlier build of the map left.</summary>
    /// <param name="level">The package the actor is in.</param>
    /// <param name="actor">The actor.</param>
    /// <param name="agent">The name of the agent size it is for.</param>
    /// <exception cref="InvalidDataException">The actor stores a member this reader does not know, or its mesh does not decode.</exception>
    private static GroundNavigationMesh? ReadMesh(CookedPackage level, ZenExport actor, string agent)
    {
        UnversionedHeader header = UnversionedHeader.Read(level.Data, CookedPackage.StartOf(actor));
        PlacedActorValues values = new(level, actor, header);
        (float Radius, float Height, float StepHeight)? size = null;
        foreach (UnversionedMember member in header.Members.Where(member => member.IsNonZero))
        {
            switch (member.Index)
            {
                case >= FirstResolution and <= LastResolution:
                    SkipResolution(values);
                    break;
                case >= TileSize and <= OldStepHeight or >= AgentRadius and <= TileLimit:
                    values.Skip(sizeof(float));
                    break;
                case Agent:
                    size = AgentSize(level, values);
                    break;
                case SupportedAreas:
                    SkipAreas(values);
                    break;
                case RootComponent:
                    values.Reference();
                    break;
                default:
                    throw new InvalidDataException($"unexpected member {member.Index}");
            }
        }

        // The actor's own native data comes first, then the mesh up to the export's end.
        if (values.Int32() != PlacedActorNativeData.FirstWord || values.Int32() != PlacedActorNativeData.SecondWord)
        {
            throw new InvalidDataException("the values do not end at the actor's native data");
        }

        values.String();
        values.Skip(PlacedActorNativeData.TailSize);
        ReadOnlySpan<byte> data = level.Data.AsSpan(values.Offset, values.Remaining);
        if (RecastMeshData.IsOutdated(data))
        {
            return null;
        }

        RecastMeshData mesh = RecastMeshData.Read(data);
        return size is { } expected && Same(expected.Radius, mesh.AgentRadius) && Same(expected.Height, mesh.AgentHeight) && Same(expected.StepHeight, mesh.StepHeight)
            ? mesh.ToMesh(agent)
            : throw new InvalidDataException($"the mesh is built for a radius of {mesh.AgentRadius}, a height of {mesh.AgentHeight} and steps of {mesh.StepHeight}, not for its agent {size}");
    }

    private static bool Same(float expected, double actual) => Math.Abs(expected - actual) < 0.01;

    private static void SkipResolution(PlacedActorValues values) =>
        values.Skip(values.StructHeader(ResolutionMemberCount).Members.Count(member => member.IsNonZero) * sizeof(float));

    private static (float Radius, float Height, float StepHeight) AgentSize(CookedPackage level, PlacedActorValues values)
    {
        (float radius, float height, float stepHeight) = (0, 0, 0);
        foreach (UnversionedMember member in values.StructHeader(AgentMemberCount).Members.Where(member => member.IsNonZero))
        {
            switch (member.Index)
            {
                case AgentPropertiesRadius:
                    radius = Single();
                    break;
                case AgentPropertiesHeight:
                    height = Single();
                    break;
                case AgentPropertiesStepHeight:
                    stepHeight = Single();
                    break;
                default:
                    values.Skip(SkippedSize(member.Index));
                    break;
            }
        }

        return (radius, height, stepHeight);

        float Single()
        {
            int at = values.Offset;
            values.Skip(sizeof(float));
            return level.ReadSingle(at);
        }
    }

    // The stored size of an agent member that is not read: its name, colour, query extent, two class paths (two names and
    // an empty string each) and whether it can walk.
    private static int SkippedSize(int member) => member switch
    {
        0 => 8,
        1 => 4,
        2 => 24,
        3 or 8 => 20,
        11 => 1,
        _ => throw new InvalidDataException($"the agent stores unexpected member {member}"),
    };

    private static void SkipAreas(PlacedActorValues values)
    {
        int count = values.Count(MaxAreas);
        for (int index = 0; index < count; index++)
        {
            foreach (UnversionedMember member in values.StructHeader(AreaMemberCount).Members.Where(member => member.IsNonZero))
            {
                if (member.Index == AreaName)
                {
                    values.String();
                }
                else
                {
                    values.Skip(sizeof(int));
                }
            }
        }
    }
}
