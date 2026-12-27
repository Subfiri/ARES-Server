using Ares.GameDataExtract.Profiles;

namespace Ares.GameDataExtract.Tests;

public sealed class ConfigSectionTests
{
    [Fact]
    public void Read_parses_matching_sections_operations_and_ignores_comments_and_bom()
    {
        const string Ini = """
            [Other]
            Ignored=1

            [Target]
            ; comment line
            Plain = Alpha
            +Added=Beta
            .Replaced=Gamma
            -Removed=Delta
            !Cleared=Epsilon
            NoEqualsHere

            [Other]
            StillIgnored=2

            [Target]
            SecondSection=Zeta
            """;

        IReadOnlyList<ConfigLine> lines = ConfigSection.Read("\uFEFF" + Ini, "Target");

        Assert.Equal(
        [
            new ConfigLine(ConfigOperation.Add, "Plain", "Alpha"),
            new ConfigLine(ConfigOperation.Add, "Added", "Beta"),
            new ConfigLine(ConfigOperation.Add, "Replaced", "Gamma"),
            new ConfigLine(ConfigOperation.Remove, "Removed", "Delta"),
            new ConfigLine(ConfigOperation.Clear, "Cleared", "Epsilon"),
            new ConfigLine(ConfigOperation.Add, "SecondSection", "Zeta"),
        ],
        lines);
    }

    [Fact]
    public void Members_unquotes_values_keeps_nested_literals_and_overrides_case_insensitively()
    {
        const string Literal = """(Name="BlockAll", bEnabled=True, Nested=(A="1,2", B=3), name=Override)""";

        IReadOnlyDictionary<string, string> members = ConfigSection.Members(Literal);

        Assert.Equal(3, members.Count);
        Assert.Equal("Override", members["NAME"]);
        Assert.Equal("True", members["bEnabled"]);
        Assert.Equal("""(A="1,2", B=3)""", members["Nested"]);
    }

    [Fact]
    public void Elements_handles_empty_whitespace_and_nested_parentheses()
    {
        Assert.Empty(ConfigSection.Elements("   "));
        Assert.Empty(ConfigSection.Elements("()"));
        Assert.Equal(
            ["a", """(b="c,d")""", "e"],
            ConfigSection.Elements("""(a, (b="c,d"), e)"""));
    }

    [Theory]
    [InlineData("not-a-list")]
    [InlineData("(")]
    [InlineData("(a, (b)")]
    [InlineData("(a=\"unterminated)")]
    public void Elements_rejects_malformed_literals(string literal)
    {
        Assert.Throws<InvalidDataException>(() => ConfigSection.Elements(literal));
    }
}
