using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Movement;

/// <summary>Movement node whose stamina drain effect is active.</summary>
public enum StaminaDrainSource : byte
{
    /// <summary>Ground sprint (the ground node's sprint drain).</summary>
    GroundSprint = 0,

    /// <summary>Sprinting up a ladder (the ladder node's sprint drain).</summary>
    LadderSprint = 1,

    /// <summary>Running up a wall (the wall climb node's drain).</summary>
    WallRun = 2,
}

/// <summary>The active stamina drain effect.</summary>
/// <param name="Source">Node that applied it.</param>
/// <param name="Ticks">Ticks since it was applied.</param>
public readonly record struct StaminaDrain(StaminaDrainSource Source, int Ticks)
{
    /// <summary>What the flow meter multiplied its cost by when it was applied, which holds for as long as it is active.</summary>
    public double CostMultiplier { get; init; } = 1;

    /// <summary>
    /// Whether the effect executes on this tick: on the one that applied it, then every period. The first period is
    /// counted from the tick after.
    /// </summary>
    public bool Executes => Ticks == 0 || (Ticks > 1 && (Ticks - 1) % StaminaSimulation.DrainPeriodTicks == 0);
}

/// <summary>Stamina state of one character, owned by the server.</summary>
/// <param name="Stamina">Stamina attribute, within [0, <paramref name="Maximum"/>].</param>
/// <param name="Maximum">Maximum stamina attribute.</param>
/// <param name="RechargeRate">Recharge-rate attribute, stamina per second before the load reduces it.</param>
/// <param name="RechargeTicks">Ticks since the recharge effect was applied (when the character spawned).</param>
/// <param name="Drain">The active drain effect, if any.</param>
/// <param name="Exhausted">
/// Whether the persistent action layer marks the character exhausted (<see cref="PawnBlackboard.ExhaustedActionFlag"/>).
/// It follows the stamina of the tick before, and the movement reads it on the tick after.
/// </param>
public readonly record struct StaminaState(float Stamina, float Maximum, float RechargeRate, int RechargeTicks, StaminaDrain? Drain = null, bool Exhausted = false)
{
    /// <summary>A newly spawned character with full stamina, on the tick its recharge effect is applied.</summary>
    /// <param name="profile">The character's stamina profile.</param>
    /// <returns>The state.</returns>
    public static StaminaState Full(StaminaProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return new StaminaState(profile.Maximum, profile.Maximum, (float)StaminaParameters.StartingRechargeRate, 0);
    }

    /// <summary>
    /// Ticks since a run on fumes started, or null while none runs: with the skill Sprinting On Fumes a sprint with next to
    /// no stamina left goes on, and nothing costs stamina meanwhile.
    /// </summary>
    public int? Fumes { get; init; }

    /// <summary>Simulation time units for which the last run on fumes still blocks the recharge.</summary>
    public int FumesRechargeBlock { get; init; }

    /// <summary>Whether a run on fumes, this one or the last, keeps the stamina from recharging.</summary>
    public bool RechargeBlockedByFumes => Fumes is not null || FumesRechargeBlock > 0;

    /// <summary>The state after a run on fumes ends: no stamina left, and none recharges for a while.</summary>
    /// <returns>The state; the same one when no run was on.</returns>
    public StaminaState EndRunOnFumes()
    {
        if (Fumes is not { } ticks)
        {
            return this;
        }

        double seconds = StaminaParameters.FumesRechargeBlockSeconds + (ticks * PawnBlackboard.TickSeconds * StaminaParameters.FumesRechargeBlockShare);
        return this with
        {
            Stamina = 0,
            Fumes = null,
            FumesRechargeBlock = (int)Math.Round(Math.Min(seconds, StaminaParameters.FumesRechargeBlockMaximumSeconds) * PawnBlackboard.TimePerSecond),
        };
    }
}

/// <summary>What the moves a character started on a tick cost, before its attributes scale them.</summary>
/// <param name="Traversal">Cost of a jump and a vault.</param>
/// <param name="DodgeRoll">Cost of a dodge roll.</param>
/// <param name="Slide">Cost of a slide, which nothing scales.</param>
/// <param name="Melee">Cost of an attack with a melee item.</param>
/// <param name="Bash">Cost of a bash with a gun, which only the flow meter scales.</param>
public readonly record struct StaminaCosts(double Traversal = 0, double DodgeRoll = 0, double Slide = 0, double Melee = 0, double Bash = 0)
{
    /// <summary>Cost of a ram, which nothing scales.</summary>
    public double Ram { get; init; }

    /// <summary>Cost of a tick on the Grappling Hook's rope (its catch, climbing and pumping), which is assumed not to be scaled.</summary>
    public double Swing { get; init; }

    /// <summary>What the moves cost a character.</summary>
    /// <param name="profile">The character's stamina profile.</param>
    /// <param name="flow">What the flow meter multiplies them by.</param>
    /// <returns>The stamina.</returns>
    public double For(StaminaProfile profile, double flow = 1)
    {
        ArgumentNullException.ThrowIfNull(profile);
        double scaled = (Traversal * profile.TraversalCostMultiplier) + (DodgeRoll * profile.DodgeRollCostMultiplier) + (Melee * profile.MeleeCostMultiplier);
        return ((scaled + Bash) * flow) + Slide + Ram + Swing;
    }
}

/// <summary>What the movement did to stamina during one tick.</summary>
/// <param name="Stance">Character stance the traversal component reports.</param>
/// <param name="Locomotion">Locomotion the traversal component reports.</param>
/// <param name="Drain">Node that wants its drain effect active after this tick, or null for none.</param>
/// <param name="Costs">The costs of the moves started this tick (roll, jump, vault, slide).</param>
/// <param name="AimMoving">Whether the held item makes the character walk or aim (lower walking recharge).</param>
/// <param name="Hanging">Whether the character holds still on a ladder or hangs on a rope.</param>
/// <param name="RechargeBlocked">Whether a tag below <c>Attribute.Stamina.BlockRecharge</c> is present for another reason than the drain (for example the slide's).</param>
/// <param name="Given">Stamina the character is given at once, before the tick's costs; negative when something takes it.</param>
/// <param name="FlowCostMultiplier">What the flow meter multiplies the costs of the moves and of a drain that starts by; a slide's stays the same.</param>
public readonly record struct StaminaInput(
    CharacterStance Stance,
    LocoMode Locomotion,
    StaminaDrainSource? Drain = null,
    StaminaCosts Costs = default,
    bool AimMoving = false,
    bool Hanging = false,
    bool RechargeBlocked = false,
    float Given = 0,
    double FlowCostMultiplier = 1);

/// <summary>
/// Stamina as the server's gameplay effects change it: instant costs, the periodic drain while sprinting and the
/// periodic recharge whose rate follows the stance, and the exhausted state it decides. Ticks are pawn simulation ticks.
/// </summary>
public static class StaminaSimulation
{
    /// <summary>Ticks between two executions of the drain effect.</summary>
    public static int DrainPeriodTicks { get; } = (int)Math.Round(StaminaParameters.DrainPeriodSeconds / PawnBlackboard.TickSeconds);

    /// <summary>Ticks between two executions of the recharge effect.</summary>
    public static int RechargePeriodTicks { get; } = (int)Math.Round(StaminaParameters.RechargePeriodSeconds / PawnBlackboard.TickSeconds);

    /// <summary>Stamina a vault costs when it starts.</summary>
    /// <param name="height">Height of the vaulted edge above the feet.</param>
    /// <returns>The cost.</returns>
    public static double VaultCost(double height) =>
        double.IsNaN(height) ? 0 : Math.Clamp(height / StaminaParameters.VaultFullCostHeight, 0, 1) * StaminaParameters.VaultCost;

    /// <summary>Recharge-rate attribute the traversal component sets for a stance and locomotion.</summary>
    /// <param name="input">What the movement did this tick.</param>
    /// <param name="profile">The character's stamina profile.</param>
    /// <returns>Stamina per second.</returns>
    public static double RechargeRate(StaminaInput input, StaminaProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        double rate = input.Stance switch
        {
            CharacterStance.Stand => input.Locomotion switch
            {
                LocoMode.Still => StaminaParameters.StillRechargeRate,
                LocoMode.Walking when input.AimMoving && !profile.WalkingRechargesMore => StaminaParameters.AimWalkingRechargeRate,
                LocoMode.Walking when input.AimMoving || !profile.WalkingRechargesMore => StaminaParameters.WalkingRechargeRate,
                LocoMode.Walking => StaminaParameters.StillRechargeRate,
                LocoMode.Running => StaminaParameters.RunningRechargeRate,
                _ => 0,
            },
            CharacterStance.Crouch => profile.CrouchedRechargeMultiplier
                * (input.Locomotion == LocoMode.Still ? StaminaParameters.CrouchedStillRechargeRate : StaminaParameters.CrouchedMovingRechargeRate),
            CharacterStance.Dbno => StaminaParameters.StillRechargeRate,
            CharacterStance.Slide => StaminaParameters.SlideRechargeRate,
            CharacterStance.Ladder or CharacterStance.Uncontrolled => input.Hanging ? StaminaParameters.HangingRechargeRate : 0,
            _ => 0,
        };
        return rate * profile.RechargeMultiplier;
    }

    /// <summary>Whether a character is exhausted: from the tick after its stamina ran out until the one after it recovered enough.</summary>
    /// <param name="before">The state of the tick before.</param>
    /// <param name="profile">The character's stamina profile.</param>
    /// <returns>True while exhausted.</returns>
    public static bool IsExhausted(StaminaState before, StaminaProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        // A character whose maximum lies below the threshold recovers with full stamina.
        double recovered = Math.Max(Math.Min(profile.ExhaustedExitThreshold, profile.Maximum), StaminaParameters.ExhaustedStateEnterThreshold);
        return before.Stamina < (before.Exhausted ? recovered : StaminaParameters.ExhaustedStateEnterThreshold);
    }

    /// <summary>
    /// Advances stamina by one tick: the exhausted state from the tick before, then the stamina it is given, the
    /// costs, the drain, the recharge rate and the recharge.
    /// </summary>
    /// <param name="state">State before the tick.</param>
    /// <param name="input">What the movement did this tick.</param>
    /// <param name="profile">The character's stamina profile.</param>
    /// <returns>The state after the tick.</returns>
    public static StaminaState Step(StaminaState state, StaminaInput input, StaminaProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        double flow = double.IsFinite(input.FlowCostMultiplier) && input.FlowCostMultiplier >= 0 ? input.FlowCostMultiplier : 1;
        float given = float.IsFinite(input.Given) ? input.Given : 0;
        StaminaDrain? drain = input.Drain is not { } source ? null
            : state.Drain is { } active && active.Source == source ? active with { Ticks = active.Ticks + 1 }
            : new StaminaDrain(source, 0) { CostMultiplier = flow };
        float stamina = Math.Clamp(state.Stamina + given, 0, profile.Maximum);
        if (!profile.CostsBlocked && state.Fumes is null)
        {
            stamina = Math.Max(0, stamina - (float)input.Costs.For(profile, flow));
            stamina = drain is { Executes: true } running
                ? Math.Max(0, stamina - (float)(DrainCost(running.Source) * profile.TraversalCostMultiplier * running.CostMultiplier))
                : stamina;
        }

        float rate = (float)RechargeRate(input, profile);
        int rechargeTicks = state.RechargeTicks + 1;
        if (drain is null && !input.RechargeBlocked && !state.RechargeBlockedByFumes && rechargeTicks % RechargePeriodTicks == 0)
        {
            stamina = Math.Min(profile.Maximum, stamina + ((float)StaminaParameters.RechargeCoefficient * (rate * profile.RechargeShare)));
        }

        StaminaState next = new(stamina, profile.Maximum, rate, rechargeTicks, drain, IsExhausted(state, profile))
        {
            Fumes = state.Fumes + 1 ?? (StartsOnFumes(state, drain, profile) ? 0 : null),
            FumesRechargeBlock = Math.Max(0, state.FumesRechargeBlock - PawnBlackboard.TimePerTick),
        };

        // Any other action than sprinting on the ground ends the run. How soon the game ends it once the sprint stops is not
        // known (its server keeps a short grace timer): it is assumed to end at once.
        return drain is { Source: StaminaDrainSource.GroundSprint } && !state.Exhausted ? next : next.EndRunOnFumes();
    }

    // Whether a sprint that was already draining goes on for free: with next to no stamina left at the start of the tick,
    // before the character is exhausted, and once the last run no longer blocks the recharge.
    private static bool StartsOnFumes(StaminaState before, StaminaDrain? drain, StaminaProfile profile) =>
        profile.RunsOnFumes && drain is { Source: StaminaDrainSource.GroundSprint, Ticks: > 0 }
        && before is { Exhausted: false, FumesRechargeBlock: 0, Stamina: <= StaminaParameters.FumesStamina };

    // What one execution of a drain removes.
    private static double DrainCost(StaminaDrainSource source) => -(source switch
    {
        StaminaDrainSource.LadderSprint => LadderParameters.SprintStaminaMagnitude,
        StaminaDrainSource.WallRun => WallRunParameters.DrainMagnitude,
        _ => StaminaParameters.SprintDrainMagnitude,
    });
}
