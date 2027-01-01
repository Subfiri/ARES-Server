using Ares.Common.GameData;
using Ares.Structs.Game.Characters;

namespace Ares.Common.Testing;

/// <summary>
/// The made-up emotes of <see cref="SyntheticGameData"/>: a bow and a wave, both on the character's fallback list, and an
/// expression tree whose first wheel has three slots, with the bow, nothing and the wave by default; its second wheel has
/// one kind of slot twice, without a default.
/// </summary>
public static class SyntheticEmotes
{
    /// <summary>Asset id of the bow, in the first slot of the default wheel.</summary>
    public const long Bow = 8_000_001;

    /// <summary>Asset id of the wave, in the third slot of the default wheel.</summary>
    public const long Wave = 8_000_002;

    private const long SecondWheel = 8_010_005;
    private const long FirstWheel = 8_010_004;

    /// <summary>The emotes and the expression tree.</summary>
    internal static EmoteTable Table { get; } = new("/Game/Synthetic/BP_Raider.BP_Raider_C",
        [Emote(Bow, "DA_Emote_Synthetic_Bow"), Emote(Wave, "DA_Emote_Synthetic_Wave")], [Wave, Bow], [],
        [
            Item(8_010_006, "DA_Expression_ActionSlot_1", ExpressionItemKind.ActionSlot, [Bow, Wave], Bow),
            Item(8_010_007, "DA_Expression_ActionSlot_2", ExpressionItemKind.ActionSlot, [Bow, Wave]),
            Item(8_010_008, "DA_Expression_ActionSlot_3", ExpressionItemKind.ActionSlot, [Bow, Wave], Wave),
            Item(8_010_009, "DA_Expression_ActionSlot_Empty", ExpressionItemKind.ActionSlot, [Bow, Wave]),
            Item(8_010_001, "DA_Expression_Root", ExpressionItemKind.Root, [8_010_002, 8_010_003]),
            Item(8_010_002, "DA_Expression_WheelSlot_1", ExpressionItemKind.WheelSlot, [FirstWheel, SecondWheel], FirstWheel),
            Item(8_010_003, "DA_Expression_WheelSlot_2", ExpressionItemKind.WheelSlot, [FirstWheel, SecondWheel], SecondWheel),
            Item(FirstWheel, "DA_Expression_Wheel_1", ExpressionItemKind.Wheel, [8_010_006, 8_010_007, 8_010_008]),
            Item(SecondWheel, "DA_Expression_Wheel_2", ExpressionItemKind.Wheel, [8_010_009, 8_010_009]),
        ]);

    /// <summary>Adds an emote that is on no default list and that every slot of the wheels can hold.</summary>
    /// <param name="data">The data to add it to.</param>
    /// <param name="assetId">The emote's asset id.</param>
    /// <param name="name">The emote's technical name.</param>
    public static SyntheticGameData WithEmote(this SyntheticGameData data, long assetId, string name)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.With(content => content with
        {
            Emotes = content.Emotes with
            {
                Emotes = [.. content.Emotes.Emotes.Append(Emote(assetId, name)).OrderBy(emote => emote.TechnicalName, StringComparer.Ordinal)],
                Expressions =
                [
                    .. content.Emotes.Expressions.Select(item => item.Kind == ExpressionItemKind.ActionSlot ? item with { Children = [.. item.Children, assetId] } : item),
                ],
            },
        });
    }

    private static ExpressionItem Item(long assetId, string name, ExpressionItemKind kind, long[] children, long? defaultChild = null) =>
        new(assetId, name, kind, [], children, defaultChild);

    private static EmoteDefinition Emote(long assetId, string name) => new(assetId, name, $"/Game/Synthetic/Emotes/{name}.{name}", [], null,
        new EmoteAnimation(null, null, $"/Game/Synthetic/Emotes/HM_{name}.HM_{name}", null, EmoteDefaults.Looping, EmoteDefaults.Fullbody),
        EmoteDefaults.HighestAllowedLocoMode, EmoteDefaults.AllowInCrouch, EmoteDefaults.Synced, EmoteDefaults.BlockShooting, EmoteDefaults.HasDuration,
        EmoteDefaults.Duration, EmoteDefaults.CanBeCanceled, null, null, null, EmoteDefaults.DialogueDelay, EmoteDefaults.AlwaysLoud, EmoteDefaults.AlwaysSubtle);
}
