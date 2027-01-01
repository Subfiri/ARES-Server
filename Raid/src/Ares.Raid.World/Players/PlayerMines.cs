using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;
using Ares.Structs.Game;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Players;

/// <summary>What a client knows of a mine.</summary>
/// <param name="Phase">What the mine does.</param>
/// <param name="MovedAt">When the place of one that flies last went (raid clock).</param>
internal readonly record struct ShownMine(MinePhase Phase, double MovedAt);

/// <summary>
/// The mines raiders put down as one player sees them, and the player's disarming of one. Who put a mine down may always disarm it,
/// their squad never, and others only with the skill for it.
/// </summary>
/// <param name="channels">The channels the mines share.</param>
internal sealed class PlayerMines(ChannelRange channels) : PlayerPutDown<RaidMine, ShownMine>(channels)
{
    /// <summary>Whether a player may disarm something that was put down.</summary>
    /// <param name="player">The player.</param>
    /// <param name="owner">User id of who put it down.</param>
    /// <returns>Whether they may.</returns>
    public static bool MayDisarm(IPlayerChannelsContext player, long owner) => owner == player.Member.Id
        || (!player.Raid.AreFriends(owner, player.Member.Id) && player.Member.Skills.Has(GameNames.SkillTags.MineDisarm));

    /// <inheritdoc />
    protected override IReadOnlyList<RaidMine> All(RaidWorld raid) => raid.Mines.All;

    /// <inheritdoc />
    protected override IEnumerable<RaidMine> Live(RaidWorld raid) => raid.Mines.Live.Select(index => raid.Mines.All[index]);

    /// <inheritdoc />
    protected override IPutDownBunches<RaidMine> BunchesOf(RaidWorld raid) => raid.MineBunches;

    /// <inheritdoc />
    protected override RaidMine? Named(RaidWorld raid, ulong interaction) => raid.MineOf(interaction, interaction: true);

    /// <inheritdoc />
    protected override bool MayTakeBack(IPlayerChannelsContext player, RaidMine thing) => MayDisarm(player, thing.Owner.Id);

    /// <inheritdoc />
    protected override bool TryHold(RaidWorld raid, int index, long player, double world) => raid.Mines.Hold(index, player, world);

    /// <inheritdoc />
    protected override void LetGo(RaidWorld raid, long player) => raid.Mines.Release(player);

    /// <inheritdoc />
    /// <remarks>Fails for a mine that is not standing any more.</remarks>
    protected override bool TakenBack(RaidWorld raid, int index, long player, double world) => raid.Disarm(index, player, world);

    /// <inheritdoc />
    /// <remarks>A mine is spawned as one that stands, whatever it does; the rest follows.</remarks>
    protected override ShownMine Shown(RaidMine thing) => default;

    /// <inheritdoc />
    /// <remarks>One that flies already was set off before.</remarks>
    protected override Link Show(RaidWorld raid, ReliableSender sender, RaidMine thing, Link link, bool waiting, double now)
    {
        MineBunches bunches = raid.MineBunches;
        if (thing.Phase != link.Shown.Phase)
        {
            ReliableKey? key = link.Shown.Phase == MinePhase.Standing ? sender.Queue(bunches.TargetFoundBunch(link.Channel)) : link.Key;
            return thing.Phase == MinePhase.Flying
                ? link with { Shown = new ShownMine(thing.Phase, now), Key = sender.Queue(bunches.JumpBunch(thing, link.Channel)) }
                : link with { Shown = link.Shown with { Phase = thing.Phase }, Key = key };
        }

        if (thing.Phase != MinePhase.Flying || now - link.Shown.MovedAt < JumpMines.MovementInterval)
        {
            return link;
        }

        // A lost movement does not matter: the next one follows.
        sender.QueueUnreliable(bunches.MovementBunch(thing, link.Channel), UnreliableContent.MissileFrame);
        return link with { Shown = link.Shown with { MovedAt = now } };
    }

    /// <inheritdoc />
    /// <remarks>The game gives no reason for one that was disarmed: it only makes way for its item.</remarks>
    protected override void ShowEnd(RaidWorld raid, ReliableSender sender, RaidMine thing, Link link)
    {
        if (thing.Phase != MinePhase.Disarmed)
        {
            sender.Queue(raid.MineBunches.EndBunch(thing, link.Channel));
        }
    }
}
