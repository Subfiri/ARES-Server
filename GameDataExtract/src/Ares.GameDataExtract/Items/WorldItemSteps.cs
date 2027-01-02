using Ares.GameDataExtract.Properties;

namespace Ares.GameDataExtract.Items;

/// <summary>
/// The timed steps the server takes with a thrown or placed item (<c>FWorldItemTrigger</c>, the <c>ServerTriggers</c> of its
/// actor). A step happens a while after it was started, and then starts the steps it names.
/// </summary>
/// <param name="triggers">The actor's triggers, as cooked.</param>
internal sealed class WorldItemSteps(IEnumerable<PropertyBag> triggers)
{
    private const int StartType = 0;

    private readonly Step[] _steps =
    [
        .. triggers.Select(trigger => new Step(
            trigger.Get("OptionalName", string.Empty),
            Convert.ToInt32(trigger.Get<object?>("TriggerType", null), null) == StartType,
            Math.Round(Convert.ToDouble(trigger.Get<object?>("WithDelay", null), null), 6),
            trigger.Get("bDestroyItem", false),
            [.. trigger.Get<object[]>("OtherManualTriggersToRun", []).OfType<string>()])),
    ];

    /// <summary>Whether the actor has no steps of its own, so that those of its class count.</summary>
    public bool IsEmpty => _steps.Length == 0;

    /// <summary>Whether a step has a name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>True for one that is there.</returns>
    public bool Has(string name) => _steps.Any(step => step.Name == name);

    /// <summary>How long after the throw a step happens that the throw leads to.</summary>
    /// <param name="name">The step's name.</param>
    /// <returns>The seconds; null for one that waits for something else.</returns>
    public double? FromThrow(string name) => First(_steps.Where(step => step.Starts), step => step.Name == name);

    /// <summary>How long after a step was started another one happens that it leads to.</summary>
    /// <param name="from">The first step's name.</param>
    /// <param name="to">The other's.</param>
    /// <returns>The seconds; null when it does not lead there.</returns>
    public double? Between(string from, string to) => First(Named(from), step => step.Name == to);

    /// <summary>How long after a step was started the item is gone.</summary>
    /// <param name="from">The step's name.</param>
    /// <returns>The seconds; null when it does not lead there.</returns>
    public double? UntilGone(string from) => First(Named(from), static step => step.Destroys);

    /// <summary>The steps the throw starts that end the item when nothing keeps them from it.</summary>
    /// <returns>Seconds from the throw until the first of them happens, and until the item is gone then; null for an item without.</returns>
    public (double Starts, double Gone)? GivesUp() =>
        _steps.Where(step => step.Starts).Select(step => First([step], static next => next.Destroys) is { } gone ? (step.Delay, gone) : ((double, double)?)null)
            .FirstOrDefault(found => found is not null);

    private IEnumerable<Step> Named(string name) => _steps.Where(step => step.Name == name);

    // The soonest of the steps wanted that one of the others leads to, or is. A chain never holds more steps than there are.
    private double? First(IEnumerable<Step> started, Func<Step, bool> wanted, int depth = 0) =>
        depth > _steps.Length ? null : started
            .Select(step => wanted(step) ? step.Delay : step.Delay + First(step.Runs.SelectMany(Named), wanted, depth + 1))
            .Min();

    private sealed record Step(string Name, bool Starts, double Delay, bool Destroys, string[] Runs);
}
