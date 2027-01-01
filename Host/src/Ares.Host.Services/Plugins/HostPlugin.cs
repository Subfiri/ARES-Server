using System.Text.Json.Nodes;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Plugins;
using Ares.Common.Terminal;
using Ares.Host.Services.Inventory;

namespace Ares.Host.Services.Plugins;

/// <summary>A player's rank in the Trials.</summary>
/// <param name="Rank">The rank, 0 for the lowest.</param>
/// <param name="KeptPoints">Points kept for the next rank, saved with the player. Only plugins use them.</param>
public sealed record TrialRankState(int Rank, long KeptPoints);

/// <summary>Why a player's rank in the Trials may change.</summary>
/// <param name="UserId">The player.</param>
/// <param name="Rank">The rank they have.</param>
/// <param name="Highest">The highest rank of the season.</param>
/// <param name="Points">The points they earned since Host last asked; 0 at the end of a week.</param>
/// <param name="WeekIsOver">The week is over, which is when ARES moves ranks. False for points that came in.</param>
public sealed record TrialRankChange(long UserId, int Rank, int Highest, long Points, bool WeekIsOver);

/// <summary>
/// A plugin's code in Host. A plugin overrides the hooks it needs; the others cost nothing. There is one object of the class for as long as
/// Host runs, and several requests can call its hooks at the same time, some of them while Host holds a player's lock: a hook must be quick
/// and must not wait for another player. When a hook throws, Host logs it and goes on as if the plugin had not answered.
/// </summary>
public abstract class HostPlugin : AresPlugin
{
    /// <summary>What the plugin keeps in Host's database. ARES sets it before <see cref="OnStarted"/>; a test of the plugin can set its own.</summary>
    public IPluginStore Store { get; set; } = null!;

    /// <summary>
    /// Commands the plugin adds to Host's console and operator API. Read once, after <see cref="OnStarted"/>. A name that is taken stops Host.
    /// </summary>
    public virtual IReadOnlyList<ConsoleCommand> Commands => [];

    /// <summary>
    /// Host is ready and lets nobody in yet: the place to read and check the settings. What it throws stops Host, with the plugin's id; a
    /// <see cref="PluginException"/> shows only its message.
    /// </summary>
    /// <param name="services">Host's services, such as the <see cref="InventoryCatalog"/>.</param>
    public virtual void OnStarted(IServiceProvider services)
    {
    }

    /// <summary>
    /// Changes the free loadout a player gets. Host asks each time the player's game asks for the state of their matchmaking, until the raid
    /// has the loadout, so it can ask more than once for one raid.
    /// </summary>
    /// <param name="loadout">The loadout so far.</param>
    /// <param name="now">The time now.</param>
    /// <returns>The loadout to give.</returns>
    public virtual PlayerLoadoutState ChangeFreeLoadout(PlayerLoadoutState loadout, DateTimeOffset now) => loadout;

    /// <summary>
    /// Changes what a player owns after a raid; the onboarding raid is none, and Host does not ask after it. Host has put the raid's result into
    /// the inventory and saves it, with the plugin's changes, in one step, so a crash leaves either all of it or nothing. Whatever a new account starts with and the returned inventory lacks (the
    /// stash, the workshop, Scrappy, unlocks, cosmetics) Host adds before it saves: <see cref="PlayerInventory.Empty"/> makes the player start
    /// over. An inventory that Host cannot keep is logged and left out. When saving fails, Host asks again with the same
    /// <see cref="RaidResult.TicketId"/>. Change the inventory only through the return value: Host holds the player's lock here.
    /// </summary>
    /// <param name="inventory">What the player owns now. Its revision, raid ticket, receipts and messages are Host's own, and stay whatever is returned.</param>
    /// <param name="result">How the raid ended for the player. <see cref="RaidResult.UserId"/> says who it is.</param>
    /// <param name="fromRaid">
    /// What the plugin's half in the raid returned from <c>ResultFor</c> of its <c>RaidPlugin</c>; null when it returned nothing, failed, or was
    /// not there.
    /// </param>
    /// <returns>The inventory to save.</returns>
    public virtual PlayerInventory ChangeSettledInventory(PlayerInventory inventory, RaidResult result, JsonNode? fromRaid) => inventory;

    /// <summary>
    /// Changes what becomes of a player's rank in the Trials (hook level 2). Host asks when the player earned points and at the end of each week,
    /// and also to show what the end of the week will do, so answer from what you get and keep nothing elsewhere. The end of a season
    /// lowers the rank afterwards. Host holds the player's lock here.
    /// </summary>
    /// <param name="rank">The rank ARES gives: the same one for points, the one the player's table leads to at the end of a week.</param>
    /// <param name="change">What happened.</param>
    /// <returns>The rank to give. One beyond the lowest or highest is taken for that one.</returns>
    public virtual TrialRankState ChangeTrialRank(TrialRankState rank, TrialRankChange change) => rank;
}
