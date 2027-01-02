using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ares.Common.Game.Loot;
using Ares.Common.GameData;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Loot;
using Ares.Structs.Game.World;

namespace Ares.Common.Game.Content;

/// <summary><c>loot-spawn.json</c>: how loot containers spawn.</summary>
internal sealed record LootSpawnDocument(
    [property: JsonPropertyName("chances")] IReadOnlyDictionary<string, double> Chances,
    [property: JsonPropertyName("areaMultipliers")] IReadOnlyDictionary<string, double> AreaMultipliers,
    [property: JsonPropertyName("groupCaps")] bool GroupCaps,
    [property: JsonPropertyName("maxPerGroup")] int MaxPerGroup,
    [property: JsonPropertyName("limiters")] bool Limiters,
    [property: JsonPropertyName("limiterDefaults")] LootLimiterDefaultsDocument LimiterDefaults,
    [property: JsonPropertyName("spawnerClasses")] IReadOnlyList<string> SpawnerClasses,
    [property: JsonPropertyName("spawnerCount")] int SpawnerCount,
    [property: JsonPropertyName("looseChances")] IReadOnlyDictionary<string, double> LooseChances,
    [property: JsonPropertyName("conditionChances")] IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>>? ConditionChances = null,
    [property: JsonPropertyName("allBuriedLoot")] IReadOnlyList<string>? AllBuriedLoot = null);

/// <summary>What a placement limiter uses for the members its map leaves unset, in <c>loot-spawn.json</c>.</summary>
internal sealed record LootLimiterDefaultsDocument(
    [property: JsonPropertyName("shape")] string Shape,
    [property: JsonPropertyName("radius")] double Radius,
    [property: JsonPropertyName("unlimited")] bool Unlimited,
    [property: JsonPropertyName("limit")] int Limit);

/// <summary><c>loot-contents.json</c>: what loot containers hold.</summary>
internal sealed record LootContentsDocument(
    [property: JsonPropertyName("excludedDropTags")] IReadOnlyList<string> ExcludedDropTags,
    [property: JsonPropertyName("tiers")] IReadOnlyList<LootTierDocument> Tiers,
    [property: JsonPropertyName("firstStackTier")] string? FirstStackTier,
    [property: JsonPropertyName("targetStacks")] IReadOnlyList<LootTargetStacksDocument> TargetStacks,
    [property: JsonPropertyName("tablePools")] IReadOnlyList<LootTablePoolDocument> TablePools,
    [property: JsonPropertyName("extraStack")] LootExtraStackDocument ExtraStack,
    [property: JsonPropertyName("typePools")] IReadOnlyList<LootTypePoolDocument> TypePools,
    [property: JsonPropertyName("looseItems")] LooseItemsDocument LooseItems,
    [property: JsonPropertyName("profiles")] IReadOnlyList<LootProfileDocument>? Profiles = null,
    [property: JsonPropertyName("singleItemShares")] IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>>? SingleItemShares = null);

/// <summary>A weighted number of stacks, in <c>loot-contents.json</c>.</summary>
internal sealed record LootTargetStacksDocument(
    [property: JsonPropertyName("target")] int Target,
    [property: JsonPropertyName("weight")] double Weight);

/// <summary>What loose item sockets hold, in <c>loot-contents.json</c>.</summary>
internal sealed record LooseItemsDocument(
    [property: JsonPropertyName("tables")] IReadOnlyList<string> Tables,
    [property: JsonPropertyName("amount")] LootCountDocument Amount,
    [property: JsonPropertyName("pools")] IReadOnlyList<LooseItemPoolDocument> Pools);

/// <summary>A pool of loose item sockets.</summary>
internal sealed record LooseItemPoolDocument(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("tags")] IReadOnlyList<string> Tags,
    [property: JsonPropertyName("entries")] IReadOnlyList<LootTypeEntryDocument> Entries,
    [property: JsonPropertyName("tableWeight")] double TableWeight = 1);

/// <summary>A tier of <c>loot-contents.json</c>.</summary>
internal sealed record LootTierDocument(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("weight")] double Weight,
    [property: JsonPropertyName("dropTag")] string? DropTag = null,
    [property: JsonPropertyName("areaMultipliers")] IReadOnlyDictionary<string, double>? AreaMultipliers = null);

/// <summary>A table pool of <c>loot-contents.json</c>.</summary>
internal sealed record LootTablePoolDocument(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("tag")] string Tag,
    [property: JsonPropertyName("tables")] IReadOnlyList<string> Tables,
    [property: JsonPropertyName("stacks")] LootCountDocument? Stacks = null,
    [property: JsonPropertyName("extraStack")] bool ExtraStack = true);

/// <summary>An entry of a type pool or of the extra stack: a drop tag or an item.</summary>
internal sealed record LootTypeEntryDocument(
    [property: JsonPropertyName("amount")] LootCountDocument Amount,
    [property: JsonPropertyName("dropTag")] string? DropTag = null,
    [property: JsonPropertyName("item")] string? Item = null,
    [property: JsonPropertyName("weight")] double Weight = 1,
    [property: JsonPropertyName("excludedDropTags")] IReadOnlyList<string>? ExcludedDropTags = null,
    [property: JsonPropertyName("durability")] LootCountDocument? Durability = null,
    [property: JsonPropertyName("ammo")] LootCountDocument? Ammo = null);

/// <summary>The extra stack of <c>loot-contents.json</c>.</summary>
internal sealed record LootExtraStackDocument(
    [property: JsonPropertyName("chance")] double Chance,
    [property: JsonPropertyName("entries")] IReadOnlyList<LootTypeEntryDocument> Entries);

/// <summary>A type pool of <c>loot-contents.json</c>.</summary>
internal sealed record LootTypePoolDocument(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("stacks")] LootCountDocument Stacks,
    [property: JsonPropertyName("entries")] IReadOnlyList<LootTypeEntryDocument> Entries,
    [property: JsonPropertyName("classes")] IReadOnlyList<string>? Classes = null,
    [property: JsonPropertyName("tags")] IReadOnlyList<string>? Tags = null);

/// <summary>
/// A contents profile of <c>loot-contents.json</c>. <see cref="FirstStackTier"/> stays a raw value: an absent member
/// inherits, <c>null</c> forces no tier.
/// </summary>
internal sealed record LootProfileDocument(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("tag")] string? Tag = null,
    [property: JsonPropertyName("class")] string? Class = null,
    [property: JsonPropertyName("only")] IReadOnlyList<LootMatchDocument>? Only = null,
    [property: JsonPropertyName("weights")] IReadOnlyList<LootProfileWeightDocument>? Weights = null,
    [property: JsonPropertyName("add")] IReadOnlyList<LootProfileAddDocument>? Add = null,
    [property: JsonPropertyName("tiers")] IReadOnlyDictionary<string, double>? Tiers = null,
    [property: JsonPropertyName("firstStackTier")] JsonElement FirstStackTier = default,
    [property: JsonPropertyName("stacks")] LootCountDocument? Stacks = null,
    [property: JsonPropertyName("extraStack")] LootProfileExtraStackDocument? ExtraStack = null);

/// <summary>A match of a profile's <c>only</c> list: a drop tag or an item.</summary>
internal sealed record LootMatchDocument(
    [property: JsonPropertyName("dropTag")] string? DropTag = null,
    [property: JsonPropertyName("item")] string? Item = null);

/// <summary>A weight of a profile: a match and its multiplier.</summary>
internal sealed record LootProfileWeightDocument(
    [property: JsonPropertyName("multiplier")] double Multiplier,
    [property: JsonPropertyName("dropTag")] string? DropTag = null,
    [property: JsonPropertyName("item")] string? Item = null);

/// <summary>An added item of a profile: a match, its amount and optionally its tier.</summary>
internal sealed record LootProfileAddDocument(
    [property: JsonPropertyName("amount")] LootCountDocument Amount,
    [property: JsonPropertyName("dropTag")] string? DropTag = null,
    [property: JsonPropertyName("item")] string? Item = null,
    [property: JsonPropertyName("tier")] string? Tier = null);

/// <summary>The extra stack of a profile; each absent part inherits.</summary>
internal sealed record LootProfileExtraStackDocument(
    [property: JsonPropertyName("chance")] double? Chance = null,
    [property: JsonPropertyName("entries")] IReadOnlyList<LootTypeEntryDocument>? Entries = null);

/// <summary>Turns <c>loot-spawn.json</c> and <c>loot-contents.json</c> into settings, refusing anything the game data does not have.</summary>
internal static class LootSettingsContent
{
    /// <summary>Checks the spawn settings.</summary>
    public static LootSpawnSettings Spawn(LootSpawnDocument document, GameDataSet data, Func<string, AresContentException> invalid)
    {
        Names names = new(data, invalid);
        FrozenDictionary<string, double> chances = Chances(document.Chances, "chances", names, invalid);
        Dictionary<string, IReadOnlyDictionary<string, double>> conditions = new(StringComparer.Ordinal);
        foreach ((string condition, IReadOnlyDictionary<string, double>? own) in document.ConditionChances ?? new Dictionary<string, IReadOnlyDictionary<string, double>>())
        {
            // Game data of an older ARES has no conditions at all.
            if ((data.MapConditions.Count > 0 && !data.MapConditions.ContainsKey(condition)) || own is null)
            {
                throw invalid($"conditionChances: {condition} needs chances and must be a map condition of the game data");
            }

            conditions[condition] = Chances(own, $"conditionChances of {condition}", names, invalid);
        }

        IReadOnlyList<string> allBuried = document.AllBuriedLoot ?? [];
        names.NoNulls(allBuried, "allBuriedLoot");
        if (data.MapConditions.Count > 0 && !allBuried.All(data.MapConditions.ContainsKey))
        {
            throw invalid("allBuriedLoot must list map conditions of the game data");
        }

        Dictionary<string, double> looseChances = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string tag, double chance) in document.LooseChances)
        {
            names.LooseTag(tag, "looseChances");
            names.Fraction(chance, $"the chance of {tag}");
            if (!looseChances.TryAdd(tag, chance))
            {
                throw invalid($"looseChances lists {tag} twice");
            }
        }

        names.NoNulls(document.SpawnerClasses, "spawnerClasses");
        foreach (string path in document.SpawnerClasses)
        {
            names.ContainerClass(path, "spawnerClasses");
        }

        if (document.MaxPerGroup < 0)
        {
            throw invalid("maxPerGroup must be 0 or more");
        }

        if (document.SpawnerCount < 1)
        {
            throw invalid("spawnerCount must be 1 or more");
        }

        return new LootSpawnSettings(chances, names.AreaFactors(document.AreaMultipliers, "areaMultipliers"),
            document.GroupCaps, document.MaxPerGroup, document.Limiters, LimiterDefaults(document.LimiterDefaults, invalid), document.SpawnerClasses.ToFrozenSet(StringComparer.Ordinal),
            document.SpawnerCount, looseChances.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase))
        {
            ConditionChances = conditions.ToFrozenDictionary(StringComparer.Ordinal),
            AllBuriedLoot = allBuried.ToFrozenSet(StringComparer.Ordinal),
        };
    }

    // The chances of container tags, each from 0 to 1 and no tag twice.
    private static FrozenDictionary<string, double> Chances(IReadOnlyDictionary<string, double> listed, string where, Names names, Func<string, AresContentException> invalid)
    {
        Dictionary<string, double> chances = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string tag, double chance) in listed)
        {
            names.ContainerTag(tag, where);
            names.Fraction(chance, $"the chance of {tag}");
            if (!chances.TryAdd(tag, chance))
            {
                throw invalid($"{where} lists {tag} twice");
            }
        }

        return chances.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Checks the content settings.</summary>
    public static LootContentSettings Contents(LootContentsDocument document, GameDataSet data, Func<string, AresContentException> invalid)
    {
        Names names = new(data, invalid);
        names.NoNulls(document.ExcludedDropTags, "excludedDropTags");
        names.NoNulls(document.Tiers, "tiers");
        names.NoNulls(document.TablePools, "tablePools");
        names.NoNulls(document.TypePools, "typePools");
        foreach (string tag in document.ExcludedDropTags)
        {
            names.DropTag(tag, "excludedDropTags");
        }

        List<LootTier> tiers = [];
        foreach (LootTierDocument tier in document.Tiers)
        {
            if (tiers.Exists(other => string.Equals(other.Name, tier.Name, StringComparison.Ordinal)))
            {
                throw invalid($"tiers lists {tier.Name} twice");
            }

            if (tier.DropTag is { } dropTag)
            {
                names.DropTag(dropTag, $"tier {tier.Name}");
            }

            names.Weight(tier.Weight, $"the weight of tier {tier.Name}");
            tiers.Add(new LootTier(tier.Name, tier.DropTag, tier.Weight, names.AreaFactors(tier.AreaMultipliers ?? new Dictionary<string, double>(), $"tier {tier.Name}")));
        }

        if (tiers.Count(tier => tier.DropTag is null) != 1)
        {
            throw invalid("tiers must hold exactly one tier without a dropTag, for every other item");
        }

        if (document.FirstStackTier is { } first && !tiers.Exists(tier => string.Equals(tier.Name, first, StringComparison.Ordinal)))
        {
            throw invalid($"firstStackTier {first} is not a tier");
        }

        List<LootTablePool> tablePools = [];
        foreach (LootTablePoolDocument pool in document.TablePools)
        {
            string where = $"table pool {pool.Name}";
            names.ContainerTag(pool.Tag, where);
            if (tablePools.Exists(other => string.Equals(other.Tag, pool.Tag, StringComparison.OrdinalIgnoreCase)))
            {
                throw invalid($"two table pools have the tag {pool.Tag}");
            }

            names.NoNulls(pool.Tables, where);
            foreach (string table in pool.Tables)
            {
                names.Table(table, where);
            }

            tablePools.Add(new LootTablePool(pool.Name, pool.Tag, pool.Tables, pool.Stacks is { } stacks ? names.Count(stacks, $"{where} stacks") : null, pool.ExtraStack));
        }

        names.Fraction(document.ExtraStack.Chance, "the extra stack's chance");
        LootExtraStack extra = new(document.ExtraStack.Chance, names.Entries(document.ExtraStack.Entries, "the extra stack"));
        List<LootTypePool> typePools = [];
        foreach (LootTypePoolDocument pool in document.TypePools)
        {
            string where = $"type pool {pool.Name}";
            IReadOnlyList<string> classes = pool.Classes ?? [];
            IReadOnlyList<string> tags = pool.Tags ?? [];
            names.NoNulls(classes, where);
            names.NoNulls(tags, where);
            foreach (string path in classes)
            {
                names.ContainerClass(path, where);
            }

            foreach (string tag in tags)
            {
                names.ContainerTag(tag, where);
            }

            typePools.Add(new LootTypePool(pool.Name, classes, tags, names.Count(pool.Stacks, $"{where} stacks"), names.Entries(pool.Entries, where)));
        }

        return new LootContentSettings(document.ExcludedDropTags, tiers, document.FirstStackTier, TargetStacks(document.TargetStacks, names, invalid), tablePools, extra, typePools,
            Profiles(document.Profiles ?? [], tiers, names, invalid), LooseItems(document.LooseItems, names, invalid), SingleItemShares(document.SingleItemShares, names, invalid));
    }

    private static FrozenDictionary<string, IReadOnlyDictionary<string, double>> SingleItemShares(
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>>? listed, Names names, Func<string, AresContentException> invalid)
    {
        Dictionary<string, IReadOnlyDictionary<string, double>> tables = new(StringComparer.OrdinalIgnoreCase);
        foreach ((string table, IReadOnlyDictionary<string, double>? shares) in listed ?? new Dictionary<string, IReadOnlyDictionary<string, double>>())
        {
            const string Where = "singleItemShares";
            names.Table(table, Where);
            if (shares is null)
            {
                throw invalid($"{Where}: {table} needs items");
            }

            foreach ((string item, double share) in shares)
            {
                names.TableItem(table, item, Where);
                names.Fraction(share, $"the share of {item}");
            }

            if (shares.Values.Sum() > 1)
            {
                throw invalid($"{Where}: the shares of {table} must add up to 1 at most");
            }

            if (!tables.TryAdd(table, shares))
            {
                throw invalid($"{Where} lists {table} twice");
            }
        }

        return tables.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static LootLimiterDefaults LimiterDefaults(LootLimiterDefaultsDocument document, Func<string, AresContentException> invalid)
    {
        if (!Enum.GetNames<LootLimiterShape>().Contains(document.Shape, StringComparer.Ordinal))
        {
            throw invalid($"limiterDefaults: {document.Shape} is not a limiter shape ({string.Join(", ", Enum.GetNames<LootLimiterShape>())})");
        }

        if (!(double.IsFinite(document.Radius) && document.Radius >= 0) || document.Limit < 0)
        {
            throw invalid("limiterDefaults: radius and limit must be 0 or more");
        }

        return new LootLimiterDefaults(Enum.Parse<LootLimiterShape>(document.Shape), document.Radius, document.Unlimited, document.Limit);
    }

    private static List<LootTargetStacks> TargetStacks(IReadOnlyList<LootTargetStacksDocument> targets, Names names, Func<string, AresContentException> invalid)
    {
        names.NoNulls(targets, "targetStacks");
        if (targets.Count == 0 || targets.Any(target => target.Target < 1))
        {
            throw invalid("targetStacks must list at least one target, each of 1 or more stacks");
        }

        foreach (LootTargetStacksDocument target in targets)
        {
            names.Weight(target.Weight, $"the weight of {target.Target} target stacks");
        }

        return [.. targets.Select(target => new LootTargetStacks(target.Target, target.Weight))];
    }

    private static List<LootProfile> Profiles(IReadOnlyList<LootProfileDocument> documents, List<LootTier> tiers, Names names, Func<string, AresContentException> invalid)
    {
        names.NoNulls(documents, "profiles");
        List<LootProfile> profiles = [];
        foreach (LootProfileDocument document in documents)
        {
            string where = $"profile {document.Name}";
            if (profiles.Exists(other => string.Equals(other.Name, document.Name, StringComparison.Ordinal)))
            {
                throw invalid($"profiles list {document.Name} twice");
            }

            if ((document.Tag is null) == (document.Class is null))
            {
                throw invalid($"{where} must set exactly one of tag and class");
            }

            bool loose = false;
            if (document.Tag is { } tag)
            {
                loose = names.ProfileTag(tag, where);
                if (profiles.Exists(other => other.Tag is { } otherTag && string.Equals(otherTag, tag, StringComparison.OrdinalIgnoreCase)))
                {
                    throw invalid($"two profiles have the tag {tag}");
                }
            }
            else if (document.Class is { } path)
            {
                names.ServedContainerClass(path, where);
                if (profiles.Exists(other => string.Equals(other.Class, path, StringComparison.Ordinal)))
                {
                    throw invalid($"two profiles have the class {path}");
                }
            }

            if (loose && (document.FirstStackTier.ValueKind != JsonValueKind.Undefined || document.Stacks is not null || document.ExtraStack is not null))
            {
                throw invalid($"{where}: a loose item socket profile cannot set firstStackTier, stacks or extraStack");
            }

            profiles.Add(new LootProfile(document.Name, document.Tag, document.Class, Only(document.Only, names, where), Weights(document.Weights ?? [], names, invalid, where),
                Adds(document.Add ?? [], tiers, names, invalid, where), ProfileTiers(document.Tiers, tiers, names, invalid, where),
                FirstStackTier(document.FirstStackTier, tiers, invalid, where), Stacks(document.Stacks, invalid, where), ExtraStack(document.ExtraStack, names, where)));
        }

        return profiles;
    }

    private static List<LootMatch>? Only(IReadOnlyList<LootMatchDocument>? only, Names names, string where)
    {
        if (only is null)
        {
            return null;
        }

        names.NoNulls(only, $"{where} only");
        return [.. only.Select(match => names.Match(match.DropTag, match.Item, where))];
    }

    private static List<LootProfileWeight> Weights(IReadOnlyList<LootProfileWeightDocument> weights, Names names, Func<string, AresContentException> invalid, string where)
    {
        names.NoNulls(weights, $"{where} weights");
        List<LootProfileWeight> result = [];
        foreach (LootProfileWeightDocument weight in weights)
        {
            LootMatch match = names.Match(weight.DropTag, weight.Item, where);
            if (result.Exists(other => other.Match.SameKey(match)))
            {
                throw invalid($"{where}: weights list {match} twice");
            }

            names.Weight(weight.Multiplier, $"{where}: the multiplier of {match}");
            result.Add(new LootProfileWeight(match, weight.Multiplier));
        }

        return result;
    }

    private static List<LootProfileAdd> Adds(IReadOnlyList<LootProfileAddDocument> adds, List<LootTier> tiers, Names names, Func<string, AresContentException> invalid, string where)
    {
        names.NoNulls(adds, $"{where} add");
        List<LootProfileAdd> result = [];
        foreach (LootProfileAddDocument add in adds)
        {
            LootMatch match = names.Match(add.DropTag, add.Item, where);
            if (result.Exists(other => other.Match.SameKey(match)))
            {
                throw invalid($"{where}: add lists {match} twice");
            }

            if (add.Tier is { } tier)
            {
                Tier(tier, tiers, invalid, where);
            }

            result.Add(new LootProfileAdd(match, names.Count(add.Amount, $"{where}: the amount of {match}"), add.Tier));
        }

        return result;
    }

    private static FrozenDictionary<string, double> ProfileTiers(IReadOnlyDictionary<string, double>? factors, List<LootTier> tiers, Names names,
        Func<string, AresContentException> invalid, string where)
    {
        if (factors is null)
        {
            return FrozenDictionary<string, double>.Empty;
        }

        foreach ((string tier, double factor) in factors)
        {
            Tier(tier, tiers, invalid, where);
            names.Weight(factor, $"{where}: the multiplier of tier {tier}");
        }

        return factors.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private static LootFirstStackTier? FirstStackTier(JsonElement value, List<LootTier> tiers, Func<string, AresContentException> invalid, string where)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Undefined:
                return null;
            case JsonValueKind.Null:
                return new LootFirstStackTier(null);
            case JsonValueKind.String:
                string tier = value.GetString()!;
                Tier(tier, tiers, invalid, where);
                return new LootFirstStackTier(tier);
            default:
                throw invalid($"{where}: firstStackTier must be a tier name or null");
        }
    }

    private static LootRange? Stacks(LootCountDocument? stacks, Func<string, AresContentException> invalid, string where) => stacks switch
    {
        null => null,
        { Min: >= 0 } when stacks.Max >= stacks.Min => new LootRange(stacks.Min, stacks.Max),
        _ => throw invalid($"{where} stacks must have 0 <= min <= max"),
    };

    private static LootProfileExtraStack? ExtraStack(LootProfileExtraStackDocument? extra, Names names, string where)
    {
        if (extra is null)
        {
            return null;
        }

        if (extra.Chance is { } chance)
        {
            names.Fraction(chance, $"{where}: the extra stack's chance");
        }

        return new LootProfileExtraStack(extra.Chance, extra.Entries is { } entries ? names.Entries(entries, $"{where} extra stack") : null);
    }

    private static void Tier(string tier, List<LootTier> tiers, Func<string, AresContentException> invalid, string where)
    {
        if (!tiers.Exists(known => string.Equals(known.Name, tier, StringComparison.Ordinal)))
        {
            throw invalid($"{where}: {tier} is not a tier");
        }
    }

    private static LooseItemSettings LooseItems(LooseItemsDocument document, Names names, Func<string, AresContentException> invalid)
    {
        names.NoNulls(document.Tables, "looseItems tables");
        names.NoNulls(document.Pools, "looseItems pools");
        foreach (string table in document.Tables)
        {
            names.Table(table, "looseItems");
        }

        List<LooseItemPool> pools = [];
        HashSet<string> listed = new(StringComparer.OrdinalIgnoreCase);
        foreach (LooseItemPoolDocument pool in document.Pools)
        {
            string where = $"loose item pool {pool.Name}";
            names.NoNulls(pool.Tags, where);
            foreach (string tag in pool.Tags)
            {
                names.LooseTag(tag, where);
                if (!listed.Add(tag))
                {
                    throw invalid($"loose item pools list the tag {tag} twice");
                }
            }

            names.Weight(pool.TableWeight, $"{where}: tableWeight");
            names.NoNulls(pool.Entries, where);
            if (pool.Entries.Any(entry => entry.Durability is not null || entry.Ammo is not null))
            {
                throw invalid($"{where}: a loose item pool cannot set durability or ammo");
            }

            pools.Add(new LooseItemPool(pool.Name, pool.Tags, pool.TableWeight, names.Entries(pool.Entries, where)));
        }

        return new LooseItemSettings(document.Tables, names.Count(document.Amount, "looseItems amount"), pools);
    }

    // Checks of names against the game data, and of numbers.
    private sealed class Names(GameDataSet data, Func<string, AresContentException> invalid)
    {
        // Tags above every loot type of a placed container and of what a map condition brings.
        private static readonly string[] s_lootTypeRoots = ["Loot.Container", "Loot.Activity"];

        private readonly string[] _containerTags = [.. LootTags.OfContainers(data)];
        private readonly HashSet<string> _dropTags = new(data.Items.All.SelectMany(item => item.DropTags), StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _looseTags = new(data.Maps.SelectMany(map => map.LooseItemSockets).Select(socket => socket.Tag), StringComparer.OrdinalIgnoreCase);

        // A loot type no loaded map uses may belong to a map this server did not load.
        public void ContainerTag(string tag, string where)
        {
            if (!Array.Exists(_containerTags, known => LootTags.IsTagOrBelow(known, tag)) && (data.OtherMaps.IsEmpty || !Array.Exists(s_lootTypeRoots, root => LootTags.IsTagOrBelow(tag, root))))
            {
                throw invalid($"{where}: no container has the tag {tag} or a tag below it");
            }
        }

        // A tag no loaded map uses may belong to a map this server did not load.
        public void LooseTag(string tag, string where)
        {
            if (data.OtherMaps.IsEmpty && !_looseTags.Any(known => LootTags.IsTagOrBelow(known, tag)))
            {
                throw invalid($"{where}: no loose item socket has the tag {tag} or a tag below it");
            }
        }

        public void Table(string table, string where)
        {
            // A name may belong to tables in several folders; a pool draws from all of them.
            if (!data.Loot.StaticValueTables.Any(known => string.Equals(known.Name, table, StringComparison.OrdinalIgnoreCase)))
            {
                throw invalid($"{where}: the game data has no loot table {table}");
            }
        }

        public void TableItem(string table, string item, string where)
        {
            if (!data.Items.ByTechnicalName.TryGetValue(item, out ItemDefinition? known)
                || !data.Loot.StaticValueTables.Any(candidate =>
                    string.Equals(candidate.Name, table, StringComparison.OrdinalIgnoreCase) && candidate.Entries.Any(entry => entry.Selects(known.TechnicalName, known.DropTags))))
            {
                throw invalid($"{where}: the loot table {table} has no item {item}");
            }
        }

        // Whether a profile's tag is a loose item socket tag (else a container tag): a tag at least one socket of that kind
        // has (or a tag below it), and no parent of both kinds.
        public bool ProfileTag(string tag, string where)
        {
            if (LooseItemTags.IsLooseItemTag(tag))
            {
                LooseTag(tag, where);
                return true;
            }

            ContainerTag(tag, where);
            return _looseTags.Any(known => LootTags.IsTagOrBelow(known, tag))
                ? throw invalid($"{where}: the tag {tag} covers both containers and loose item sockets")
                : false;
        }

        public void ServedContainerClass(string path, string where)
        {
            if (!LootContainerSupport.IsSupported(path) || data.Loot.FindContainerClass(path) is null)
            {
                throw invalid($"{where}: ARES serves no container class {path}");
            }
        }

        public LootMatch Match(string? dropTag, string? item, string where)
        {
            if ((dropTag is null) == (item is null))
            {
                throw invalid($"{where}: a match must set exactly one of dropTag and item");
            }

            if (dropTag is not null)
            {
                DropTag(dropTag, where);
            }
            else if (item is not null && !data.Items.ByTechnicalName.ContainsKey(item))
            {
                throw invalid($"{where}: the game data has no item {item}");
            }

            return new LootMatch(dropTag, item);
        }

        public void ContainerClass(string path, string where)
        {
            // Game data of an older ARES has no buried containers at all.
            if (data.OtherMaps.IsEmpty && data.Loot.FindContainerClass(path) is null && !(data.BuriedLoot is null && BuriedLootClasses.IsContainer(path)))
            {
                throw invalid($"{where}: the game data has no container class {path}");
            }
        }

        public void DropTag(string tag, string where)
        {
            if (!_dropTags.Any(known => LootTags.IsTagOrBelow(known, tag)))
            {
                throw invalid($"{where}: no item has the drop tag {tag} or a tag below it");
            }
        }

        public void Fraction(double value, string what)
        {
            if (value is not (>= 0 and <= 1))
            {
                throw invalid($"{what} must be from 0 to 1");
            }
        }

        public void Weight(double value, string what)
        {
            if (!(double.IsFinite(value) && value >= 0))
            {
                throw invalid($"{what} must be 0 or more");
            }
        }

        public void NoNulls<T>(IReadOnlyList<T> list, string where)
        {
            // The reader keeps null list entries.
            if (list.Any(entry => entry is null))
            {
                throw invalid($"{where} must not hold null");
            }
        }

        public LootRange Count(LootCountDocument range, string what) =>
            range.Min >= 1 && range.Max >= range.Min ? new LootRange(range.Min, range.Max) : throw invalid($"{what} must have 1 <= min <= max");

        private LootRange Percent(LootCountDocument range, string what) =>
            range.Max <= 100 ? Count(range, what) : throw invalid($"{what} must be at most 100 percent");

        public FrozenDictionary<PointOfInterestLootValue, double> AreaFactors(IReadOnlyDictionary<string, double> factors, string where)
        {
            Dictionary<PointOfInterestLootValue, double> result = [];
            foreach ((string name, double factor) in factors)
            {
                if (!Enum.TryParse(name, ignoreCase: false, out PointOfInterestLootValue value) || !Enum.IsDefined(value))
                {
                    throw invalid($"{where}: {name} is not a loot value ({string.Join(", ", Enum.GetNames<PointOfInterestLootValue>())})");
                }

                Weight(factor, $"{where}: the factor of {name}");
                result[value] = factor;
            }

            return result.ToFrozenDictionary();
        }

        public List<LootTypeEntry> Entries(IReadOnlyList<LootTypeEntryDocument> entries, string where)
        {
            NoNulls(entries, where);
            List<LootTypeEntry> result = [];
            foreach (LootTypeEntryDocument entry in entries)
            {
                LootMatch match = Match(entry.DropTag, entry.Item, where);
                IReadOnlyList<string> excluded = entry.ExcludedDropTags ?? [];
                NoNulls(excluded, where);
                foreach (string tag in excluded)
                {
                    DropTag(tag, where);
                }

                Weight(entry.Weight, $"{where}: the weight of {match}");
                LootTypeEntry added = new(match, excluded, Count(entry.Amount, $"{where}: the amount of {match}"), entry.Weight)
                {
                    Ammo = entry.Ammo is { } ammo ? Count(ammo, $"{where}: the ammo of {match}") : null,
                };
                result.Add(entry.Durability is { } durability ? added with { Durability = Percent(durability, $"{where}: the durability of {match}") } : added);
            }

            return result;
        }
    }
}
