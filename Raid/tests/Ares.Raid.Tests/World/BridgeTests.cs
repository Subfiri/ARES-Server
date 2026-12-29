using Ares.Raid.World.Actors;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Game;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;
using Ares.Structs.Net.Session;

namespace Ares.Raid.Tests.World;

/// <summary>The bridges of Stella Montis as its raiders see and move them.</summary>
public sealed class BridgeTests
{
    private const long OtherId = 43;

    [Fact]
    public void Pulling_a_lever_moves_the_bridge_for_everybody()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(OtherId);
        BridgeStates bridges = player.Raid.Bridges!;
        Show(raid, player, 0);
        Show(raid, other, 1);
        Assert.Contains(player.Sent, bunch => bunch.Opened && player.Raid.Channels.Bridges.Contains(bunch.Channel));
        Assert.Contains(player.Sent, bunch => bunch.Opened && player.Raid.Channels.BridgeLevers.Contains(bunch.Channel));
        player.Sent.Clear();
        other.Sent.Clear();

        raid.Press(player, player.Raid.BridgeCatalog!.Levers.Interaction(0));
        raid.Run(1);
        Assert.Equal((MovablePlatformState.MovingToStart, 1), (bridges.Get(0).State, bridges.Moves));
        Assert.All((ScriptedPlayer[])[player, other], raider => Assert.Equal(bridges.Get(0), Snapshot(Assert.Single(raider.Sent, IsBridge))));
        Assert.Contains("pulled=1", player.Channels.Bridges, StringComparison.Ordinal);
        Assert.Contains("pulled=0", other.Channels.Bridges, StringComparison.Ordinal);

        // The one on the other side turns it back.
        other.Sent.Clear();
        raid.Press(other, player.Raid.BridgeCatalog.Levers.Interaction(1));
        raid.Run(1);
        Assert.Equal((MovablePlatformState.MovingToEnd, 2), (bridges.Get(0).State, bridges.Moves));
        Assert.Equal(bridges.Get(0), Snapshot(Assert.Single(other.Sent, IsBridge)));
        Assert.InRange(bridges.Get(0).Progress, 10, 12);
        raid.Run(12.5);
        Assert.True(bridges.IsRaised(0));
        Assert.Equal(CurrentInteractionState.Idle, bridges.Lever(0).Interaction);
        return;

        bool IsBridge(ChannelBunch bunch) => player.Raid.Channels.Bridges.Contains(bunch.Channel);
    }

    [Fact]
    public void A_player_who_disconnects_lets_go_of_the_lever()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        ScriptedPlayer other = raid.Join(OtherId);
        Show(raid, player, 0);
        Show(raid, other, 0);
        raid.Press(other, player.Raid.BridgeCatalog!.Levers.Interaction(0));
        Assert.Equal(OtherId, player.Raid.Bridges!.Lever(0).Hold?.Player);
        raid.Disconnect(other);
        raid.Run(1);
        Assert.Equal((0, CurrentInteractionState.Idle), (player.Raid.Bridges.Moves, player.Raid.Bridges.Lever(0).Interaction));
    }

    [Fact]
    public void A_lever_out_of_reach_moves_nothing()
    {
        ScriptedRaiders raid = new(Player());
        ScriptedPlayer player = raid.First;
        Show(raid, player, 0);
        raid.Press(player, player.Raid.BridgeCatalog!.Levers.Interaction(player.Raid.Bridges!.Devices.Levers.Length - 1));
        raid.Run(1);
        Assert.Equal(0, player.Raid.Bridges.Moves);
    }

    [Fact]
    public void The_ids_of_the_levers_are_found()
    {
        BridgeLeverCatalog levers = Player().Raid.BridgeCatalog!.Levers;
        Assert.All(Enumerable.Range(0, 5), lever => Assert.Equal(lever, levers.Find(levers.Interaction(lever))));
        Assert.Null(levers.Find(0));
    }

    private static ScriptedPlayer Player()
    {
        ScriptedPlayer player = new(gameData: RealMaps.Game(GameNames.Maps.StellaMontis));
        Assert.SkipWhen(player.Raid.Bridges is null, "the game data is older than the bridges");
        return player;
    }

    // Puts a player at a lever, with its level.
    private static void Show(ScriptedRaiders raid, ScriptedPlayer player, int lever)
    {
        raid.StandAt(player, player.Raid.Bridges!.Devices.Levers[lever].Lever.InteractionLocation);
        player.ReportVisible((player.Raid.BridgeCatalog!.Levers.Cell(lever), true, false));
        raid.Run(1);
    }

    // What an update tells a client about a bridge.
    private static PlatformState Snapshot(ChannelBunch bunch)
    {
        BitReader reader = new(bunch.Payload, bunch.PayloadBits);
        ValueCodec values = new(GameReplication.Catalog, [KnownEnums.NetRole, MovableBridgeClasses.StateEnum], new Dictionary<ulong, string>());
        Dictionary<string, object?> content = new PropertyCodec(values).Decode(new PropertyLayout(GameReplication.Catalog, MovableBridgeClasses.BridgeClass),
            ActorContentBlock.Read(reader), swapActorRoles: false);
        return new PlatformState((MovablePlatformState)Assert.IsType<ulong>(Value(PropertyNames.State)), Assert.IsType<double>(Value(PropertyNames.ServerStateChangeTime)),
            Assert.IsType<double>(Value(PropertyNames.ServerPlatformProgressOnChange)));

        object? Value(string name) => content[$"{PropertyNames.PlatformStateSnapshot}.{name}"];
    }
}
