using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Inventory;

/// <summary>
/// The missiles of a throwable (<see cref="ThrowableMissiles"/>). Each is a world item that a movement component moves, and has a
/// component that tells clients whether it got its target. From then on it looks armed, and its end is an explosion instead of a dud.
/// </summary>
public static class ThrowableMissileComponent
{
    /// <summary>Class whose replication layout a missile uses.</summary>
    public const string ActorClass = ClassPaths.WorldItem;

    /// <summary>Name of the component.</summary>
    public const string Name = "WolfpackHomingWorldItemComponent";

    /// <summary>Export checksum of that component. Its own is not known; 0 makes the client skip the check.</summary>
    public const uint ExportChecksum = 0;

    private const uint TargetReceivedHandle = 3;
    private const uint EndHandle = 0;

    /// <summary>Tells a client whether a missile got its target (<c>bTargetReceived</c>).</summary>
    /// <param name="received">Whether it did.</param>
    /// <returns>The content block.</returns>
    public static ActorContentBlock TargetReceived(bool received)
    {
        BitWriter writer = new();
        writer.WriteBit(false);
        writer.WritePacked(TargetReceivedHandle);
        writer.WriteBit(received);
        writer.WritePacked(EndHandle);
        return new ActorContentBlock(writer.ToArray(), writer.Length, true);
    }
}
