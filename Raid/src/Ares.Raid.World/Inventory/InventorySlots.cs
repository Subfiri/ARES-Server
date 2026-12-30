using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// The slots and pages the nodes of a character's guns and quick-use items take in the character state, after the
/// variables it always has. A kind of gun decides how many pages its node takes, so a slot's position follows from what the
/// slots before it hold. A slot keeps its pages once a node laid it out, also while it is empty.
/// </summary>
public sealed class InventorySlots
{
    private const int GunSlots = 2;

    private static readonly int s_firstSlot = PawnBlackboard.InitialState.Max(variable => variable.Slot) + 1;

    private readonly int[] _gunPages = new int[GunSlots];
    private readonly bool[] _holdsGun = new bool[GunSlots];
    private readonly List<(int Slot, int Pages, uint From)> _items = [];

    /// <summary>Notes what a weapon slot holds.</summary>
    /// <param name="index">The weapon slot, from 0.</param>
    /// <param name="node">The node of its gun, or null while it is empty.</param>
    public void SetGun(int index, FirearmNodeLayout? node)
    {
        _holdsGun[index] = node is not null;
        _gunPages[index] = node?.Pages ?? _gunPages[index];
    }

    /// <summary>Whether a slot holds a gun's node.</summary>
    public bool HoldsGun(int slot) => slot is >= WeaponProtocol.FirstWeaponSlot and < WeaponProtocol.FirstWeaponSlot + GunSlots && _holdsGun[slot - WeaponProtocol.FirstWeaponSlot];

    /// <summary>The first page of a weapon slot's node; a first weapon slot that never held a gun leaves one page free.</summary>
    /// <param name="index">The weapon slot, from 0.</param>
    public int GunPosition(int index) => WeaponProtocol.FirstWeaponPosition + _gunPages.Take(index).Sum(pages => Math.Max(1, pages));

    /// <summary>The first page of a quick-use item's node.</summary>
    /// <param name="slot">A slot <see cref="Allocate"/> gave.</param>
    public int ItemPosition(int slot)
    {
        // The first weapon slot always has a node, even for a raider who never held a gun. A client whose item shares its page
        // crashes when it reads the weapon slot after the item.
        int last = Math.Max(0, Array.FindLastIndex(_gunPages, pages => pages > 0));
        return GunPosition(last + 1) + _items.TakeWhile(entry => entry.Slot != slot).Where(entry => !HoldsGun(entry.Slot)).Sum(entry => entry.Pages);
    }

    /// <summary>
    /// A slot for a new quick-use item node: the lowest one after the guns that no node holds and that an earlier node of
    /// the same size laid out, if any, else a new one on the pages after every other slot.
    /// </summary>
    /// <param name="pages">Pages the node takes.</param>
    /// <param name="frame">The node's first frame.</param>
    /// <param name="held">Whether another quick-use item's node holds a slot.</param>
    /// <returns>The slot.</returns>
    public int Allocate(int pages, uint frame, Func<int, bool> held)
    {
        int last = _holdsGun.AsSpan().LastIndexOf(true);
        int slot = last >= 0 ? WeaponProtocol.FirstWeaponSlot + last + 1 : s_firstSlot;
        while (held(slot) || _items.Any(entry => entry.Slot == slot && entry.Pages != pages))
        {
            slot++;
        }

        if (_items.TrueForAll(entry => entry.Slot != slot))
        {
            _items.Add((slot, pages, frame));
        }

        return slot;
    }

    /// <summary>Slots earlier quick-use item nodes laid out that hold no node, in slot order.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="held">Whether a quick-use item's node holds a slot at the frame.</param>
    public IReadOnlyList<PendulumSlot> Empty(uint frame, Func<int, bool> held) =>
    [
        .. _items.Where(entry => entry.From <= frame && !HoldsGun(entry.Slot) && !held(entry.Slot)).OrderBy(entry => entry.Slot)
            .Select(entry => new PendulumSlot(entry.Slot, ItemPosition(entry.Slot), entry.Pages, null, [])),
    ];
}
