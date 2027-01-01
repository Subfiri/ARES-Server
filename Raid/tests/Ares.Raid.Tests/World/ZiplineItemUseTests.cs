using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>Using an item while riding a zipline: the ride goes on, and the client hears when the use starts and ends.</summary>
public sealed class ZiplineItemUseTests
{
    private const ulong Allowed = 1UL << WeaponProtocol.AllowPrimaryBit;
    private const ulong Hold = Allowed | (1UL << WeaponProtocol.FireDownBit);
    private const ulong Press = Hold | (1UL << WeaponProtocol.FirePressedBit);

    // The item is drawn by this frame; the ride starts on it.
    private const uint Start = 76;

    // The bandage is pressed when the ride is under way.
    private const uint Used = Start + 45;

    [Theory]
    [InlineData(0)]
    [InlineData(-60)]
    public void A_use_that_ends_during_a_ride_ends_for_the_client_without_a_frame_that_takes_it_off_the_line(double pitch)
    {
        HealingItemDefinition item = PlayerHealingTests.Bandage();
        (ScriptedPlayer session, Guid id, ulong itemObject) = PlayerHealingTests.Session(item);
        session.Member.Vitals.SetHealth(session.Member.Vitals.MaxHealth - 50);
        double now = PlayerHealingTests.Draw(session, itemObject);
        uint finished = Used + PlayerHealingTests.Frames(item.HoldDuration);
        ZiplineLine line = Line(session.Member.Spawn.Location, pitch);
        ((IPlayerChannelsContext)session.Channels).RideZipline(Start, line);

        now = Ride(session, line, Start, Start + 2, now, Allowed);
        int frames = session.Channels.BlackboardFrames;
        now = Ride(session, line, Start + 3, Used - 1, now, Allowed);
        now = Ride(session, line, Used, Used, now, Press);
        now = Ride(session, line, Used + 1, Used + 5, now, Hold);
        Assert.Equal(new ItemUseState(id, true, null), session.Member.Weapons.UseState);
        Assert.Equal(1, Shown(session, itemObject, true));

        now = Ride(session, line, Used + 6, finished + 5, now, Hold);
        Assert.Equal(new ItemUseState(id, false, ItemEndUseReason.Finished), session.Member.Weapons.UseState);
        Assert.Equal(1, Shown(session, itemObject, false));
        Assert.NotNull(session.Channels.SimulatedCharacter!.Value.Zipline);
        Assert.Equal(frames, session.Channels.BlackboardFrames);

        // Off the line and standing still, the character gets the frame with the smaller stack; the end is not told twice.
        PlayerHealingTests.Run(session, finished + 8, finished + 38, now, 3, _ => Allowed);
        Assert.InRange(session.Channels.BlackboardFrames, frames + 1, int.MaxValue);
        Assert.Equal(1, Shown(session, itemObject, false));
    }

    [Fact]
    public void A_raider_who_stands_still_by_a_line_they_do_not_ride_gets_their_frames()
    {
        (ScriptedPlayer session, _, ulong itemObject) = PlayerHealingTests.Session(PlayerHealingTests.Bandage());
        session.Member.Vitals.SetHealth(session.Member.Vitals.MaxHealth - 50);
        double now = PlayerHealingTests.Draw(session, itemObject);
        ((IPlayerChannelsContext)session.Channels).RideZipline(Start, Line(session.Member.Spawn.Location, 0));

        now = PlayerHealingTests.Run(session, Start, Used - 1, now, 1, _ => Allowed);
        int frames = session.Channels.BlackboardFrames;
        PlayerHealingTests.Run(session, Used, Used + 6, now, 1, frame => frame == Used ? Press : Hold);
        Assert.NotNull(session.Channels.SimulatedCharacter!.Value.Zipline);
        Assert.InRange(session.Channels.BlackboardFrames, frames + 1, int.MaxValue);
        Assert.Equal(1, Shown(session, itemObject, true));
    }

    // A line whose rider hangs at the spawn when the ride starts.
    internal static ZiplineLine Line(Vector3D feet, double pitch)
    {
        const double Length = 20000;
        Vector3D hang = ZiplineMovement.HangOffset(TestGameData.Data);
        Vector3D start = new(feet.X - hang.X, feet.Y - hang.Y, feet.Z + PlayerStartCapsule.Group.HalfHeight - hang.Z);
        double radians = pitch * Math.PI / 180;
        return ZiplineLine.Between(start, new Vector3D(start.X + (Length * Math.Cos(radians)), start.Y, start.Z + (Length * Math.Sin(radians))), default, [], 0);
    }

    // Input frames up to `to` with the character moving along the line at half its full speed.
    private static double Ride(ScriptedPlayer session, ZiplineLine line, uint from, uint to, double now, ulong flags)
    {
        const double Step = ZiplineParameters.MaximumSpeed / 2 * PawnBlackboard.TickSeconds;
        Vector3D spawn = session.Member.Spawn.Location;
        Vector3D along = line.Rotation.Rotate(new Vector3D(1, 0, 0));
        for (uint latest = from; latest <= to; latest++)
        {
            double travelled = (latest - Start) * Step;
            session.AcknowledgeSent();
            session.Input(latest - 1, latest, position: new Vector3D(spawn.X + (along.X * travelled), spawn.Y + (along.Y * travelled), spawn.Z + (along.Z * travelled)), weaponFlags: flags);
            session.Service(now += 0.05);
        }

        return now;
    }

    // How often the client was told that the item is used, or not any more.
    private static int Shown(ScriptedPlayer session, ulong itemObject, bool used)
    {
        ItemUseState state = new(Guid.Empty, used, used ? null : ItemEndUseReason.Finished);
        ulong itemClass = session.ItemObjectBlocks().First(block => block.Item.Guid == itemObject).Item.ClassGuid;
        ChannelBunch expected = Bunches.Actor(ChannelLayout.Controller, session.Raid.State.ItemBeingUsedContent(session.Player, itemObject, itemClass, state).Write);
        return session.Sent.Count(bunch => bunch.Channel == ChannelLayout.Controller && bunch.PayloadBits == expected.PayloadBits
            && bunch.Payload.AsSpan().SequenceEqual(expected.Payload));
    }
}
