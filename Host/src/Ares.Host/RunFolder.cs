using Ares.Common.Game.Content;

namespace Ares.Host;

/// <summary>
/// The folder next to the configuration file that Host writes at every start, <c>ares-host.run</c>: the merged content and the copies of the
/// plugins. The raids read it while they run, so only one Host at a time uses it.
/// </summary>
/// <param name="configurationFile">Path of the configuration file.</param>
public sealed class RunFolder(string configurationFile) : IDisposable
{
    private readonly string _path = Path.ChangeExtension(configurationFile, ".run");
    private FileStream? _lock;

    /// <summary>Where the merged content goes.</summary>
    public string Content => Path.Combine(_path, "content");

    /// <summary>Where the copies of the plugins go.</summary>
    public string Plugins => Path.Combine(_path, "plugins");

    /// <summary>Takes the folder for this Host, until it is disposed.</summary>
    /// <param name="needed">Whether Host has something to write there. If not, a folder that is not there is not made.</param>
    /// <exception cref="AresContentException">Another Host uses the folder, or it cannot be written.</exception>
    public void Take(bool needed)
    {
        if (!needed && !Directory.Exists(_path))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(_path);
            _lock = new FileStream(Path.Combine(_path, "lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException error)
        {
            throw new AresContentException($"Cannot use the folder {_path}: {error.Message} If another Host runs with {configurationFile}, stop it first, "
                + "or give this one a configuration file of its own.", error);
        }
        catch (UnauthorizedAccessException error)
        {
            throw new AresContentException($"Cannot write to the folder {_path}: {error.Message}", error);
        }
    }

    /// <summary>Lets another Host use the folder.</summary>
    public void Dispose() => _lock?.Dispose();
}
