using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>What a client knows of a Door Blocker besides that it hangs there: nothing.</summary>
internal readonly record struct ShownDoorBlocker;

/// <summary>The Door Blockers raiders put up (<see cref="WorldDoorBlockers"/>) as one player sees them. Their doors say whether one holds.</summary>
/// <param name="channels">The channels they share.</param>
internal sealed class PlayerDoorBlockers(ChannelRange channels) : PlayerPutDown<RaidDoorBlocker, ShownDoorBlocker>(channels)
{
    /// <inheritdoc />
    protected override IReadOnlyList<RaidDoorBlocker> All(RaidWorld raid) => raid.DoorBlockers.All;

    /// <inheritdoc />
    protected override IEnumerable<RaidDoorBlocker> Live(RaidWorld raid) => raid.DoorBlockers.Live.Select(index => raid.DoorBlockers.All[index]);

    /// <inheritdoc />
    protected override IPutDownBunches<RaidDoorBlocker> BunchesOf(RaidWorld raid) => raid.DoorBlockerBunches;

    /// <inheritdoc />
    protected override RaidDoorBlocker? Named(RaidWorld raid, ulong interaction) => null;

    /// <inheritdoc />
    protected override ShownDoorBlocker Shown(RaidDoorBlocker thing) => default;

    /// <inheritdoc />
    protected override Link Show(RaidWorld raid, ReliableSender sender, RaidDoorBlocker thing, Link link, bool waiting, double now) => link;

    /// <inheritdoc />
    protected override void ShowEnd(RaidWorld raid, ReliableSender sender, RaidDoorBlocker thing, Link link)
    {
        // The door says that it is open to all again; the blocker just goes.
    }

    /// <inheritdoc />
    protected override bool TryHold(RaidWorld raid, int index, long player, double world) => false;

    /// <inheritdoc />
    protected override void LetGo(RaidWorld raid, long player)
    {
        // Nobody holds one.
    }

    /// <inheritdoc />
    protected override bool TakenBack(RaidWorld raid, int index, long player, double world) => false;
}
