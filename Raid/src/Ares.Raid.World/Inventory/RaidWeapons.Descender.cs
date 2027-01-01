using Ares.Raid.World.Movement;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using static Ares.Raid.World.Inventory.SimulationUnits;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// The Powered Descender in hand. It is used while its control is held, on the ground as well. After its activation delay it
/// takes its switch-on cost at once and then gadget power for as long as it is used, and it pushes its holder
/// (<see cref="DescenderUse"/>). Letting go ends the use, and so does the tick the power runs out on, which still pushes.
/// Landing does not. It wears while it is used, and a worn out one does not start. Shots that hit it take power from it.
/// </summary>
public sealed partial class RaidWeapons
{
    // The input frame up to which the descender in use has taken power, and the one its power ran out on.
    private uint _descentPaidUntil;
    private uint? _descentPowerOut;

    /// <summary>
    /// How many shots have taken power from a descender. Its holder's client does not know of them: until a frame tells it, it
    /// glides on with the power it thinks it has.
    /// </summary>
    public int DescenderHits { get; private set; }

    /// <summary>
    /// Takes the power a shot costs the descender in use. Its end comes with the next input, once no power is left. The game
    /// says between which two amounts the power lies and that it depends on the damage, not how: that it is the damage itself
    /// within those bounds is a guess.
    /// </summary>
    /// <param name="damage">The damage of the shot.</param>
    public void HitDescender(double damage)
    {
        if (Descent is not { Thrust: var thrust })
        {
            return;
        }

        DescenderHits++;
        _ = _hookPower.Consume(Math.Clamp(damage, thrust.LeastPowerPerShot, Math.Max(thrust.LeastPowerPerShot, thrust.MostPowerPerShot)), _frame);
        Version++;
    }

    /// <summary>Whether a Powered Descender is used on the latest applied input frame.</summary>
    public bool DescenderInUse => Descent is not null;

    /// <summary>The Powered Descender's use on the latest applied input frame, or null when none is used on it.</summary>
    private DescenderUse? Descent
    {
        get
        {
            if (_latestUse is not { Use: { Item.Descender: { Descender: { } thrust } descender } use })
            {
                return null;
            }

            DescenderUse descent = new(thrust, use.Start, PushesFrom(use, descender), LastPush(use));
            return descent.Runs(_frame) ? descent : null;
        }
    }

    private bool MayDescend(GadgetItemDefinition descender, Guid item) => _hookPower.Power >= descender.ActivationCost && Belt(item) is { Durability: > 0 };

    // A tick counts as a tick of the use at its end, so the delay is over one frame before its length has passed since the first one.
    private static uint PushesFrom(NodeUse use, GadgetItemDefinition descender) => use.Start + Math.Max(1, Frames(descender.ActivationDelay)) - 1;

    private uint LastPush(NodeUse use) => use.End is not { } end ? uint.MaxValue : _descentPowerOut == end ? end : end - 1;

    /// <summary>Whether a descender in use keeps gadget power from recharging on a frame.</summary>
    private bool DescentHoldsPower(uint frame) =>
        _using is { } node && node.Uses[^1] is { End: null, Item.Descender: { } descender } use && frame >= PushesFrom(use, descender);

    /// <summary>One frame of a descender in use: its power, its wear, and its end once no power is left.</summary>
    private void Descend(uint frame)
    {
        if (!DescentHoldsPower(frame) || _using is not { } node || node.Uses[^1] is not { Item.Descender: { Descender: { } thrust } descender } use)
        {
            return;
        }

        if (use.CostPaidAt is null)
        {
            _hookPower.Consume(descender.ActivationCost, frame);
            _descentPaidUntil = PushesFrom(use, descender) - 1;
            use.CostPaidAt = frame;
            Version++;
        }

        _hookPower.Consume(descender.ContinuousCost * (frame - _descentPaidUntil) * PawnBlackboard.TickSeconds, frame);
        _descentPaidUntil = frame;
        if (_hookPower.Power <= 0)
        {
            _descentPowerOut = frame;
            End(node, use, frame, ItemEndUseReason.Cancelled, timed: false);
        }
        else if (frame >= _wornUntil + Frames(WearStepSeconds))
        {
            WearInUse(node.Item, thrust.WearPerSecond, frame);
            Version++;
        }
    }

    // The use ended on a frame. Unless its power ran out, the frame recharges again; its recharge was held back until here.
    private void StopDescending(GadgetItemDefinition descender, Guid item, NodeUse use, uint frame)
    {
        WearInUse(item, descender.Descender?.WearPerSecond ?? 0, frame);
        if (_descentPowerOut != frame && frame >= PushesFrom(use, descender))
        {
            _hookPower.Recharge(frame);
        }
    }
}
