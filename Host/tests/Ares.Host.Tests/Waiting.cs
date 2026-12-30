namespace Ares.Host.Tests;

/// <summary>Waiting for something that is sure to come, however slow the machine is.</summary>
internal static class Waiting
{
    /// <summary>Only a broken test waits this long. A busy machine can stand still for several seconds.</summary>
    internal static TimeSpan Limit { get; } = TimeSpan.FromMinutes(1);

    /// <summary>Waits until <paramref name="done"/> is true.</summary>
    internal static async Task Until(Func<bool> done)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(Limit);
        while (!done())
        {
            await Task.Delay(10, timeout.Token);
        }
    }
}
