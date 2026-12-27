using Ares.Host.Services.SharedLogs;

namespace Ares.Host.Tests;

public sealed class SharedLogVocabularyTests
{
    [Theory]
    [InlineData("player")]
    [InlineData("PLAYER")]
    [InlineData("connection")]
    [InlineData("a")]
    [InlineData("9")]
    [InlineData("12x3e")]
    [InlineData("0x1a")]
    [InlineData("123")]
    [InlineData("12.5s")]
    [InlineData("250cm")]
    [InlineData("v2")]
    [InlineData("x4")]
    [InlineData("DA_Item_Bandage")]
    [InlineData("/Game/Maps/Dam")]
    [InlineData("/Temp/Game/Maps/Dam")]
    [InlineData("Ares.Host.Services.SharedLogs.SharedLogText")]
    [InlineData("player_not_found")]
    [InlineData("PlayerController")]
    [InlineData("x-www-form")]
    public void IsKnown_accepts_vocabulary_words_handles_numbers_assets_and_joined_tokens(string token)
    {
        Assert.True(SharedLogVocabulary.IsKnown(token));
    }

    [Theory]
    [InlineData("AliceSmith")]
    [InlineData("J4n3")]
    [InlineData("123456789")]
    [InlineData("1.2.3.4")]
    [InlineData("secretpass")]
    [InlineData("my_custom_nick")]
    public void IsKnown_rejects_unknown_words_long_numbers_and_name_like_tokens(string token)
    {
        Assert.False(SharedLogVocabulary.IsKnown(token));
    }

    [Theory]
    [InlineData("player", true)]
    [InlineData("12x3e", true)]
    [InlineData("42", true)]
    [InlineData("player_not_found", false)]
    [InlineData("DA_Item_Bandage", false)]
    [InlineData("AliceSmith", false)]
    public void IsPlain_matches_only_single_words_handles_and_digit_strings(string token, bool expected)
    {
        Assert.Equal(expected, SharedLogVocabulary.IsPlain(token));
    }
}
