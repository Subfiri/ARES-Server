using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>What a client knows of a trap.</summary>
/// <param name="Told">How many of the things that happened to it the client was told, or never will be.</param>
/// <param name="Rings">Whether it rings.</param>
/// <param name="Laser">How long its laser is; null while it is not on.</param>
internal readonly record struct ShownTrap(int Told, bool Rings, double? Laser);

/// <summary>
/// The traps, flags and boxes raiders put down (<see cref="WorldTraps"/>) as one player sees them, and the player's disarming of one,
/// which the same raiders may as a mine.
/// </summary>
/// <param name="channels">The channels the traps share.</param>
internal sealed class PlayerTraps(ChannelRange channels) : PlayerPutDown<RaidTrap, ShownTrap>(channels)
{
    /// <inheritdoc />
    protected override IReadOnlyList<RaidTrap> All(RaidWorld raid) => raid.Traps.All;

    /// <inheritdoc />
    protected override IEnumerable<RaidTrap> Live(RaidWorld raid) => raid.Traps.Live.Select(index => raid.Traps.All[index]);

    /// <inheritdoc />
    protected override IPutDownBunches<RaidTrap> BunchesOf(RaidWorld raid) => raid.TrapBunches;

    /// <inheritdoc />
    protected override RaidTrap? Named(RaidWorld raid, ulong interaction) => raid.TrapOf(interaction, interaction: true) is { TakingBack: not null } trap ? trap : null;

    /// <inheritdoc />
    protected override bool MayTakeBack(IPlayerChannelsContext player, RaidTrap thing) => PlayerMines.MayDisarm(player, thing.Owner.Id);

    /// <inheritdoc />
    protected override bool TryHold(RaidWorld raid, int index, long player, double world) => raid.Traps.Hold(index, player, world);

    /// <inheritdoc />
    protected override void LetGo(RaidWorld raid, long player) => raid.Traps.Release(player);

    /// <inheritdoc />
    /// <remarks>Fails for a trap that went off meanwhile.</remarks>
    protected override bool TakenBack(RaidWorld raid, int index, long player, double world) => raid.Traps.Disarm(index, player, world);

    /// <inheritdoc />
    /// <remarks>Who gets here late sees the trap as it is now, not what happened to it before.</remarks>
    protected override ShownTrap Shown(RaidTrap thing) => new(thing.Calls.Count, thing.Rings, thing.Laser);

    /// <inheritdoc />
    protected override Link Show(RaidWorld raid, ReliableSender sender, RaidTrap thing, Link link, bool waiting, double now)
    {
        ShownTrap shown = Shown(thing);
        if (shown == link.Shown)
        {
            return link;
        }

        ReliableKey? key = link.Key;
        if ((shown.Rings, shown.Laser) != (link.Shown.Rings, link.Shown.Laser))
        {
            key = sender.Queue(raid.TrapBunches.StateBunch(thing, link.Channel));
        }

        return link with { Shown = shown, Key = Tell(raid, sender, thing, link) ?? key };
    }

    /// <inheritdoc />
    /// <remarks>A trap that was disarmed only makes way for its item, as a mine does.</remarks>
    protected override void ShowEnd(RaidWorld raid, ReliableSender sender, RaidTrap thing, Link link)
    {
        _ = Tell(raid, sender, thing, link);
        if (thing.DisarmedBy is null)
        {
            sender.Queue(raid.TrapBunches.EndBunch(thing, link.Channel));
        }
    }

    // Tells the client what happened to a trap since it was told last. Null when that is nothing.
    private static ReliableKey? Tell(RaidWorld raid, ReliableSender sender, RaidTrap trap, Link link)
    {
        ReliableKey? last = null;
        foreach (TrapCall call in trap.Calls.Skip(link.Shown.Told))
        {
            last = sender.Queue(raid.TrapBunches.CallBunch(trap, call, link.Channel));
        }

        return last;
    }
}
