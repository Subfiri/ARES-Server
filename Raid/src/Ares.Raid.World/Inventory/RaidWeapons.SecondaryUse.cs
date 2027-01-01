using Ares.Raid.World.Healing;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// The secondary use of an item in hand that has one (<see cref="HandItemUse.HasSecondary"/>), such as a spray's on others. It starts
/// from a held press of the secondary control on a frame the item runs its update, with the use allowed and the item not worn out, and
/// lasts until the control is released. Putting the item away and whatever blocks the control end it too, always as cancelled. A
/// spray's runs on its own: a primary use may run at the same time.
/// <para>
/// A healing item's (<see cref="HandItemUse.OnOthers"/>) starts only on a raider the item can heal, whom the player's input names, and
/// completes like the primary one after the item's hold time. The healing rules then have to allow it on that raider again.
/// </para>
/// <para>
/// A remote's (<see cref="HandItemUse.Remote"/>) starts whether or not something waits for it, and has done its work then.
/// </para>
/// </summary>
public sealed partial class RaidWeapons
{
    // How long an ended use is kept for the frames that may still show it.
    private const uint EndedUseFrames = 64;

    private readonly List<string> _usedRemotes = [];
    private ItemNode? _usingSecondary;
    private (Guid Item, NodeUse Use)? _latestSecondary;

    /// <summary>
    /// Supplies the vitals of the raider a healing item is used on, by the network id of their character; null when there is none or
    /// they are out of the item's reach. Without it healing items work on nobody else.
    /// </summary>
    internal Func<HealingItemDefinition, ulong, RaiderVitals?>? OtherVitals { get; set; }

    /// <summary>The latest item use as the used item's object shares it, or null before any.</summary>
    public ItemUseState? UseState
    {
        get
        {
            if (_latestSecondary is not { } secondary || (_latestUse is { } later && later.Item != secondary.Item && later.Use.Start > secondary.Use.Start))
            {
                return PrimaryUseState;
            }

            ItemUseState state = PrimaryUseState is { } primary && primary.Item == secondary.Item
                ? primary
                : new ItemUseState(secondary.Item, false, null) { PutsDown = secondary.Use.Item.PutsDown };
            return state with { SecondaryBeingUsed = secondary.Use.End is null };
        }
    }

    /// <summary>The remotes used since the last call, by the technical names of their items, oldest first.</summary>
    /// <returns>The names.</returns>
    public IReadOnlyList<string> TakeUsedRemotes()
    {
        string[] used = [.. _usedRemotes];
        _usedRemotes.Clear();
        return used;
    }

    /// <summary>Ends, completes or starts the secondary use of the item in hand for one input frame.</summary>
    private void UseSecondary(WeaponInput input, uint frame, HandState hand, MoodInput mood, Guid? cancelled)
    {
        bool blocked = mood.AimBlocked || mood.ItemUseBlocked;
        bool released = input is { AnySecondaryDown: false, AnySecondaryDownBefore: true };
        if (_usingSecondary is { } node && node.SecondaryUses[^1] is { } running)
        {
            if (blocked || !input.AnySecondaryDown || hand.Current.Node != node || hand.Phase == WeaponProtocol.EquipPhaseUnequipping || Belt(node.Item) is null
                || (running.Item.OnOthers && cancelled == node.Item))
            {
                EndSecondary(node, frame);
                released = false;
            }
            else if (running.Item.OnOthers && running.Item.Completes(frame - running.Start))
            {
                CompleteSecondary(node, running, frame);
            }
        }

        if (blocked || _usingSecondary is not null || hand.Current.Node is not { } held || UseOf(held) is not { HasSecondary: true } item || !ItemUpdates(frame, hand))
        {
            return;
        }

        if (released)
        {
            if (item.Remote)
            {
                return;
            }

            // The client ends a use with every release, also when the item let none start.
            AddSecondaryUse(held, item, frame).Finish(frame, ItemEndUseReason.Cancelled, timed: false);
            return;
        }

        if (!_buffer.Secondary || !input.AllowSecondary || !MayUseSecondary(item, held.Item, input.ItemUseTarget, frame))
        {
            return;
        }

        _buffer = _buffer with { Secondary = false };
        _latestSecondary = (held.Item, AddSecondaryUse(held, item, frame, input.ItemUseTarget));
        _usingSecondary = held;
        if (item is { Remote: true, Trap: { } trap })
        {
            _usedRemotes.Add(trap.TechnicalName);
        }
    }

    private bool MayUseSecondary(HandItemUse item, Guid id, ulong target, uint frame) => item.OnOthers
        ? _using is null && Belt(id) is { Amount: > 0 } && item.Healing is { } healing && OtherVitals?.Invoke(healing, target) is { } vitals
            && HealingRules.CanUse(healing, vitals, SecondsSinceLastUse(id, frame)) == HealingRefusal.None
        : Belt(id) is { Durability: > 0 };

    // The hold time of a healing item used on another raider passed.
    private void CompleteSecondary(ItemNode node, NodeUse use, uint frame)
    {
        _usingSecondary = null;
        Version++;
        if (use.Item.Healing is not { } healing || !MayUseSecondary(use.Item, node.Item, use.Target, frame) || (use.Item.Consumes && !inventory.TakeFrom(node.Item, 1)))
        {
            use.Finish(frame, ItemEndUseReason.Cancelled, timed: true);
            return;
        }

        _lastCompletion[node.Item] = frame;
        _completedUses.Add(new CompletedUse(healing, node.Item, frame) { Target = use.Target });
        CompletedItemUses++;
        use.Finish(frame, ItemEndUseReason.Finished, timed: true);
        use.TakenAt = use.Item.Consumes ? use.NodeEnd : null;
    }

    private NodeUse AddSecondaryUse(ItemNode node, HandItemUse item, uint frame, ulong target = 0)
    {
        node.SecondaryUses.RemoveAll(use => use.End is { } end && end + EndedUseFrames < frame);
        NodeUse added = new(item, frame, null) { Target = target };
        node.SecondaryUses.Add(added);
        Version++;
        return added;
    }

    private void EndSecondary(ItemNode node, uint frame)
    {
        // A remote did its work at the start, and the client gives no other reason for its end.
        NodeUse use = node.SecondaryUses[^1];
        use.Finish(frame, use.Item.Remote ? ItemEndUseReason.Finished : ItemEndUseReason.Cancelled, timed: false);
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

        if (latest.Item.Remote)
        {
            Set(layout.RemoteUseTimeField, NodeTime(latest.Start));
        }

        if (latest.Item.Remote && latest.Running(frame))
        {
            Set(layout.LastEndUseReasonField, (ulong)ItemEndUseReason.Finished);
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
