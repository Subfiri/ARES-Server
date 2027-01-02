using Ares.Common.Game.Events;
using Ares.Common.Game.Expeditions;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Projects;
using Ares.Structs.Backend.Progression;

namespace Ares.Host.Services.Inventory;

/// <summary>
/// Where players are with the Expeditions: which caravan they build, when they can sign up and when they leave, and which buff they have. A
/// caravan is a project, so the live event it belongs to says whether there are Expeditions: by its dates, in which case players sign up during
/// the windows of the content; on, in which case they can sign up at any time and leave at once; or off.
/// </summary>
internal sealed class ExpeditionBook(ExpeditionContent content, ProjectContent projects, EventBook events)
{
    // The windows that are not the content's: the one that always runs, and one that ended before the game came out. Whoever leaves at once does so
    // with the second.
    private const long AlwaysOpen = ExpeditionContent.MaximumWindow + 1;
    private const long LongOver = ExpeditionContent.MaximumWindow + 2;
    private static readonly ExpeditionWindow s_longOver = new(LongOver, 1_735_689_600, 1_735_776_000);

    // The game takes the first one by start date that the player did not depart with.
    private readonly ProjectDefinition[] _caravans = projects.Enabled ? [.. projects.All.Where(project => project.IsExpedition).OrderBy(project => project.Description.StartDate)] : [];

    /// <summary>The buffs departures give, as the client gets them.</summary>
    internal ExpeditionsConfig Config { get; } =
        new([.. content.Buffs.Select((buff, index) => new ExpeditionRewardTier(index + 1, index + 1, buff.Effects))]);

    /// <summary>The windows at <paramref name="now"/>, in Unix seconds, as the client gets them; null while there are no Expeditions.</summary>
    internal IReadOnlyList<ExpeditionWindow>? Windows(long now)
    {
        if (_caravans.FirstOrDefault(caravan => IsOn(caravan, now)) is not { } open)
        {
            return null;
        }

        EventDates dates = events.Dates(open, now);
        return IsOnByHand(open) ? [s_longOver, new ExpeditionWindow(AlwaysOpen, dates.StartAt, dates.EndAt)]
            : [s_longOver, .. content.Windows.Select(window => new ExpeditionWindow(window.Id, window.StartAt, window.EndAt))];
    }

    /// <summary>Whether a project is an Expedition nobody can go on with at <paramref name="now"/>, which the client then hears nothing of.</summary>
    internal bool IsHidden(ProjectDefinition project, long now) => project.IsExpedition && !IsOn(project, now);

    /// <summary>
    /// The player's projects without the Expeditions that are hidden. While they are on by hand, whoever departed with every one starts over
    /// with the first.
    /// </summary>
    internal PlayerProjects? Shown(PlayerProjects? player, long now)
    {
        if (player is null)
        {
            return null;
        }

        HashSet<int> shown = StartsOver(player, now) ? [] : [.. Open(now).Select(caravan => caravan.Id)];
        return shown.Count == _caravans.Length ? player : player with { Projects = [.. player.Projects.Where(state => shown.Contains(state.ProjectId) || _caravans.All(caravan => caravan.Id != state.ProjectId))] };
    }

    /// <summary>The Expedition the player builds a caravan for at <paramref name="now"/>; null for none.</summary>
    internal ProjectDefinition? Current(PlayerProjects? player, long now)
    {
        PlayerProjects? shown = Shown(player, now);
        return Open(now).FirstOrDefault(caravan => shown?.Of(caravan.Id) is not { Departed: true });
    }

    /// <summary>Whether the player departed with every Expedition and can begin with the first again, which needs them to be on by hand.</summary>
    internal bool StartsOver(PlayerProjects player, long now) =>
        Open(now) is [_, ..] open && open.All(caravan => IsOnByHand(caravan) && player.Of(caravan.Id) is { Departed: true });

    /// <summary>Whether only the departure is left of a caravan.</summary>
    internal static bool IsBuilt(ProjectDefinition caravan, PlayerProjectState? state) =>
        state is { Completed: false } && ProjectBook.Step(caravan, state) == caravan.Steps[^1];

    /// <summary>The window the player can sign up in at <paramref name="now"/>; null while none is open. Nobody leaves twice with the same one.</summary>
    internal long? OpenWindow(PlayerExpeditions? player, ProjectDefinition caravan, long now) =>
        IsOnByHand(caravan) ? AlwaysOpen : content.Windows.FirstOrDefault(window => window.StartAt <= now && now < window.EndAt && window.Id != player?.DepartedWindow)?.Id;

    /// <summary>
    /// The Expedition the player signed up for; null when they did not, or what they signed up for is no longer there: the caravan, its window, or
    /// the always open one. Then they have to sign up again, as nobody may leave at another time than they were told.
    /// </summary>
    internal ProjectDefinition? SignedUp(PlayerInventory inventory, long now) =>
        inventory.Expeditions?.SignedUp is { } signed && Current(inventory.Projects, now) is { } caravan && caravan.Id == signed.ProjectId
            && IsBuilt(caravan, inventory.Projects?.Of(caravan.Id)) && (IsOnByHand(caravan) ? signed.WindowId == AlwaysOpen : Window(signed.WindowId) is not null) ? caravan : null;

    /// <summary>The Expedition that leaves with the player now, and when it departed; null when they did not sign up or its window still runs.</summary>
    internal (ProjectDefinition Caravan, long WindowId, long DepartedAt)? Leaving(PlayerInventory inventory, long now) =>
        SignedUp(inventory, now) is not { } caravan ? null
        : Window(inventory.Expeditions!.SignedUp!.WindowId) is not { } window ? (caravan, LongOver, now)
        : now >= window.EndAt ? (caravan, window.Id, window.EndAt) : null;

    /// <summary>The player after departing with a window: its id is kept when it is one of the content's.</summary>
    internal PlayerExpeditions Departed(PlayerExpeditions player, ProjectDefinition caravan, long windowId, long departedAt, int skillPoints) =>
        new(player.Departed + 1, TierAfter(player, caravan, departedAt), player.SkillPoints + skillPoints, departedAt) { DepartedWindow = Window(windowId)?.Id ?? 0 };

    /// <summary>What the client hears of the player's Expedition (<c>GET /v1/pioneer/expeditions</c>).</summary>
    internal ExpeditionStatus Status(PlayerInventory inventory, long now)
    {
        PlayerExpeditions player = inventory.Expeditions ?? PlayerExpeditions.None;
        ProjectDefinition? caravan = Current(inventory.Projects, now);
        PlayerProjectState? built = caravan is null ? null : Shown(inventory.Projects, now)?.Of(caravan.Id);
        (ProjectDefinition Caravan, long WindowId, long DepartedAt)? leaving = Leaving(inventory, now);
        string state = caravan is null ? ExpeditionStates.Unspecified
            : leaving is not null ? ExpeditionStates.Depart
            : SignedUp(inventory, now) is not null ? ExpeditionStates.Committed
            : built is null ? ExpeditionStates.NotStarted
            : IsBuilt(caravan, built) ? ExpeditionStates.Ready : ExpeditionStates.InProgress;
        long next = leaving?.DepartedAt ?? content.Windows.FirstOrDefault(window => now < window.EndAt)?.EndAt ?? now;
        return new ExpeditionStatus(state, player.Departed, BuffTier(player, now), TierAfter(player, caravan, next), leaving?.WindowId ?? 0);
    }

    // The buff the player has, by its number; zero for none. It lasts until the next Expedition departs without them.
    private int BuffTier(PlayerExpeditions player, long now) =>
        _caravans is [var first, ..] && IsByDates(first) && Later(player).Any(window => window.EndAt <= now) ? 0
            : Math.Min(player.Tier, content.Buffs.Count);

    /// <summary>The buff the player has; null for none.</summary>
    internal ExpeditionBuff? Buff(PlayerExpeditions? player, long now) => player is not null && BuffTier(player, now) is > 0 and var tier ? content.Buffs[tier - 1] : null;

    /// <summary>What the client hears of the player's buff (<c>GET /v1/pioneer/bonuses</c>).</summary>
    internal BonusesResponse Bonuses(PlayerExpeditions? player, long now) => new([],
        [.. (Buff(player, now)?.Effects ?? []).Select(effect => new PlayerBonusEffect("expedition-" + effect.Kind, effect.Kind, effect.Amount, IsPending: false, new BonusSource(BonusSource.Expedition, 0)))]);

    /// <summary>What the player's buff gives them in a raid.</summary>
    internal RaidBonuses InRaid(PlayerExpeditions? player, long now) => Buff(player, now) is { } buff ? new RaidBonuses(More(buff.Experience), More(buff.Repair)) : RaidBonuses.None;

    /// <summary>What a factor adds: 0.05 for 1.05, without what the two are off by as binary fractions.</summary>
    internal static double More(double factor) => Math.Round(Math.Max(0, factor - 1), 9);

    // The buff for a departure at that time: the next one unless another Expedition departed without the player since.
    private int TierAfter(PlayerExpeditions player, ProjectDefinition? caravan, long departsAt) =>
        Math.Min(content.Buffs.Count, 1 + (caravan is not null && IsByDates(caravan) && Later(player).Any(window => window.EndAt < departsAt) ? 0 : player.Tier));

    // The windows after the one the player departed with last, whose end an operator may have moved since.
    private IEnumerable<ExpeditionSeason> Later(PlayerExpeditions player) => content.Windows.Where(window => window.EndAt > player.DepartedAt && window.Id != player.DepartedWindow);

    private ProjectDefinition[] Open(long now) => [.. _caravans.Where(caravan => IsOn(caravan, now))];

    private ExpeditionSeason? Window(long id) => content.Windows.FirstOrDefault(window => window.Id == id);

    private bool IsOnByHand(ProjectDefinition caravan) => events.StateOf(caravan) == LiveEventStates.On;

    private bool IsByDates(ProjectDefinition caravan) => events.StateOf(caravan) is null or LiveEventStates.Dates;

    private bool IsOn(ProjectDefinition caravan, long now)
    {
        EventDates dates = events.Dates(caravan, now);
        return dates.StartAt <= now && now < dates.EndAt;
    }
}
