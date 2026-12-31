using System.Collections.Immutable;
using Ares.Common.Maps;
using Ares.GameDataExtract.Components;
using Ares.GameDataExtract.Packages;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;

namespace Ares.GameDataExtract.World;

/// <summary>
/// Reads the air navigation octrees placed in a map's persistent level and generated cells
/// (<see cref="AirNavigationOctree"/>): actors of <see cref="OctreeNavigationMembers.ClassPath"/>, each with its voxel
/// size (<see cref="OctreeNavigationMembers.DefaultVoxelSize"/> when not stored), depth, nodes and bricks, and the
/// location of its root component (one of its own components, unrotated and unscaled), which is the minimum corner of
/// its root cube. The actor's label names the octree.
/// </summary>
internal static class OctreeNavigationReader
{
    private const int MaxElements = 1 << 28;

    private static readonly PackageObjectIndex s_class = PackageObjectIndex.FromScriptPath(OctreeNavigationMembers.ClassPath);

    /// <summary>The octrees placed in a map's levels, ordered by voxel size, then name.</summary>
    /// <param name="packages">The game's packages.</param>
    /// <param name="scenes">Resolves the root components' transforms.</param>
    /// <param name="gameBuildId">The game build the octrees are read from.</param>
    /// <param name="levels">The map's levels.</param>
    /// <exception cref="InvalidDataException">A level is missing, or an octree stores a member this reader does not know or does not decode.</exception>
    public static MapAirNavigation Read(PackageCache packages, SceneResolver scenes, int gameBuildId, MapLevels levels)
    {
        List<AirNavigationOctree> octrees = [];
        foreach (string path in levels.Packages)
        {
            CookedPackage level = packages.Load(path) ?? throw new InvalidDataException($"{path} is not in the game archives");
            foreach (ZenExport actor in PlacedActors.Actors(level).Where(actor => actor.Class == s_class))
            {
                try
                {
                    octrees.Add(ReadOctree(level, actor, scenes));
                }
                catch (Exception error) when (error is InvalidDataException or ArgumentException)
                {
                    throw new InvalidDataException($"{level.Header.ExportPath(actor.Index)}: {error.Message}", error);
                }
            }
        }

        return new MapAirNavigation(gameBuildId, levels.MapName, octrees);
    }

    private static AirNavigationOctree ReadOctree(CookedPackage level, ZenExport actor, SceneResolver scenes)
    {
        UnversionedHeader header = UnversionedHeader.Read(level.Data, CookedPackage.StartOf(actor));
        PlacedActorValues values = new(level, actor, header);
        int unknown0 = 0;
        int voxelSize = OctreeNavigationMembers.DefaultVoxelSize;
        Vector3D bounds = default;
        int rootSize = 0;
        int depth = 0;
        ImmutableArray<int> firstChildren = [];
        ImmutableArray<byte> childMasks = [];
        ImmutableArray<byte> bricks = [];
        int root = 0;
        foreach (UnversionedMember member in header.Members)
        {
            if (!member.IsNonZero)
            {
                if (member.Index == OctreeNavigationMembers.VoxelSize)
                {
                    voxelSize = 0;
                }

                continue;
            }

            switch (member.Index)
            {
                case OctreeNavigationMembers.Unknown0:
                    unknown0 = values.Int32();
                    break;
                case OctreeNavigationMembers.VoxelSize:
                    voxelSize = values.Int32();
                    break;
                case OctreeNavigationMembers.BoundsSize:
                    bounds = new Vector3D(values.Int32(), values.Int32(), values.Int32());
                    break;
                case OctreeNavigationMembers.RootSize:
                    rootSize = values.Int32();
                    break;
                case OctreeNavigationMembers.Depth:
                    depth = values.Int32();
                    break;
                case OctreeNavigationMembers.Nodes:
                    (firstChildren, childMasks) = Nodes(values);
                    break;
                case OctreeNavigationMembers.Bricks:
                    bricks = Bricks(values);
                    break;
                case OctreeNavigationMembers.RootComponent:
                    root = values.Reference();
                    break;
                default:
                    throw new InvalidDataException($"unexpected member {member.Index}");
            }
        }

        string label = values.ActorTrailer();
        if (depth is < OctreeNavigationTree.BrickParentLevelsAboveVoxels or > OctreeNavigationTree.MaxDepth || voxelSize <= 0
            || rootSize != (long)voxelSize << depth)
        {
            throw new InvalidDataException($"root size {rootSize} is not voxel size {voxelSize} times two to the depth {depth}");
        }

        ZenExport? component = root > 0 && root <= level.Exports.Count ? level.Exports[root - 1] : null;
        if (component is null || component.Outer.Kind != PackageObjectKind.Export || component.Outer.ExportIndex != actor.Index)
        {
            throw new InvalidDataException($"the root component reference {root} is not one of the actor's components");
        }

        Transform placement = scenes.WorldTransform(level, component);
        if (placement.Scale3D != Vector3D.One || placement.Rotation != Quaternion.Identity)
        {
            throw new InvalidDataException($"the root component {component.Name} is rotated or scaled");
        }

        return new AirNavigationOctree(label, voxelSize, placement.Translation, depth, bounds, unknown0, firstChildren, childMasks, bricks);
    }

    private static (ImmutableArray<int> FirstChildren, ImmutableArray<byte> ChildMasks) Nodes(PlacedActorValues values)
    {
        int count = values.Count(MaxElements);
        int[] firstChildren = new int[count];
        byte[] childMasks = new byte[count];
        for (int index = 0; index < count; index++)
        {
            UnversionedHeader node = values.StructHeader(OctreeNodeMembers.MemberCount);
            foreach (UnversionedMember member in node.Members.Where(member => member.IsNonZero))
            {
                switch (member.Index)
                {
                    case OctreeNodeMembers.FirstChild:
                        firstChildren[index] = values.Int32();
                        break;
                    case OctreeNodeMembers.ChildMask:
                        childMasks[index] = values.Byte();
                        break;
                    default:
                        throw new InvalidDataException($"node {index} stores unexpected member {member.Index}");
                }
            }
        }

        return ([.. firstChildren], [.. childMasks]);
    }

    private static ImmutableArray<byte> Bricks(PlacedActorValues values)
    {
        int count = values.Count(MaxElements);
        byte[] bricks = new byte[count];
        for (int index = 0; index < count; index++)
        {
            bricks[index] = values.Byte();
        }

        return [.. bricks];
    }
}
