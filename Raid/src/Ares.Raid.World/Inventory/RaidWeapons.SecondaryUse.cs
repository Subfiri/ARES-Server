using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// The secondary use of an item in hand that has one (<see cref="HandItemUse.HasSecondary"/>), such as a spray's on others. It starts
/// from a held press of the secondary control on a frame the item runs its update, with the use allowed and the item not worn out, and
/// lasts until the control is released. Putting the item away and whatever blocks the control end it too, always as cancelled. It runs
/// on its own: a primary use may run at the same time.
/// </summary>
public sealed partial class RaidWeapons
{
    // How long an ended use is kept for the frames that may still show it.
    private const uint EndedUseFrames = 64;

    private ItemNode? _usingSecondary;
    private (Guid Item, NodeUse Use)? _latestSecondary;

    /// <summary>The latest item use as the used item's object shares it, or null before any.</summary>
    public ItemUseState? UseState
    {
        get
        {
            if (_latestSecondary is not { } secondary || (_latestUse is { } later && later.Item != secondary.Item && later.Use.Start > secondary.Use.Start))
            {
                return PrimaryUseState;
            }

            ItemUseState state = PrimaryUseState is { } primary && primary.Item == secondary.Item ? primary : new ItemUseState(secondary.Item, false, null);
            return state with { SecondaryBeingUsed = secondary.Use.End is null };
        }
    }

    /// <summary>Ends or starts the secondary use of the item in hand for one input frame.</summary>
    private void UseSecondary(WeaponInput input, uint frame, HandState hand, MoodInput mood)
    {
        bool blocked = mood.AimBlocked || mood.ItemUseBlocked;
        bool released = input is { AnySecondaryDown: false, AnySecondaryDownBefore: true };
        if (_usingSecondary is { } node
            && (blocked || !input.AnySecondaryDown || hand.Current.Node != node || hand.Phase == WeaponProtocol.EquipPhaseUnequipping || Belt(node.Item) is null))
        {
            EndSecondary(node, frame);
            released = false;
        }

        if (blocked || _usingSecondary is not null || hand.Current.Node is not { } held || UseOf(held) is not { HasSecondary: true } item || !ItemUpdates(frame, hand))
        {
            return;
        }

        if (released)
        {
            // The client ends a use with every release, also when the item let none start.
            AddSecondaryUse(held, item, frame).Finish(frame, ItemEndUseReason.Cancelled, timed: false);
            return;
        }

        if (!_buffer.Secondary || !input.AllowSecondary || Belt(held.Item) is not { Durability: > 0 })
        {
            return;
        }

        _buffer = _buffer with { Secondary = false };
        _latestSecondary = (held.Item, AddSecondaryUse(held, item, frame));
        _usingSecondary = held;
    }

    private NodeUse AddSecondaryUse(ItemNode node, HandItemUse item, uint frame)
    {
        node.SecondaryUses.RemoveAll(use => use.End is { } end && end + EndedUseFrames < frame);
        NodeUse added = new(item, frame, null);
        node.SecondaryUses.Add(added);
        Version++;
        return added;
    }

    private void EndSecondary(ItemNode node, uint frame)
    {
        node.SecondaryUses[^1].Finish(frame, ItemEndUseReason.Cancelled, timed: false);
        _usingSecondary = null;
        StopSpraying(node, frame);
        Version++;
    }

    /// <summary>
    /// An item node's use fields at a frame with its secondary use: whether it runs, and what the later of the two uses leaves in the
    /// fields they share. On the same frame the secondary use comes after the primary one.
    /// </summary>
    private static List<PendulumIntegerValue> WithSecondaryUse(ItemNode node, uint frame, List<PendulumIntegerValue> values)
    {
        if (node.SecondaryUses.LastOrDefault(use => use.Start <= frame) is not { } latest)
        {
            return values;
        }

        QuickItemNodeLayout layout = node.Layout;
        ulong primaryBits = values.Where(value => value.Field == layout.UseBitsField).Select(value => value.Value).SingleOrDefault();
        Set(layout.UseBitsField, primaryBits | (latest.Running(frame) ? 1UL << QuickItemNodes.SecondaryBeingUsedBit : 0));
        if (node.Uses.LastOrDefault(use => use.Start <= frame) is not { } primary || Changed(latest) >= Changed(primary))
        {
            Set(layout.LastUseStateField, (ulong)LastItemUseState.SecondaryUse);
        }

        if (Ended(node.SecondaryUses) is { } ended && !(Ended(node.Uses)?.NodeEnd > ended.NodeEnd))
        {
            Set(layout.LastEndUseReasonField, (ulong)ended.Reason);
        }

        return values;

        uint Changed(NodeUse use) => use.NodeEnd is { } end && end <= frame ? end : use.Start;

        NodeUse? Ended(List<NodeUse> uses) => uses.LastOrDefault(use => use.NodeEnd <= frame);

        void Set(int? field, ulong value)
        {
            if (field is not { } index)
            {
                return;
            }

            values.RemoveAll(earlier => earlier.Field == index);
            values.Add(new PendulumIntegerValue(index, value));
        }
    }
}
