using Ares.Raid.World.Healing;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Replication;

namespace Ares.Raid.World.Players;

/// <summary>An effect of an item that gives a character stamina every period while it lasts.</summary>
public sealed class StaminaOverTimeRun
{
    // The game's period is a rounded number, so the last execution falls next to the end of the effect rather than on it.
    private const double PeriodTolerance = 1e-4;

    private readonly double _firstAt;

    internal StaminaOverTimeRun(int id, HealingItemDefinition item, GameplayEffectDefinition effect, uint startFrame, double startedAt)
    {
        Id = id;
        Item = item;
        Effect = effect;
        StartFrame = startFrame;
        StartedAt = startedAt;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(effect.Period, nameof(effect));
        _firstAt = effect.ExecutePeriodicOnApplication ? 0 : effect.Period;
        Executions = Duration + PeriodTolerance < _firstAt
            ? 0
            : (int)Math.Floor(((Duration - _firstAt) / effect.Period) + PeriodTolerance) + 1;
    }

    /// <summary>Number of the effect among the effects of healing items the character had, counting from 1.</summary>
    public int Id { get; }

    /// <summary>The item whose use applied it.</summary>
    public HealingItemDefinition Item { get; }

    /// <summary>The effect.</summary>
    public GameplayEffectDefinition Effect { get; }

    /// <summary>Seconds it lasts.</summary>
    public double Duration => Effect.Duration ?? 0;

    /// <summary>How often it gives stamina in all.</summary>
    public int Executions { get; }

    /// <summary>Input frame of its application.</summary>
    public uint StartFrame { get; internal set; }

    /// <summary>Raid world time of its application, in seconds.</summary>
    public double StartedAt { get; }

    /// <summary>How often it gave stamina so far.</summary>
    public int Executed { get; internal set; }

    /// <summary>How often it is to have given stamina once some time passed since its application.</summary>
    /// <param name="elapsedSeconds">The time.</param>
    /// <returns>The number of times.</returns>
    internal int ExecutionsDueBy(double elapsedSeconds) => HealingRules.StepsDueBy(elapsedSeconds, _firstAt, Effect.Period, Executions);
}

/// <summary>
/// The items that restore stamina: some of it at once, the rest every period while their effect lasts. Two of them run side by
/// side, and only going down ends one early.
/// </summary>
public sealed partial class PlayerHealing
{
    private readonly List<StaminaOverTimeRun> _staminaRuns = [];
    private double _stamina;

    /// <summary>The effects that give the character stamina over time, oldest first.</summary>
    public IReadOnlyList<StaminaOverTimeRun> StaminaOverTime => _staminaRuns;

    /// <summary>Takes the stamina items gave since the last call, for the character's simulation to add.</summary>
    /// <returns>The stamina; 0 when none gave any.</returns>
    public float TakeStamina()
    {
        float taken = (float)_stamina;
        _stamina = 0;
        return taken;
    }

    private void GiveStamina(HealingItemDefinition item, uint frame, double startedAt)
    {
        foreach (GameplayEffectDefinition effect in item.StaminaEffects ?? [])
        {
            if (effect.DurationPolicy == GameplayEffectDurationPolicy.Instant)
            {
                _stamina += PerExecution(effect);
                continue;
            }

            StaminaOverTimeRun run = new(++_healCount, item, effect, frame, startedAt);
            _staminaRuns.Add(run);
            Step(run, frame);
        }
    }

    // Gives the stamina due by the frame and forgets the effects that gave all of theirs.
    private void AdvanceStamina(uint frame)
    {
        for (int index = _staminaRuns.Count - 1; index >= 0; index--)
        {
            StaminaOverTimeRun run = _staminaRuns[index];
            Step(run, frame);
            if (run.Executed >= run.Executions)
            {
                EndStamina(run, Done);
            }
        }
    }

    private void Step(StaminaOverTimeRun run, uint frame)
    {
        int due = Math.Max(run.Executed, run.ExecutionsDueBy(Seconds(run.StartFrame, frame)));
        _stamina += (due - run.Executed) * PerExecution(run.Effect);
        run.Executed = due;
    }

    // What was given and not taken yet goes with the effects: a downed character has no use for it.
    private void CancelStamina()
    {
        while (_staminaRuns.Count > 0)
        {
            EndStamina(_staminaRuns[^1], Downed);
        }

        _stamina = 0;
    }

    private void EndStamina(StaminaOverTimeRun run, string reason)
    {
        _staminaRuns.Remove(run);
        LogEnd("stamina over time", run.Item, reason, run.Executed * PerExecution(run.Effect), run.Executed, "steps");
    }

    private static double PerExecution(GameplayEffectDefinition effect) =>
        effect.Modifiers.Where(modifier => modifier.Attribute == PropertyNames.Stamina).Sum(modifier => modifier.Magnitude(0));
}
