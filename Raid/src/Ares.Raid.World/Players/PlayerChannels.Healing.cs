using Ares.Common.Game.Players;
using Ares.Raid.Transport;
using Ares.Raid.World.Enemies.Movement;
using Ares.Raid.World.Healing;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Players;

/// <summary>
/// The effects of the healing items that last, for the character's own client: an entry of its active effects for each heal over
/// time and for each item that gives stamina over time.
/// </summary>
public sealed partial class PlayerChannels
{
    // Centimetres a raider may be further away than a healing item reaches to be healed with it: what the client allows them to move
    // away while the use runs.
    private const double OthersLeeway = 100;

    private int _healingCloudSequence;

    // The raider whose character has a network id, while a healing item in the player's hand reaches them; null for no such raider.
    private RaidPlayer? HealTarget(HealingItemDefinition item, ulong character)
    {
        if (character == 0 || _member.Motion?.Motion.Position is not { } from)
        {
            return null;
        }

        RaidPlayer? target = _raid.Players.FirstOrDefault(other => other.Id != _member.Id && _raid.State.FindPlayer(other.Id)?.Pawn == character);
        return target is { Left: false, Departed: false, Vanished: false, Vitals.Status: PlayerStateStatus.Alive or PlayerStateStatus.Dbno, Motion.Motion.Position: var place }
            && ArcRoutes.Distance(from, place) < item.UseDistance + OthersLeeway ? target : null;
    }

    // A completed use takes effect on who it was for: the player, or the raider in front of them.
    private void Heal(CompletedUse use, double now)
    {
        if (use.Target is not { } character)
        {
            _member.Healing.Complete(use, _raid.WorldSeconds(now), DateTime.UtcNow);
            HurtByItem(_member, use.Item);
            return;
        }

        if (HealTarget(use.Item, character) is not { } target)
        {
            return;
        }

        target.Healing.Receive(use.Item, _member.Id, _raid.WorldSeconds(now), DateTime.UtcNow);
        HurtByItem(target, use.Item);
    }

    // The damage an item deals to who it is used on. Which kind of damage the game shows for it is not known.
    private void HurtByItem(RaidPlayer target, HealingItemDefinition item)
    {
        if (item.Damage > 0 && target.Motion?.Motion.Position is { } place)
        {
            _ = _raid.PlayerDamage.Apply(target, new PlayerHit(ArcDamageType.ArmorBypass, item.Damage, null), item.TechnicalName,
                new PlayerHitSource(_player.Pawn, null, null, place, place, default, _raid.GameData.Data.Names.BluntDamageTag) { Item = item.TechnicalName },
                attacker: target.Id == _member.Id ? null : _member.Id);
        }
    }

    // The classes of the healing items' effects that last, each once: the heals over time, then those that give stamina.
    private string[] HealingEffectClasses =>
    [
        .. _raid.GameData.Data.Items.HealingItems.Where(item => item is { Kind: HealingEffectKind.Health, OverTime: true }).Select(item => item.EffectClass)
            .Concat(_raid.GameData.Data.Items.HealingItems.SelectMany(item => item.StaminaEffects ?? []).Where(effect => effect.Duration is not null)
                .Select(effect => effect.EffectClass))
            .OfType<string>().Distinct(StringComparer.Ordinal),
    ];

    // Adds the effect of each heal over time, and of each item that gives stamina over time, to the character's active effects
    // once its class default is exported, and removes it once it ends. A heal whose item names no effect shows none.
    private void ServiceHealingEffects(ReliableSender sender)
    {
        if (!_abilitiesGranted)
        {
            return;
        }

        if (_member.RevivalCloud is { } cloud && cloud.EffectSequence != _healingCloudSequence)
        {
            _healingCloudSequence = cloud.EffectSequence;
            sender.Queue(Bunches.Actor(ChannelLayout.Pawn, _raid.State.HealingCloudEffectCall(cloud.LastEffectDuration).Write));
        }

        IReadOnlyList<HealOverTimeRun> heals = _member.Healing.HealsOverTime;
        IReadOnlyList<StaminaOverTimeRun> stamina = _member.Healing.StaminaOverTime;
        foreach ((int ended, int replicationId) in _healingEffects
            .Where(pair => heals.All(run => run.Id != pair.Key) && stamina.All(run => run.Id != pair.Key)).ToArray())
        {
            _effects.Remove(sender, replicationId);
            _healingEffects.Remove(ended);
        }

        foreach (HealOverTimeRun run in heals)
        {
            Show(run.Id, run.Item.EffectClass, run.Heal.Duration, HealingRules.HealOverTimePeriod, run.StartedAt);
        }

        foreach (StaminaOverTimeRun run in stamina)
        {
            Show(run.Id, run.Effect.EffectClass, run.Duration, run.Effect.Period, run.StartedAt);
        }

        return;

        void Show(int id, string? effectClass, double duration, double period, double startedAt)
        {
            if (effectClass is not null && !_healingEffects.ContainsKey(id) && _healingEffectDefaults.TryGetValue(effectClass, out ulong effect))
            {
                _healingEffects[id] = _effects.Add(sender, new SelfEffect(effect, (float)duration, (float)period), startedAt);
            }
        }
    }
}
