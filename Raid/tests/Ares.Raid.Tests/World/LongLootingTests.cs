using Ares.Raid.World.Loot;
using Ares.Structs.Game.Loot;

namespace Ares.Raid.Tests.World;

/// <summary>A raider who searches one container after the other.</summary>
public sealed class LongLootingTests
{
    private const int Containers = 40;

    /// <summary>
    /// The raid sends no more for the last container than for the first, and leaves nothing waiting. The client here answers
    /// at once, so this says nothing about a slow connection.
    /// </summary>
    [Fact]
    public void The_last_of_many_containers_takes_no_more_messages_than_the_first()
    {
        ScriptedPlayer session = new();
        LootContainer[] containers =
        [
            .. session.Raid.Loot.Containers.Where(container => container.Class.Acquisition == LootAcquisitionMethod.LootUi && container.Socket is not null).Take(Containers),
        ];
        Assert.Equal(Containers, containers.Length);
        (uint frame, double at) = LootTests.Reach(session, containers[0]);
        List<int> sent = [];
        foreach (LootContainer container in containers)
        {
            for (int step = 0; step < 300 && (!session.Channels.HasLoot(container.Index) || session.Channels.LootChannelsInUse > 0); step++)
            {
                session.Input(frame, frame + 3, position: container.Prompt);
                session.Service(at);
                (frame, at) = (frame + 3, at + 0.1);
            }

            session.Sent.Clear();
            (frame, at) = LootRevealTests.Open(session, container, frame, at);
            frame = LootRevealTests.Close(session, container, frame, at + 0.1);
            at += 0.2;
            session.Input(frame, frame + 3, position: container.Prompt);
            session.Service(at);
            (frame, at) = (frame + 3, at + 0.1);
            sent.Add(session.Sent.Count);
            Assert.Equal(0, session.Io.Sender.TakeTimings().Backlog);
        }

        Assert.All(containers, container => Assert.True(session.Raid.LootStates.WasOpened(container.Index)));
        Assert.InRange(sent[^1], 1, sent[0]);
    }
}
