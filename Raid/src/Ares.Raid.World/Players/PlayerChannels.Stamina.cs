using Ares.Raid.Transport;
using Ares.Raid.World.Movement;
using Ares.Raid.World.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// The character's stamina for its own client. The character's simulation spends and recharges it from the player's
/// profile and the weight the client was last shown; the client gets the resulting attributes, and the exhausted state
/// with its frames.
/// </summary>
public sealed partial class PlayerChannels
{
    private ShownStamina _staminaShown;

    // The player's profile and the weight the simulation was last given.
    private (StaminaProfile Profile, WeightAttributes Weight)? _staminaFed;

    // The hits (RaidPlayer.DamageTaken) the simulation was last told of; null before the first time.
    private int? _hitsFed;

    // Gives the simulation the player's stamina profile, slowed down by the load, from its next frame on when either changed,
    // and tells it of hits and the stamina they gave the character, of the stamina its items gave and of the stamina gas took.
    private void FeedStamina(double now)
    {
        if (_frames.Movement is not { } movement)
        {
            return;
        }

        // A client that connects again starts a movement without a meter or a run that an earlier hit could end.
        int hits = _member.DamageTaken;
        if (hits != (_hitsFed ?? hits))
        {
            movement.TakeHit(movement.Frame + 1);
        }

        _hitsFed = hits;
        if (_member.StaminaBoost?.Take() is { } boost and > 0)
        {
            movement.GiveStamina(movement.Frame + 1, boost);
        }

        if (_member.Healing.TakeStamina() is > 0 and var given)
        {
            movement.GiveStamina(movement.Frame + 1, given);
        }

        if (_member.ShieldBreakBoost?.Take(_raid.WorldSeconds(now)) is { } shieldBoost and > 0)
        {
            movement.GiveStamina(movement.Frame + 1, shieldBoost);
        }

        if (_member.Gas.Take(_raid.WorldSeconds(now)) is > 0 and var drained)
        {
            movement.TakeStamina(movement.Frame + 1, drained);
        }

        bool healing = _member.Healing.HealsOverTime.Count > 0;
        double rechargeMultiplier = _member.Stamina.RechargeMultiplier
            * SkilledCharacter.StaminaRechargeMultiplier(_member.Skills, healing);
        StaminaProfile profile = _member.Stamina with { RechargeMultiplier = rechargeMultiplier };
        (StaminaProfile Profile, WeightAttributes Weight) current = (profile, _frames.ShownWeight);
        if (current == _staminaFed)
        {
            return;
        }

        bool weighs = _raid.GameData.Settings.OverweightSlowdownPercent != 0;
        movement.SetStamina(movement.Frame + 1, current.Profile with
        {
            CarryingLimit = current.Weight.MaxWeight,
            ExcessWeight = weighs ? Math.Max(0, current.Weight.Weight - current.Weight.MaxWeight) : 0,
        });
        _staminaFed = current;
    }

    // Sends the character's stamina as it changes: every step of its recharge and drain.
    private void ServiceStamina(ReliableSender sender, double now)
    {
        if (_frames.Movement is not { } movement)
        {
            return;
        }

        _member.StaminaLeft = movement.Latest.Stamina;
        _staminaShown = _staminaShown.Send(_raid.State, sender, _player, ChannelLayout.Pawn, StaminaAttributes.Of(movement.Latest.Stamina), now);
    }

    // The stamina a character spawns with.
    private StaminaAttributes SpawnStamina() => StaminaAttributes.Of(_member.StaminaLeft ?? StaminaState.Full(_member.Stamina));
}
