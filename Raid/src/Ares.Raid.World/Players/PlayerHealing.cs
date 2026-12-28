using System.Globalization;
using Ares.Common.GameData;
using Ares.Raid.World.Healing;
using Ares.Raid.World.Inventory;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Players;

/// <summary>A heal over time running on a character.</summary>
public sealed class HealOverTimeRun
{
    internal HealOverTimeRun(int id, HealingItemDefinition item, HealOverTime heal, uint startFrame, double startedAt)
    {
        Id = id;
        Item = item;
        Heal = heal;
        StartFrame = startFrame;
        StartedAt = startedAt;
    }

    /// <summary>Number of the heal among the character's heals over time, counting from 1.</summary>
    public int Id { get; }

    /// <summary>The item whose use started it.</summary>
    public HealingItemDefinition Item { get; }

    /// <summary>Its heals.</summary>
    public HealOverTime Heal { get; }

    /// <summary>Input frame of its application; its first heal falls on the frame after, the next ones a heal period apart from it.</summary>
    public uint StartFrame { get; internal set; }

    /// <summary>Raid world time of its application, in seconds.</summary>
    public double StartedAt { get; }

    /// <summary>Heals applied so far.</summary>
    public int Executed { get; internal set; }

    /// <summary>Health given so far.</summary>
    public double Healed { get; internal set; }
}

/// <summary>One heal of a heal over time, as the healed player's client is shown it.</summary>
/// <param name="Amount">Health the heal gives by its effect (its share of the item's healing), also when health reached its maximum.</param>
/// <param name="PreviousHealth">Health before the heal.</param>
/// <param name="CurrentHealth">Health after it.</param>
public sealed record HealTick(double Amount, double PreviousHealth, double CurrentHealth);

/// <summary>A shield repair over time running on a character's equipped shield.</summary>
public sealed class ShieldRepairRun
{
    internal ShieldRepairRun(HealingItemDefinition item, ShieldRepair repair, uint startFrame, Guid shield, ShieldRepairShown shown)
    {
        Item = item;
        Repair = repair;
        StartFrame = startFrame;
        Shield = shield;
        Shown = shown;
    }

    /// <summary>The item whose use started it.</summary>
    public HealingItemDefinition Item { get; }

    /// <summary>Its steps.</summary>
    public ShieldRepair Repair { get; }

    /// <summary>Input frame it started on.</summary>
    public uint StartFrame { get; internal set; }

    /// <summary>Inventory identity of the shield it repairs.</summary>
    public Guid Shield { get; }

    /// <summary>The repair as the character's health component shows it.</summary>
    public ShieldRepairShown Shown { get; }

    /// <summary>Steps applied so far.</summary>
    public int Steps { get; internal set; }

    /// <summary>Shield health given so far.</summary>
    public double Repaired { get; internal set; }
}

/// <summary>
/// The healing items' effects on a character: the completed uses of its healing items restore its health or its equipped
/// shield's health at once or over time, through its <see cref="PlayerVitals"/>. Heals over time may run together;
/// each ends after its last heal, once health is full, or when the character takes damage or goes down. A shield repair
/// over time runs alone and ends after its last step, once the shield is full, when the shield is unequipped or breaks,
/// or when the character goes down.
/// Times count in the owning client's input frames.
/// <para>Not thread-safe: the raid's game loop owns it, like the vitals it changes.</para>
/// </summary>
public sealed partial class PlayerHealing
{
    private const string Done = "done";
    private const string Full = "full";
    private const string Damaged = "damaged";
    private const string Removed = "removed";
    private const string Downed = "downed";
    private const int TickCapacity = 64;

    private readonly long _player;
    private readonly PlayerVitals _vitals;
    private readonly ItemCatalog _items;
    private readonly PlayerHealingLog _log;
    private readonly List<HealOverTimeRun> _heals = [];
    private readonly Queue<HealTick> _ticks = new();
    private readonly Queue<HealingItemDefinition> _finished = new();
    private int _healCount;
    private uint _frame;
    private bool _rebase;

    /// <summary>Starts with no healing running.</summary>
    /// <param name="player">The player's user id, for the log.</param>
    /// <param name="vitals">The character's vitals the healing restores; damage to them ends the heals over time.</param>
    /// <param name="items">The item catalog that names the used items' asset ids.</param>
    /// <param name="log">The raid's healing log.</param>
    public PlayerHealing(long player, PlayerVitals vitals, ItemCatalog items, PlayerHealingLog log)
    {
        _player = player;
        _vitals = vitals ?? throw new ArgumentNullException(nameof(vitals));
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _vitals.Damaged += _ => CancelHealsOverTime();
        _vitals.StatusChanged += status =>
        {
            if (status != PlayerStateStatus.Alive)
            {
                CancelHealing();
            }
        };
    }

    /// <summary>Called with every heal an item gave the character and the health they gained.</summary>
    internal Action<HealingItemDefinition, double>? Healed { get; set; }

    /// <summary>The heals over time running, oldest first.</summary>
    public IReadOnlyList<HealOverTimeRun> HealsOverTime => _heals;

    /// <summary>
    /// The heals of heals over time applied since the last call, oldest first; the oldest are dropped once many wait.
    /// </summary>
    /// <returns>The heals.</returns>
    public IReadOnlyList<HealTick> TakeHealTicks()
    {
        HealTick[] ticks = [.. _ticks];
        _ticks.Clear();
        return ticks;
    }

    /// <summary>
    /// The items whose uses completed since the last call and that play an effect on completion
    /// (<see cref="HealingItemDefinition.FinishUseEffect"/>), oldest first; the oldest are dropped once many wait.
    /// </summary>
    /// <returns>The items.</returns>
    public IReadOnlyList<HealingItemDefinition> TakeFinishEffects()
    {
        HealingItemDefinition[] finished = [.. _finished];
        _finished.Clear();
        return finished;
    }

    /// <summary>The shield repair over time running, or null.</summary>
    public ShieldRepairRun? ShieldRepair { get; private set; }

    /// <summary>
    /// The health the character is shown heading for (<c>OngoingHealOverTimeTargetValue</c>): the target the newest running
    /// heal over time started with, 0 while none runs.
    /// </summary>
    public double HealOverTimeTarget => _heals.Count > 0 ? _heals[^1].Heal.TargetValue : 0;

    /// <summary>The character's vitals as the healing rules read them.</summary>
    public RaiderVitals Vitals
    {
        get
        {
            ShieldVitals shield = _vitals.Shield;
            return new RaiderVitals(_vitals.Health, _vitals.MaxHealth, _vitals.IsDbno, shield.Health, shield.MaxHealth, _heals.Count > 0, ShieldRepair is not null);
        }
    }

    /// <summary>
    /// Applies a completed healing item use: an instant item restores its amount, an over-time item starts its heal (with
    /// its first heal on the next frame) or its shield repair, and one that restores stamina gives it (<see cref="TakeStamina"/>).
    /// Revive items need a downed character and do nothing. An item
    /// with a completion effect plays it (<see cref="TakeFinishEffects"/>).
    /// </summary>
    /// <param name="use">The completed use.</param>
    /// <param name="startedAt">Raid world time of the completion, in seconds.</param>
    /// <param name="startedAtUtc">Wall-clock time of the completion, which a shield repair shows as its start.</param>
    public void Complete(CompletedUse use, double startedAt, DateTime startedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(use);
        GoOnFrom(use.Frame);
        HealingItemDefinition item = use.Item;
        (double Health, double Shield) before = (_vitals.Health, _vitals.Shield.Health);
        if (item.FinishUseEffect is not null)
        {
            _finished.Enqueue(item);
            if (_finished.Count > TickCapacity)
            {
                _finished.Dequeue();
            }
        }

        switch (item.Kind)
        {
            case HealingEffectKind.Health when item.OverTime:
            {
                HealOverTimeRun run = new(++_healCount, item, HealingRules.StartHealOverTime(item, _vitals.Health), use.Frame, startedAt);
                _heals.Add(run);
                string? ended = Step(run, use.Frame);
                LogUse(item, run.Healed, before);
                if (ended is not null)
                {
                    End(run, ended);
                }

                break;
            }
            case HealingEffectKind.Health:
                LogUse(item, Heal(item, item.Amount), before);
                break;
            case HealingEffectKind.Shield when item.OverTime:
            {
                ShieldVitals shield = _vitals.Shield;
                if (_vitals.ShieldItem is not { } equipped || !_vitals.HasShield)
                {
                    LogUse(item, 0, before);
                    break;
                }

                ShieldRepair repair = HealingRules.StartShieldRepair(item, shield.Health);
                ShieldRepair = new ShieldRepairRun(item, repair, use.Frame, equipped.Id,
                    new ShieldRepairShown(repair.TargetValue, startedAtUtc, _items.ByTechnicalName[item.TechnicalName].AssetId, shield.Health, shield.MaxHealth));
                string? ended = Step(ShieldRepair, use.Frame);
                LogUse(item, ShieldRepair.Repaired, before);
                if (ended is not null)
                {
                    EndRepair(ended);
                }

                break;
            }
            case HealingEffectKind.Shield:
            {
                ShieldVitals shield = _vitals.Shield;
                _vitals.SetShieldHealth(HealingRules.Restore(shield.Health, item.Amount, shield.MaxHealth));
                LogUse(item, _vitals.Shield.Health - shield.Health, before);
                break;
            }
            case HealingEffectKind.Stamina:
                GiveStamina(item, use.Frame, startedAt);
                LogUse(item, item.Amount, before);
                break;
            case HealingEffectKind.Revive:
                _log.Add($"player {_player} used {item.TechnicalName} (revive): no downed target in range");
                break;
        }
    }

    /// <summary>
    /// Applies a completed defibrillator use (<see cref="HealingEffectKind.Revive"/>) to a downed target: revives them
    /// with <see cref="HealingRules.HealthAfterRevive"/>, plays the completion effect, and logs the outcome.
    /// </summary>
    /// <param name="use">The completed revive item use.</param>
    /// <param name="targetId">The downed target's player id.</param>
    /// <param name="target">The downed target's vitals.</param>
    /// <returns>True when the target was revived; false when they were not downed or were being knocked out.</returns>
    public bool CompleteDefib(CompletedUse use, long targetId, PlayerVitals target)
    {
        ArgumentNullException.ThrowIfNull(use);
        ArgumentNullException.ThrowIfNull(target);
        HealingItemDefinition item = use.Item;
        if (item.Kind != HealingEffectKind.Revive)
        {
            throw new ArgumentException($"{item.TechnicalName} is not a revive item.", nameof(use));
        }

        GoOnFrom(use.Frame);
        double health = HealingRules.HealthAfterRevive(item, 0, target.MaxHealth);
        if (!target.DefibRevive(health))
        {
            _log.Add($"player {_player} used {item.TechnicalName} on player {targetId} (revive failed)");
            return false;
        }

        if (item.FinishUseEffect is not null)
        {
            _finished.Enqueue(item);
            if (_finished.Count > TickCapacity)
            {
                _finished.Dequeue();
            }
        }

        _log.Add(string.Create(CultureInfo.InvariantCulture,
            $"player {_player} revived player {targetId} with {item.TechnicalName}: health -> {target.Health:0.###}"));
        return true;
    }

    /// <summary>Applies the heals and repair steps due by an input frame and ends what is finished.</summary>
    /// <param name="frame">The newest input frame the character's simulation reached.</param>
    public void Advance(uint frame)
    {
        GoOnFrom(frame);
        _frame = frame;
        foreach (HealOverTimeRun run in _heals.ToArray())
        {
            if (Step(run, frame) is { } ended)
            {
                End(run, ended);
            }
        }

        if (ShieldRepair is { } repair && Step(repair, frame) is { } reason)
        {
            EndRepair(reason);
        }

        AdvanceStamina(frame);
    }

    /// <summary>The player's next client counts its input frames anew: what runs goes on from its first one.</summary>
    public void Rebase() => _rebase = true;

    // The first frame of a new client: what runs is as far into its effect as at the last client's newest frame. A start before
    // the new client's frame 0 wraps around.
    private void GoOnFrom(uint frame)
    {
        if (!_rebase)
        {
            return;
        }

        _rebase = false;
        _heals.ForEach(run => run.StartFrame += frame - _frame);
        _staminaRuns.ForEach(run => run.StartFrame += frame - _frame);
        ShieldRepair?.StartFrame += frame - _frame;
        _frame = frame;
    }

    // Every running heal over time is cancelled by damage (its effect carries GameplayEffect.CancelOnDamage).
    private void CancelHealsOverTime()
    {
        foreach (HealOverTimeRun run in _heals.ToArray())
        {
            End(run, Damaged);
        }
    }

    // Going down ends every heal over time (the downed status removes the healing over time effects), the shield repair and what
    // gives stamina.
    private void CancelHealing()
    {
        foreach (HealOverTimeRun run in _heals.ToArray())
        {
            End(run, Downed);
        }

        EndRepair(Downed);
        CancelStamina();
    }

    // Gives health back through an item; returns how much the character gained.
    private double Heal(HealingItemDefinition item, double amount)
    {
        double healed = _vitals.Heal(amount);
        if (healed > 0)
        {
            Healed?.Invoke(item, healed);
        }

        return healed;
    }

    // Applies the heals due by the frame, none on the application frame and none once health is full; returns why the heal
    // ended, if it did.
    private string? Step(HealOverTimeRun run, uint frame)
    {
        double elapsed = Seconds(run.StartFrame, frame);
        int due = elapsed <= 0 ? 0 : run.Heal.ExecutionsDueBy(elapsed);
        while (run.Executed < due && !_vitals.IsFullHealth)
        {
            double previous = _vitals.Health;
            run.Healed += Heal(run.Item, run.Heal.PerExecution);
            run.Executed++;
            _ticks.Enqueue(new HealTick(run.Heal.PerExecution, previous, _vitals.Health));
            if (_ticks.Count > TickCapacity)
            {
                _ticks.Dequeue();
            }
        }

        return run.Executed >= run.Heal.Executions ? Done : _vitals.IsFullHealth ? Full : null;
    }

    // Applies the repair steps due by the frame on the shield it started on; returns why the repair ended, if it did.
    private string? Step(ShieldRepairRun run, uint frame)
    {
        if (_vitals.ShieldItem?.Id != run.Shield || !_vitals.HasShield)
        {
            return Removed;
        }

        int due = run.Repair.StepsDueBy(Seconds(run.StartFrame, frame));
        if (due <= run.Steps)
        {
            return RepairEnd(run);
        }

        ShieldVitals shield = _vitals.Shield;
        _vitals.SetShieldHealth(HealingRules.Restore(shield.Health, run.Repair.AmountAfter(due) - run.Repair.AmountAfter(run.Steps), shield.MaxHealth));
        run.Repaired += _vitals.Shield.Health - shield.Health;
        run.Steps = due;
        return RepairEnd(run);
    }

    // Seconds from an effect's start to a frame, negative before it; right also for a start that wrapped around (Advance).
    private static double Seconds(uint start, uint frame) => unchecked((int)(frame - start)) * PawnBlackboard.TickSeconds;

    // Why the repair ended after its steps so far, or null when it goes on.
    private string? RepairEnd(ShieldRepairRun run) => run.Steps >= run.Repair.Steps ? Done : _vitals.ShieldIsFull ? Full : null;

    private void End(HealOverTimeRun run, string reason)
    {
        _heals.Remove(run);
        LogEnd("heal over time", run.Item, reason, run.Healed, run.Executed, "heals");
    }

    private void EndRepair(string reason)
    {
        if (ShieldRepair is not { } run)
        {
            return;
        }

        ShieldRepair = null;
        LogEnd("shield repair", run.Item, reason, run.Repaired, run.Steps, "steps");
    }

    private void LogUse(HealingItemDefinition item, double applied, (double Health, double Shield) before)
    {
        string kind = item.Kind switch
        {
            HealingEffectKind.Shield => "shield",
            HealingEffectKind.Stamina => "stamina",
            _ => "health",
        };
        _log.Add(string.Create(CultureInfo.InvariantCulture,
            $"player {_player} used {item.TechnicalName} ({kind}{(item.OverTime ? " over time" : "")}): applied {applied:0.###} health {before.Health:0.###} -> {_vitals.Health:0.###} shield {before.Shield:0.###} -> {_vitals.Shield.Health:0.###}"));
    }

    private void LogEnd(string what, HealingItemDefinition item, string reason, double applied, int count, string unit) =>
        _log.Add(string.Create(CultureInfo.InvariantCulture,
            $"player {_player} {what} of {item.TechnicalName} ended ({reason}): applied {applied:0.###} in {count} {unit} health {_vitals.Health:0.###} shield {_vitals.Shield.Health:0.###}"));
}
