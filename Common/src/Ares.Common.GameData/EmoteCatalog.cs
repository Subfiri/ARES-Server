using System.Collections.Immutable;

namespace Ares.Common.GameData;

/// <summary>
/// The emotes (<see cref="EmoteTable"/>), checked: ordered by technical name, with distinct non-zero asset ids, names
/// and object paths, at least one animation sequence each, durations and delays of zero or more, default lists that
/// name listed emotes (the character's fallback list not empty), and one expression tree whose slots hold listed items.
/// </summary>
public sealed class EmoteCatalog
{
    private readonly Dictionary<long, EmoteDefinition> _byAssetId;
    private readonly Dictionary<long, ExpressionItem> _expressions;

    internal EmoteCatalog(GameDataContent content)
    {
        EmoteTable table = content.Emotes;
        CharacterClass = table.CharacterClass;
        All = [.. table.Emotes];
        if (CharacterClass.Length == 0 || All.Zip(All.Skip(1)).Any(pair => string.CompareOrdinal(pair.First.TechnicalName, pair.Second.TechnicalName) >= 0)
            || !All.All(Valid))
        {
            throw Invalid("a character class, emotes ordered by technical name, each with a non-zero asset id, an object path, an animation sequence, a known locomotion mode and a duration and dialogue delay of zero or more");
        }

        _byAssetId = GameDataIndex.Unique(All.Select(emote => (emote.AssetId, emote)), "emote of asset id");
        ByName = GameDataIndex.Unique(All.Select(emote => (emote.TechnicalName, emote)), "emote", StringComparer.Ordinal);
        _ = GameDataIndex.Unique(All.Select(emote => (emote.ObjectPath, emote)), "emote of object path", StringComparer.Ordinal);
        DefaultEmotes = [.. table.DefaultEmotes.Select(Listed)];
        DefaultSelfieEmotes = [.. table.DefaultSelfieEmotes.Select(Listed)];
        if (DefaultEmotes.IsEmpty)
        {
            throw Invalid("a character with at least one default emote");
        }

        Expressions = [.. table.Expressions];
        _expressions = GameDataIndex.Unique(Expressions.Select(item => (item.AssetId, item)), "expression item of asset id");
        ExpressionItem[] roots = [.. Expressions.Where(item => item.Kind == ExpressionItemKind.Root)];
        if (roots is not [{ Children.Count: > 0 } root] || !Expressions.All(ValidExpression))
        {
            throw Invalid("one expression tree root with a wheel slot, whose slots hold listed wheels and emotes");
        }

        ExpressionRoot = root;
        Wheel = [.. _expressions[_expressions[root.Children[0]].DefaultChild!.Value].Children.Select(slot => _expressions[slot])];
        if (Wheel.Distinct().Count() != Wheel.Length)
        {
            throw Invalid("a first wheel with each of its action slots once");
        }

        DefaultWheel = [.. Wheel.Select(slot => slot.DefaultChild is { } emote ? _byAssetId[emote] : null)];
    }

    /// <summary>Class path of the raider character whose emote component holds <see cref="DefaultEmotes"/>.</summary>
    public string CharacterClass { get; }

    /// <summary>Every emote, ordered by technical name.</summary>
    public ImmutableArray<EmoteDefinition> All { get; }

    /// <summary>The emotes by technical name.</summary>
    public IReadOnlyDictionary<string, EmoteDefinition> ByName { get; }

    /// <summary>The character's fallback emote list, in list order (see <see cref="EmoteTable.DefaultEmotes"/>).</summary>
    public ImmutableArray<EmoteDefinition> DefaultEmotes { get; }

    /// <summary>The character's fallback selfie emote list, in list order (see <see cref="EmoteTable.DefaultSelfieEmotes"/>).</summary>
    public ImmutableArray<EmoteDefinition> DefaultSelfieEmotes { get; }

    /// <summary>The items of the character expression tree, ordered by technical name.</summary>
    public ImmutableArray<ExpressionItem> Expressions { get; }

    /// <summary>The root of the expression tree.</summary>
    public ExpressionItem ExpressionRoot { get; }

    /// <summary>The action slots of the first wheel, the one the menu fills and a raid shows, in order.</summary>
    public ImmutableArray<ExpressionItem> Wheel { get; }

    /// <summary>The default emote of each slot of <see cref="Wheel"/>; null for a slot without one.</summary>
    public ImmutableArray<EmoteDefinition?> DefaultWheel { get; }

    /// <summary>The emote with asset id <paramref name="assetId"/>, or null when there is none.</summary>
    public EmoteDefinition? Find(long assetId) => _byAssetId.GetValueOrDefault(assetId);

    /// <summary>The item of the expression tree with asset id <paramref name="assetId"/>.</summary>
    /// <exception cref="KeyNotFoundException">There is none.</exception>
    public ExpressionItem Expression(long assetId) => _expressions[assetId];

    // A root and a wheel have slots of the next kind; a wheel slot always holds a wheel, an action slot an emote or none.
    private bool ValidExpression(ExpressionItem item) => item.AssetId != 0 && item.TechnicalName.Length > 0 && item.Kind switch
    {
        ExpressionItemKind.Root => item.Children.All(child => Is(child, ExpressionItemKind.WheelSlot)),
        ExpressionItemKind.WheelSlot => item.DefaultChild is { } wheel && item.Children.Contains(wheel) && item.Children.All(child => Is(child, ExpressionItemKind.Wheel)),
        ExpressionItemKind.Wheel => item.Children.All(child => Is(child, ExpressionItemKind.ActionSlot)),
        ExpressionItemKind.ActionSlot => (item.DefaultChild is not { } emote || item.Children.Contains(emote)) && item.Children.All(_byAssetId.ContainsKey),
        _ => false,
    };

    private bool Is(long assetId, ExpressionItemKind kind) => _expressions.TryGetValue(assetId, out ExpressionItem? item) && item.Kind == kind;

    private EmoteDefinition Listed(long assetId) => Find(assetId) ?? throw Invalid($"default lists that name listed emotes, not asset id {assetId}");

    private static bool Valid(EmoteDefinition emote) => emote.AssetId != 0 && emote.TechnicalName.Length > 0 && emote.ObjectPath.Length > 0
        && (emote.Animation.Enter ?? emote.Animation.Loop ?? emote.Animation.AnimSequence) is not null
        && Enum.IsDefined(emote.HighestAllowedLocoMode) && NonNegative(emote.Duration) && NonNegative(emote.DialogueDelay);

    private static bool NonNegative(double value) => double.IsFinite(value) && value >= 0;

    private static GameDataException Invalid(string needs) =>
        new($"Game data table {GameTables.Emotes} needs {needs}. Run the ARES-GameDataExtract of this ARES version again.");
}
