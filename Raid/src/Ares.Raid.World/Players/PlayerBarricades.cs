using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>What a client knows of a barricade.</summary>
/// <param name="Health">Its health; null while the client knows of none, which is one that nothing hurt.</param>
internal readonly record struct ShownBarricade(double? Health);

/// <summary>
/// The barricades raiders put up (<see cref="WorldBarricades"/>) as one player sees them, and the player's dismantling of one. Whoever
/// put it up, everybody may dismantle it, foes too: the game shows all of them the same prompt.
/// </summary>
/// <param name="channels">The barricade channels in the connection's layout.</param>
internal sealed class PlayerBarricades(ChannelRange channels) : PlayerPutDown<RaidBarricade, ShownBarricade>(channels)
{
    /// <inheritdoc />
    protected override bool RaidEndsHold => true;

    /// <inheritdoc />
    public override bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    protected override IReadOnlyList<RaidBarricade> All(RaidWorld raid) => raid.Barricades.All;

    /// <inheritdoc />
    protected override IEnumerable<RaidBarricade> Live(RaidWorld raid) => raid.Barricades.Live;

    /// <inheritdoc />
    protected override IPutDownBunches<RaidBarricade> BunchesOf(RaidWorld raid) => raid.BarricadeBunches;

    /// <inheritdoc />
    protected override RaidBarricade? Named(RaidWorld raid, ulong interaction) => raid.BarricadeToDismantle(interaction);

    /// <inheritdoc />
    protected override bool TryHold(RaidWorld raid, int index, long player, double world) => raid.Barricades.Hold(index, player, world);

    /// <inheritdoc />
    protected override void LetGo(RaidWorld raid, long player) => raid.Barricades.Release(player);

    /// <inheritdoc />
    protected override bool TakenBack(RaidWorld raid, int index, long player, double world) => raid.Barricades.All[index].Folding?.By == player;

    /// <inheritdoc />
    protected override ShownBarricade Shown(RaidBarricade thing) => default;

    /// <inheritdoc />
    /// <remarks>The client has to know the full health before it can notice a loss.</remarks>
    protected override Link Show(RaidWorld raid, ReliableSender sender, RaidBarricade thing, Link link, bool waiting, double now)
    {
        BarricadeBunches bunches = raid.BarricadeBunches;
        return (waiting, link.Shown.Health) switch
        {
            (_, null) when thing.Health < thing.Barricade.Health => link with
            {
                Shown = new ShownBarricade(thing.Barricade.Health),
                Key = sender.Queue(bunches.FullHealthBunch(thing, link.Channel)),
            },
            (false, { } known) when !known.Equals(thing.Health) => link with
            {
                Shown = new ShownBarricade(thing.Health),
                Key = sender.Queue(bunches.HealthBunch(thing, link.Channel)),
            },
            _ => link,
        };
    }

    /// <inheritdoc />
    protected override void ShowEnd(RaidWorld raid, ReliableSender sender, RaidBarricade thing, Link link)
    {
        BarricadeBunches bunches = raid.BarricadeBunches;

        // A client that does not know that it was dismantled would see it fall apart.
        if (thing.Folding is not null)
        {
            _ = WithInteraction(raid, sender, thing, link);
        }

        if (thing.Phase == BarricadePhase.Broken && link.Shown.Health is null)
        {
            sender.Queue(bunches.FullHealthBunch(thing, link.Channel));
        }

        if (thing.Phase == BarricadePhase.Broken && link.Shown.Health is not 0)
        {
            sender.Queue(bunches.HealthBunch(thing, link.Channel));
        }

        sender.Queue(bunches.EndBunch(thing, link.Channel));
    }
}
