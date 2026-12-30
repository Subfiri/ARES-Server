using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>What a raider does at the power cores of the Frigate.</summary>
/// <param name="Raises">Whether they are at a control of the core that raiders raise, not at the shell of a shield.</param>
/// <param name="Index">Index of the control or of the shield.</param>
internal readonly record struct FrigateCoreUse(bool Raises, int Index);

/// <summary>
/// The power cores of the raid's Frigate and their relay as one player sees them, while their client has the ship's level, and
/// what the player does there (<see cref="DeviceHold{TDevice}"/>): they hold a shield until its shell turns aside, or stay at a
/// control until the core rises (<see cref="FrigateRisingCoreState"/>). How all of it looks, the client learns from the round's
/// own actor (<see cref="PlayerFrigate"/>).
/// </summary>
/// <param name="channels">The channels of the cores and the relay; none in a raid without the ship.</param>
internal sealed class PlayerFrigateCores(ChannelRange channels) : ITimedFamily, IHeldDevices<FrigateCoreUse>
{
    private PlacedDeviceChannels<FrigatePowerView> _devices = new(channels);
    private DeviceHold<FrigateCoreUse> _hold = new();

    /// <summary>Cores and relays this client has.</summary>
    public int Ready => _devices.Ready;

    /// <summary>Shields this player breached.</summary>
    public int Breached { get; private set; }

    /// <summary>Breaches and controls this player broke off, or that something else ended.</summary>
    public int Cancelled => _hold.Cancelled;

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _hold.Running;

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerFrigateCores copy = (PlayerFrigateCores)MemberwiseClone();
        copy._devices = _devices.Copy();
        copy._hold = _hold.Copy();
        return copy;
    }

    /// <inheritdoc />
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => _devices.Failed(channel);

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (Find(player, request.Target) is not { } use)
        {
            return false;
        }

        if (!repeated && (request.Request & PendulumInput.PressRequest) != 0 && !player.InteractionRunning && Usable(player, request.Target))
        {
            _hold.Start(player, this, use, request, now);
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) =>
        player.Phase == DeliveryPhase.Possessed && Find(player, target) is { } use && Named(player, use) && player.Raid.Frigate!.Devices is { } devices
        && (Holds(devices, player, use) || (use.Raises ? devices.ControlFree(use.Index) : devices.Breachable(use.Index)));

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (Find(player, target) is not { } use)
        {
            return null;
        }

        FrigateDeviceStates devices = player.Raid.Frigate!.Devices!;
        return (use.Raises ? devices.Controls[use.Index] : devices.Breaches[use.Index]) is { } place
            ? PromptReach.Of(place, InteractionMovementParameters.StationaryPromptDistance)
            : null;
    }

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => Find(player, target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool NeedsFreeHands(IPlayerChannelsContext player, ulong target) => Knows(player, target);

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) =>
        Find(player, target) is { } use && Named(player, use);

    /// <inheritdoc />
    public void FollowInput(IPlayerChannelsContext player, double now) => _hold.Follow(player, this, now);

    /// <inheritdoc />
    public void Release(IPlayerChannelsContext player) => _hold.LetGo(player, this);

    /// <inheritdoc />
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now) => _hold.LetGo(player, this);

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (player.Raid is not { Frigate: { EntersAt: not null, Devices: { } devices } frigate, FrigateCatalog: { } catalog })
        {
            return;
        }

        bool present = player.LevelVisible(frigate.LevelPackage);
        for (int device = 0; device < catalog.Count; device++)
        {
            _devices.Service(sender, catalog, device, catalog.View(devices, device), present, player.PlacedLevelNames);
        }
    }

    /// <inheritdoc />
    BunkerInteraction IHeldDevices<FrigateCoreUse>.Interaction(IPlayerChannelsContext player, FrigateCoreUse device)
    {
        FrigateDevices design = player.Raid.Frigate!.Devices!.Design;
        if (device.Raises)
        {
            return design.RisingCore!.Controls[device.Index].Interaction;
        }

        BunkerInteraction interaction = design.Shields[device.Index].Breach!.Interaction;
        return interaction with { HoldSeconds = SkilledCharacter.BreachSeconds(player.Member.Skills, interaction.HoldSeconds) };
    }

    /// <inheritdoc />
    /// <remarks>Clients ask for it at a shield only.</remarks>
    bool IHeldDevices<FrigateCoreUse>.DrawsTool() => true;

    /// <inheritdoc />
    bool IHeldDevices<FrigateCoreUse>.TryHold(IPlayerChannelsContext player, FrigateCoreUse device, double world)
    {
        FrigateDeviceStates devices = player.Raid.Frigate!.Devices!;
        BunkerInteraction interaction = ((IHeldDevices<FrigateCoreUse>)this).Interaction(player, device);
        return device.Raises
            ? devices.TryRaise(device.Index, player.Member.Id, interaction.HoldStartsAt(world))
            : devices.TryBreach(device.Index, player.Member.Id, interaction.EndsAt(world));
    }

    /// <inheritdoc />
    bool IHeldDevices<FrigateCoreUse>.Holds(IPlayerChannelsContext player, FrigateCoreUse device) => Holds(player.Raid.Frigate!.Devices!, player, device);

    /// <inheritdoc />
    void IHeldDevices<FrigateCoreUse>.LetGo(IPlayerChannelsContext player) => player.Raid.Frigate!.Devices!.Release(player.Member.Id);

    /// <inheritdoc />
    /// <remarks>
    /// A shield that was destroyed before its shell gave way ends the breach without success. A raider at a control is only let
    /// go because the core rises.
    /// </remarks>
    bool IHeldDevices<FrigateCoreUse>.Ended(IPlayerChannelsContext player, FrigateCoreUse device, uint frame)
    {
        FrigateDeviceStates devices = player.Raid.Frigate!.Devices!;
        if (device.Raises)
        {
            return devices.RisingCore!.RaisedAt is not null;
        }

        if (!devices.Shield(device.Index).Breached)
        {
            return false;
        }

        Breached++;
        return true;
    }

    // Whether this client has the names of what it takes.
    private bool Named(IPlayerChannelsContext player, FrigateCoreUse use) =>
        player.Raid.FrigateCatalog is { } catalog && _devices.Has(use.Raises ? catalog.ControlsOwner : catalog.Owner(use.Index));

    private static bool Holds(FrigateDeviceStates devices, IPlayerChannelsContext player, FrigateCoreUse use) =>
        use.Raises ? devices.RisingCore!.Holds(use.Index, player.Member.Id) : devices.Holds(use.Index, player.Member.Id);

    private static FrigateCoreUse? Find(IPlayerChannelsContext player, ulong interaction)
    {
        if (player.Raid is not { Frigate.Devices: not null, FrigateCatalog: { } catalog })
        {
            return null;
        }

        return catalog.FindControl(interaction) is { } control ? new FrigateCoreUse(true, control)
            : catalog.FindBreach(interaction) is { } shield ? new FrigateCoreUse(false, shield)
            : null;
    }
}
