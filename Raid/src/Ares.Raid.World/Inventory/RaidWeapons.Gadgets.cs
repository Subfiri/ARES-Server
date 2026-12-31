using Ares.Raid.World.Movement;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

public sealed partial class RaidWeapons
{
    // A gadget's use never completes on its own: it runs for as long as its ability does.
    private static readonly HandItemUse s_gadgetUse = new(double.PositiveInfinity, Consumes: false, WalkOnPrimaryUse: false, BlockSprintDuringPrimaryUse: false);

    private GadgetRun? _activeGadget;

    /// <summary>The currently active held gadget, or null when none is active.</summary>
    public ActiveGadgetState? ActiveGadget => _activeGadget is { } active
        ? new ActiveGadgetState(active.Item, active.Asset, active.Definition.Kind, active.StartedAtFrame, Active: true, active.Definition.GrantedAbility)
        : null;

    /// <summary>Whether the active gadget is still within its <c>ActivationDelay</c>, so nothing drains from it yet.</summary>
    public bool GadgetActivating => _activeGadget is { } active && !DelayPassed(_frame, active.StartedAtFrame, active.Definition);

    /// <summary>Whether the last ended gadget ability also stopped item use (<c>bStopUsingItemWhenAbilityEnds</c>).</summary>
    public bool GadgetUseStopped { get; private set; }

    /// <summary>Whether the player currently has a sight-suppressing gadget (such as Photoelectric Cloak) active.</summary>
    public bool Cloaked => _activeGadget is { Definition.SuppressesArcSight: true };

    /// <summary>Whether an active gadget past its activation delay keeps gadget power from recharging.</summary>
    private bool GadgetPowerPaused => _activeGadget is { } active && DelayPassed(_frame, active.StartedAtFrame, active.Definition);

    /// <summary>Starts, ticks activation delay or gadget power drain for, or ends a supported gadget in hand for one input frame.</summary>
    private void UpdateGadget(WeaponInput input, uint frame, HandState hand, double elapsedSeconds, MoodInput mood)
    {
        bool aiming = input.AnySecondaryDown && !mood.AimBlocked;
        Guid? cancelled = _cancelRequested;
        if (_activeGadget is { } active)
        {
            bool stillHeld = hand.Current.Node is { } heldNode && heldNode.Item == active.Item
                && hand.Phase != WeaponProtocol.EquipPhaseUnequipping;
            bool stillUsable = stillHeld && Belt(active.Item) is { Amount: > 0 }
                && (active.Definition.DrainPerSecond <= 0 || _hookPower.Power > 0);
            // The power of binoculars is their second zoom step: it lasts while the player aims and holds the button.
            bool released = IsBinoculars(active.Definition.Kind)
                ? !input.FireDown || !aiming
                : active.Definition.CancelAbilityOnStopUse && !input.FireDown;
            if (!stillUsable || input.FireBlocked || cancelled == active.Item || released)
            {
                EndActiveGadget(active, frame,
                    !stillUsable || released ? ItemUseProtocol.InputReleasedEndUseReason : ItemEndUseReason.Cancelled,
                    endedByAbility: !stillUsable);
            }
            else if (DelayPassed(frame, active.StartedAtFrame, active.Definition))
            {
                ChargeDelayedCost(active, frame);
                if (_activeGadget is { Definition.DrainPerSecond: > 0 } draining && elapsedSeconds > 0)
                {
                    if (_hookPower.Consume(draining.Definition.DrainPerSecond * elapsedSeconds, frame))
                    {
                        Version++;
                    }

                    if (_hookPower.Power <= 0)
                    {
                        EndActiveGadget(draining, frame, ItemUseProtocol.InputReleasedEndUseReason, endedByAbility: true);
                    }
                }
            }

            if (_activeGadget is not null)
            {
                return;
            }
        }

        if (hand.Current.Node is not { } node || !ItemUpdates(frame, hand)
            || input is not { FireDown: true, AllowPrimary: true, FireBlocked: false }
            || cancelled == node.Item)
        {
            return;
        }

        if (node.Asset is < 0 or > ushort.MaxValue)
        {
            return;
        }

        ushort asset = (ushort)node.Asset;
        if (_items.Gadgets.TryGetValue(asset, out GadgetDefinition? gadget)
            && (!IsBinoculars(gadget.Kind) || aiming)
            && CanStartGadget(node.Item, gadget))
        {
            StartGadget(node, asset, gadget, frame);
        }
    }

    /// <summary>The held item with what binoculars in hand do to movement: aiming enables zoom and walks slower.</summary>
    private HeldItemInput WithBinoculars(HeldItemInput held, HandState hand) =>
        hand.Current.Node is { Asset: >= 0 and <= ushort.MaxValue } node
            && _items.Gadgets.TryGetValue((ushort)node.Asset, out GadgetDefinition? gadget)
            && IsBinoculars(gadget.Kind)
            ? held with
            {
                Item = held.Item with { WalkOnSecondaryUse = true },
                EnablesZoom = true,
                ZoomAllowed = true,
            }
            : held;

    private static bool IsBinoculars(GadgetKind kind) =>
        kind is GadgetKind.CommonBinoculars or GadgetKind.IntegratedBinoculars;

    private bool CanStartGadget(Guid item, GadgetDefinition gadget)
    {
        if (Belt(item) is not { Amount: > 0 })
        {
            return false;
        }

        bool needsEnergy = gadget.ActivationCost > 0 || gadget.DrainPerSecond > 0;
        if (needsEnergy && _hookPower.Power <= 0)
        {
            return false;
        }

        // bUseDynamicActivationCost means the item computes its own cost; it does not make activation free.
        if (!ChargesUpfront(gadget))
        {
            return true;
        }

        return gadget.DrainPerSecond > 0
            ? _hookPower.Power > gadget.ActivationCost
            : _hookPower.Power >= gadget.ActivationCost;
    }

    private void StartGadget(ItemNode node, ushort asset, GadgetDefinition gadget, uint frame)
    {
        bool upfront = ChargesUpfront(gadget);
        if (upfront)
        {
            _hookPower.Consume(gadget.ActivationCost, frame);
            if (gadget.DrainPerSecond > 0 && _hookPower.Power <= 0)
            {
                return;
            }
        }

        int stale = node.Uses.FindLastIndex(use => use.End is { } end && end + 64 < frame);
        if (stale > 0)
        {
            node.Uses.RemoveRange(0, stale);
        }

        // The item's node says it is being used and since when, the way a healing item's does.
        NodeUse use = new(s_gadgetUse, frame, null);
        node.Uses.Add(use);
        _latestUse = (node.Item, use);
        GadgetUseStopped = false;
        _activeGadget = new GadgetRun(node.Item, asset, gadget, frame, use, upfront);
        Version++;
    }

    /// <summary>Charges the switch-on cost at the end of the delay when <c>bUseActivationDelay</c> moved it there.</summary>
    private void ChargeDelayedCost(GadgetRun active, uint frame)
    {
        if (active.CostCharged || active.Definition is not { UseActivationDelay: true, ShouldAutomaticallyConsumeActivationCost: true, ActivationCost: > 0 })
        {
            return;
        }

        if (_hookPower.Power < active.Definition.ActivationCost)
        {
            EndActiveGadget(active, frame, ItemEndUseReason.Cancelled, endedByAbility: true);
            return;
        }

        _hookPower.Consume(active.Definition.ActivationCost, frame);
        _activeGadget = active with { CostCharged = true };
        Version++;
    }

    private void EndActiveGadget(GadgetRun active, uint frame, ItemEndUseReason reason, bool endedByAbility)
    {
        active.Use.Finish(frame, reason, timed: false);
        _activeGadget = null;
        GadgetUseStopped = endedByAbility && active.Definition.StopUsingItemWhenAbilityEnds;
        Version++;
    }

    // Whether the switch-on cost comes off as the use starts, rather than at the end of the activation delay.
    private static bool ChargesUpfront(GadgetDefinition gadget) =>
        gadget is { UseActivationDelay: false, ShouldAutomaticallyConsumeActivationCost: true, ActivationCost: > 0 };

    // Nothing drains until ActivationDelay has passed since the use started, whatever bUseActivationDelay says.
    private static bool DelayPassed(uint frame, uint startedAt, GadgetDefinition gadget) =>
        gadget.ActivationDelaySeconds <= 0 || (frame >= startedAt && frame - startedAt >= SimulationUnits.Frames(gadget.ActivationDelaySeconds));

    /// <summary>One gadget's run, from the frame its use started to the frame its ability ends.</summary>
    private sealed record GadgetRun(Guid Item, ushort Asset, GadgetDefinition Definition, uint StartedAtFrame, NodeUse Use, bool CostCharged);
}
