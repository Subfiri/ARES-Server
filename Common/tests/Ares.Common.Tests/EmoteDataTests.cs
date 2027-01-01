using System.Text.Json;
using Ares.Common.GameData;
using Ares.Common.Testing;
using Ares.Structs.Game.Characters;

namespace Ares.Common.Tests;

/// <summary>
/// The emote table: its JSON form and checks on made-up data, and the extracted emotes and default lists
/// (<see cref="RealGameData.DirectoryVariable"/>).
/// </summary>
public sealed class EmoteDataTests
{
    [Fact]
    public void The_emote_table_reads_back_from_its_json_and_resolves_its_default_lists()
    {
        EmoteTable table = new SyntheticGameData().BuildContent().Emotes;

        string json = JsonSerializer.Serialize(table, GameDataJsonContext.Default.EmoteTable);
        EmoteTable read = JsonSerializer.Deserialize(json, GameDataJsonContext.Default.EmoteTable)!;
        EmoteCatalog emotes = GameDataSet.Create(new SyntheticGameData().BuildContent() with { Emotes = read }).Emotes;

        Assert.Equal(json, JsonSerializer.Serialize(read, GameDataJsonContext.Default.EmoteTable));
        Assert.Equal(["DA_Emote_Synthetic_Wave", "DA_Emote_Synthetic_Bow"], emotes.DefaultEmotes.Select(emote => emote.TechnicalName));
        Assert.Equal(["DA_Emote_Synthetic_Bow", null, "DA_Emote_Synthetic_Wave"], emotes.DefaultWheel.Select(emote => emote?.TechnicalName));
        Assert.Empty(emotes.DefaultSelfieEmotes);
        Assert.Same(emotes.ByName["DA_Emote_Synthetic_Wave"], emotes.Find(SyntheticEmotes.Wave));
        Assert.Null(emotes.Find(1));
        Assert.Equal(("DA_Expression_Root", 2), (emotes.ExpressionRoot.TechnicalName, emotes.ExpressionRoot.Children.Count));
        Assert.Equal(["DA_Expression_ActionSlot_1", "DA_Expression_ActionSlot_2", "DA_Expression_ActionSlot_3"], emotes.Wheel.Select(slot => slot.TechnicalName));
        Assert.Same(emotes.Wheel[0], emotes.Expression(emotes.Wheel[0].AssetId));
    }

    [Theory]
    [InlineData("order")]
    [InlineData("asset id")]
    [InlineData("animation")]
    [InlineData("duration")]
    [InlineData("loco mode")]
    [InlineData("default list")]
    [InlineData("empty default list")]
    [InlineData("no expression root")]
    [InlineData("two expression roots")]
    [InlineData("unknown slot")]
    [InlineData("wheel slot without a wheel")]
    [InlineData("unknown emote in a slot")]
    [InlineData("default emote a slot does not allow")]
    [InlineData("slot twice on the first wheel")]
    public void Emote_tables_out_of_order_out_of_range_or_naming_unknown_emotes_are_refused(string fault)
    {
        EmoteTable table = new SyntheticGameData().BuildContent().Emotes;
        EmoteDefinition first = table.Emotes[0];
        EmoteTable broken = fault switch
        {
            "order" => table with { Emotes = [.. table.Emotes.Reverse()] },
            "asset id" => table with { Emotes = [first with { AssetId = 0 }, table.Emotes[1]] },
            "animation" => table with { Emotes = [first with { Animation = first.Animation with { AnimSequence = null } }, table.Emotes[1]] },
            "duration" => table with { Emotes = [first with { Duration = double.NaN }, table.Emotes[1]] },
            "loco mode" => table with { Emotes = [first with { HighestAllowedLocoMode = (EmoteLocoMode)4 }, table.Emotes[1]] },
            "default list" => table with { DefaultSelfieEmotes = [1] },
            "empty default list" => table with { DefaultEmotes = [] },
            "no expression root" => Expressions(ExpressionItemKind.Root, _ => null),
            "two expression roots" => table with { Expressions = [.. table.Expressions, new ExpressionItem(1, "Root", ExpressionItemKind.Root, [], table.Expressions.First(item => item.Kind == ExpressionItemKind.Root).Children, null)] },
            "unknown slot" => Expressions(ExpressionItemKind.Wheel, item => item with { Children = [1] }),
            "wheel slot without a wheel" => Expressions(ExpressionItemKind.WheelSlot, item => item with { DefaultChild = null }),
            "unknown emote in a slot" => Expressions(ExpressionItemKind.ActionSlot, item => item with { Children = [.. item.Children, 1] }),
            "default emote a slot does not allow" => Expressions(ExpressionItemKind.ActionSlot, item => item with { Children = [] }),
            _ => Expressions(ExpressionItemKind.Wheel, item => item with { Children = [.. item.Children, item.Children[0]] }),
        };

        GameDataException error = Assert.Throws<GameDataException>(() => new SyntheticGameData().With(content => content with { Emotes = broken }).Build());

        Assert.Contains(GameTables.Emotes, error.Message, StringComparison.Ordinal);
        return;

        // The table with every expression item of the kind changed, or left out.
        EmoteTable Expressions(ExpressionItemKind kind, Func<ExpressionItem, ExpressionItem?> change) =>
            table with { Expressions = [.. table.Expressions.Select(item => item.Kind == kind ? change(item) : item).OfType<ExpressionItem>()] };
    }

    [RealDataFact]
    public void The_extracted_raider_falls_back_to_its_cooked_emote_list_and_wheel()
    {
        EmoteCatalog emotes = RealGameData.Data.Emotes;

        Assert.Equal(PlayerClasses.Pawn.Class, emotes.CharacterClass);
        Assert.Equal(73, emotes.All.Length);
        Assert.Equal(["Greet", "Yes", "No", "Thank", "Sorry", "Dance", "TeamUp", "DontShoot"], emotes.DefaultEmotes.Select(Short));
        Assert.Equal(["Camera_Wave", "Camera_Peace", "Camera_Heart"], emotes.DefaultSelfieEmotes.Select(Short));
        Assert.Equal(["DontShoot", "Sorry", "No", "Dance_01", "TeamUp", "Greet", "Yes", "Thank"], emotes.DefaultWheel.Select(emote => Short(emote!)));
    }

    [RealDataFact]
    public void The_extracted_expression_tree_has_two_wheels_of_eight_slots_that_allow_every_emote()
    {
        EmoteCatalog emotes = RealGameData.Data.Emotes;
        ExpressionItem[] wheels = [.. emotes.ExpressionRoot.Children.Select(slot => emotes.Expression(emotes.Expression(slot).DefaultChild!.Value))];

        Assert.Equal(-1061882909, emotes.ExpressionRoot.AssetId);
        Assert.Equal([2009955329, -1441122968], emotes.ExpressionRoot.Children);
        Assert.Equal([708753323, 2915815], wheels.Select(wheel => wheel.AssetId));
        Assert.Equal([1604244329, -1461982949, -1132144391, -470741017, -242292194, -984895585, -745251425, 355732461], emotes.Wheel.Select(slot => slot.AssetId));
        Assert.Equal(Enumerable.Repeat(2009997924L, 8), wheels[1].Children);
        Assert.Null(emotes.Expression(2009997924).DefaultChild);
        Assert.All(wheels.SelectMany(wheel => wheel.Children).Select(emotes.Expression), slot => Assert.Equal(73, slot.Children.Count));
    }

    [RealDataFact]
    public void The_extracted_emotes_hold_their_cooked_values_over_the_script_defaults()
    {
        EmoteDefinition greet = RealGameData.Data.Emotes.ByName["DA_Emote_Greet"];
        EmoteDefinition dance = RealGameData.Data.Emotes.ByName["DA_Emote_Dance_01"];

        Assert.Equal(1961280641, greet.AssetId);
        Assert.Equal("/Game/Pioneer/Items/Emotes/Greet/DA_Emote_Greet.DA_Emote_Greet", greet.ObjectPath);
        Assert.Equal(("EmoteType.Greet", "DialogueBucket.Any.EmoteGreet"), (greet.EmoteType, greet.DialogueTag));
        Assert.Equal(
            new EmoteAnimation(null, null, "/Game/Pioneer/Characters/Avatar/Animations/AnimationDatabase/NewEmotes/HM_Emote_A_UA_Greet_00.HM_Emote_A_UA_Greet_00",
                "Animation.Emote.Upperbody.Greet", false, false),
            greet.Animation);
        Assert.Equal((EmoteLocoMode.Sprinting, true, false, true, 1.9, true), (greet.HighestAllowedLocoMode, greet.AllowInCrouch, greet.BlockShooting, greet.HasDuration, greet.Duration, greet.CanBeCanceled));
        Assert.Equal((EmoteLocoMode.Still, false, 0.0, true, true), (dance.HighestAllowedLocoMode, dance.AllowInCrouch, dance.Duration, dance.Animation.Looping, dance.Animation.Fullbody));
        Assert.All(RealGameData.Data.Emotes.All, emote => Assert.Contains("CharacterExpression.ItemType.Action.Emote", emote.Tags));
    }

    private static string Short(EmoteDefinition emote) => emote.TechnicalName["DA_Emote_".Length..];
}
