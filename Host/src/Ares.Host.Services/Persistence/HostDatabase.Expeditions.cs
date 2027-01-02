using System.Globalization;
using Ares.Host.Services.Inventory;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Services.Persistence;

/// <summary>An account as it was right before a departure, or before one was taken back.</summary>
/// <param name="Time">When it was made, in Unix milliseconds.</param>
/// <param name="Reason"><see cref="Departure"/> or <see cref="Restore"/>.</param>
/// <param name="Inventory">What the player had.</param>
public sealed record ExpeditionCopy(long Time, string Reason, PlayerInventory Inventory)
{
    /// <summary>The player departed.</summary>
    public const string Departure = "departure";

    /// <summary>An operator put another copy back.</summary>
    public const string Restore = "restore";
}

/// <summary>A copy of an account, without what is in it.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Time">When it was made, in Unix milliseconds.</param>
/// <param name="Reason">See <see cref="ExpeditionCopy.Reason"/>.</param>
public sealed record ExpeditionCopyLine(string Id, long Time, string Reason);

/// <summary>
/// The accounts as they were before a departure: <c>expeditionCopies</c>, one document per copy (<c>playerId</c>, <c>time</c>, <c>reason</c> and
/// <c>inventory</c>, as the account has it). They stay until the account is deleted.
/// </summary>
public sealed partial class HostDatabase
{
    private IMongoCollection<BsonDocument> ExpeditionCopyRecords => _accounts.Database.GetCollection<BsonDocument>("expeditionCopies");

    /// <summary>The copies of an account, the oldest first.</summary>
    internal IReadOnlyList<ExpeditionCopyLine> ExpeditionCopies(long userId)
    {
        List<BsonDocument> records = Execute(() => ExpeditionCopyRecords.Find(new BsonDocument("playerId", PlayerId(userId)))
            .Project(Builders<BsonDocument>.Projection.Exclude("inventory")).Sort(new BsonDocument { ["time"] = 1, ["_id"] = 1 }).ToList());
        return [.. records.Select(record => new ExpeditionCopyLine(record["_id"].AsObjectId.ToString(), record["time"].AsInt64, record["reason"].AsString))];
    }

    /// <summary>What the player had in a copy of their account; null when it is not there.</summary>
    internal PlayerInventory? ReadExpeditionCopy(long userId, string id)
    {
        BsonDocument? record = Execute(() => ExpeditionCopyRecords.Find(new BsonDocument { ["_id"] = ObjectId.Parse(id), ["playerId"] = PlayerId(userId) }).FirstOrDefault());
        return record is null ? null : Decode<PlayerInventory>(record["inventory"], InventoryStore.SerializationOptions);
    }

    /// <summary>How many Expeditions each of these players departed with. Players there are not are left out.</summary>
    internal IReadOnlyDictionary<long, int> DepartedCounts(IEnumerable<long> userIds)
    {
        List<BsonDocument> records = Execute(() => _accounts.Find(Builders<BsonDocument>.Filter.In("_id", userIds.Select(PlayerId)))
            .Project(Builders<BsonDocument>.Projection.Include("inventory.expeditions.departed")).ToList());
        return records.ToDictionary(record => long.Parse(record["_id"].AsString, NumberStyles.None, CultureInfo.InvariantCulture), Count);

        static int Count(BsonDocument record) => record.TryGetValue("inventory", out BsonValue? inventory) && inventory is BsonDocument owned
            && owned.TryGetValue("expeditions", out BsonValue? expeditions) && expeditions is BsonDocument player
            && player.TryGetValue("departed", out BsonValue? departed) && departed.IsNumeric ? departed.ToInt32() : 0;
    }

    private void InitializeExpeditions() =>
        Execute(() => ExpeditionCopyRecords.Indexes.CreateOne(new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending("playerId"))));

    private void InsertExpeditionCopy(IClientSessionHandle session, string playerId, ExpeditionCopy copy, CancellationToken cancellationToken) =>
        ExpeditionCopyRecords.InsertOne(session, new BsonDocument
        {
            ["playerId"] = playerId,
            ["time"] = copy.Time,
            ["reason"] = copy.Reason,
            ["inventory"] = Encode(copy.Inventory, InventoryStore.SerializationOptions),
        }, cancellationToken: cancellationToken);

    private void DeleteExpeditionCopies(IClientSessionHandle session, string playerId, CancellationToken cancellationToken) =>
        ExpeditionCopyRecords.DeleteMany(session, new BsonDocument("playerId", playerId), cancellationToken: cancellationToken);
}
