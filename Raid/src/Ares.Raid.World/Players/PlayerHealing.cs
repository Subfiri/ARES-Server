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

    /// <summary>User id of who used the item.</summary>
    public long By { get; init; }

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
public sealed record HealTick(double Amount, double PreviousHealth, double CurrentHealth)
{
    /// <summary>User id of who used the item.</summary>
    public long By { get; init; }
}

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

/// <summary>An equip charge-up (<see cref="ShieldDefinition.EquipChargeUp"/>) running on a newly equipped shield.</summary>
public sealed class ShieldChargeUpRun
{
    internal ShieldChargeUpRun(ShieldDefinition shieldType, ShieldRepair chargeUp, uint startFrame, Guid shield)
    {
        ShieldType = shieldType;
        ChargeUp = chargeUp;
        StartFrame = startFrame;
        Shield = shield;
    }

    /// <summary>The equipped shield's definition.</summary>
    public ShieldDefinition ShieldType { get; }

    /// <summary>Its steps.</summary>
    public ShieldRepair ChargeUp { get; }

    /// <summary>Input frame it started on.</summary>
    public uint StartFrame { get; internal set; }

    /// <summary>Inventory identity of the shield it charges.</summary>
    public Guid Shield { get; }

    /// <summary>Steps applied so far.</summary>
    public int Steps { get; internal set; }

    /// <summary>Shield health given so far.</summary>
    public double Charged { get; internal set; }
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
    private Guid? _lastShieldId;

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
        _lastShieldId = _vitals.ShieldItem?.Id;
        _vitals.Damaged += _ => CancelHealsOverTime();
        _vitals.StatusChanged += status =>
        {
            if (status != PlayerStateStatus.Alive)
            {
                CancelHealing();
            }
        };
    }

    /// <summary>Called with every heal an item gave the character, the user id of who used it and the health they gained.</summary>
    internal Action<HealingItemDefinition, long, double>? Healed { get; set; }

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

    /// <summary>The equip charge-up (<see cref="ShieldDefinition.EquipChargeUp"/>) running on the equipped shield, or null.</summary>
    public ShieldChargeUpRun? EquipChargeUp { get; private set; }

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
    /// its first heal on the next frame) or its shield repair, and one that restores stamina gives it (<see cref="TakeStamina"/>)
    /// and its health. The damage an item deals is left to the caller.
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
        Restore(use.Item, use.Frame, _player, startedAt, startedAtUtc);
    }

    /// <summary>Applies an item another raider used on the character, as if it had completed on the character's own newest input frame.</summary>
    /// <param name="item">The item.</param>
    /// <param name="by">User id of who used it.</param>
    /// <param name="startedAt">Raid world time of the completion, in seconds.</param>
    /// <param name="startedAtUtc">Wall-clock time of the completion.</param>
    public void Receive(HealingItemDefinition item, long by, double startedAt, DateTime startedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(item);
        Restore(item, _frame, by, startedAt, startedAtUtc);
    }

    private void Restore(HealingItemDefinition item, uint frame, long by, double startedAt, DateTime startedAtUtc)
    {
        (double Health, double Shield) before = (_vitals.Health, _vitals.Shield.Health);

        switch (item.Kind)
        {
            case HealingEffectKind.Health when item.OverTime:
            {
                EnqueueFinished(item);
                HealOverTimeRun run = new(++_healCount, item, HealingRules.StartHealOverTime(item, _vitals.Health), frame, startedAt) { By = by };
                _heals.Add(run);
                string? ended = Step(run, frame);
                LogUse(item, by, run.Healed, before);
                if (ended is not null)
                {
                    End(run, ended);
                }

                break;
            }
            case HealingEffectKind.Health:
                EnqueueFinished(item);
                LogUse(item, by, Heal(item, by, item.Amount), before);
                break;
            case HealingEffectKind.Shield when item.OverTime:
            {
                ShieldVitals shield = _vitals.Shield;
                if (_vitals.ShieldItem is not { } equipped || !_vitals.HasShield)
                {
                    LogUse(item, by, 0, before);
                    break;
                }

                EnqueueFinished(item);
                EndChargeUp("repaired");
                ShieldRepair repair = HealingRules.StartShieldRepair(item, shield.Health);
                ShieldRepair = new ShieldRepairRun(item, repair, frame, equipped.Id,
                    new ShieldRepairShown(repair.TargetValue, startedAtUtc, _items.ByTechnicalName[item.TechnicalName].AssetId, shield.Health, shield.MaxHealth));
                string? ended = Step(ShieldRepair, frame);
                LogUse(item, by, ShieldRepair.Repaired, before);
                if (ended is not null)
                {
                    EndRepair(ended);
                }

                break;
            }
            case HealingEffectKind.Shield:
            {
                ShieldVitals shield = _vitals.Shield;
                if (_vitals.ShieldItem is null || !_vitals.HasShield)
                {
                    LogUse(item, by, 0, before);
                    break;
                }

                EnqueueFinished(item);
                _vitals.SetShieldHealth(HealingRules.Restore(shield.Health, item.Amount, shield.MaxHealth));
                LogUse(item, by, _vitals.Shield.Health - shield.Health, before);
                break;
            }
            case HealingEffectKind.Stamina:
                EnqueueFinished(item);
                GiveStamina(item, frame, startedAt);
                _ = Heal(item, by, item.Health);
                LogUse(item, by, item.Amount, before);
                break;
            case HealingEffectKind.Revive:
                _log.Add($"player {_player} used {item.TechnicalName} (revive): no downed target in range");
                break;
        }
    }

    private void EnqueueFinished(HealingItemDefinition item)
    {
        if (item.FinishUseEffect is not null)
        {
            _finished.Enqueue(item);
            if (_finished.Count > TickCapacity)
            {
                _finished.Dequeue();
            }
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

        AdvanceEquipChargeUp(frame);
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
        EquipChargeUp?.StartFrame += frame - _frame;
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
        EndChargeUp(Downed);
        CancelStamina();
    }

    // Gives health back through an item somebody used; returns how much the character gained.
    private double Heal(HealingItemDefinition item, long by, double amount)
    {
        double healed = _vitals.Heal(amount);
        if (healed > 0)
        {
            Healed?.Invoke(item, by, healed);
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
            run.Healed += Heal(run.Item, run.By, run.Heal.PerExecution);
            run.Executed++;
            _ticks.Enqueue(new HealTick(run.Heal.PerExecution, previous, _vitals.Health) { By = run.By });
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

    // Starts equip charge-up when a different shield below full charge is equipped, and steps any active charge-up.
    private void AdvanceEquipChargeUp(uint frame)
    {
        Guid? currentId = _vitals.ShieldItem?.Id;
        if (currentId != _lastShieldId)
        {
            EndChargeUp(Removed);
            _lastShieldId = currentId;
            if (currentId is { } id
                && _vitals.Status == PlayerStateStatus.Alive
                && ShieldRepair is null
                && _vitals.HasShield
                && !_vitals.ShieldIsFull
                && _vitals.ShieldType is { EquipChargeUp: { ArmorPerSecond: > 0, ReceivePeriod: > 0 } } shieldType)
            {
                ShieldRepair chargeUp = HealingRules.StartShieldChargeUp(shieldType, _vitals.Shield.Health);
                if (chargeUp.Steps > 0)
                {
                    EquipChargeUp = new ShieldChargeUpRun(shieldType, chargeUp, frame, id);
                }
            }
        }

        if (EquipChargeUp is { } run && StepChargeUp(run, frame) is { } reason)
        {
            EndChargeUp(reason);
        }
    }

    // Applies the equip charge-up steps due by the frame on the shield it started on; returns why it ended, if it did.
    private string? StepChargeUp(ShieldChargeUpRun run, uint frame)
    {
        if (_vitals.ShieldItem?.Id != run.Shield || !_vitals.HasShield)
        {
            return Removed;
        }

        int due = run.ChargeUp.StepsDueBy(Seconds(run.StartFrame, frame));
        if (due <= run.Steps)
        {
            return ChargeUpEnd(run);
        }

        ShieldVitals shield = _vitals.Shield;
        _vitals.SetShieldHealth(HealingRules.Restore(shield.Health, run.ChargeUp.AmountAfter(due) - run.ChargeUp.AmountAfter(run.Steps), shield.MaxHealth));
        run.Charged += _vitals.Shield.Health - shield.Health;
        run.Steps = due;
        return ChargeUpEnd(run);
    }

    private string? ChargeUpEnd(ShieldChargeUpRun run) => run.Steps >= run.ChargeUp.Steps ? Done : _vitals.ShieldIsFull ? Full : null;

    private void EndChargeUp(string reason)
    {
        if (EquipChargeUp is not { } run)
        {
            return;
        }

        EquipChargeUp = null;
        _log.Add(string.Create(CultureInfo.InvariantCulture,
            $"player {_player} shield equip charge-up ended ({reason}): applied {run.Charged:0.###} in {run.Steps} steps health {_vitals.Health:0.###} shield {_vitals.Shield.Health:0.###}"));
    }

    private void LogUse(HealingItemDefinition item, long by, double applied, (double Health, double Shield) before)
    {
        string kind = item.Kind switch
        {
            HealingEffectKind.Shield => "shield",
            HealingEffectKind.Stamina => "stamina",
            _ => "health",
        };
        _log.Add(string.Create(CultureInfo.InvariantCulture,
            $"player {by} used {item.TechnicalName}{(by == _player ? "" : $" on player {_player}")} ({kind}{(item.OverTime ? " over time" : "")}): applied {applied:0.###} health {before.Health:0.###} -> {_vitals.Health:0.###} shield {before.Shield:0.###} -> {_vitals.Shield.Health:0.###}"));
    }

    private void LogEnd(string what, HealingItemDefinition item, string reason, double applied, int count, string unit) =>
        _log.Add(string.Create(CultureInfo.InvariantCulture,
            $"player {_player} {what} of {item.TechnicalName} ended ({reason}): applied {applied:0.###} in {count} {unit} health {_vitals.Health:0.###} shield {_vitals.Shield.Health:0.###}"));
}
