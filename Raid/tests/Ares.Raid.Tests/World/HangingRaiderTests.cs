using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;
using static Ares.Raid.Tests.World.MultiplayerTests;

namespace Ares.Raid.Tests.World;

/// <summary>What a raider who hangs on a zipline or a ladder looks like to others, and what their own game is sent meanwhile.</summary>
public sealed class HangingRaiderTests
{
    private const int Delay = 1;

    [Theory]
    [InlineData(0, false)]
    [InlineData(-90, false)]
    [InlineData(-90, true)]
    public void Others_see_a_rider_hang_on_the_zipline_until_they_let_go(double pitch, bool jumps)
    {
        ScriptedPlayer watcher = new();
        ScriptedPlayer rider = new(watcher, 43);
        watcher.Possess();
        rider.Possess();
        (_, double at) = watcher.Settle(30, 101);
        (uint frame, at) = rider.Settle(30, at);
        Vector3D position = rider.Member.Spawn.Location;
        (int channel, Dictionary<int, PendulumSlot> seen) = Watch(watcher, rider, ref frame, ref at, position);
        Assert.False(Hanging());

        ZiplineLine line = ZiplineItemUseTests.Line(position, pitch);
        ((IPlayerChannelsContext)rider.Channels).RideZipline(frame + 1, line);
        Vector3D along = line.Rotation.Rotate(new Vector3D(1, 0, 0));
        for (int step = 0; step < 60; step++)
        {
            Ride();
            // Others see a tick once the next one is known.
            Assert.Equal(step >= Delay, Hanging());
        }

        // They let go, with their hands still at the line: they stand where they were, or jump off and fall beside it.
        for (int step = 0; step < 5; step++)
        {
            if (jumps)
            {
                Ride(step == 0 ? MovementButtons.Jump : MovementButtons.None);
            }
            else
            {
                Move();
            }
        }

        Assert.NotNull(rider.Channels.SimulatedCharacter!.Value.Zipline);
        Assert.False(Hanging());
        return;

        void Ride(MovementButtons buttons = MovementButtons.None)
        {
            position = new Vector3D(position.X + (25 * along.X), position.Y + (25 * along.Y), position.Z + (25 * along.Z));
            Move(buttons);
        }

        void Move(MovementButtons buttons = MovementButtons.None)
        {
            rider.Input(frame, frame + 1, position: position, buttons: buttons);
            frame++;
            rider.Service(at += 0.05);
            seen = WatchedFrame(watcher, channel, at, seen) ?? seen;
        }

        bool Hanging()
        {
            PendulumSlot graph = seen[PawnBlackboard.GraphStateSlot];
            ulong tags = PendulumCodec.Integer(PendulumRegistry.Descriptors[graph.DescriptorId!.Value].Fields[PawnBlackboard.GraphTagsField], graph.Value);
            return (tags & TestGameData.Flags.ZiplineRiding) == TestGameData.Flags.ZiplineRiding;
        }
    }

    [Fact]
    public void A_new_item_is_shown_to_its_owner_as_soon_as_they_let_go_of_the_zipline()
    {
        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout());
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100);
        Vector3D position = session.Member.Spawn.Location;
        ((IPlayerChannelsContext)session.Channels).RideZipline(frame + 1, ZiplineItemUseTests.Line(position, -90));
        Move(30, -25);
        int frames = session.Channels.BlackboardFrames;
        Assert.Equal(1, session.Member.Inventory.PickUp(new ContainerItem(InventoryBlackboard.RubberDuckIndex, Guid.NewGuid(), 1, 1)));
        Move(30, -25);
        Assert.Equal(frames, session.Channels.BlackboardFrames);

        // They stand at the foot of the line, still within reach of it.
        Move(3, 0);
        Assert.NotNull(session.Channels.SimulatedCharacter!.Value.Zipline);
        Assert.Equal(frames + 1, session.Channels.BlackboardFrames);
        return;

        void Move(int ticks, double up)
        {
            for (int tick = 0; tick < ticks; tick++)
            {
                session.AcknowledgeSent();
                position = position with { Z = position.Z + up };
                session.Input(frame, frame + 1, position: position);
                frame++;
                session.Service(at += PawnBlackboard.TickSeconds);
            }
        }
    }

    [Fact]
    public void A_new_item_is_shown_to_its_owner_once_they_are_off_the_ladder_they_stand_still_on()
    {
        ScriptedPlayer session = new(loadout: InventoryTests.StandardLoadout());
        session.Possess();
        (uint frame, double at) = session.Settle(30, 100);
        Ladder ladder = session.Raid.Ladders.Ladders.Where(candidate => candidate.Cell == session.Door.Cell).MaxBy(candidate => candidate.Height)!;
        Vector3D position = LadderLine.From(TestGameData.Dam.Ladders[ladder.Index]).Origin;
        Move(5, 0);
        int entry = LadderLogic.InteractionComponents.ToList().FindIndex(component => component != LadderParameters.TopEntryInteraction);
        session.Input(frame, frame + 1, press: ladder.Interactions[entry], position: position);
        frame++;
        session.Service(at += PawnBlackboard.TickSeconds);
        Move(60, 0);
        Assert.True(Character().OnLadder);

        // A frame without the ladder would take the raider's own game off it, and the gun back into the hands.
        int frames = session.Channels.BlackboardFrames;
        Assert.Equal(1, session.Member.Inventory.PickUp(new ContainerItem(InventoryBlackboard.RubberDuckIndex, Guid.NewGuid(), 1, 1)));
        Move(60, 0);
        Assert.True(Character().OnLadder);
        Assert.Equal(frames, session.Channels.BlackboardFrames);

        while (Character().OnLadder)
        {
            position = Character().Position;
            Move(1, -126);
            Assert.True(at < 160);
        }

        Move(10, 0);
        Assert.Equal(frames + 1, session.Channels.BlackboardFrames);
        return;

        CharacterState Character() => session.Channels.SimulatedCharacter!.Value;

        void Move(int ticks, sbyte forward)
        {
            for (int tick = 0; tick < ticks; tick++)
            {
                session.AcknowledgeSent();
                session.Input(frame, frame + 1, position: position, forward: forward, buttons: forward == 0 ? MovementButtons.None : MovementButtons.Sprint);
                frame++;
                session.Service(at += PawnBlackboard.TickSeconds);
            }
        }
    }
}
