using System.Globalization;
using Ares.Common.Archives;
using Ares.Common.GameData;
using Ares.GameDataExtract.Archives;
using Ares.GameDataExtract.Enemies;
using Ares.GameDataExtract.Output;

namespace Ares.GameDataExtract;

/// <summary>
/// An older copy of the game, which still holds the ways of walking the ARCs learned: the supported game build no longer
/// does. Nothing else is read from it.
/// </summary>
/// <param name="directory">Its folder.</param>
/// <param name="keysFile">The keys file of its game build, with a <c>toc-key</c> line.</param>
internal sealed class OlderGame(string directory, string keysFile)
{
    /// <summary>Its folder.</summary>
    public string Directory { get; } = directory;

    /// <summary>Tries the keys on its archives, before the long work on the supported game build begins.</summary>
    /// <exception cref="OlderGameException">It cannot be read.</exception>
    public void Check() => _ = Read(static _ => true);

    /// <summary>Reads the ways of walking and writes them into the game data.</summary>
    /// <param name="walkers">The ARCs of the supported game build that walk on legs.</param>
    /// <param name="writer">The game data writer.</param>
    /// <param name="output">Standard output, for what was read and left out.</param>
    /// <exception cref="OlderGameException">It cannot be read, or holds no way of walking ARES can use.</exception>
    public void WriteWalks(IReadOnlyList<ArcWalker> walkers, GameDataWriter writer, TextWriter output)
    {
        List<string> left = [];
        IReadOnlyList<TrainedWalk> walks = Read(archive => TrainedWalkReader.Read(archive, walkers, left));
        foreach (string reason in left)
        {
            output.WriteLine($"Trained walk left out: {reason}");
        }

        if (walks.Count == 0)
        {
            throw new OlderGameException($"{Directory} holds no trained walks ARES can use");
        }

        Write(walks, writer);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Trained walks: {walks.Count:N0} for {walks.Select(walk => walk.Walk.ArcClass).Distinct().Count():N0} ARCs"));
    }

    /// <summary>Writes ways of walking into the game data: their table, and the weights of each.</summary>
    /// <param name="walks">The ways of walking.</param>
    /// <param name="writer">The game data writer.</param>
    public static void Write(IReadOnlyList<TrainedWalk> walks, GameDataWriter writer)
    {
        writer.WriteTable(GameTables.ArcTrainedWalks, walks.Select(walk => walk.Walk), GameDataJsonContext.Default.ArcTrainedWalk);
        foreach (TrainedWalk walk in walks)
        {
            writer.WriteFile(walk.Walk.WeightsFile, stream => stream.Write(walk.Weights));
        }
    }

    private T Read<T>(Func<GameArchive, T> read)
    {
        try
        {
            ArchiveKeys keys = ArchiveKeys.Parse(File.ReadAllText(keysFile));
            TocKey tocKey = keys.TocKey is { } bytes ? TocKey.FromBytes(bytes) : throw new OlderGameException($"{keysFile} has no toc-key line");
            using GameArchive archive = GameArchive.Open(Directory, keys, tocKey);
            return read(archive);
        }
        catch (WrongTocKeyException)
        {
            throw new OlderGameException($"{keysFile}: the toc-key does not decrypt the .utoc files in {Directory}; the keys have to be those of that game build");
        }
        catch (Exception failure) when (failure is FormatException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            throw new OlderGameException($"{Directory} cannot be read with {keysFile}: {failure.Message}");
        }
    }
}

/// <summary>The older copy of the game cannot be used.</summary>
internal sealed class OlderGameException(string message) : Exception(message);
