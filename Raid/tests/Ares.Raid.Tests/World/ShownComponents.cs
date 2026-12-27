using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>What clients show of the wrecks, read from the bunches they got.</summary>
internal static class ShownComponents
{
    /// <summary>The members of a component as a client has them: what the bunches said of it, a later one over an earlier one.</summary>
    /// <param name="bunches">The bunches the client got of the wreck, or of several.</param>
    /// <param name="component">Id of the component.</param>
    /// <param name="type">Its class.</param>
    /// <returns>The members the client heard of.</returns>
    public static Dictionary<string, object?> Members(IEnumerable<ChannelBunch> bunches, ulong component, string type)
    {
        PropertyCodec codec = new(new ValueCodec(GameReplication.Catalog, [DoorClasses.InteractionState, HarvesterClasses.LootStateEnum, KnownEnums.ItemContainerSoundState]));
        PropertyLayout layout = new(GameReplication.Catalog, type);
        Dictionary<string, object?> shown = [];
        foreach ((_, ActorContentBlock content) in bunches.Where(bunch => bunch.CloseReason is null).SelectMany(Read).Where(entry => entry.Guid == component))
        {
            foreach ((string name, object? value) in codec.Decode(layout, content))
            {
                shown[name] = value;
            }
        }

        return shown;
    }

    /// <summary>The components a bunch of a wreck the map places has values for, in order.</summary>
    /// <param name="bunch">The bunch.</param>
    /// <returns>The components' ids and content; 0 is the actor itself.</returns>
    public static List<(ulong Guid, ActorContentBlock Content)> Read(ChannelBunch bunch)
    {
        const int Most = 32;
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        if (bunch.Opened)
        {
            NetGuid.Read(reader);
            ActorContentBlock.Read(reader);
        }

        List<(ulong, ActorContentBlock)> components = [];
        while (reader.Remaining > 0 && components.Count < Most)
        {
            bool layout = reader.ReadBit();
            ulong guid = 0;
            if (!reader.ReadBit())
            {
                guid = NetGuid.Read(reader);
                Assert.True(reader.ReadBit());
            }

            uint size = reader.ReadPacked();
            components.Add((guid, new ActorContentBlock(reader.ReadBitArray(size), size, layout)));
        }

        Assert.Equal(0, reader.Remaining);
        return components;
    }
}
