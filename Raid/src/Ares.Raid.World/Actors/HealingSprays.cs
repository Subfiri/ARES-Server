using Ares.Raid.World.Enemies;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Players;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Actors;

/// <summary>
/// What the players' sprays heal: the raider who holds one, and with its secondary use every other raider its shape reaches, whatever
/// their squad. Walls do not stop it, and who is down gets nothing.
/// </summary>
/// <param name="raid">The raid.</param>
public sealed class HealingSprays(RaidWorld raid)
{
    // A spray heals many times a second; a raider's journey and quests hear of it once per this many seconds.
    private const double NoteSeconds = 1;

    // What each raider got from another's (or their own) spray and is not noted yet, and since when.
    private readonly Dictionary<(long Healed, long By, string Item), (double Since, double Amount)> _given = [];

    /// <summary>One application of a player's spray.</summary>
    /// <param name="player">The player who sprays.</param>
    /// <param name="application">The application.</param>
    /// <param name="pose">How they stand and where they aim; null while that is not known, when it reaches only themselves.</param>
    /// <param name="now">Raid clock.</param>
    public void Apply(RaidPlayer player, SprayApplication application, MeleePose? pose, double now)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (application.OnSelf)
        {
            Heal(player, player, application.Spray, now);
        }

        if (!application.Ahead || pose is not { } held)
        {
            return;
        }

        WorldBall[] balls = SprayShape.Balls(application.Spray.Reach, application.Spray.Reach.Balls, held);
        foreach (ArcSensedPlayer target in raid.SensedPlayers().Where(target => target.Status == PlayerStateStatus.Alive && SprayShape.Touches(balls, target)))
        {
            if (raid.PlayerOf(target.Target) is { } healed && healed != player)
            {
                Heal(healed, player, application.Spray, now);
            }
        }
    }

    /// <summary>Notes the healing of sprays that is not noted yet, once a second of it is over.</summary>
    /// <param name="now">Raid clock.</param>
    internal void NoteHeals(double now)
    {
        foreach (((long healed, long by, string item) key, (_, double amount)) in _given.Where(given => now - given.Value.Since >= NoteSeconds).ToArray())
        {
            _given.Remove(key);
            if (raid.Player(key.healed) is { } player)
            {
                raid.NoteHeal(player, key.by, key.item, amount);
            }
        }
    }

    private void Heal(RaidPlayer healed, RaidPlayer by, HealthSprayDefinition spray, double now)
    {
        double amount = healed.Vitals.Heal(spray.HealthPerApplication);
        if (amount <= 0)
        {
            return;
        }

        (long, long, string) key = (healed.Id, by.Id, spray.TechnicalName);
        (double since, double before) = _given.GetValueOrDefault(key, (now, 0));
        _given[key] = (since, before + amount);
    }
}
