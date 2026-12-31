using Ares.Common.Game.Players;
using Ares.Raid.Transport;
using Ares.Raid.World;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Control;

namespace Ares.Raid.Tests.World;

/// <summary>Reconnecting to an active raid preserves actor identity and state while rejecting dead, departed, or left players.</summary>
public sealed class ReconnectTests
{
    private const string MatchId = "0b7f6c3e-9d0a-4c1b-8e2f-3a4b5c6d7e8f";

    [Fact]
    public void Reconnecting_restores_the_players_last_position_rotation_and_reuses_their_actors()
    {
        const double Now = 10;
        RaidWorlds worlds = new(TestGameData.Raid, () => Now, "Lighting.GreyMorning", () => 123456789);
        worlds.Prepare(MatchId, [42], [InventoryTests.StandardLoadout()]);
        RaidWorld raid = worlds.Current!;
        RaidPlayer member = raid.Player(42)!;
        SessionPrincipal principal = new(42, MatchId);
        PlayerLogin login = new(1, 0, new UniqueNetId(5, "42", "", false, false));

        ChannelIo firstIo = new(new ReliableSender(0), new ReliableReceiver(0));
        IPlayerChannels first = worlds.StartPlayer(principal, login, firstIo);
        WorldPlayer firstWorldPlayer = raid.State.Player(principal);
        Assert.True(member.Connected);
        Assert.Equal(1, member.Client);

        // Simulate the player moving elsewhere in the raid, turning, and taking damage before disconnecting.
        Vector3D movedFeet = new(1234.5, -567.25, 300.0);
        const double MovedYaw = 1.25;
        member.Publish(new PlayerMotion(10, new PawnMotion(movedFeet, default, MovedYaw), [], 0, 0) { Client = 1 });
        double healthBefore = member.Vitals.Health;
        member.Vitals.ApplyDamage(new PlayerHit(ArcDamageType.Blunt, 20, ArmorZone.Body));
        Assert.True(member.Vitals.Health < healthBefore);
        double damagedHealth = member.Vitals.Health;

        // Closing while alive and not departed keeps the player in the raid for reconnect.
        first.Closed();
        Assert.False(member.Left);
        Assert.NotNull(worlds.WelcomeFor(principal));

        // Reconnect with a new connection.
        ChannelIo secondIo = new(new ReliableSender(0), new ReliableReceiver(0));
        worlds.StartPlayer(principal, login, secondIo);
        WorldPlayer reconnectedPlayer = raid.State.Player(principal);

        Assert.Equal(2, member.Client);
        Assert.Equal(firstWorldPlayer.Controller, reconnectedPlayer.Controller);
        Assert.Equal(firstWorldPlayer.PlayerState, reconnectedPlayer.PlayerState);
        Assert.Equal(firstWorldPlayer.Pawn, reconnectedPlayer.Pawn);
        Assert.Equal(firstWorldPlayer.Squad, reconnectedPlayer.Squad);
        Assert.Equal(damagedHealth, member.Vitals.Health);

        Vector3D expectedCentre = movedFeet with { Z = movedFeet.Z + PlayerStartCapsule.Group.HalfHeight };
        WorldActor pawn = raid.State.Actor(reconnectedPlayer.Pawn);
        WorldActor controller = raid.State.Actor(reconnectedPlayer.Controller);
        Assert.Equal(expectedCentre, pawn.Location);
        Assert.Equal(double.RadiansToDegrees(MovedYaw), pawn.Rotation.Yaw);
        Assert.Equal(expectedCentre, controller.Properties[PropertyNames.SpawnLocation]);
    }

    [Fact]
    public void A_dead_player_cannot_reconnect()
    {
        const double Now = 10;
        RaidWorlds worlds = new(TestGameData.Raid, () => Now, "Lighting.GreyMorning", () => 123456789);
        worlds.Prepare(MatchId, [42], [InventoryTests.StandardLoadout()]);
        RaidPlayer member = worlds.Current!.Player(42)!;
        SessionPrincipal principal = new(42, MatchId);
        PlayerLogin login = new(1, 0, new UniqueNetId(5, "42", "", false, false));

        ChannelIo io = new(new ReliableSender(0), new ReliableReceiver(0));
        worlds.StartPlayer(principal, login, io);
        member.Vitals.Kill(PlayerDeathCause.Fall);

        Assert.True(member.Vitals.IsDead);
        Assert.Null(worlds.WelcomeFor(principal));
        Assert.Throws<InvalidPacketException>(() => worlds.StartPlayer(principal, login, new ChannelIo(new ReliableSender(0), new ReliableReceiver(0))));
    }

    [Fact]
    public void An_extracted_player_cannot_reconnect()
    {
        const double Now = 10;
        RaidWorlds worlds = new(TestGameData.Raid, () => Now, "Lighting.GreyMorning", () => 123456789);
        worlds.Prepare(MatchId, [42], [InventoryTests.StandardLoadout()]);
        RaidPlayer member = worlds.Current!.Player(42)!;
        SessionPrincipal principal = new(42, MatchId);
        PlayerLogin login = new(1, 0, new UniqueNetId(5, "42", "", false, false));

        ChannelIo io = new(new ReliableSender(0), new ReliableReceiver(0));
        worlds.StartPlayer(principal, login, io);
        member.Depart();

        Assert.True(member.Departed);
        Assert.Null(worlds.WelcomeFor(principal));
        Assert.Throws<InvalidPacketException>(() => worlds.StartPlayer(principal, login, new ChannelIo(new ReliableSender(0), new ReliableReceiver(0))));
    }

    [Fact]
    public void A_left_player_cannot_reconnect()
    {
        const double Now = 10;
        RaidWorlds worlds = new(TestGameData.Raid, () => Now, "Lighting.GreyMorning", () => 123456789);
        worlds.Prepare(MatchId, [42], [InventoryTests.StandardLoadout()]);
        RaidPlayer member = worlds.Current!.Player(42)!;
        SessionPrincipal principal = new(42, MatchId);
        PlayerLogin login = new(1, 0, new UniqueNetId(5, "42", "", false, false));

        ChannelIo io = new(new ReliableSender(0), new ReliableReceiver(0));
        worlds.StartPlayer(principal, login, io);
        member.Leave();

        Assert.True(member.Left);
        Assert.Null(worlds.WelcomeFor(principal));
        Assert.Throws<InvalidPacketException>(() => worlds.StartPlayer(principal, login, new ChannelIo(new ReliableSender(0), new ReliableReceiver(0))));
    }
}
