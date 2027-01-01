using System.Security.Cryptography;

namespace Ares.Common.Security;

/// <summary>Reads operator-supplied secrets from files, so they never appear on a command line.</summary>
public static class SecretFiles
{
    /// <summary>Reads a binary signing key and checks its length.</summary>
    /// <exception cref="ArgumentException">The key is shorter than <paramref name="minimumBytes"/> or longer than <paramref name="maximumBytes"/>.</exception>
    public static byte[] ReadKey(string path, int minimumBytes = 32, int maximumBytes = 4096)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minimumBytes);
        ArgumentOutOfRangeException.ThrowIfLessThan(maximumBytes, minimumBytes);
        byte[] key = File.ReadAllBytes(path);
        return key.Length >= minimumBytes && key.Length <= maximumBytes
            ? key
            : throw new ArgumentException($"Identity key must be {minimumBytes}–{maximumBytes} bytes", nameof(path));
    }

    /// <summary>Reads an operator token (surrounding whitespace removed) and validates it.</summary>
    public static string ReadOperatorToken(string path)
    {
        string token = File.ReadAllText(path).Trim();
        try
        {
            return OperatorToken.Validate(token);
        }
        catch (ArgumentException error)
        {
            throw new ArgumentException($"{path} must hold at least {OperatorToken.MinimumLength} ASCII characters", error);
        }
    }

    /// <summary>Reads an operator token from a file, which gets a new random token when it does not exist yet. Only its owner can read a new file on Linux.</summary>
    public static string ReadOrMakeOperatorToken(string path)
    {
        if (File.Exists(path))
        {
            return ReadOperatorToken(path);
        }

        FileStreamOptions options = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        string token = RandomNumberGenerator.GetHexString(64, lowercase: true);
        using StreamWriter file = new(path, options);
        file.WriteLine(token);
        return token;
    }
}
