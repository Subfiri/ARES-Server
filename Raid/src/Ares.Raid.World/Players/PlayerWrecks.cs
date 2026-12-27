using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Movement;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Players;

/// <summary>
/// One player's use of the wrecks of ARCs of one kind of place: they pry one open and search it like a loot container
/// (<see cref="ContainerSearch{TTarget}"/>), after the breach of its hatch when it has one. How the client gets the wrecks is up
/// to the families below this.
/// </summary>
internal abstract class PlayerWrecks : ILootingFamily, ISearchedContainers<(int Husk, int Container)>
{
    // Tells the containers of one wreck from the next one's; no wreck has as many.
    private const int ContainersPerHusk = 16;

    private ContainerSearch<(int Husk, int Container)> _search = new();

    // The wreck this player breaches, and the input frame of the press.
    private (int Husk, uint Press)? _breach;
    private int _cancelledBreaches;

    /// <summary>Wrecks whose state this client has.</summary>
    public abstract int Ready { get; }

    /// <summary>Hatches this player breached.</summary>
    public int Breached { get; private set; }

    /// <summary>Containers this player was the first to look into.</summary>
    public int Opened { get; private set; }

    /// <summary>Breaches and searches this player broke off, or that had no room for what is inside.</summary>
    public int Cancelled => _cancelledBreaches + _search.Cancelled;

    /// <inheritdoc />
    /// <remarks>While the player breaches a wreck, or searches it before it opens.</remarks>
    public bool HoldsFrames(IPlayerChannelsContext player) => _breach is not null || _search.Searching;

    /// <inheritdoc />
    public IPlayerFamily Copy()
    {
        PlayerWrecks copy = (PlayerWrecks)MemberwiseClone();
        copy._search = _search.Copy();
        copy.CopyChannels();
        return copy;
    }

    /// <inheritdoc />
    public abstract bool ChannelFailed(IPlayerChannelsContext player, int channel);

    /// <inheritdoc />
    public bool ClosesMenu(IPlayerChannelsContext player, InteractionRequest request) => _search.ClosesMenu(request);

    /// <inheritdoc />
    public bool TryHandle(IPlayerChannelsContext player, InteractionRequest request, bool repeated, double now)
    {
        if (Find(player, request.Target) is not { } found)
        {
            return false;
        }

        if (repeated || (request.Request & PendulumInput.PressRequest) == 0 || _breach is not null || _search.Busy || !Usable(player, request.Target))
        {
            return true;
        }

        if (found.Container is { } container)
        {
            _search.Press(player, (found.Husk, container), request);
        }
        else
        {
            Breach(player, found, request, now);
        }

        return true;
    }

    /// <inheritdoc />
    public bool Usable(IPlayerChannelsContext player, ulong target)
    {
        if (Find(player, target) is not { } found || !Has(player, found.Husk))
        {
            return false;
        }

        HuskState state = States(player.Raid)!.Get(found.Husk);
        return found.Container is { } container
            ? _search.Has((found.Husk, container)) || (state.Searchable && state.Containers[container].Shared.Player is null)
            : _breach?.Husk == found.Husk || state is { Locked: false, Searchable: false, Hold: null };
    }

    /// <inheritdoc />
    public PromptReach? ReachOf(IPlayerChannelsContext player, ulong target)
    {
        ArgumentNullException.ThrowIfNull(player);
        return Find(player, target) is { } found && Place(player, found) is { } place ? PromptReach.Of(place.Location, InteractionMovementParameters.StationaryPromptDistance) : null;
    }

    /// <inheritdoc />
    public bool Knows(IPlayerChannelsContext player, ulong target) => Find(player, target) is not null;

    /// <inheritdoc />
    public bool UsableWhileDowned(IPlayerChannelsContext player, ulong target) => false;

    /// <inheritdoc />
    public bool NeedsFreeHands(IPlayerChannelsContext player, ulong target) => Knows(player, target);

    /// <inheritdoc />
    public bool ShowsOthersUsing(IPlayerChannelsContext player, ulong target) => Find(player, target) is { } found && Has(player, found.Husk);

    /// <inheritdoc />
    /// <remarks>Also ends the player's breach once it is through; the search sees to itself.</remarks>
    public void FollowInput(IPlayerChannelsContext player, double now)
    {
        if (_breach is not { } breach || States(player.Raid) is not { } husks)
        {
            return;
        }

        if (!Breaching(husks, player.Member.Id, breach.Husk))
        {
            _breach = null;
            Through(player, breach.Husk, now);
            player.HoldFrames(now + PlayerChannels.BreachEndingSeconds);
            player.ShownInteractionEvent(LastInteractionEvent.Succeeded);
        }
        else if (player.MovedSince(breach.Press))
        {
            LetGo(player);
            _cancelledBreaches++;
        }
    }

    /// <inheritdoc />
    public void Release(IPlayerChannelsContext player)
    {
        LetGo(player);
        _search.LetGo(player, this);
    }

    /// <inheritdoc />
    public InterruptionOutcome Interrupt(IPlayerChannelsContext player, ReliableSender sender, Interruption cause, double now)
    {
        if (LetGo(player) is { } outcome)
        {
            return outcome;
        }

        if (!_search.LetGo(player, this))
        {
            return InterruptionOutcome.Nothing;
        }

        player.ShownInteractionEvent(LastInteractionEvent.Failed);
        return InterruptionOutcome.Failed;
    }

    /// <inheritdoc />
    public void Service(IPlayerChannelsContext player, ReliableSender sender, double now)
    {
        if (States(player.Raid) is not { } husks)
        {
            return;
        }

        _search.Service(player, sender, this, now);
        for (int husk = 0; husk < husks.Count; husk++)
        {
            Show(player, sender, husk, View(husks, husk));
        }
    }

    /// <inheritdoc />
    SearchedContainer ISearchedContainers<(int Husk, int Container)>.Describe(IPlayerChannelsContext player, (int Husk, int Container) target)
    {
        HuskStates husks = States(player.Raid)!;
        IWreckNames names = Names(player.Raid)!;
        (BeaconContainer container, bool holdsEverySearch) = husks.Model(target.Husk).Containers[target.Container];
        HuskContainerState state = husks.Get(target.Husk).Containers[target.Container];
        HuskPlace place = husks.Design(target.Husk).Searches[target.Container];
        bool opened = state.Shared.OpenedAt is not null;
        double? hold = container.HoldSeconds > 0 && (!opened || holdsEverySearch)
            ? Math.Max(0, SkilledCharacter.BreachSeconds(player.Member.Skills, container.HoldSeconds) - state.KeptSeconds)
            : null;
        return new SearchedContainer((target.Husk * ContainersPerHusk) + target.Container, names.Interaction(new HuskTarget(target.Husk, target.Container)), place.Location, container.Location,
            place.Yaw, container.AlignmentSeconds, hold, container.EquipsRaiderTool, container.AnimationContainer, names.Animation(container.AnimationContainer), opened,
            container.LootType, container.Interactions);
    }

    /// <inheritdoc />
    IReadOnlyList<ContainerItem?> ISearchedContainers<(int Husk, int Container)>.Items(IPlayerChannelsContext player, (int Husk, int Container) target) =>
        States(player.Raid)!.Items(target.Husk, target.Container);

    /// <inheritdoc />
    bool ISearchedContainers<(int Husk, int Container)>.TryHold(IPlayerChannelsContext player, (int Husk, int Container) target, double holdStartsAt, double world) =>
        States(player.Raid)!.TrySearch(target.Husk, target.Container, player.Member.Id, holdStartsAt, player.Member.LootReveal.Volume);

    /// <inheritdoc />
    void ISearchedContainers<(int Husk, int Container)>.Open(IPlayerChannelsContext player, (int Husk, int Container) target, double world)
    {
        HuskStates husks = States(player.Raid)!;
        bool first = husks.Get(target.Husk).Containers[target.Container].Shared.OpenedAt is null;
        husks.Open(target.Husk, target.Container, world);
        if (!first)
        {
            return;
        }

        Opened++;
        if (husks.Model(target.Husk).Containers[target.Container].Container is { EquipsRaiderTool: true, HoldSeconds: > 0, BreachItems: { } list })
        {
            GiveItems(player, list, player.Raid.Clock());
        }
    }

    /// <inheritdoc />
    void ISearchedContainers<(int Husk, int Container)>.Store(IPlayerChannelsContext player, (int Husk, int Container) target, IReadOnlyList<ContainerItem?> items) =>
        States(player.Raid)!.Store(target.Husk, target.Container, items);

    /// <inheritdoc />
    void ISearchedContainers<(int Husk, int Container)>.SetSound(IPlayerChannelsContext player, (int Husk, int Container) target, ItemContainerSoundState sound) =>
        States(player.Raid)!.SetSound(target.Husk, target.Container, sound);

    /// <inheritdoc />
    void ISearchedContainers<(int Husk, int Container)>.Release(IPlayerChannelsContext player, (int Husk, int Container) target, double world) =>
        States(player.Raid)!.Release(target.Husk, target.Container, player.Member.Id, world);

    /// <inheritdoc />
    void ISearchedContainers<(int Husk, int Container)>.Show(IPlayerChannelsContext player, ReliableSender sender, (int Husk, int Container) target) =>
        Show(player, sender, target.Husk, View(States(player.Raid)!, target.Husk));

    /// <summary>What raiders did with the wrecks.</summary>
    /// <param name="raid">The raid.</param>
    /// <returns>The states, or null in a raid without any of these wrecks.</returns>
    protected abstract HuskStates? States(RaidWorld raid);

    /// <summary>The ids of the wrecks.</summary>
    /// <param name="raid">The raid.</param>
    /// <returns>The ids, or null in a raid without any of these wrecks.</returns>
    protected abstract IWreckNames? Names(RaidWorld raid);

    /// <summary>Whether the client has a wreck and can use it.</summary>
    /// <param name="player">The player.</param>
    /// <param name="husk">Wreck index.</param>
    /// <returns>True while it has.</returns>
    protected abstract bool Has(IPlayerChannelsContext player, int husk);

    /// <summary>Gives the client a wreck as it is now, if it should have it.</summary>
    /// <param name="player">The player.</param>
    /// <param name="sender">The connection's sender.</param>
    /// <param name="husk">Wreck index.</param>
    /// <param name="view">The wreck as the player sees it.</param>
    protected abstract void Show(IPlayerChannelsContext player, ReliableSender sender, int husk, HuskView view);

    /// <summary>Gives a new copy of the family channels of its own.</summary>
    protected abstract void CopyChannels();

    private static bool Breaching(HuskStates husks, long player, int husk) => husks.Get(husk).Hold is { } hold && hold.Player == player;

    private static void GiveItems(IPlayerChannelsContext player, string list, double now) =>
        PlayerBreaches.GiveItems(player, player.Raid.GameData.Data.Loot.FindBreachItemList(list), now);

    private HuskView View(HuskStates husks, int husk) =>
        _search.Opened is { } opened && opened.Target.Husk == husk ? new HuskView(husks.Get(husk), opened.Target.Container, opened.ItemContainer) : new HuskView(husks.Get(husk));

    private HuskTarget? Find(IPlayerChannelsContext player, ulong interaction) =>
        States(player.Raid) is null ? null : Names(player.Raid)?.Find(interaction);

    // Where the player uses a wreck; null for the hatch of one that has none to breach.
    private HuskPlace? Place(IPlayerChannelsContext player, HuskTarget target)
    {
        Husk design = States(player.Raid)!.Design(target.Husk);
        return target.Container is { } container ? design.Searches[container] : design.Breach;
    }

    // Starts to breach a hatch, once the raider tool is drawn and the character lined up.
    private void Breach(IPlayerChannelsContext player, HuskTarget target, InteractionRequest request, double now)
    {
        RaidWorld raid = player.Raid;
        HuskStates husks = States(raid)!;
        if (husks.Model(target.Husk).Breach is not { Interaction: var interaction } || Place(player, target) is not { } place)
        {
            return;
        }

        double draw = (request.Request & PendulumInput.EquipToolRequestFlag) != 0 ? PlayerLoot.ToolDrawSeconds(raid.GameData.Items, player.Member.Weapons) : 0;
        double requested = raid.WorldSeconds(now) + draw;
        double hold = SkilledCharacter.BreachSeconds(player.Member.Skills, interaction.HoldSeconds);
        if (player.InteractionRunning || !husks.TryBreach(target.Husk, player.Member.Id, interaction.HoldStartsAt(requested), hold))
        {
            return;
        }

        _breach = (target.Husk, request.Frame);
        player.Member.Weapons.InteractionBlocksReload(request.Frame);
        player.ShowInteraction(new PawnInteraction(request.Target, LastInteractionEvent.AlignmentStarted, requested, requested, interaction.HoldStartsAt(requested), 0,
            Animation: Names(raid)!.Animation(interaction.AnimationContainer), Immobilizes: true), null,
            InteractNodeSource.Of(raid.GameData.Data, interaction.AnimationContainer, place.Location, place.Yaw * Math.PI / 180, interaction.AlignmentSeconds,
                Math.Max(0, hold - husks.Get(target.Husk).KeptSeconds), restages: false));
    }

    // The player lets go of the hatch they breach, unless they were through already; null when they breach none.
    private InterruptionOutcome? LetGo(IPlayerChannelsContext player)
    {
        if (_breach is not { } breach || States(player.Raid) is not { } husks)
        {
            return null;
        }

        _breach = null;
        double now = player.Raid.Clock();
        bool unfinished = Breaching(husks, player.Member.Id, breach.Husk);
        if (unfinished)
        {
            husks.ReleaseBreach(breach.Husk, player.Member.Id, player.Raid.WorldSeconds(now));
        }
        else
        {
            Through(player, breach.Husk, now);
        }

        player.ShownInteractionEvent(unfinished ? LastInteractionEvent.Failed : LastInteractionEvent.Succeeded);
        return unfinished ? InterruptionOutcome.Failed : InterruptionOutcome.Nothing;
    }

    // The player is through a hatch, which gives a raider with the skill for it some items.
    private void Through(IPlayerChannelsContext player, int husk, double now)
    {
        Breached++;
        if (States(player.Raid)!.Model(husk).Breach?.BreachItems is { } list)
        {
            GiveItems(player, list, now);
        }
    }
}
