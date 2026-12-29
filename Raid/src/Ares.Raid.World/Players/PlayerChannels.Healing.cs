using Ares.Raid.Transport;
using Ares.Raid.World.Healing;
using Ares.Raid.World.Replication;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Players;

/// <summary>
/// The effects of the healing items that last, for the character's own client: an entry of its active effects for each heal over
/// time and for each item that gives stamina over time.
/// </summary>
public sealed partial class PlayerChannels
{
    private int _healingCloudSequence;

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
