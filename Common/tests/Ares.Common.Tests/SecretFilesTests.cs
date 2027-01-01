using Ares.Common.Security;

namespace Ares.Common.Tests;

public sealed class SecretFilesTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("ares-secret-files-").FullName;

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private string WriteTempBytes(string name, byte[] bytes)
    {
        string path = Path.Combine(_directory, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private string WriteTempText(string name, string text)
    {
        string path = Path.Combine(_directory, name);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void ReadKey_AcceptsMinimumAndMaximumDefaultBounds()
    {
        byte[] minBytes = [.. Enumerable.Range(0, 32).Select(i => (byte)i)];
        byte[] maxBytes = [.. Enumerable.Range(0, 4096).Select(i => (byte)(i % 251))];

        Assert.Equal(minBytes, SecretFiles.ReadKey(WriteTempBytes("min.key", minBytes)));
        Assert.Equal(maxBytes, SecretFiles.ReadKey(WriteTempBytes("max.key", maxBytes)));
    }

    [Fact]
    public void ReadKey_RejectsLengthOutsideDefaultBounds()
    {
        string tooShort = WriteTempBytes("short.key", new byte[31]);
        string tooLong = WriteTempBytes("long.key", new byte[4097]);

        ArgumentException shortEx = Assert.Throws<ArgumentException>(() => SecretFiles.ReadKey(tooShort));
        Assert.Equal("path", shortEx.ParamName);
        Assert.Contains("32–4096 bytes", shortEx.Message);

        ArgumentException longEx = Assert.Throws<ArgumentException>(() => SecretFiles.ReadKey(tooLong));
        Assert.Equal("path", longEx.ParamName);
        Assert.Contains("32–4096 bytes", longEx.Message);
    }

    [Fact]
    public void ReadKey_RespectsCustomBounds()
    {
        string exact = WriteTempBytes("custom.key", [1, 2, 3, 4]);
        string tooShort = WriteTempBytes("custom-short.key", [1, 2, 3]);
        string tooLong = WriteTempBytes("custom-long.key", [1, 2, 3, 4, 5]);

        Assert.Equal([1, 2, 3, 4], SecretFiles.ReadKey(exact, minimumBytes: 4, maximumBytes: 4));

        ArgumentException shortEx = Assert.Throws<ArgumentException>(() => SecretFiles.ReadKey(tooShort, minimumBytes: 4, maximumBytes: 4));
        Assert.Contains("4–4 bytes", shortEx.Message);

        ArgumentException longEx = Assert.Throws<ArgumentException>(() => SecretFiles.ReadKey(tooLong, minimumBytes: 4, maximumBytes: 4));
        Assert.Contains("4–4 bytes", longEx.Message);
    }

    [Fact]
    public void ReadOperatorToken_TrimsSurroundingWhitespaceAndReturnsValidToken()
    {
        string token = new('a', OperatorToken.MinimumLength);
        string path = WriteTempText("operator.token", $"  \r\n\t{token}\r\n  ");

        Assert.Equal(token, SecretFiles.ReadOperatorToken(path));
    }

    [Fact]
    public void ReadOrMakeOperatorToken_MakesAPrivateFileOnceAndKeepsAnExistingOne()
    {
        string path = Path.Combine(_directory, "operator-token");
        string token = SecretFiles.ReadOrMakeOperatorToken(path);

        Assert.True(token.Length >= OperatorToken.MinimumLength);
        Assert.Equal(token, SecretFiles.ReadOrMakeOperatorToken(path));
        Assert.NotEqual(token, SecretFiles.ReadOrMakeOperatorToken(Path.Combine(_directory, "another-token")));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
        }
    }

    [Fact]
    public void ReadOperatorToken_RejectsTooShortOrNonAsciiToken()
    {
        string tooShort = WriteTempText("short.token", $"  {new string('x', OperatorToken.MinimumLength - 1)}\n");
        string nonAscii = WriteTempText("unicode.token", new string('é', OperatorToken.MinimumLength));

        Assert.Contains(tooShort, Assert.Throws<ArgumentException>(() => SecretFiles.ReadOperatorToken(tooShort)).Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => SecretFiles.ReadOperatorToken(nonAscii));
    }
}
