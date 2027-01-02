using System.Collections.Concurrent;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Loot;
using Ares.Common.GameData;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;

namespace Ares.Raid.World.Loot;

/// <summary>One stack a container holds from its creation.</summary>
/// <param name="Item">The item.</param>
/// <param name="Amount">Items in the stack.</param>
/// <param name="Durability">Durability as a fraction of maximum durability.</param>
public sealed record LootStack(ItemDefinition Item, int Amount, double Durability);

/// <summary>What a container holds from its creation.</summary>
/// <param name="Pool">Name of the pool it drew from; null when no pool covers the container.</param>
/// <param name="Stacks">The stacks in slot order; empty when the pool has no item for the container.</param>
public sealed record LootContents(string? Pool, IReadOnlyList<LootStack> Stacks);

/// <summary>
/// Draws the contents of a loot container from the content's loot settings (<see cref="LootContentSettings"/>). A table
/// pool offers the carried items its tables select whose own placement list accepts the container's tag; the container
/// gets 2 or 3 stacks (the content's weighted targets, or the pool's own range), at most one per slot: one of the first
/// stack's tier first when there is one, then by tier weight (scaled by the loot value of the area), each item at most
/// once and never next to an item of a group either one avoids. Some containers then get the extra stack. A type pool
/// draws its stacks from its entries. Only plain items qualify (see <see cref="LoadoutDefinitions.PlainItems"/>),
/// and for the entries of a type pool also weapons, which may bring their ammunition.
/// The container's contents profile (<see cref="MergedLootProfile"/>) shapes both: it filters and weights the items, adds
/// items whatever their placement lists, and may set the stacks, the first stack's tier, the tier weights and the extra
/// stack. Built once from the game data and shared by the raids.
/// </summary>
public sealed class LootContentRolls
{
    // Durability, in percent, of an added item's stack.
    private static readonly LootRange s_fullDurability = new(100, 100);

    private readonly LootData _loot;
    private readonly LootContentSettings _settings;
    private readonly ItemDefinition[] _items;

    // Every given item, root excluded drop tags or not: the items a profile may name.
    private readonly ItemDefinition[] _plainItems;

    // With weapons and shields: the items a table may give alone, or a type pool or an extra stack by drop tag.
    private readonly ItemDefinition[] _singleItems;
    private readonly Func<ItemDefinition, ItemDefinition?>? _ammunition;

    // Positions in the settings' tiers: the first stack's tier (or -1), and the tier of items no other tier takes.
    private readonly int _firstTier;
    private readonly int _otherTier;

    // Every drop tag of each item with the tags above them, which avoid groups are matched against.
    private readonly Dictionary<ItemDefinition, HashSet<string>> _dropTagGroups;

    // What each table the pools name selects: every item with the entry that selects it, in entry order.
    private readonly Dictionary<string, (ItemDefinition Item, StaticValueLootTableEntry Entry)[]> _tableSelections;

    private readonly Dictionary<string, PreparedPool> _tablePools;

    // The table pool items each container type's tag accepts.
    private readonly Dictionary<string, PoolItem[]> _typeCandidates;

    private readonly Dictionary<LootTypeEntry, ItemDefinition[]> _typeItems;

    // What a raid's thousands of containers would each work out again: what each kind of container (tag and class) draws
    // from, and the items that never share a container with an item. Filled as they are needed.
    private readonly ConcurrentDictionary<(string? Tag, string Class), ContainerKind> _kinds = new();
    private readonly ConcurrentDictionary<ItemDefinition, HashSet<ItemDefinition>> _avoided = new(ReferenceEqualityComparer.Instance);

    /// <summary>Prepares the pools from the game data and the loot settings.</summary>
    /// <param name="definitions">The shared item definitions: their plain items are the items a container may hold.</param>
    /// <param name="loot">The loot definitions: container types, value loot tables and the container defaults.</param>
    /// <param name="settings">The loot content settings.</param>
    /// <param name="ammunition">The ammunition a weapon loads, or null for an item that loads none.</param>
    public LootContentRolls(LoadoutDefinitions definitions, LootData loot, LootContentSettings settings, Func<ItemDefinition, ItemDefinition?> ammunition)
        : this((definitions ?? throw new ArgumentNullException(nameof(definitions))).PlainItems, loot, settings, definitions.ContainerItems, ammunition)
    {
    }

    /// <summary>Prepares the pools from the items a container may hold and the loot settings.</summary>
    /// <param name="items">The items a container may hold: plain items.</param>
    /// <param name="loot">The loot definitions: container types, value loot tables and the container defaults.</param>
    /// <param name="settings">The loot content settings.</param>
    /// <param name="containerItems">The items a table may give alone (<see cref="RollItem"/>) and a type pool or an extra stack may name, weapons included; null for the plain items.</param>
    /// <param name="ammunition">The ammunition a weapon loads, or null for an item that loads none; null for no ammunition at all.</param>
    public LootContentRolls(IEnumerable<ItemDefinition> items, LootData loot, LootContentSettings settings, IEnumerable<ItemDefinition>? containerItems = null,
        Func<ItemDefinition, ItemDefinition?>? ammunition = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        _loot = loot ?? throw new ArgumentNullException(nameof(loot));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _firstTier = TierNamed(settings.FirstStackTier);
        _otherTier = settings.Tiers.ToList().FindIndex(tier => tier.DropTag is null);
        _plainItems = [.. items];
        _items = [.. _plainItems.Where(MayDrop)];
        ItemDefinition[] withWeapons = containerItems is null ? _plainItems : [.. containerItems];
        _singleItems = [.. withWeapons.Where(MayDrop)];
        _ammunition = ammunition;
        _dropTagGroups = _plainItems.Union<ItemDefinition>(withWeapons, ReferenceEqualityComparer.Instance).ToDictionary<ItemDefinition, ItemDefinition, HashSet<string>>(item => item,
            item => new HashSet<string>(item.DropTags.SelectMany(TagAndParents), StringComparer.OrdinalIgnoreCase), ReferenceEqualityComparer.Instance);
        _tableSelections = settings.TablePools
            .SelectMany(pool => pool.Tables).Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(name => name, Selections, StringComparer.OrdinalIgnoreCase);
        _tablePools = settings.TablePools.ToDictionary(pool => pool.Tag, Prepare, StringComparer.OrdinalIgnoreCase);
        _typeCandidates = loot.ContainerTypes.ToDictionary(type => type.Tag, type => FilterCandidates(type.Tag), StringComparer.OrdinalIgnoreCase);
        _typeItems = settings.TypePools
            .SelectMany(pool => pool.Entries).Concat(settings.ExtraStack.Entries).Concat(settings.Profiles.SelectMany(profile => profile.ExtraStack?.Entries ?? [])).Distinct()
            .ToDictionary(entry => entry, entry => entry.Select(withWeapons, _singleItems));
        return;

        bool MayDrop(ItemDefinition item) => !item.DropTags.Any(tag => settings.ExcludedDropTags.Any(excluded => IsTagOrBelow(tag, excluded)));
    }

    /// <summary>Whether a gameplay tag is another tag or below it (<c>A.B.C</c> is below <c>A.B</c>), ignoring case.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="parent">The other tag.</param>
    /// <returns>True when <paramref name="tag"/> equals <paramref name="parent"/> or lies below it.</returns>
    public static bool IsTagOrBelow(string tag, string parent) => LootTags.IsTagOrBelow(tag, parent);

    /// <summary>
    /// Whether an item's placement list accepts a container: one placement's tag is the container's tag or above it, and
    /// none of that placement's excluded tags is.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="containerTag">The container's tag.</param>
    /// <returns>True when the item may spawn in the container.</returns>
    public static bool MatchesContainerTag(ItemDefinition item, string containerTag)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(containerTag);
        return item.LootPlacements.Any(placement => placement.SocketTag.Length > 0 && IsTagOrBelow(containerTag, placement.SocketTag)
            && !placement.ExcludeTags.Any(excluded => IsTagOrBelow(containerTag, excluded)));
    }

    /// <summary>The tier of an item: the first tier whose drop tag it carries, else the tier without a drop tag.</summary>
    /// <param name="item">The item.</param>
    /// <returns>The tier.</returns>
    public LootTier TierOf(ItemDefinition item) => _settings.Tiers[TierIndex(item)];

    /// <summary>The table pool of a container tag: the pool of the tag itself, else of its nearest parent tag.</summary>
    /// <param name="containerTag">The container's tag.</param>
    /// <returns>The pool, or null.</returns>
    public LootTablePool? TablePool(string containerTag) => FindTablePool(containerTag)?.Pool;

    /// <summary>The type pool of a container: the one listing its class, else one listing its tag or a parent of it.</summary>
    /// <param name="containerTag">The container's tag, or null when it has none.</param>
    /// <param name="containerClass">The container's class path.</param>
    /// <returns>The pool, or null.</returns>
    public LootTypePool? TypePool(string? containerTag, string containerClass)
    {
        ArgumentNullException.ThrowIfNull(containerClass);
        return _settings.TypePools.FirstOrDefault(pool => pool.Classes.Contains(containerClass, StringComparer.Ordinal))
            ?? (containerTag is null ? null : _settings.TypePools.FirstOrDefault(pool => pool.Tags.Any(tag => IsTagOrBelow(containerTag, tag))));
    }

    /// <summary>The items a container of a tag may get from its table pool.</summary>
    /// <param name="containerTag">The container's tag.</param>
    /// <returns>The items, in pool order; none when no table pool covers the tag.</returns>
    public IReadOnlyList<ItemDefinition> Candidates(string containerTag) => [.. PoolCandidates(containerTag).Select(entry => entry.Item)];

    /// <summary>The contents profile of a container: the profiles of its tag's chain, then of its class, merged.</summary>
    /// <param name="containerTag">The container's tag, or null when it has none.</param>
    /// <param name="containerClass">The container's class path.</param>
    /// <returns>The merged profile.</returns>
    public MergedLootProfile Profile(string? containerTag, string containerClass)
    {
        ArgumentNullException.ThrowIfNull(containerClass);
        return KindOf(containerTag, containerClass).Profile;
    }

    /// <summary>
    /// Draws a container's contents from an operator rule's list: the list's number of stacks (else the game's target)
    /// capped by the slots, each an item drawn by weight with an amount in its range, at full durability.
    /// </summary>
    /// <param name="rule">Name of the rule, kept as the contents' pool.</param>
    /// <param name="list">The rule's contents.</param>
    /// <param name="slotCount">Slots of the container.</param>
    /// <param name="random">The raid's random numbers for contents.</param>
    /// <returns>The contents.</returns>
    public LootContents Roll(string rule, LootList list, int slotCount, Random random)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(random);
        int target = list.Stacks is { } stacks ? Uniform(new LootRange(Math.Min(stacks.Min, slotCount), Math.Min(stacks.Max, slotCount)), random)
            : Math.Min(Target(random), slotCount);
        double total = list.Items.Sum(entry => entry.Weight);
        List<LootStack> drawn = [];
        while (drawn.Count < target)
        {
            LootListItem picked = Pick(list.Items, random.NextDouble() * total);
            drawn.Add(new LootStack(picked.Item, Uniform(picked.Amount, random), 1.0));
        }

        return new LootContents($"rule {rule}", drawn);
    }

    // The item a weighted roll in [0, total weight) lands on.
    private static LootListItem Pick(IReadOnlyList<LootListItem> items, double roll)
    {
        foreach (LootListItem item in items)
        {
            if (roll < item.Weight)
            {
                return item;
            }

            roll -= item.Weight;
        }

        return items[^1];
    }

    /// <summary>Draws a container's contents.</summary>
    /// <param name="containerTag">The container's tag, or null when it has none.</param>
    /// <param name="containerClass">The container's class path.</param>
    /// <param name="slotCount">Slots of the container.</param>
    /// <param name="value">Loot value of the area around the container.</param>
    /// <param name="random">The raid's random numbers for contents.</param>
    /// <returns>The contents.</returns>
    public LootContents Roll(string? containerTag, string containerClass, int slotCount, PointOfInterestLootValue value, Random random)
    {
        ArgumentNullException.ThrowIfNull(containerClass);
        ArgumentNullException.ThrowIfNull(random);
        ContainerKind kind = KindOf(containerTag, containerClass);
        MergedLootProfile profile = kind.Profile;
        if (kind.TypePool is { } type)
        {
            return RollType(type, kind, slotCount, random);
        }

        if (kind.TablePool is not { } pool)
        {
            return new LootContents(null, []);
        }

        if (kind.Candidates.Length == 0)
        {
            return new LootContents(pool.Pool.Name, []);
        }

        // The candidates that still fit are kept at the front, in pool order.
        PoolItem[] available = [.. kind.Candidates];
        PoolItem[] inTier = new PoolItem[available.Length];
        int left = available.Length;
        List<LootStack> drawn = [];
        LootRange? stacks = profile.Stacks ?? pool.Pool.Stacks;
        int stackTarget = Math.Min(stacks is { } range ? Uniform(range, random) : Target(random), slotCount);
        int firstTier = profile.FirstStackTier is { } first ? TierNamed(first.Tier) : _firstTier;
        while (drawn.Count < stackTarget && left > 0)
        {
            ReadOnlySpan<PoolItem> open = available.AsSpan(0, left);
            int tier = drawn.Count == 0 && firstTier >= 0 && HasTier(open, firstTier) ? firstTier : PickTier(open, value, profile, random);
            if (tier < 0)
            {
                break;
            }

            PoolItem picked = MergedLootProfile.Pick(InTier(open, tier, inTier), item => item.Multiplier, random);
            drawn.Add(new LootStack(picked.Item, Amount(picked.Item, picked.StackSize, random), Uniform(picked.Durability, random) / 100.0));
            left = KeepFitting(available.AsSpan(0, left), picked.Item);
        }

        if (pool.Pool.ExtraStack || profile.SetsExtraStack)
        {
            AddExtraStack(drawn, slotCount, kind, random);
        }

        // Containers shuffle their contents on spawn.
        LootStack[] shuffled = [.. drawn];
        random.Shuffle(shuffled);
        return new LootContents(pool.Pool.Name, shuffled);
    }

    /// <summary>
    /// Draws the one item a table gives: one of its entries that select an item, then one of that entry's items, each as likely
    /// as the others. Items with a share of their own (<see cref="LootContentSettings.SingleItemShares"/>) come that often
    /// instead.
    /// </summary>
    /// <param name="table">Name of the table.</param>
    /// <param name="random">The raid's random numbers for contents.</param>
    /// <returns>The item; none without the table.</returns>
    public LootContents RollItem(string table, Random random)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(random);
        (StaticValueLootTableEntry Entry, ItemDefinition[] Items)[] entries =
        [
            .. _loot.StaticValueTables.Where(candidate => string.Equals(candidate.Name, table, StringComparison.OrdinalIgnoreCase)).SelectMany(candidate => candidate.Entries)
                .Select(entry => (Entry: entry, Items: _singleItems.Where(item => entry.Selects(item.TechnicalName, item.DropTags)).ToArray())).Where(entry => entry.Items.Length > 0),
        ];
        if (_settings.SingleItemShares.GetValueOrDefault(table) is { Count: > 0 } shares)
        {
            string? shared = Shared(shares, random);
            (StaticValueLootTableEntry Entry, ItemDefinition[] Items)[] left =
            [
                .. entries.Select(entry => entry with { Items = [.. entry.Items.Where(item => shared is null ? !shares.ContainsKey(item.TechnicalName) : item.TechnicalName == shared)] })
                    .Where(entry => entry.Items.Length > 0),
            ];

            // A table whose every item has a share has nothing else to give.
            entries = left.Length > 0 ? left : entries;
        }

        if (entries.Length == 0)
        {
            return new LootContents(null, []);
        }

        (StaticValueLootTableEntry drawn, ItemDefinition[] items) = entries[random.Next(entries.Length)];
        ItemDefinition item = items[random.Next(items.Length)];
        return new LootContents(table, [new LootStack(item, Amount(item, drawn.StackSize, random), Uniform(drawn.Durability, random) / 100.0)]);
    }

    // The item whose share comes up, or null for one of the others.
    private static string? Shared(IReadOnlyDictionary<string, double> shares, Random random)
    {
        double roll = random.NextDouble();
        foreach ((string item, double share) in shares)
        {
            if (roll < share)
            {
                return item;
            }

            roll -= share;
        }

        return null;
    }

    // A type pool's stacks from the kind's entries; then the extra stack when a profile sets it.
    private LootContents RollType(LootTypePool type, ContainerKind kind, int slotCount, Random random)
    {
        List<LootStack> stacks = [];
        int target = Math.Min(Uniform(kind.Profile.Stacks ?? type.Stacks, random), slotCount);
        bool drew = true;
        while (drew && stacks.Count < target)
        {
            drew = Draw(kind.TypeEntries, stacks, slotCount, false, random);
        }

        if (kind.Profile.SetsExtraStack)
        {
            AddExtraStack(stacks, slotCount, kind, random);
        }

        return new LootContents(type.Name, stacks);
    }

    // Adds the extra stack, when the container has a free slot and the chance roll succeeds.
    private void AddExtraStack(List<LootStack> drawn, int slotCount, ContainerKind kind, Random random)
    {
        if (drawn.Count < slotCount && random.NextDouble() < (kind.Profile.ExtraStackChance ?? _settings.ExtraStack.Chance))
        {
            Draw(kind.ExtraEntries, drawn, slotCount, true, random);
        }
    }

    // Adds one stack from weighted entries: an entry that still has an item not in the container, then one of its items by
    // the profile's multiplier, then the ammunition it brings while there is a slot for it. False when no entry has an item left.
    private bool Draw(DrawEntry[] entries, List<LootStack> present, int slotCount, bool avoidGroups, Random random)
    {
        DrawEntry[] open = present.Count == 0 ? entries : [.. entries.Select(Left).Where(entry => entry.Items.Length > 0)];
        if (open.Length == 0)
        {
            return false;
        }

        double roll = random.NextDouble() * open.Sum(entry => entry.Weight);
        DrawEntry chosen = open[^1];
        foreach (DrawEntry entry in open)
        {
            if (roll < entry.Weight)
            {
                chosen = entry;
                break;
            }

            roll -= entry.Weight;
        }

        ItemDefinition item = MergedLootProfile.Pick(chosen.Items, choice => choice.Multiplier, random).Item;
        present.Add(new LootStack(item, Amount(item, chosen.AmountRange, random), Uniform(chosen.Durability, random) / 100.0));
        if (chosen.Ammo is { } rounds && present.Count < slotCount && _ammunition?.Invoke(item) is { } ammunition && present.TrueForAll(stack => !ReferenceEquals(stack.Item, ammunition)))
        {
            present.Add(new LootStack(ammunition, Amount(ammunition, rounds, random), 1));
        }

        return true;

        // The entry itself while it keeps all its items, as most do.
        DrawEntry Left(DrawEntry entry)
        {
            bool avoid = avoidGroups || entry.Ammo is not null;
            return Array.TrueForAll(entry.Items, Open) ? entry : entry with { Items = Array.FindAll(entry.Items, Open) };

            bool Open(ItemChoice choice) => avoid ? Fits(choice.Item, present) : present.TrueForAll(stack => !ReferenceEquals(stack.Item, choice.Item));
        }
    }

    private static bool HasTier(ReadOnlySpan<PoolItem> items, int tier)
    {
        foreach (PoolItem item in items)
        {
            if (item.Tier == tier)
            {
                return true;
            }
        }

        return false;
    }

    // The items of a tier, in their order, written to the start of a buffer.
    private static ReadOnlySpan<PoolItem> InTier(ReadOnlySpan<PoolItem> items, int tier, PoolItem[] buffer)
    {
        int count = 0;
        foreach (PoolItem item in items)
        {
            if (item.Tier == tier)
            {
                buffer[count++] = item;
            }
        }

        return buffer.AsSpan(0, count);
    }

    // A tier (by position) by weight among those of the items; the area's loot value and the profile scale the weights.
    // Tiers weighing 0 are never picked; -1 when no tier present weighs more than 0.
    private int PickTier(ReadOnlySpan<PoolItem> items, PointOfInterestLootValue value, MergedLootProfile profile, Random random)
    {
        Span<bool> present = stackalloc bool[_settings.Tiers.Count];
        foreach (PoolItem item in items)
        {
            present[item.Tier] = true;
        }

        Span<double> weights = stackalloc double[present.Length];
        double total = 0;
        int last = -1;
        for (int tier = 0; tier < present.Length; tier++)
        {
            weights[tier] = present[tier] ? Weight(tier, value) * profile.TierMultiplier(_settings.Tiers[tier].Name) : 0;
            total += weights[tier];
            last = weights[tier] > 0 ? tier : last;
        }

        if (total <= 0)
        {
            return -1;
        }

        double roll = random.NextDouble() * total;
        for (int tier = 0; tier < present.Length; tier++)
        {
            if (!present[tier])
            {
                continue;
            }

            if (roll < weights[tier])
            {
                return tier;
            }

            roll -= weights[tier];
        }

        return last;
    }

    // Moves the items that fit next to one just drawn to the front, in their order, and returns how many there are.
    private int KeepFitting(Span<PoolItem> items, ItemDefinition drawn)
    {
        HashSet<ItemDefinition> avoided = Avoided(drawn);
        int kept = 0;
        foreach (PoolItem item in items)
        {
            if (!ReferenceEquals(item.Item, drawn) && !avoided.Contains(item.Item))
            {
                items[kept++] = item;
            }
        }

        return kept;
    }

    private double Weight(int tier, PointOfInterestLootValue value) =>
        _settings.Tiers[tier].Weight * _settings.Tiers[tier].AreaMultipliers.GetValueOrDefault(value, 1);

    // Position of an item's tier: the first tier whose drop tag it carries, else the tier without a drop tag.
    private int TierIndex(ItemDefinition item)
    {
        ArgumentNullException.ThrowIfNull(item);
        IReadOnlyList<LootTier> tiers = _settings.Tiers;
        for (int index = 0; index < tiers.Count; index++)
        {
            if (tiers[index].DropTag is { } tag && item.DropTags.Any(drop => IsTagOrBelow(drop, tag)))
            {
                return index;
            }
        }

        return _otherTier;
    }

    // The weighted target number of stacks of the content.
    private int Target(Random random)
    {
        IReadOnlyList<LootTargetStacks> targets = _settings.TargetStacks;
        double roll = random.NextDouble() * targets.Sum(target => target.Weight);
        foreach (LootTargetStacks target in targets)
        {
            if (roll < target.Weight)
            {
                return target.Target;
            }

            roll -= target.Weight;
        }

        return targets[^1].Target;
    }

    // Whether an item may join a container's stacks: not there yet, and no avoid group of either item covers another.
    private bool Fits(ItemDefinition item, List<LootStack> present) => present.TrueForAll(stack => Fits(item, stack.Item));

    private bool Fits(ItemDefinition item, ItemDefinition other) => !ReferenceEquals(item, other) && !Avoided(other).Contains(item);

    // The items that an avoid group keeps apart from an item, whichever of the two has the group.
    private HashSet<ItemDefinition> Avoided(ItemDefinition other) => _avoided.GetOrAdd(other, picked =>
        new HashSet<ItemDefinition>(_dropTagGroups.Keys.Where(item => Avoids(item, picked) || Avoids(picked, item)), ReferenceEqualityComparer.Instance));

    private bool Avoids(ItemDefinition item, ItemDefinition other)
    {
        HashSet<string> groups = _dropTagGroups[other];
        return item.LootAvoidGroups.Any(groups.Contains);
    }

    private static IEnumerable<string> TagAndParents(string tag)
    {
        for (string current = tag; current.Length > 0; current = current.LastIndexOf('.') is var dot and > 0 ? current[..dot] : string.Empty)
        {
            yield return current;
        }
    }

    private static int Amount(ItemDefinition item, LootRange range, Random random) => Math.Max(1, Math.Min(Uniform(range, random), item.MaxStack));

    private static int Uniform(LootRange range, Random random) => range.Max <= range.Min ? range.Min : random.Next(range.Min, range.Max + 1);

    // Position of a tier by name, or -1 for none.
    private int TierNamed(string? name) => name is null ? -1 : _settings.Tiers.ToList().FindIndex(tier => tier.Name == name);

    private ContainerKind KindOf(string? containerTag, string containerClass) => _kinds.GetOrAdd((containerTag, containerClass), PrepareKind);

    // What the containers of a kind draw from, filtered and weighted by their profile: the stacks of a type pool from its
    // entries and the profile's added items (an entry of weight 1 each), the others from their table pool's candidates.
    private ContainerKind PrepareKind((string? Tag, string Class) kind)
    {
        MergedLootProfile profile = MergedLootProfile.Resolve(_settings.Profiles, kind.Tag, kind.Class);
        LootTypePool? type = TypePool(kind.Tag, kind.Class);
        PreparedPool? table = type is null && kind.Tag is not null ? FindTablePool(kind.Tag) : null;
        return new ContainerKind(profile, type,
            type is null ? [] : Entries([.. type.Entries.Select(Entry), .. profile.Add.Select(add => new DrawEntry(1, Choices(AddedItems(add)), add.Amount))]),
            table,
            table is null ? [] : ProfileCandidates(kind.Tag!, profile),
            Entries((profile.ExtraStackEntries ?? _settings.ExtraStack.Entries).Select(Entry)));

        DrawEntry Entry(LootTypeEntry entry) => new(entry.Weight, Choices(_typeItems[entry]), entry.StackSize) { Durability = entry.Durability, Ammo = entry.Ammo };

        ItemChoice[] Choices(IEnumerable<ItemDefinition> items) => [.. items.Where(profile.Keeps).Select(item => new ItemChoice(item, profile.Multiplier(item)))];

        static DrawEntry[] Entries(IEnumerable<DrawEntry> entries) => [.. entries.Where(entry => entry.Items.Length > 0 && entry.Weight > 0)];
    }

    // The items an add brings: by name any given item, by drop tag those without a root excluded drop tag.
    private IEnumerable<ItemDefinition> AddedItems(LootProfileAdd add) => (add.Match.DropTag is null ? _plainItems : _items).Where(add.Match.Matches);

    // The pool's candidates with the profile's added items (the first add bringing an item sets its amount and tier, and
    // replaces the item's pool entry), then only those the profile keeps, each with its multiplier.
    private PoolItem[] ProfileCandidates(string containerTag, MergedLootProfile profile)
    {
        List<PoolItem> candidates = [.. PoolCandidates(containerTag)];
        HashSet<ItemDefinition> added = new(ReferenceEqualityComparer.Instance);
        foreach (LootProfileAdd add in profile.Add)
        {
            int tier = TierNamed(add.Tier);
            foreach (ItemDefinition item in AddedItems(add).Where(added.Add))
            {
                PoolItem entry = new(item, tier >= 0 ? tier : TierIndex(item), add.Amount, s_fullDurability);
                int existing = candidates.FindIndex(candidate => ReferenceEquals(candidate.Item, item));
                if (existing >= 0)
                {
                    candidates[existing] = entry;
                }
                else
                {
                    candidates.Add(entry);
                }
            }
        }

        return [.. candidates.Where(entry => profile.Keeps(entry.Item)).Select(entry => entry with { Multiplier = profile.Multiplier(entry.Item) })];
    }

    private PoolItem[] PoolCandidates(string containerTag)
    {
        ArgumentNullException.ThrowIfNull(containerTag);
        return _typeCandidates.TryGetValue(containerTag, out PoolItem[]? candidates) ? candidates : FilterCandidates(containerTag);
    }

    private PoolItem[] FilterCandidates(string containerTag) =>
        FindTablePool(containerTag) is { } pool ? [.. pool.Items.Where(entry => MatchesContainerTag(entry.Item, containerTag))] : [];

    private PreparedPool? FindTablePool(string containerTag)
    {
        ArgumentNullException.ThrowIfNull(containerTag);
        string current = containerTag;
        while (current.Length > 0)
        {
            if (_tablePools.TryGetValue(current, out PreparedPool? pool))
            {
                return pool;
            }

            int dot = current.LastIndexOf('.');
            current = dot < 0 ? string.Empty : current[..dot];
        }

        return null;
    }

    // The items a pool's tables select, each with the stack size and durability of the first entry that selects it.
    private PreparedPool Prepare(LootTablePool pool)
    {
        List<PoolItem> items = [];
        HashSet<ItemDefinition> seen = new(ReferenceEqualityComparer.Instance);
        foreach ((ItemDefinition item, StaticValueLootTableEntry entry) in pool.Tables.SelectMany(name => _tableSelections[name]))
        {
            if (seen.Add(item))
            {
                items.Add(new PoolItem(item, TierIndex(item), entry.StackSize, entry.Durability));
            }
        }

        return new PreparedPool(pool, items);
    }

    // The items a table (every table of that name) selects, entry by entry.
    private (ItemDefinition Item, StaticValueLootTableEntry Entry)[] Selections(string name)
    {
        StaticValueLootTable[] tables = [.. _loot.StaticValueTables.Where(table => string.Equals(table.Name, name, StringComparison.OrdinalIgnoreCase))];
        if (tables.Length == 0)
        {
            throw new InvalidDataException($"A loot pool names the unknown table {name}");
        }

        return [.. tables.SelectMany(table => table.Entries)
            .SelectMany(entry => _items.Where(item => entry.Selects(item.TechnicalName, item.DropTags)).Select(item => (item, entry)))];
    }

    private sealed record PoolItem(ItemDefinition Item, int Tier, LootRange StackSize, LootRange Durability, double Multiplier = 1);

    // Weighted items a stack may come from, with their amount range.
    private sealed record DrawEntry(double Weight, ItemChoice[] Items, LootRange AmountRange)
    {
        public LootRange Durability { get; init; } = s_fullDurability;

        public LootRange? Ammo { get; init; }
    }

    // An item with its profile's weight factor.
    private readonly record struct ItemChoice(ItemDefinition Item, double Multiplier);

    // What the containers of one tag and class draw from; a type pool goes before a table pool, and a kind may have neither.
    private sealed record ContainerKind(MergedLootProfile Profile, LootTypePool? TypePool, DrawEntry[] TypeEntries, PreparedPool? TablePool, PoolItem[] Candidates, DrawEntry[] ExtraEntries);

    private sealed record PreparedPool(LootTablePool Pool, IReadOnlyList<PoolItem> Items);
}
