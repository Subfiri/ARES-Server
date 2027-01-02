using System.Numerics;
using Ares.Common.Maps;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Quaternion = Ares.Structs.Core.Geometry.Quaternion;

namespace Ares.WalkTraining.Places;

/// <summary>A box of made-up ground.</summary>
/// <param name="Middle">Its middle, in centimetres.</param>
/// <param name="Turn">How it is turned.</param>
/// <param name="Half">Half its size along its own axes, in centimetres.</param>
public readonly record struct WalkBlock(Vector3D Middle, Quaternion Turn, Vector3D Half)
{
    /// <summary>A box by where the middle of its top is.</summary>
    /// <param name="top">The middle of its top.</param>
    /// <param name="turn">How it is turned.</param>
    /// <param name="half">Half its size along its own axes.</param>
    /// <returns>The box.</returns>
    public static WalkBlock Below(Vector3D top, Quaternion turn, Vector3D half) =>
        new((Double3.From(top) - ArcHoverMath.Rotate(turn, new Double3(0, 0, half.Z))).ToVector3D(), turn, half);

    /// <summary>The ground that boxes are.</summary>
    /// <param name="name">What it is called.</param>
    /// <param name="blocks">The boxes.</param>
    /// <returns>The ground, as a raid asks it.</returns>
    internal static CollisionWorld World(string name, IEnumerable<WalkBlock> blocks)
    {
        MapCollisionBuilder builder = new(GameBuild.GameDataBuildId, name);
        int cell = builder.AddCell(name, []);
        foreach ((int index, WalkBlock block) in blocks.Index())
        {
            CollisionBox box = new(Vector3.Zero, System.Numerics.Quaternion.Identity, new Vector3((float)block.Half.X, (float)block.Half.Y, (float)block.Half.Z));
            int body = builder.AddBody(new CollisionBody($"{name} {index}", [box], [], [], [], []));
            builder.AddPlacement(body, cell, new Transform(block.Turn, block.Middle, Vector3D.One), CollisionChannelMask.Of(GameCollisionChannels.Minion));
        }

        return new CollisionWorld(builder.Build());
    }
}
