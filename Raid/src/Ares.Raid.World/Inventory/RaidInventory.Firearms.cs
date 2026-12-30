using Ares.Common.Game.Inventory;
using Ares.Structs.Game.Inventory;

namespace Ares.Raid.World.Inventory;

/// <summary>The carried firearms: the values they fire with, the rounds in them and the wear of their shots.</summary>
public sealed partial class RaidInventory
{
    // The values of each gun with the quality and the mod slots they were worked out from.
    private readonly Dictionary<Guid, (ushort Asset, int Quality, IReadOnlyList<ContainerItem?> Mods, FirearmStats Stats)> _firearms = [];

    /// <summary>Rounds of a gun's ammunition in carried containers, excluding rounds already chambered; 0 for an item that loads none.</summary>
    /// <param name="gun">The gun.</param>
    public int Reserve(ContainerItem gun) => Items.Traits.Of((gun ?? throw new ArgumentNullException(nameof(gun))).AssetIndex).Ammunition is { } ammo ? Rounds(ammo) : 0;

    /// <summary>
    /// The values a carried gun fires and reloads with: its firearm class's at the gun's quality, with the weapon mods in
    /// its mod container applied; null for an item that is no firearm.
    /// </summary>
    /// <param name="gun">The gun.</param>
    public FirearmStats? Firearm(ContainerItem gun)
    {
        ArgumentNullException.ThrowIfNull(gun);
        if (!Items.Firearms.TryGetValue(gun.AssetIndex, out FirearmDefinition? firearm))
        {
            return null;
        }

        // A container's slots are replaced whole by every change of them.
        IReadOnlyList<ContainerItem?> mods = ModSlots(gun);
        if (_firearms.TryGetValue(gun.Id, out (ushort Asset, int Quality, IReadOnlyList<ContainerItem?> Mods, FirearmStats Stats) known)
            && known.Asset == gun.AssetIndex && known.Quality == gun.Quality && ReferenceEquals(known.Mods, mods))
        {
            return known.Stats;
        }

        FirearmStats stats = FirearmStats.Of(firearm, gun.Quality,
            [.. InstalledMods(gun).Select(mod => Items.WeaponMods.GetValueOrDefault(mod.AssetIndex)).OfType<WeaponModDefinition>()]);
        _firearms[gun.Id] = (gun.AssetIndex, gun.Quality, mods, stats);
        return stats;
    }

    /// <summary>
    /// Whether one round fills the item's magazine: such a gun starts a raid with a full magazine, which cannot be unloaded
    /// (<c>CanEverUnload_CDO</c>) and weighs nothing.
    /// </summary>
    private bool FilledByOneRound(ContainerItem item) => Items.Firearms.TryGetValue(item.AssetIndex, out FirearmDefinition? firearm) && firearm.OneAmmoReloadsFullClip;

    /// <summary>
    /// The state of each of a gun's mod slots as its simulation node holds it: the position of the installed mod among the
    /// slot's mods (<see cref="RaidItems.ModPositions"/>), or <see cref="WeaponProtocol.EmptyModSlot"/>.
    /// </summary>
    /// <param name="gun">The gun.</param>
    /// <returns>One state for each mod slot its firearm class has.</returns>
    public IReadOnlyList<byte> ModStates(ContainerItem gun)
    {
        int slots = Firearm(gun)?.Firearm.ModSlots.Count ?? 0;
        IReadOnlyList<ContainerItem?> mods = ModSlots(gun);
        return [.. Enumerable.Range(0, slots).Select(slot => slot < mods.Count && mods[slot] is { } mod
            ? Items.ModPositions.GetValueOrDefault(mod.AssetIndex, (byte)WeaponProtocol.EmptyModSlot)
            : (byte)WeaponProtocol.EmptyModSlot)];
    }

    /// <summary>Changes a gun's chamber, optionally loading the added rounds from carried ammunition of the gun atomically.</summary>
    /// <remarks>Loading takes from the first carried stacks and fails when they hold too few rounds or more than the magazine holds.</remarks>
    /// <param name="id">The gun.</param>
    /// <param name="amount">Rounds in the magazine afterwards.</param>
    /// <param name="consumeReserve">Whether the added rounds come from carried ammunition.</param>
    /// <param name="reserveTaken">
    /// Rounds the load takes from carried ammunition when it differs from the rounds added (a firearm whose one round fills
    /// the magazine); null takes the rounds added.
    /// </param>
    public bool SetChamber(Guid id, int amount, bool consumeReserve = false, int? reserveTaken = null)
    {
        if (amount < 0 || Gun(id) is not { } target)
        {
            return false;
        }

        ContainerItem gun = Item(target)!;
        if (Items.Traits.Of(gun.AssetIndex).Ammunition is not { } ammunition)
        {
            return false;
        }
        if (gun.AmmoInClip == amount || amount > (Firearm(gun)?.ClipSize ?? 0))
        {
            return false;
        }

        int needed = consumeReserve ? reserveTaken ?? (amount - gun.AmmoInClip) : 0;
        if (consumeReserve && (needed <= 0 || needed > Rounds(ammunition)))
        {
            return false;
        }

        ItemContainerState[] updated = [.. Containers];
        Replace(updated, target, gun with { AmmoInClip = amount });
        foreach ((int Container, int Slot) source in CarriedSlots().Where(position => Item(position) is { Amount: > 0 } item && item.AssetIndex == ammunition))
        {
            if (needed == 0)
            {
                break;
            }

            ContainerItem item = Item(source)!;
            int taken = Math.Min(needed, item.Amount);
            Replace(updated, source, item.Amount == taken ? null : item with { Amount = item.Amount - taken });
            needed -= taken;
        }

        Commit(updated);
        return true;
    }

    /// <summary>
    /// One shot of a carried gun with a round in its magazine: it takes the round and wears the gun, down to no durability.
    /// </summary>
    /// <param name="id">The gun.</param>
    /// <param name="wear">Durability the shot takes at the official rate, as a fraction of maximum durability; nothing when negative.</param>
    public void Fire(Guid id, double wear)
    {
        if (Gun(id) is not { } target || Item(target) is not { AmmoInClip: > 0 } gun)
        {
            return;
        }

        double safeWear = double.IsFinite(wear) && wear > 0 ? wear : 0;
        ItemContainerState[] updated = [.. Containers];
        Replace(updated, target, gun with { AmmoInClip = gun.AmmoInClip - 1, Durability = Math.Max(0, gun.Durability - DurabilityLost(safeWear)) });
        Commit(updated);
    }

    // The mods in the mod slots of an item of the set; none for an item without a mod container.
    private IEnumerable<ContainerItem> InstalledMods(ContainerItem item) => ModSlots(item).OfType<ContainerItem>();

    /// <summary>
    /// The contents of an item's mod slots, as one object until they change; empty for an item without a mod container.
    /// </summary>
    /// <param name="item">The item.</param>
    internal IReadOnlyList<ContainerItem?> ModSlots(ContainerItem item) =>
        item.ModContainerId is { } container && container < Containers.Count ? Containers[container].Items : [];

    // Where a carried gun is: only carried items load or are loaded, not those of an open world container.
    private (int Container, int Slot)? Gun(Guid id)
    {
        foreach ((int Container, int Slot) position in CarriedSlots())
        {
            if (Item(position) is { } item && item.Id == id)
            {
                return Items.Traits.Of(item.AssetIndex).Ammunition is null ? null : position;
            }
        }

        return null;
    }

    private IEnumerable<(int Container, int Slot)> CarriedSlots() => Enumerable.Range(0, Containers.Count).Where(container => container != OpenLoot)
        .SelectMany(container => Enumerable.Range(0, Containers[container].Items.Count), (container, slot) => (container, slot));

    private ContainerItem? Item((int Container, int Slot) position) => Containers[position.Container].Items[position.Slot];

    private static void Replace(ItemContainerState[] containers, (int Container, int Slot) position, ContainerItem? item)
    {
        ContainerItem?[] contents = [.. containers[position.Container].Items];
        contents[position.Slot] = item;
        containers[position.Container] = containers[position.Container] with { Items = Array.AsReadOnly(contents) };
    }

    private void Commit(ItemContainerState[] containers)
    {
        Containers = Array.AsReadOnly(containers);
        Version++;
        Blackboard = EncodeContainers(Version);
    }
}
