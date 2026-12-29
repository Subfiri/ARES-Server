using Ares.Raid.Transport;
using Ares.Raid.World.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>What the channels of actors the server spawns put on the control channel, whose queue has an end.</summary>
public sealed class SpawnedActorChannelsTests
{
    private const int Actors = 40;

    // Names that may wait for the client at the same time.
    private const int MostWaiting = 8;

    [Fact]
    public void A_client_that_answers_nothing_has_only_some_actors_named_and_gets_the_rest_once_it_does()
    {
        ReliableSender sender = new(0);
        NamedActors actors = new();
        SpawnedActorChannels<int> channels = new(new ChannelRange(20, Actors));
        Service();
        Assert.Equal(Actors, Enumerable.Range(0, Actors).Count(channels.HasChannel));

        // The client has spawned them all, then stops answering.
        int packet = 0;
        Answer();
        for (int service = 0; service < 5; service++)
        {
            Service();
        }

        Assert.Equal((MostWaiting, 0), (sender.Waiting(0), channels.Ready));

        for (int answer = 0; answer < 2 * Actors && channels.Ready < Actors; answer++)
        {
            Answer();
            Service();
            Assert.InRange(sender.Waiting(0), 0, MostWaiting);
        }

        Assert.Equal((Actors, Actors), (channels.Ready, actors.Named.Distinct().Count()));
        Assert.Equal(Actors, actors.Named.Count);
        return;

        void Service()
        {
            for (int actor = 0; actor < Actors; actor++)
            {
                channels.Service(sender, actors, actor, 1);
            }
        }

        // The client gets everything that waits.
        void Answer()
        {
            while (sender.Select(packet, long.MaxValue) is { Count: > 0 } keys)
            {
                sender.Sent(packet, keys, packet);
                sender.Acknowledge(new NotificationHeader(1, packet, [uint.MaxValue]));
                packet++;
            }
        }
    }

    // Actors whose state is a number, which need no exports and have components to name.
    private sealed class NamedActors : ISpawnedActors<int>
    {
        public List<int> Named { get; } = [];

        public IReadOnlyList<ChannelBunch> ExportBunches() => [];

        public ChannelBunch OpenBunch(int actor, int channel, int sequence, int state) => Bunches.Actor(channel, writer => writer.WriteBit(true)) with { Opened = true, Sequence = sequence };

        public ChannelBunch ComponentExportBunch(int actor)
        {
            Named.Add(actor);
            return new ChannelBunch(0, [1], 1) { Name = ChannelName.Control, PackageExports = true };
        }

        public ChannelBunch ComponentBunch(int actor, int channel, int state) => Bunches.Actor(channel, writer => writer.WriteBit(true));

        public ChannelBunch? UpdateBunch(int actor, int channel, int shown, int state) => null;
    }
}
