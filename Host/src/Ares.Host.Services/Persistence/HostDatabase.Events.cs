using Ares.Host.Services.Inventory;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Services.Persistence;

/// <summary>The live events switched from the console: <c>events</c>, one document per event (<c>_id</c> its name, <c>state</c>, and <c>until</c> for one that goes off by itself).</summary>
public sealed partial class HostDatabase
{
    private IMongoCollection<BsonDocument> Events => _accounts.Database.GetCollection<BsonDocument>("events");

    /// <summary>The state of every switched event, by the event's name.</summary>
    internal IReadOnlyDictionary<string, EventSwitch> ReadEventStates() =>
        Execute(() => Events.Find(FilterDefinition<BsonDocument>.Empty).ToList()).ToDictionary(row => row["_id"].AsString,
            row => new EventSwitch(row["state"].AsString, row.TryGetValue("until", out BsonValue? until) ? until.AsInt64 : null), StringComparer.Ordinal);

    /// <summary>Keeps the state of an event; null forgets it.</summary>
    internal void WriteEventState(string name, EventSwitch? state)
    {
        BsonDocument filter = new("_id", name);
        if (state is null)
        {
            _ = Execute(() => Events.DeleteOne(filter).DeletedCount);
            return;
        }

        BsonDocument document = new() { ["_id"] = name, ["state"] = state.State };
        if (state.Until is { } until)
        {
            document["until"] = until;
        }

        _ = Execute(() => Events.ReplaceOne(filter, document, new ReplaceOptions { IsUpsert = true }).ModifiedCount);
    }
}
