using System.Net;
using Ares.Host.Services.Persistence;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.Core.Clusters;
using MongoDB.Driver.Core.Connections;
using MongoDB.Driver.Core.Servers;

namespace Ares.Host.Tests;

public sealed class HostDatabaseRetryTests
{
    private static readonly ConnectionId s_testConnection = new(new ServerId(new ClusterId(1), new DnsEndPoint("127.0.0.1", 27017)), 1);

    [Fact]
    public void Retries_transient_write_conflict_and_succeeds_with_exponential_backoff()
    {
        List<TimeSpan> delays = [];
        int attempts = 0;

        bool result = HostDatabase.ExecuteWithRetry(() =>
        {
            attempts++;
            if (attempts < 3)
            {
                throw WriteConflict();
            }

            return true;
        }, delays.Add);

        Assert.True(result);
        Assert.Equal(3, attempts);
        Assert.Equal([TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(40)], delays);
    }

    [Fact]
    public void Retries_transient_transaction_error_label()
    {
        List<TimeSpan> delays = [];
        int attempts = 0;

        int result = HostDatabase.ExecuteWithRetry(() =>
        {
            attempts++;
            if (attempts == 1)
            {
                MongoException error = new("transient");
                error.AddErrorLabel("TransientTransactionError");
                throw error;
            }

            return 42;
        }, delays.Add);

        Assert.Equal(42, result);
        Assert.Equal(2, attempts);
        Assert.Equal([TimeSpan.FromMilliseconds(20)], delays);
    }

    [Fact]
    public void Does_not_retry_non_transient_errors()
    {
        int attempts = 0;

        Assert.Throws<PersistenceConflictException>(() => HostDatabase.ExecuteWithRetry<bool>(() =>
        {
            attempts++;
            throw new PersistenceConflictException();
        }, _ => Assert.Fail("Unexpected retry delay")));

        Assert.Equal(1, attempts);
    }

    [Fact]
    public void Wraps_exhausted_write_conflicts_in_persistence_exception()
    {
        List<TimeSpan> delays = [];
        int attempts = 0;

        Assert.Throws<PersistenceException>(() => HostDatabase.ExecuteWithRetry<bool>(() =>
        {
            attempts++;
            throw WriteConflict();
        }, delays.Add, maxAttempts: 4));

        Assert.Equal(4, attempts);
        Assert.Equal([TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(80)], delays);
    }

    private static MongoCommandException WriteConflict() =>
        new(s_testConnection, "WriteConflict", new BsonDocument("commitTransaction", 1), new BsonDocument
        {
            ["ok"] = 0,
            ["code"] = 112,
            ["codeName"] = "WriteConflict",
        });
}
