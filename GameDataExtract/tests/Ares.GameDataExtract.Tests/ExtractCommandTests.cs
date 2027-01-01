using Ares.Common.CommandLine;
using Ares.GameDataExtract.Archives;

namespace Ares.GameDataExtract.Tests;

public sealed class ExtractCommandTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("ares-gamedata-").FullName;

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void Game_keys_and_out_are_required_and_the_toc_key_file_is_optional()
    {
        Assert.Throws<CommandLineException>(() => ExtractCommand.Parse(["--game", _directory, "--keys", "k", "--toc-key", "t"]));
        Assert.Throws<CommandLineException>(() => ExtractCommand.Parse(["--game", _directory, "--toc-key", "t", "--out", "o"]));
        _ = ExtractCommand.Parse(["--game", _directory, "--keys", "k, ipfs://bafy", "--out", "o"]);
        Assert.Throws<CommandLineException>(() => ExtractCommand.Parse(["--game", _directory, "--keys", "k", "--toc-key", "t", "--out", "o", "--extra", "x"]));
        Assert.Throws<HelpRequestedException>(() => ExtractCommand.Parse(["--help"]));
    }

    [Fact]
    public void A_missing_game_folder_is_a_usage_error()
    {
        (int code, string error) = Run(Path.Combine(_directory, "missing"), Path.Combine(_directory, "keys.txt"));

        Assert.Equal(ExtractCommand.UsageError, code);
        Assert.Contains("game folder not found", error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_keys_file_is_a_usage_error()
    {
        (int code, string error) = Run(_directory, Path.Combine(_directory, "keys.txt"));

        Assert.Equal(ExtractCommand.UsageError, code);
        Assert.Contains($"{Path.Combine(_directory, "keys.txt")}: not found", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Keys_of_another_build_are_a_usage_error()
    {
        string keys = Path.Combine(_directory, "keys.txt");
        File.WriteAllText(keys, """
            pak-key = 000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F
            container-key = 1, 2, 3, 4, 5, 6, 7, 8
            """);

        (int code, string error) = Run(_directory, keys);

        Assert.Equal(ExtractCommand.UsageError, code);
        Assert.Contains("these keys are not the supported game build's", error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_toc_key_file_holds_one_key_with_optional_prefix_comments_and_whitespace()
    {
        TocKey key = TocKey.Parse("""
            # TOC key
            0x000102030405060708090A0B0C0D0E0F
              101112131415161718191a1b1c1d1e1f  # second half
            """);

        Assert.Equal([.. Enumerable.Range(0, 32).Select(i => (byte)i)], key.Bytes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("# only a comment")]
    [InlineData("000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E")]
    [InlineData("000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F00")]
    [InlineData("000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1G")]
    [InlineData("toc-key = 000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F")]
    public void Malformed_toc_key_files_are_rejected_without_echoing_them(string text)
    {
        FormatException error = Assert.Throws<FormatException>(() => TocKey.Parse(text));

        Assert.DoesNotContain("0102", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_or_malformed_toc_key_file_is_reported()
    {
        string path = Path.Combine(_directory, "toc-key.txt");
        ExtractCommand command = ExtractCommand.Parse(["--game", _directory, "--keys", "k", "--toc-key", path, "--out", "o"]);
        StringWriter missing = new();
        Assert.Null(command.ReadTocKey(missing));
        Assert.Contains("TOC key file not found", missing.ToString(), StringComparison.Ordinal);

        File.WriteAllText(path, "00");
        StringWriter malformed = new();
        Assert.Null(command.ReadTocKey(malformed));
        Assert.Contains("expected one key of 64 hex digits", malformed.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Without_a_toc_key_file_the_keys_toc_key_line_is_used()
    {
        ExtractCommand command = ExtractCommand.Parse(["--game", _directory, "--keys", "k", "--out", "o"]);
        Common.Archives.ArchiveKeys keys = ArchiveTests.Keys();

        StringWriter missing = new();
        Assert.Null(command.ReadTocKey(missing, keys));
        Assert.Contains("no toc-key line; add one or pass --toc-key", missing.ToString(), StringComparison.Ordinal);

        TocKey? key = command.ReadTocKey(new StringWriter(), keys with { TocKey = SyntheticArchives.TocKey });
        Assert.NotNull(key);
        Assert.Equal(SyntheticArchives.TocKey, key.Bytes);
    }

    [Fact]
    public void An_older_game_needs_its_own_keys_and_a_folder_that_is_there()
    {
        Assert.Throws<CommandLineException>(() => ExtractCommand.Parse(["--game", _directory, "--keys", "k", "--out", "o", "--older-game", _directory]));

        (int code, string error) = Run(_directory, "k", "--older-game", Path.Combine(_directory, "missing"), "--older-keys", "k");

        Assert.Equal(ExtractCommand.UsageError, code);
        Assert.Contains("folder of the older game not found", error, StringComparison.Ordinal);
    }

    private (int Code, string Error) Run(string game, string keys, params string[] more)
    {
        ExtractCommand command = ExtractCommand.Parse(
            ["--game", game, "--keys", keys, "--toc-key", Path.Combine(_directory, "toc-key.txt"), "--out", Path.Combine(_directory, "out"), .. more]);
        StringWriter output = new();
        StringWriter error = new();
        int code = command.Run(output, error);
        return (code, error.ToString());
    }
}
