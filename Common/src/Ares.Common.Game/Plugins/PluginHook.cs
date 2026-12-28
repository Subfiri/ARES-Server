using System.Reflection;

namespace Ares.Common.Game.Plugins;

/// <summary>
/// One hook: the plugins that override it, in load order. Calling a hook nobody overrides costs a look at an empty array. What a plugin throws is
/// logged, and its answer to that call is left out. Callers pass what the hook needs as arguments, so that a call makes no garbage.
/// </summary>
/// <typeparam name="TPlugin">The class that declares the hook.</typeparam>
public sealed class PluginHook<TPlugin>
    where TPlugin : AresPlugin
{
    private readonly string _name;
    private readonly TPlugin[] _plugins;
    private readonly PluginFailures _failures;
    private readonly PluginWatch _watch;

    /// <summary>Finds the plugins that override a hook.</summary>
    /// <param name="name">The name of the method, of which <typeparamref name="TPlugin"/> declares one.</param>
    /// <param name="plugins">The loaded plugins, in load order.</param>
    /// <param name="failures">Where what they throw is logged.</param>
    /// <param name="watch">Logs calls that do not come back.</param>
    public PluginHook(string name, IEnumerable<TPlugin> plugins, PluginFailures failures, PluginWatch watch)
    {
        MethodInfo hook = typeof(TPlugin).GetMethod(name) ?? throw new ArgumentException($"{typeof(TPlugin).Name} has no hook {name}", nameof(name));
        _name = name;
        _plugins = [.. plugins.Where(plugin => Overrides(plugin.GetType(), hook))];
        _failures = failures;
        _watch = watch;
    }

    /// <summary>Whether no plugin overrides the hook, for callers that have something to prepare for it.</summary>
    public bool IsUnused => _plugins.Length == 0;

    /// <summary>
    /// Asks every plugin: the last one with an answer wins. When it overrules another answer, the log says so once for the two plugins.
    /// </summary>
    /// <param name="arguments">What the hook takes.</param>
    /// <param name="ask">Calls the hook, which answers null to leave the decision to others.</param>
    /// <returns>The answer, or null when no plugin has one and ARES decides.</returns>
    public TAnswer? Ask<TAnswer, TArguments>(TArguments arguments, Func<TPlugin, TArguments, TAnswer?> ask)
        where TAnswer : struct
    {
        ArgumentNullException.ThrowIfNull(ask);
        TAnswer? answer = null;
        TPlugin? from = null;
        foreach (TPlugin plugin in _plugins)
        {
            int call = _watch.Enter(plugin.Plugin.Id, _name);
            try
            {
                if (ask(plugin, arguments) is not { } given)
                {
                    continue;
                }

                if (from is not null && !EqualityComparer<TAnswer?>.Default.Equals(answer, given))
                {
                    _failures.AddOverruled(from, plugin, _name);
                }

                (answer, from) = (given, plugin);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                _failures.Add(plugin, _name, error);
            }
            finally
            {
                _watch.Exit(call);
            }
        }

        return answer;
    }

    /// <summary>Tells every plugin that something happened.</summary>
    /// <param name="arguments">What the hook takes.</param>
    /// <param name="tell">Calls the hook.</param>
    public void Tell<TArguments>(TArguments arguments, Action<TPlugin, TArguments> tell)
    {
        ArgumentNullException.ThrowIfNull(tell);
        foreach (TPlugin plugin in _plugins)
        {
            int call = _watch.Enter(plugin.Plugin.Id, _name);
            try
            {
                tell(plugin, arguments);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                _failures.Add(plugin, _name, error);
            }
            finally
            {
                _watch.Exit(call);
            }
        }
    }

    /// <summary>Has each plugin change a value: each gets what the one before it made of it.</summary>
    /// <param name="value">ARES's own value.</param>
    /// <param name="arguments">What else the hook takes.</param>
    /// <param name="change">Calls the hook.</param>
    /// <returns>The value to use.</returns>
    public T Change<T, TArguments>(T value, TArguments arguments, Func<TPlugin, T, TArguments, T> change)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(change);
        foreach (TPlugin plugin in _plugins)
        {
            int call = _watch.Enter(plugin.Plugin.Id, _name);
            try
            {
                // Plugins may be compiled without null checks.
                value = change(plugin, value, arguments) ?? throw new InvalidOperationException($"{_name} returned null");
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                _failures.Add(plugin, _name, error);
            }
            finally
            {
                _watch.Exit(call);
            }
        }

        return value;
    }

    private static bool Overrides(Type plugin, MethodInfo hook) =>
        plugin.GetMethods().Any(method => method.DeclaringType != typeof(TPlugin) && method.GetBaseDefinition() == hook);
}
