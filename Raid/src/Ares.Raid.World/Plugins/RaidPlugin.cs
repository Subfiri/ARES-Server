using System.Text.Json.Nodes;
using Ares.Common.Game.Plugins;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Loot;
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

    /// <summary>
    /// Whether an ARC may notice and target a player. Asked many times a second for each ARC and player near it, when the ARC
    /// looks around, hears a shot, or is hit or touched. An ARC that ignores a player can still hurt them, for example with a blast
    /// meant for somebody else.
    /// </summary>
    /// <param name="raid">The raid.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="player">The player.</param>
    /// <returns>False to make the ARC ignore the player; null to leave it to other plugins and to ARES.</returns>
    public virtual bool? CanArcTarget(RaidWorld raid, WorldArc arc, RaidPlayer player) => null;

    /// <summary>
    /// Whether an ARC may notice and target another ARC (for example, ARC infighting or friendly drones fighting enemy ARCs).
    /// Asked when an ARC looks around. By default ARCs never target other ARCs, so only true enables targeting.
    /// </summary>
    /// <param name="raid">The raid.</param>
    /// <param name="attacker">The ARC looking for targets.</param>
    /// <param name="target">Another live, non-wreck ARC in the raid.</param>
    /// <returns>True to let the attacker sense and target the other ARC; false or null to leave it to other plugins and to ARES.</returns>
    public virtual bool? CanArcTargetArc(RaidWorld raid, WorldArc attacker, WorldArc target) => null;

    /// <summary>
    /// Whether an ARC in combat should flee away from the player it targets. Currently applied to rolling and walking ground ARCs.
    /// </summary>
    /// <param name="raid">The raid.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="threat">The player the ARC targets.</param>
    /// <returns>True to make the ARC retreat away from the player; false or null to leave it to other plugins and to ARES.</returns>
    public virtual bool? ShouldArcFlee(RaidWorld raid, WorldArc arc, RaidPlayer threat) => null;

    /// <summary>
    /// Multiplies incoming damage to a player before shield mitigation and health loss. Asked for each hit from another
    /// player, an ARC, a fall, or the world. Negative or non-finite values are ignored.
    /// </summary>
    /// <param name="raid">The raid.</param>
    /// <param name="attacker">The player who dealt the hit; null when no player did (such as an ARC or fall).</param>
    /// <param name="victim">The player taking the hit.</param>
    /// <returns>The damage multiplier (for example, 0.5 for half damage or 0 for none), or null to leave it to other plugins and to ARES.</returns>
    public virtual double? DamageMultiplier(RaidWorld raid, RaidPlayer? attacker, RaidPlayer victim) => null;

    /// <summary>
    /// Multiplies the damage of an attack on an ARC, before its parts lose health: a bullet, a blade, a blast or fire. Not asked
    /// about an ARC's falls and its own end. Negative or non-finite values are ignored.
    /// </summary>
    /// <param name="raid">The raid.</param>
    /// <param name="arc">The ARC taking the hit.</param>
    /// <param name="attacker">The player the attack comes from; null when it's no player's, such as another ARC's explosion.</param>
    /// <returns>The damage multiplier (for example, 2 for double damage or 0 for none), or null to leave it to other plugins and to ARES.</returns>
    public virtual double? ArcDamageMultiplier(RaidWorld raid, WorldArc arc, RaidPlayer? attacker) => null;

    /// <summary>
    /// Changes where the raid's containers and loose loot appear and how many, before they are rolled. Return
    /// <paramref name="rules"/> to leave them as they are.
    /// </summary>
    /// <param name="raid">The raid, which is still being made: it has its map and its time, and no players, ARCs or loot yet.</param>
    /// <param name="rules">The loot spawn rules for this raid.</param>
    /// <returns>The rules to use (never null).</returns>
    public virtual LootSpawnRules ChangeLootRules(RaidWorld raid, LootSpawnRules rules) => rules;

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
