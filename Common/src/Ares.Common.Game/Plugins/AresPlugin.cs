namespace Ares.Common.Game.Plugins;

/// <summary>What ARES gives a plugin to work with.</summary>
public interface IPluginContext
{
    /// <summary>The plugin's id.</summary>
    string Id { get; }

    /// <summary>Writes a line to the server's log, under the plugin's id. A log that is shared leaves the text out.</summary>
    /// <param name="message">The text.</param>
    void Log(string message);

    /// <summary>
    /// The plugin's settings: its <c>settings.json</c> with the operator's changes. Every member of the file must exist in
    /// <typeparamref name="T"/>, in camel case. The same object is returned each time, so a record that cannot be changed fits best.
    /// </summary>
    /// <typeparam name="T">The type the settings are read into.</typeparam>
    /// <returns>The settings.</returns>
    /// <exception cref="PluginException">There is no such file, or it does not fit the type.</exception>
    T Settings<T>()
        where T : class;
}

/// <summary>The base of a plugin's classes. ARES creates one object of the class, through a constructor without parameters.</summary>
public abstract class AresPlugin
{
    /// <summary>The plugin's id, log and settings. ARES sets it after the constructor; a test of the plugin can set its own.</summary>
    public IPluginContext Plugin { get; set; } = null!;
}
