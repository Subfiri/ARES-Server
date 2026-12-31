using Ares.Raid.World.Movement;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// Things in the raid that players use with a press or a hold. The raid has a player at a console, a switch or a drop box and
/// ends the use itself once its time is over. A mine that a player disarms is theirs alone too, but only their input ends the use.
/// </summary>
/// <typeparam name="TDevice">What names a device, and what the player does with it if there is more than one thing to do.</typeparam>
internal interface IHeldDevices<in TDevice>
    where TDevice : struct
{
    /// <summary>What the character does while its player uses a device.</summary>
    /// <param name="player">The player.</param>
    /// <param name="device">The device.</param>
    /// <returns>The interaction.</returns>
    BunkerInteraction Interaction(IPlayerChannelsContext player, TDevice device);

    /// <summary>Whether the character takes its raider tool in hand first, when its client says it does not have it there.</summary>
    /// <returns>Always false for devices that need no tool.</returns>
    bool DrawsTool() => false;

    /// <summary>The player starts to use a device. Most are theirs alone until they are done.</summary>
    /// <param name="player">The player.</param>
    /// <param name="device">The device.</param>
    /// <param name="world">Server world time, once the character has its raider tool in hand if it has to draw it.</param>
    /// <returns>False when they can't, for example because someone else has it.</returns>
    bool TryHold(IPlayerChannelsContext player, TDevice device, double world);

    /// <summary>Whether the player's use of a device can still go on: it has neither succeeded nor failed yet.</summary>
    /// <param name="player">The player.</param>
    /// <param name="device">The device.</param>
    /// <returns>True while it goes on.</returns>
    bool Holds(IPlayerChannelsContext player, TDevice device);

    /// <summary>
    /// Whether a use that the raid does not end itself has lasted long enough to end now. It ends only with the player's input,
    /// so a player who moved before then has not done it.
    /// </summary>
    /// <returns>Always false for devices whose uses the raid ends.</returns>
    bool Lasted() => false;

    /// <summary>The player lets go of the device they use before their use of it succeeded: others can use it.</summary>
    /// <param name="player">The player.</param>
    void LetGo(IPlayerChannelsContext player);

    /// <summary>
    /// The player's use of a device is over, because the raid ended it or because it has lasted long enough. Does what is left to
    /// do then: counts it, gives the player what they get for it, or disarms the mine.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="device">The device.</param>
    /// <param name="frame">Newest input frame of the use.</param>
    /// <returns>Whether it succeeded.</returns>
    bool Ended(IPlayerChannelsContext player, TDevice device, uint frame);
}

/// <summary>
/// One player's use of such devices, one at a time. A press starts it, and it ends once its time is over. Until then moving
/// stops it, unless the interaction has no hold: that one runs to its end, whether the player moves or not.
/// </summary>
/// <typeparam name="TDevice">What names a device.</typeparam>
internal sealed class DeviceHold<TDevice>
    where TDevice : struct
{
    // The device, the input frame of the press, and the newest one of the use.
    private (TDevice Device, uint Press, uint Newest)? _hold;

    /// <summary>Whether the player uses a device now.</summary>
    public bool Running => _hold is not null;

    /// <summary>Uses that ended before they succeeded because the player moved or was stopped.</summary>
    public int Cancelled { get; private set; }

    /// <summary>A copy that changes apart from this one.</summary>
    /// <returns>The copy.</returns>
    public DeviceHold<TDevice> Copy() => (DeviceHold<TDevice>)MemberwiseClone();

    /// <summary>Starts the use of a device from its press, unless the player can't have it.</summary>
    /// <param name="player">The player.</param>
    /// <param name="devices">The devices.</param>
    /// <param name="device">The pressed one.</param>
    /// <param name="request">The press.</param>
    /// <param name="now">Raid clock.</param>
    public void Start(IPlayerChannelsContext player, IHeldDevices<TDevice> devices, TDevice device, InteractionRequest request, double now)
    {
        double draw = devices.DrawsTool() && (request.Request & PendulumInput.EquipToolRequestFlag) != 0
            ? PlayerLoot.ToolDrawSeconds(player.Raid.GameData.Items, player.Member.Weapons)
            : 0;
        double at = player.Raid.WorldSeconds(now) + draw;
        if (Running || !devices.TryHold(player, device, at))
        {
            return;
        }

        _hold = (device, request.Frame, request.Frame);
        BunkerInteraction interaction = devices.Interaction(player, device);
        bool press = interaction.IsPress;
        double hold = interaction.GoesOn ? double.PositiveInfinity : interaction.HoldSeconds;
        player.Member.Weapons.InteractionBlocksReload(request.Frame);
        player.ShowInteraction(new PawnInteraction(request.Target, LastInteractionEvent.AlignmentStarted, at, at, interaction.HoldStartsAt(at), 0, Immobilizes: true),
            press ? interaction.EndsAt(at) : null,
            InteractNodeSource.Of(player.Raid.GameData.Data, interaction.AnimationContainer, null, 0, interaction.AlignmentSeconds, press ? 0 : hold, restages: false));
        if (press)
        {
            player.ExtendFrameHold(now + interaction.EndsAt(0) + PlayerChannels.BreachEndingSeconds);
        }
    }

    /// <summary>Follows the player's input: ends the use once it is over, or once the player moved.</summary>
    /// <param name="player">The player.</param>
    /// <param name="devices">The devices.</param>
    /// <param name="now">Raid clock.</param>
    public void Follow(IPlayerChannelsContext player, IHeldDevices<TDevice> devices, double now)
    {
        if (_hold is not { } hold)
        {
            return;
        }

        // What the raid ended has happened, whatever the player did since. Anything else a movement still stops, even one that
        // arrives late: after the use has lasted long enough.
        bool press = devices.Interaction(player, hold.Device).IsPress;
        bool goesOn = devices.Holds(player, hold.Device);
        if (goesOn && !press && player.MovedSince(hold.Press))
        {
            LetGo(player, devices);
        }
        else if (!goesOn || devices.Lasted())
        {
            _hold = null;
            if (!devices.Ended(player, hold.Device, hold.Newest))
            {
                player.ShownInteractionEvent(LastInteractionEvent.Failed);
            }
            else if (!press)
            {
                // The character ends a press by itself.
                player.HoldFrames(now + PlayerChannels.BreachEndingSeconds);
                player.ShownInteractionEvent(LastInteractionEvent.Succeeded);
            }
        }
        else
        {
            _hold = hold with { Newest = Math.Max(hold.Newest, player.InputFrame ?? hold.Newest) };
        }
    }

    /// <summary>The player lets go of what they use. A use that had just succeeded ends as such.</summary>
    /// <param name="player">The player.</param>
    /// <param name="devices">The devices.</param>
    /// <returns>What became of it.</returns>
    public InterruptionOutcome LetGo(IPlayerChannelsContext player, IHeldDevices<TDevice> devices)
    {
        if (_hold is not { } hold)
        {
            return InterruptionOutcome.Nothing;
        }

        _hold = null;
        bool succeeded = false;
        if (devices.Holds(player, hold.Device))
        {
            devices.LetGo(player);
            Cancelled++;
        }
        else
        {
            succeeded = devices.Ended(player, hold.Device, hold.Newest);
        }

        player.ShownInteractionEvent(succeeded ? LastInteractionEvent.Succeeded : LastInteractionEvent.Failed);
        return succeeded ? InterruptionOutcome.Nothing : InterruptionOutcome.Failed;
    }
}
