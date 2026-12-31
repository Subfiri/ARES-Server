using Ares.Structs.Core.Serialization;
using Ares.Structs.Game.Pings;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <content>The player's pings (<see cref="PlayerPings"/>).</content>
public sealed partial class PlayerChannels
{
    /// <summary>The pings of the squad this client has, by number.</summary>
    public IReadOnlyList<int> PingsShown => _families.Of<PlayerPings>().Shown;

    /// <summary>The first ping calls of the client that did not decode, with their bits (<see cref="PlayerPings.Undecoded"/>).</summary>
    public IReadOnlyList<string> UndecodedPings => _families.Of<PlayerPings>().Undecoded;

    /// <inheritdoc />
    int? IPlayerChannelsContext.CharacterOpening(long player) => _families.Of<PlayerObserved>().CharacterOpening(player);

    // Calls on the controller's ping manager, named by path until the server names it to the client and by its id after.
    private void ReceivePingCalls(ActorContentBlock content)
    {
        IReadOnlyList<(NetField Field, ActorFieldPayload Payload)> calls;
        try
        {
            calls = _raid.State.Replication.Calls().ReadFields(PingRequest.ComponentClass, content, RpcDirection.Server);
        }
        catch (InvalidPacketException)
        {
            Count("ping:undecoded");
            return;
        }

        CountAll(_families.Of<PlayerPings>().Receive(calls, _raid.GameData.Data.GameplayTags.Tags.Length));
    }

    private void CommitPings(double now) =>
        CountAll(_families.Of<PlayerPings>().Commit(this, InputFrame is { } latest ? _input.View(latest) : null, now));

    private void CountAll(IReadOnlyList<string> names)
    {
        foreach (string name in names)
        {
            Count(name);
        }
    }
}
