using Ares.Host.Services.SharedLogs;

namespace Ares.Host.Tests;

public sealed class SharedLogTextTests
{
    [Theory]
    [InlineData("2026010203", "2026010203")]
    [InlineData("1.2.3", "1.2.3")]
    [InlineData("1.2.3.4-12345678", "1.2.3.4-12345678")]
    [InlineData("1.2.3.4", SharedLogText.Hidden)]
    [InlineData("custom-build", SharedLogText.Hidden)]
    public void Version_shows_only_recognized_version_formats(string input, string expected)
    {
        Assert.Equal(expected, SharedLogText.Version(input));
    }

    [Theory]
    [InlineData(@"C:\Users\Alice\secretpass.txt", "[folder]")]
    [InlineData("/home/alice/logs/mycustom.xyz", "[folder]")]
    [InlineData(@"C:\ARES\config.json", "[folder]/config.json")]
    public void FolderOf_hides_location_and_keeps_only_known_file_names(string path, string expected)
    {
        Assert.Equal(expected, SharedLogText.FolderOf(path));
    }

    [Fact]
    public void Text_redacts_secrets_paths_ids_accounts_ips_and_known_names_while_keeping_ares_version()
    {
        SharedLogPseudonyms pseudonyms = new();
        SharedLogPeople people = new(pseudonyms);
        people.Names.Add("AliceSmith");
        people.Hosts.Add("internal.example.com");
        SharedLogText sanitizer = new(pseudonyms, people);

        const string Input = @"ARES-Host 2026010203 user AliceSmith email a@b.com id 550e8400-e29b-41d4-a716-446655440000 acct 1234567890123456 ip 198.51.100.7 host internal.example.com path C:\Users\Alice\file.txt";
        string output = sanitizer.Text(Input);

        Assert.Contains("ARES-Host 2026010203", output);
        Assert.DoesNotContain("AliceSmith", output);
        Assert.DoesNotContain("a@b.com", output);
        Assert.DoesNotContain("550e8400-e29b-41d4-a716-446655440000", output);
        Assert.DoesNotContain("1234567890123456", output);
        Assert.DoesNotContain("198.51.100.7", output);
        Assert.DoesNotContain("internal.example.com", output);
        Assert.Contains("[hidden]", output);
        Assert.Contains("[folder]", output);
        Assert.Contains("player-1", output);
        Assert.Contains("id-1", output);
        Assert.Contains("address-1", output);
    }

    [Fact]
    public void Words_keeps_known_ares_words_and_collapses_unknown_runs()
    {
        SharedLogPseudonyms pseudonyms = new();
        SharedLogText sanitizer = new(pseudonyms, new SharedLogPeople(pseudonyms));

        Assert.Equal("player [hidden] failed", sanitizer.Words("player Alice Bob failed"));
    }

    [Fact]
    public void Refusal_preserves_trailing_ares_call_sites()
    {
        SharedLogPseudonyms pseudonyms = new();
        SharedLogText sanitizer = new(pseudonyms, new SharedLogPeople(pseudonyms));

        string output = sanitizer.Refusal("invalid AliceXYZ (at Foo.Bar < Baz.Qux)");
        Assert.Equal("invalid [hidden] (at Foo.Bar < Baz.Qux)", output);
    }

    [Fact]
    public void Person_keeps_plain_handles_and_pseudonymizes_accounts_and_long_numbers()
    {
        SharedLogPseudonyms pseudonyms = new();
        SharedLogPeople people = new(pseudonyms);
        people.Names.Add("player");
        SharedLogText sanitizer = new(pseudonyms, people);

        Assert.Equal("", sanitizer.Person(""));
        Assert.Equal("12x3e", sanitizer.Person("12x3e"));
        Assert.Equal("42", sanitizer.Person("42"));
        Assert.Equal("player-1", sanitizer.Person("1234"));
        Assert.Equal("player-2", sanitizer.Person("player")); // explicitly in people.Names
    }

    [Fact]
    public void Trace_keeps_only_ares_and_framework_types_and_frames()
    {
        const string Trace = """
            Ares.Host.HostException: secret message for Alice
               at Ares.Host.Program.Main() in C:\Users\Alice\Program.cs:line 10
               at MyApp.Secret.Run() in C:\Users\Alice\Secret.cs:line 5
            """;

        string output = SharedLogText.Trace(Trace);
        Assert.Equal("Ares.Host.HostException\nat Ares.Host.Program.Main()", output);
    }
}
