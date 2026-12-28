using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// A dead raider as the game shows them: the defeat on their own character at the end of their round, and their body's
/// item container, which other players loot.
/// </summary>
public sealed partial class WorldState
{
    private readonly Dictionary<ulong, ulong> _bodyContainers = [];

    /// <summary>
    /// The dead character's defeat on its own client, in one bunch of its channel: its life state defeated, keeping its
    /// equipped armor, containers, carried weight and shield capacity intact until the client has captured its final
    /// end-of-round inventory snapshot (<see cref="EndOfRoundInventory"/>).
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The content of the character's channel.</returns>
    public Action<BitWriter> DefeatContent(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        ActorContentBlock status = PawnStatusContent(PlayerStateStatus.Defeated);
        return status.Write;
    }

    /// <summary>The network id of the character's item container (its body's loot), given on first use.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The id.</returns>
    private ulong BodyContainerOf(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        lock (_lock)
        {
            if (_bodyContainers.TryGetValue(player.Pawn, out ulong container))
            {
                return container;
            }

            container = Next();
            _bodyContainers[player.Pawn] = container;
            return container;
        }
    }

    /// <summary>
    /// Names the character's item container, which its loot interaction opens. Like a loot container's components it goes
    /// without a checksum.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports and the container's id.</returns>
    public (ObjectExports Exports, ulong Root) BodyContainerExports(WorldPlayer player)
    {
        ulong container = BodyContainerOf(player);
        return (new ObjectExports([
            new DynamicActorExport(player.Pawn),
            new StableSubobjectExport(container, player.Pawn, LootContainerBlueprintMembers.ItemContainerComponent, 0),
        ]), container);
    }

    /// <summary>
    /// The body's item container as one looting client sees it: the container it has open among its own, and the sound of
    /// its search.
    /// </summary>
    /// <param name="player">The dead player.</param>
    /// <param name="containerId">Id of the open container among the looting player's containers; null leaves it as it was.</param>
    /// <param name="sound">The container's sound.</param>
    /// <param name="volume">How loud the looting player searches (<see cref="LootRevealModifiers.Volume"/>).</param>
    /// <returns>The item container's content.</returns>
    public StableSubobjectContent BodyContainerContent(WorldPlayer player, int? containerId, ItemContainerSoundState sound, double volume = 1)
    {
        // A client keeps the volume it was sent last, which may be another looter's: every sound comes with its own.
        Dictionary<string, object?> values = new()
        {
            [$"{PropertyNames.SoundData}.{PropertyNames.SoundState}"] = (ulong)sound,
            [$"{PropertyNames.SoundData}.{PropertyNames.VolumeMultiplier}"] = volume,
        };
        if (containerId is not { } id)
        {
            return Content();
        }

        values[$"{PropertyNames.Content}.{PropertyNames.Id}"] = id;
        values[$"{PropertyNames.Content}.{PropertyNames.Revision}"] = (ushort)0;
        return Content();

        StableSubobjectContent Content() => new(BodyContainerOf(player), Replication.Encode(ClassPaths.ItemContainerComponent, values, Objects([])));
    }
}
