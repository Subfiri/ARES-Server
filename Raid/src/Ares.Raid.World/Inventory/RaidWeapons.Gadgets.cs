using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

public sealed partial class RaidWeapons
{
    private (Guid Item, ushort Asset, GadgetDefinition Definition, uint StartedAtFrame)? _activeGadget;
    private (Guid Item, ushort Asset, GadgetDefinition Definition, double RemainingSeconds)? _pendingGadget;

    /// <summary>The currently active held gadget, or null when none is active.</summary>
    public ActiveGadgetState? ActiveGadget => _activeGadget is { } active
        ? new ActiveGadgetState(active.Item, active.Asset, active.Definition.Kind, active.StartedAtFrame, Active: true, active.Definition.GrantedAbility)
        : null;

    /// <summary>Whether a gadget is waiting for its <c>ActivationDelay</c> before switching on.</summary>
    public bool GadgetActivating => _pendingGadget is not null;

    /// <summary>Whether the last ended gadget ability also stopped item use (<c>bStopUsingItemWhenAbilityEnds</c>).</summary>
    public bool GadgetUseStopped { get; private set; }

    /// <summary>Whether the player currently has a sight-suppressing gadget (such as Photoelectric Cloak) active.</summary>
    public bool Cloaked => _activeGadget is { Definition.SuppressesArcSight: true };

    /// <summary>Starts, ticks activation delay or gadget power drain for, or ends a supported gadget in hand for one input frame.</summary>
    private void UpdateGadget(WeaponInput input, uint frame, HandState hand, double elapsedSeconds)
    {
        Guid? cancelled = _cancelRequested;
        if (_activeGadget is { } active)
        {
            bool stillHeld = hand.Current.Node is { } heldNode && heldNode.Item == active.Item
                && hand.Phase != WeaponProtocol.EquipPhaseUnequipping;
            ContainerItem? carried = Belt(active.Item);
            bool stillUsable = stillHeld && carried is { Amount: > 0 } && (active.Definition.DrainPerSecond <= 0 || _hookPower.Power > 0);
            bool stopRequested = input.FireBlocked
                || cancelled == active.Item
                || (active.Definition.CancelAbilityOnStopUse && !input.FireDown);
            if (!stillUsable || stopRequested)
            {
                EndActiveGadget(active.Definition, endedByAbility: !stillUsable);
            }
            else if (active.Definition.DrainPerSecond > 0 && elapsedSeconds > 0)
            {
                if (_hookPower.Consume(active.Definition.DrainPerSecond * elapsedSeconds, frame))
                {
                    Version++;
                }

                if (_hookPower.Power <= 0)
                {
                    EndActiveGadget(active.Definition, endedByAbility: true);
                }
            }

            if (_activeGadget is not null)
            {
                return;
            }
        }

        if (_pendingGadget is { } pending)
        {
            bool stillHeld = hand.Current.Node is { } pendingNode && pendingNode.Item == pending.Item
                && hand.Phase != WeaponProtocol.EquipPhaseUnequipping;
            bool validPending = stillHeld
                && input is { FireDown: true, AllowPrimary: true, FireBlocked: false }
                && cancelled != pending.Item
                && Belt(pending.Item) is { Amount: > 0 };
            if (!validPending)
            {
                _pendingGadget = null;
                return;
            }

            double remaining = pending.RemainingSeconds - Math.Max(0, elapsedSeconds);
            if (remaining > 0)
            {
                _pendingGadget = pending with { RemainingSeconds = remaining };
                return;
            }

            _pendingGadget = null;
            TryActivateGadget(pending.Item, pending.Asset, pending.Definition, frame);
            return;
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
        if (!_items.Gadgets.TryGetValue(asset, out GadgetDefinition? gadget))
        {
            return;
        }

        if (!CanStartGadget(node.Item, gadget))
        {
            return;
        }

        GadgetUseStopped = false;
        if (gadget is { UseActivationDelay: true, ActivationDelaySeconds: > 0 })
        {
            _pendingGadget = (node.Item, asset, gadget, gadget.ActivationDelaySeconds);
            return;
        }

        TryActivateGadget(node.Item, asset, gadget, frame);
    }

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
        bool consumesActivationCost = gadget is { ShouldAutomaticallyConsumeActivationCost: true, ActivationCost: > 0 };
        return !consumesActivationCost || _hookPower.Power >= gadget.ActivationCost;
    }

    private void TryActivateGadget(Guid item, ushort asset, GadgetDefinition gadget, uint frame)
    {
        if (!CanStartGadget(item, gadget))
        {
            return;
        }

        bool consumesActivationCost = gadget is { ShouldAutomaticallyConsumeActivationCost: true, ActivationCost: > 0 };
        if (consumesActivationCost)
        {
            _hookPower.Consume(gadget.ActivationCost, frame);
            if (gadget.DrainPerSecond > 0 && _hookPower.Power <= 0)
            {
                return;
            }
        }

        GadgetUseStopped = false;
        _activeGadget = (item, asset, gadget, frame);
        Version++;
    }

    private void EndActiveGadget(GadgetDefinition definition, bool endedByAbility)
    {
        _activeGadget = null;
        GadgetUseStopped = endedByAbility && definition.StopUsingItemWhenAbilityEnds;
        Version++;
    }
}
