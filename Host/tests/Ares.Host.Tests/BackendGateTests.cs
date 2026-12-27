using Ares.Host.Services;
using Ares.Structs.Backend;

namespace Ares.Host.Tests;

/// <summary>Focused unit tests for <see cref="BackendGate"/>, <see cref="ServiceReply"/>, and <see cref="RawReply"/>.</summary>
public sealed class BackendGateTests
{
    [Fact]
    public async Task EnterAsync_serializes_concurrent_callers()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using BackendGate gate = new();
        Task<BackendGate.Releaser> second;
        using (await gate.EnterAsync(ct))
        {
            second = gate.EnterAsync(ct);
            await Task.Delay(50, ct);
            Assert.False(second.IsCompleted);
        }

        using BackendGate.Releaser entered = await second;
    }

    [Fact]
    public async Task EnterAsync_can_be_canceled_without_corrupting_gate()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using BackendGate gate = new();
        using (await gate.EnterAsync(ct))
        {
            using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromMilliseconds(30));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gate.EnterAsync(cts.Token));
        }

        // Gate must still be acquirable after a canceled waiter.
        using BackendGate.Releaser next = await gate.EnterAsync(ct);
    }

    [Fact]
    public void ServiceReply_and_RawReply_construct_expected_values()
    {
        object payload = new { ok = true };
        ServiceReply ok = ServiceReply.Ok(payload);
        Assert.Equal(200, ok.StatusCode);
        Assert.Same(payload, ok.Body);

        ServiceReply error = ServiceReply.Error(409, "conflict");
        Assert.Equal(409, error.StatusCode);
        ErrorResponse body = Assert.IsType<ErrorResponse>(error.Body);
        Assert.Equal("conflict", body.Error);

        byte[] bytes = [1, 2, 3];
        RawReply raw = new("application/octet-stream", bytes);
        Assert.Equal("application/octet-stream", raw.ContentType);
        Assert.Same(bytes, raw.Payload);
    }
}
