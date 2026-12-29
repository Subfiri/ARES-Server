using System.Text.Json.Nodes;
using Ares.Common.Game.Plugins;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Players;

namespace Ares.Raid.World.Plugins;

/// <summary>
/// A plugin's code in a raid. A plugin overrides the hooks it needs; the others cost nothing. Every raid is a process of its own with an object
/// of its own: what a plugin keeps in fields ends with the raid. All hooks but <see cref="OnStarted"/> run on the game loop, one after the other,
/// so they need no locks, but every millisecond they take is one the whole raid waits. When a hook throws, the raid logs it and goes on as if
/// the plugin had not answered.
/// </summary>
public abstract class RaidPlugin : AresPlugin
{
    /// <summary>
    /// The server is ready and has no raid yet: the place to read and check the settings. What it throws stops the Raid server, with the
    /// plugin's id; a <see cref="PluginException"/> shows only its message.
    /// </summary>
    /// <param name="gameData">What the raid reads and nobody changes: the map, the items, the ARCs, the content.</param>
    public virtual void OnStarted(RaidGameData gameData)
    {
    }

    /// <summary>The raid is built and its game loop begins. Its first players are known, and may still be connecting.</summary>
    /// <param name="raid">The raid.</param>
    public virtual void OnRaidStarted(RaidWorld raid)
    {
    }

    /// <summary>A server tick is over for what the players share, and before each player gets what changed. Many times a second.</summary>
    /// <param name="raid">The raid.</param>
    /// <param name="now">The raid's clock, in seconds.</param>
    public virtual void OnTick(RaidWorld raid, double now)
    {
    }

    /// <summary>
    /// Whether a player may hurt another one: with a shot, a blast, fire, or by knocking them out while they are down. Asked for each hit,
    /// so also for the hits of one shot. Nobody asks about players who hurt themselves, and about ARCs and falls neither.
    /// Also asked before a mine, a throwable, a drop or a ram of one pushes or stuns another: only a no stops that.
    /// </summary>
    /// <param name="raid">The raid.</param>
    /// <param name="attacker">Who would hurt.</param>
    /// <param name="victim">Who would be hurt. It can be a player of the attacker's squad, whom nobody can knock out in any case.</param>
    /// <returns>True for yes, also in a ceasefire; false for no; null to leave it to other plugins and to ARES.</returns>
    public virtual bool? CanHurt(RaidWorld raid, RaidPlayer attacker, RaidPlayer victim) => null;

    /// <summary>A player's character died. Called in the middle of what killed it, so what follows from the death may still be to come.</summary>
    /// <param name="raid">The raid.</param>
    /// <param name="player">The player.</param>
    /// <param name="death">When, of what, and by whom.</param>
    public virtual void OnPlayerDied(RaidWorld raid, RaidPlayer player, PlayerDeath death)
    {
    }

    /// <summary>An ARC took damage, from a player or from anything else. <see cref="ArcDamageTaken.Destroyed"/> says whether that was its end.</summary>
    /// <param name="raid">The raid.</param>
    /// <param name="damage">The damage.</param>
    public virtual void OnArcDamaged(RaidWorld raid, ArcDamageTaken damage)
    {
    }

    /// <summary>
    /// What the plugin's half in Host gets to know about a player, with the player's result (<c>ChangeSettledInventory</c> of its
    /// <c>HostPlugin</c>). Asked once for each player, when they have left the raid for good and their character is dead or gone, so after
    /// <see cref="OnPlayerDied"/>. Nobody asks about a player who never connected, and a raid that crashes has no results.
    /// </summary>
    /// <param name="raid">The raid.</param>
    /// <param name="player">The player. <see cref="RaidPlayer.End"/> says how their raid ended.</param>
    /// <returns>
    /// Any JSON value of at most <see cref="PluginResults.MaximumBytes"/> bytes, or null for nothing. One that is too large is logged and left
    /// out; the rest of the result goes to Host in any case.
    /// </returns>
    public virtual JsonNode? ResultFor(RaidWorld raid, RaidPlayer player) => null;
}
