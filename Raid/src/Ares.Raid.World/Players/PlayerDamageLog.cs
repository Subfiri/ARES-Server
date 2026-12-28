using System.Globalization;
using Ares.Common.Game.Players;
using Ares.Raid.World.Movement;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Players;

/// <summary>The damage the raid's players took: one log line per hit with damage, whatever its source.</summary>
/// <param name="experience">Credits the players who dealt damage.</param>
/// <param name="canHurt">Whether a player, by user id, may hurt another one; everybody may by default. Hits of those who may not are ignored.</param>
public sealed class PlayerDamageLog(RaidExperience experience, Func<long, RaidPlayer, bool>? canHurt = null)
{
    /// <summary>Name of the log line of each hit.</summary>
    public const string EventName = "raid_player_damage";

    private readonly RaidExperience _experience = experience ?? throw new ArgumentNullException(nameof(experience));
    private readonly List<string> _events = [];

    /// <summary>The raid's player damage events, oldest first.</summary>
    public IReadOnlyList<string> Events => _events;

    /// <summary>Called with every hit with damage, once it is applied.</summary>
    public Action<PlayerDamageTaken>? Taken { get; init; }

    /// <summary>
    /// Applies a hit to a player's vitals (<see cref="PlayerVitals.ApplyDamage"/>); when it had damage, logs it and adds it to
    /// the player's <see cref="RaidPlayer.Hits"/> for the clients to show, and the attacker earns its experience. A
    /// <see cref="RaidPlayer.Sheltered"/> player takes none, an <see cref="RaidPlayer.Invulnerable"/> one only an operator's
    /// (<see cref="PlayerDeathCause.Operator"/>), and hits from a player who may not hurt this one deal none.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="hit">The hit.</param>
    /// <param name="source">What dealt it, for the log: an ARC, another player, a fall or an operator.</param>
    /// <param name="shown">Where it came from and where it landed, as clients are shown it.</param>
    /// <param name="cause">What a downing or killing hit counts as.</param>
    /// <param name="attacker">The player who dealt it, or null.</param>
    /// <param name="bone">The bone it struck, or null when unknown.</param>
    /// <returns>What the hit did.</returns>
    public PlayerDamageOutcome Apply(RaidPlayer player, PlayerHit hit, string source, PlayerHitSource shown, PlayerDeathCause cause = PlayerDeathCause.Damage,
        long? attacker = null, string? bone = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(hit);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(shown);
        if (player.Sheltered || (player.Invulnerable && cause != PlayerDeathCause.Operator) || (attacker is { } byPlayer && canHurt?.Invoke(byPlayer, player) == false))
        {
            return player.Vitals.Unhurt(hit);
        }

        PlayerStateStatus before = player.Vitals.Status;
        double dbnoHealth = player.Vitals.DbnoHealth;
        PlayerDamageOutcome outcome = player.Vitals.ApplyDamage(hit, new DamageTaken(shown.ImpactLocation, shown.AttackOrigin, bone,
            TotalDamage: hit.Damage.Sum(part => part.Amount)), cause, attacker);
        if (outcome.RawDamage <= 0)
        {
            return outcome;
        }

        player.Hits.Add(new PlayerHitReport(outcome, shown, hit.Zone == ArmorZone.Head));
        string zone = hit.Zone?.ToString() ?? "area";
        string damage = string.Join(" + ", hit.Damage.Select(part => string.Create(CultureInfo.InvariantCulture, $"{part.Type} {part.Amount:0.###}")));
        PlayerStateStatus after = player.Vitals.Status;
        string life = (before, after) switch
        {
            (PlayerStateStatus.Alive, PlayerStateStatus.Dbno) => " (downed)",
            (_, PlayerStateStatus.Dead) when before != PlayerStateStatus.Dead => " (killed)",
            _ => "",
        };
        string downed = before == PlayerStateStatus.Dbno
            ? string.Create(CultureInfo.InvariantCulture, $" downed health {dbnoHealth:0.###} -> {player.Vitals.DbnoHealth:0.###}")
            : "";
        _events.Add(string.Create(CultureInfo.InvariantCulture,
            $"player {player.Id} hit by {source} on {zone} with {damage} (dominant {outcome.DamageType}): raw {outcome.RawDamage:0.###} health {outcome.PreviousHealth:0.###} -> {outcome.CurrentHealth:0.###}{downed} shield {outcome.PreviousShieldHealth:0.###} -> {outcome.CurrentShieldHealth:0.###} durability -{outcome.DurabilityLost:0.#####}{(outcome.FloorClamped ? " (health floor)" : "")}{(outcome.ShieldBroke ? " (shield broke)" : "")}{life}"));
        if (attacker is { } by)
        {
            _experience.RaiderDamaged(by, player, outcome.HealthDealt, before);
        }

        Taken?.Invoke(new PlayerDamageTaken(player, outcome, shown, cause, attacker, before));

        return outcome;
    }
}
