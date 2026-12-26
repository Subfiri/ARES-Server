using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

public sealed partial class RaidWeapons
{
    private (Guid Item, ushort Asset, GadgetDefinition Definition, uint StartedAtFrame)? _activeGadget;

    /// <summary>The currently active held gadget, or null when none is active.</summary>
    public ActiveGadgetState? ActiveGadget => _activeGadget is { } active
        ? new ActiveGadgetState(active.Item, active.Asset, active.Definition.Kind, active.StartedAtFrame, Active: true, active.Definition.GrantedAbility)
        : null;

    /// <summary>Whether the player currently has a sight-suppressing gadget (such as Photoelectric Cloak) active.</summary>
    public bool Cloaked => _activeGadget is { Definition.SuppressesArcSight: true };

    /// <summary>Starts, ticks durability drain for, or ends a supported gadget in hand for one input frame.</summary>
    private void UpdateGadget(WeaponInput input, uint frame, HandState hand, double elapsedSeconds)
    {
        Guid? cancelled = _cancelRequested;
        if (_activeGadget is { } active)
        {
            bool stillHeld = hand.Current.Node is { } heldNode && heldNode.Item == active.Item
                && hand.Phase != WeaponProtocol.EquipPhaseUnequipping;
            ContainerItem? carried = Belt(active.Item);
            bool stillUsable = stillHeld && carried is { Amount: > 0 } && (active.Definition.DrainPerSecond <= 0 || carried.Durability > 0);
            if (!stillUsable || !input.FireDown || input.FireBlocked || cancelled == active.Item)
            {
                _activeGadget = null;
                Version++;
            }
            else if (active.Definition.DrainPerSecond > 0 && elapsedSeconds > 0)
            {
                inventory.WearBeltItem(active.Item, active.Definition.DrainPerSecond * elapsedSeconds);
                if (Belt(active.Item) is not { Durability: > 0 })
                {
                    _activeGadget = null;
                    Version++;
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
        if (!_items.Gadgets.TryGetValue(asset, out GadgetDefinition? gadget))
        {
            return;
        }

        bool needsEnergy = gadget.ActivationCost > 0 || gadget.DrainPerSecond > 0;
        if (Belt(node.Item) is not { Amount: > 0 } beltItem)
        {
            return;
        }

        if (needsEnergy && (beltItem.Durability <= 0 || beltItem.Durability < gadget.ActivationCost))
        {
            return;
        }

        if (gadget.ActivationCost > 0)
        {
            inventory.WearBeltItem(node.Item, gadget.ActivationCost);
            if (gadget.DrainPerSecond > 0 && Belt(node.Item) is not { Durability: > 0 })
            {
                return;
            }
        }

        _activeGadget = (node.Item, asset, gadget, frame);
        Version++;
    }
}
