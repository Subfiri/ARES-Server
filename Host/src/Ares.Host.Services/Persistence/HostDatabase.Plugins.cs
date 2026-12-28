using MongoDB.Bson;
using MongoDB.Driver;

namespace Ares.Host.Services.Persistence;

/// <summary>
/// The data of plugins: <c>pluginData</c> (one document per plugin and key: <c>_id</c> "plugin:key", <c>plugin</c>, <c>json</c>) and
/// <c>pluginPlayerData</c> (one per plugin and player: <c>_id</c> "plugin:player", <c>plugin</c>, <c>player</c>, <c>json</c>). A plugin's id has
/// no colon. The values are kept as the text of their JSON, which keeps every number and member name as the plugin wrote it.
/// </summary>
public sealed partial class HostDatabase
{
    private bool _pluginIndexMade;

    private IMongoCollection<BsonDocument> PluginData => _accounts.Database.GetCollection<BsonDocument>("pluginData");

    private IMongoCollection<BsonDocument> PluginPlayerData => _accounts.Database.GetCollection<BsonDocument>("pluginPlayerData");

    /// <summary>The JSON a plugin kept under a key, or null.</summary>
    internal string? ReadPluginData(string plugin, string key) => ReadJson(PluginData, plugin + ":" + key);

    /// <summary>Keeps JSON for a plugin under a key; null deletes it.</summary>
    internal void WritePluginData(string plugin, string key, string? json) =>
        WriteJson(PluginData, new BsonDocument { ["_id"] = plugin + ":" + key, ["plugin"] = plugin }, json);

    /// <summary>The JSON a plugin kept for a player, or null.</summary>
    internal string? ReadPluginPlayerData(string plugin, long userId) => ReadJson(PluginPlayerData, plugin + ":" + PlayerId(userId));

    /// <summary>Keeps JSON for a plugin and a player; null deletes it.</summary>
    /// <returns>False when the account does not exist: nothing is kept then.</returns>
    internal bool WritePluginPlayerData(string plugin, long userId, string? json)
    {
        // Deleting an account searches by player. Made once there is something to find; making it again changes nothing.
        if (json is not null && !Volatile.Read(ref _pluginIndexMade))
        {
            Execute(() => PluginPlayerData.Indexes.CreateOne(new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending("player"))));
            Volatile.Write(ref _pluginIndexMade, true);
        }

        BsonDocument document = new() { ["_id"] = plugin + ":" + PlayerId(userId), ["plugin"] = plugin, ["player"] = PlayerId(userId) };
        WriteJson(PluginPlayerData, document, json);

        // Looked up after the write, so that an account deleted meanwhile leaves nothing behind.
        if (Execute(() => _accounts.Find(new BsonDocument("_id", PlayerId(userId))).Project(new BsonDocument("_id", 1)).Any()))
        {
            return true;
        }

        WriteJson(PluginPlayerData, document, null);
        return false;
    }

    private void DeletePluginPlayerData(IClientSessionHandle session, string playerId, CancellationToken cancellationToken) =>
        PluginPlayerData.DeleteMany(session, new BsonDocument("player", playerId), cancellationToken: cancellationToken);

    private static string? ReadJson(IMongoCollection<BsonDocument> collection, string id) =>
        Execute(() => collection.Find(new BsonDocument("_id", id)).FirstOrDefault())?["json"].AsString;

    private static void WriteJson(IMongoCollection<BsonDocument> collection, BsonDocument document, string? json)
    {
        BsonDocument filter = new("_id", document["_id"]);
        if (json is null)
        {
            Execute(() => collection.DeleteOne(filter));
            return;
        }

        document["json"] = json;
        Execute(() => collection.ReplaceOne(filter, document, new ReplaceOptions { IsUpsert = true }));
    }
}
