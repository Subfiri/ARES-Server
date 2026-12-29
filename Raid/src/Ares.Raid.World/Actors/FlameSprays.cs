using System.Globalization;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies;
using Ares.Raid.World.Players;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Actors;

/// <summary>
/// What the players' sprays that burn set on fire. Every other raider the shape reaches, downed ones too, burns for as long as it does
/// and the spray runs, unless the world stands between them and who sprays. The parts of ARCs in it take the damage of each application.
/// </summary>
/// <param name="raid">The raid.</param>
public sealed class FlameSprays(RaidWorld raid)
{
    // How long a burn outlasts the last application the raid heard of, in seconds: who sprays may have lost their connection.
    private const double SilentSeconds = 0.5;

    // The raiders a spray set on fire, by id: who sprayed them last, with what, and when that was on the raid clock.
    private readonly Dictionary<long, (RaidPlayer By, BurningEffect Burn, double At)> _lit = [];

    /// <summary>One application of a player's spray.</summary>
    /// <param name="player">The player who sprays.</param>
    /// <param name="spray">The spray.</param>
    /// <param name="pose">How they stand and where they aim; null while that is not known, when it reaches no one.</param>
    /// <param name="now">Raid clock.</param>
    public void Apply(RaidPlayer player, FlameSprayDefinition spray, MeleePose? pose, double now)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(spray);
        if (pose is not { } held)
        {
            return;
        }

        WorldPlayer? world = raid.State.FindPlayer(player.Id);
        RoundShooter by = new(player.Id, checked((uint)(world?.Pawn ?? 0)), world?.AiTarget ?? 0, held.Feet, player.Vanished);
        Double3 origin = SprayShape.Origin(spray.Reach, held);
        HashSet<long> reached = Burn(player, spray, held, by, now);
        foreach (long left in _lit.Where(lit => lit.Value.By == player && !reached.Contains(lit.Key)).Select(lit => lit.Key).ToArray())
        {
            PutOut(left);
        }

        raid.Arcs.Burn(spray, SprayShape.Balls(spray.Reach, spray.PartBalls, held), origin, Double3.From(held.Middle), by, now);
    }

    /// <summary>Puts out a player whom no spray burns anymore: who sprayed them stopped, went down or left.</summary>
    /// <param name="player">The player who may burn.</param>
    /// <param name="now">Raid clock.</param>
    public void Advance(RaidPlayer player, double now)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (_lit.TryGetValue(player.Id, out (RaidPlayer By, BurningEffect Burn, double At) lit)
            && (lit.By is not { Left: false, Departed: false, Vitals.Status: PlayerStateStatus.Alive, Weapons.SpraysFlames: true } || now - lit.At > SilentSeconds))
        {
            PutOut(player.Id);
        }
    }

    // Burns the raiders a spray reaches and tells whom.
    private HashSet<long> Burn(RaidPlayer player, FlameSprayDefinition spray, MeleePose pose, RoundShooter by, double now)
    {
        WorldBall[] balls = SprayShape.Balls(spray.Reach, spray.Reach.Balls, pose);
        Double3 origin = SprayShape.Origin(spray.Reach, pose);
        HashSet<long> reached = [];
        foreach (ArcSensedPlayer target in raid.SensedPlayers().Where(target => target.Status is PlayerStateStatus.Alive or PlayerStateStatus.Dbno && SprayShape.Touches(balls, target)))
        {
            if (raid.PlayerOf(target.Target) is not { } victim || victim == player || !raid.CanHurt(player.Id, victim) || raid.Arcs.Blast?.Sees(origin, target) == false)
            {
                continue;
            }

            PlayerHitSource shown = new(by.Pawn, null, null, by.Location, target.Location, default, raid.GameData.Data.Names.ThermalDamageTag) { Item = spray.TechnicalName };
            BurnSource source = new(string.Create(CultureInfo.InvariantCulture, $"player {player.Id} ({spray.TechnicalName})"), shown) { Attacker = player.Id };
            if (!victim.Burning.Apply(spray.Burn, source, raid.WorldSeconds(now)))
            {
                continue;
            }

            reached.Add(victim.Id);
            _lit[victim.Id] = (player, spray.Burn, now);
        }

        return reached;
    }

    private void PutOut(long player)
    {
        if (_lit.Remove(player, out (RaidPlayer By, BurningEffect Burn, double At) lit))
        {
            _ = raid.Player(player)?.Burning.Remove(lit.Burn);
        }
    }
}
