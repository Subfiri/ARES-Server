using Ares.Raid.Transport;
using Ares.Raid.World.Loot;
using Ares.Raid.World.Movement;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// The buried loot as one player finds it and digs it up. Their metal detector shows how near the nearest of it is while it is
/// on, and lets them dig up what it found; digging is a hold that ends when they move and goes on from there next time. The
/// containers themselves come with the others (<see cref="PlayerLoot"/>).
/// </summary>
internal sealed class PlayerDigs : ITimedFamily, IHeldDevices<int>
{
    private DeviceHold<int> _hold = new();

    /// <summary>Containers this player dug up.</summary>
    public int DugUp { get; private set; }

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerDigs copy = (PlayerDigs)MemberwiseClone();
        copy._hold = _hold.Copy();
        return copy;
    }

    /// <inheritdoc />
    /// <remarks>It has no channels.</remarks>
    public bool ChannelFailed(IPlayerChannelsContext player, int channel) => false;

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (Find(player, request.Target) is not { } container)
        {
            return false;
        }

        if (!repeated && (request.Request & PendulumInput.PressRequest) != 0 && Usable(player, request.Target))
        {
            _hold.Start(player, this, container.Index, request, now);
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target) =>
        player.Phase == DeliveryPhase.Possessed && !_hold.Running && Find(player, target) is { } container && player.HasLoot(container.Index)
        && player.Raid.Buried.MayDig(container.Index, player.Member.Id);

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target) =>
        Find(player, target) is { } container ? PromptReach.Of(container.DigPrompt, InteractionMovementParameters.StationaryPromptDistance) : null;

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => Find(player, target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool NeedsFreeHands(IPlayerChannelsContext player, ulong target) => Knows(player, target);

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) => Find(player, target) is { } container && player.HasLoot(container.Index);

    /// <inheritdoc />
    public bool HoldsFrames(IPlayerChannelsContext player) => _hold.Running;

    /// <inheritdoc />
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now) => _hold.LetGo(player, this);

    /// <inheritdoc />
    public void Release(IPlayerChannelsContext player) => _hold.LetGo(player, this);

    /// <inheritdoc />
    public void FollowInput(IPlayerChannelsContext player, double now) => _hold.Follow(player, this, now);

    BunkerInteraction IHeldDevices<int>.Interaction(IPlayerChannelsContext player, int device) => player.Raid.Buried.Digging(device);

    bool IHeldDevices<int>.TryHold(IPlayerChannelsContext player, int device, double world) =>
        player.Raid.Buried.TryDig(device, player.Member.Id, player.Raid.Buried.Digging(device).HoldStartsAt(world));

    bool IHeldDevices<int>.Holds(IPlayerChannelsContext player, int device) => player.Raid.Buried.Digs(device, player.Member.Id);

    void IHeldDevices<int>.LetGo(IPlayerChannelsContext player) => player.Raid.Buried.ReleaseAll(player.Member.Id, player.Raid.WorldSeconds(player.Raid.Clock()));

    bool IHeldDevices<int>.Ended(IPlayerChannelsContext player, int device, uint frame)
    {
        DugUp++;
        return true;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (player.Raid.Loot.Buried.Count == 0)
        {
            return;
        }

        Detect(player);
        AllowDigging(player, sender);
    }

    // Shows on the detector that is on what it finds.
    private static void Detect(IPlayerChannelsContext player)
    {
        if (player.Member.Weapons.DetectorOn is not { } detector || player.Member.Vitals.Status != PlayerStateStatus.Alive || player.InputPosition is not { } feet)
        {
            player.Member.Weapons.ShowDetection(default);
            return;
        }

        BuriedLootStates buried = player.Raid.Buried;
        Detection found = buried.Detect(detector, feet, player.InputYaw ?? 0);
        player.Member.Weapons.ShowDetection(detector.FindsDirection ? found : found with { Direction = 0 });
        if (found is { Amount: >= 1, Container: { } container })
        {
            buried.Find(container, player.Member.Id);
        }
    }

    // The client offers to dig only to a character that may, by the interactions listed for it. It has to have those first.
    private static void AllowDigging(IPlayerChannelsContext player, ReliableSender sender)
    {
        RaidWorld raid = player.Raid;
        ulong[] found = [.. raid.Buried.FoundBy(player.Member.Id).Where(player.HasLoot).Order().Select(index => raid.Loot.Containers[index].DigInteraction)];
        if (found.SequenceEqual(player.Access.Found))
        {
            return;
        }

        player.ExportInteractor(sender);
        if (player.InteractorExported)
        {
            player.ShowAccess(sender, player.Access with { Found = found });
        }
    }

    private static LootContainer? Find(IPlayerChannelsContext player, ulong target) => player.Raid.Loot.ByDigInteraction(target);
}
