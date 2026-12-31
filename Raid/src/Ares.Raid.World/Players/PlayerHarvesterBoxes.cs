using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The boxes for power cells in a Harvester as one player sees them while the client has their level, and the player's use of
/// one: they open its hatch, or put the cell they carry into it.
/// </summary>
internal sealed class PlayerHarvesterBoxes : ITimedFamily, IHeldDevices<(int Box, HarvesterBoxUse Use)>
{
    private PlacedDeviceChannels<HarvesterBoxView> _boxes;
    private DeviceHold<(int Box, HarvesterBoxUse Use)> _hold = new();

    /// <summary>Creates the boxes of a connection that has none of them yet.</summary>
    /// <param name="channels">The channels of the boxes; none in a raid without a Harvester.</param>
    public PlayerHarvesterBoxes(ChannelRange channels) => _boxes = new PlacedDeviceChannels<HarvesterBoxView>(channels);

    /// <summary>Boxes whose state this client has.</summary>
    public int Ready => _boxes.Ready;

    /// <summary>Hatches this player opened.</summary>
    public int Opened { get; private set; }

    /// <summary>Power cells this player put into a box.</summary>
    public int Loaded { get; private set; }

    /// <summary>Uses of an open box refused because the player carried no power cell.</summary>
    public int EmptyHands { get; private set; }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerHarvesterBoxes copy = (PlayerHarvesterBoxes)MemberwiseClone();
        copy._boxes = _boxes.Copy();
        copy._hold = _hold.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => _boxes.Failed(channel);

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (Find(player, request.Target) is not { } found)
        {
            return false;
        }

        if (repeated || (request.Request & PendulumInput.PressRequest) == 0 || !Usable(player, request.Target))
        {
            return true;
        }

        if (found.Use == HarvesterBoxUse.Drop && !player.Raid.CarriesCell(player.Member.Id, found.Box))
        {
            EmptyHands++;
        }
        else
        {
            _hold.Start(player, this, found, request, now);
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) =>
        player.Phase == DeliveryPhase.Possessed && !_hold.Running && Find(player, target) is { } found && _boxes.Has(found.Box)
        && player.Raid.HarvesterCore!.Box(found.Box) is { Hold: null } box && box.Interaction(found.Use) == CurrentInteractionState.Idle;

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target)
    {
        ArgumentNullException.ThrowIfNull(player);
        return Find(player, target) is { } found
            ? PromptReach.Of(player.Raid.HarvesterCore!.Design(found.Box).Location(found.Use), InteractionMovementParameters.StationaryPromptDistance)
            : null;
    }

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => Find(player, target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _hold.Running;

    /// <inheritdoc />
    public void FollowInput(IPlayerChannelsContext player, double now) => _hold.Follow(player, this, now);

    /// <inheritdoc />
    /// <remarks>A player who is stopped at an open box keeps the cell, as far as what stopped them lets them.</remarks>
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now) => _hold.LetGo(player, this);

    /// <inheritdoc />
    public void Release(IPlayerChannelsContext player) => _hold.LetGo(player, this);

    BunkerInteraction IHeldDevices<(int Box, HarvesterBoxUse Use)>.Interaction(IPlayerChannelsContext player, (int Box, HarvesterBoxUse Use) device) =>
        player.Raid.HarvesterCore!.Design(device.Box).Interaction(device.Use);

    bool IHeldDevices<(int Box, HarvesterBoxUse Use)>.TryHold(IPlayerChannelsContext player, (int Box, HarvesterBoxUse Use) device, double world) =>
        player.Raid.HarvesterCore!.Hold(device.Box, device.Use, player.Member.Id, world);

    bool IHeldDevices<(int Box, HarvesterBoxUse Use)>.Holds(IPlayerChannelsContext player, (int Box, HarvesterBoxUse Use) device) =>
        player.Raid.HarvesterCore!.Box(device.Box).Hold?.Player == player.Member.Id;

    void IHeldDevices<(int Box, HarvesterBoxUse Use)>.LetGo(IPlayerChannelsContext player) => player.Raid.HarvesterCore!.Release(player.Member.Id);

    // A box stays empty when the player held no cell any more, and somebody else may have loaded it since.
    bool IHeldDevices<(int Box, HarvesterBoxUse Use)>.Ended(IPlayerChannelsContext player, (int Box, HarvesterBoxUse Use) device, uint frame)
    {
        if (device.Use == HarvesterBoxUse.Hatch)
        {
            Opened++;
            player.Raid.Interacted(player.Member, player.Raid.CoreCatalogs!.Boxes.Interaction(device.Box, device.Use), [], first: true);
            return true;
        }

        if (player.Raid.HarvesterCore!.LoadedBy(device.Box) != player.Member.Id)
        {
            return false;
        }

        Loaded++;
        player.Raid.Interacted(player.Member, player.Raid.CoreCatalogs!.Boxes.Interaction(device.Box, device.Use), [GameNames.Interactions.PowerHarvesterCore], first: true);
        return true;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (player.Raid is not { HarvesterCore: { } core, CoreCatalogs.Boxes: { } catalog })
        {
            return;
        }

        bool present = player.LevelVisible(catalog.Cell);
        for (int box = 0; box < core.Boxes; box++)
        {
            _boxes.Service(sender, catalog, box, core.Box(box), present);
        }
    }

    private static (int Box, HarvesterBoxUse Use)? Find(IPlayerChannelsContext player, ulong interaction) =>
        player.Raid is { HarvesterCore: not null, CoreCatalogs.Boxes: { } catalog } ? catalog.Find(interaction) : null;
}
