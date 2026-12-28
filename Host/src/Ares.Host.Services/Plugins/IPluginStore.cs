using Ares.Common.Game.Plugins;

namespace Ares.Host.Services.Plugins;

/// <summary>
/// What a plugin keeps in Host's database, for itself and for each player. Every plugin has its own: two plugins can use the same key. It stays
/// when the plugin is off or removed, and what is kept for a player is deleted with their account. Values are written as JSON, in camel case;
/// members that the type no longer has are skipped when they are read. Every call goes to the database, so don't make one in a loop. Two
/// requests that read and write the same value at the same time can lose a change: that needs a lock of the plugin's.
/// </summary>
public interface IPluginStore
{
    /// <summary>Reads what the plugin kept under a key.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="key">The key.</param>
    /// <returns>The value, or null when there is none.</returns>
    /// <exception cref="PluginException">The key is not allowed, or the value does not fit the type.</exception>
    T? Read<T>(string key)
        where T : class;

    /// <summary>Keeps a value under a key, in place of the one before.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="key">1 to 100 letters, digits, dots, hyphens and underscores.</param>
    /// <param name="value">The value, or null to delete it.</param>
    /// <exception cref="PluginException">The key is not allowed, or the value is larger than <see cref="PluginStore.MaximumBytes"/>.</exception>
    void Write<T>(string key, T? value)
        where T : class;

    /// <summary>Reads what the plugin kept for a player.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="userId">The player's user id.</param>
    /// <returns>The value, or null when there is none.</returns>
    /// <exception cref="PluginException">The value does not fit the type.</exception>
    T? ReadPlayer<T>(long userId)
        where T : class;

    /// <summary>Keeps a value for a player, in place of the one before. There is one for each player.</summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <param name="userId">The player's user id.</param>
    /// <param name="value">The value, or null to delete it.</param>
    /// <exception cref="PluginException">There is no such account, or the value is larger than <see cref="PluginStore.MaximumBytes"/>.</exception>
    void WritePlayer<T>(long userId, T? value)
        where T : class;
}
