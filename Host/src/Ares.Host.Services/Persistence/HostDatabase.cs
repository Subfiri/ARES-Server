using System.Globalization;
using System.Text.Json;
using Ares.Common.Game.Inventory;
using Ares.Common.Game.Quests;
using Ares.Common.Game.Skills;
using Ares.Host.Services.Accounts;
using Ares.Host.Services.Inventory;
using Ares.Structs.Backend.Progression;
using MongoDB.Bson;
using MongoDB.Bson.IO;
using MongoDB.Driver;

namespace Ares.Host.Services.Persistence;

/// <summary>A stale database update; callers must reload before trying the operation again.</summary>
public sealed class PersistenceConflictException() : InvalidOperationException("Player data changed; reload before retrying");

/// <summary>A database failure: MongoDB unreachable or not set up for ARES, or an operation it rejected.</summary>
public sealed class PersistenceException(string message, Exception? cause = null) : InvalidOperationException(message, cause);

/// <summary>The skills a raid reservation holds, as its record stores them.</summary>
internal sealed record ReservedSkills(IReadOnlyList<SkillRank> Ranks);

/// <summary>The accepted quests a raid reservation holds, with the items for them in the stash, as its record stores them.</summary>
internal sealed record ReservedQuests(IReadOnlyList<AcceptedQuest> Accepted, IReadOnlyList<ItemAssetAmount> ItemsInStash);

/// <summary>
/// One operator-owned MongoDB database per Host. Each account is one document: its sign-in fields
/// plus the game's settings and inventory sections, which use optimistic concurrency for atomic updates.
/// </summary>
public sealed partial class HostDatabase : IDisposable
{
    private static readonly JsonWriterSettings s_json = new() { OutputMode = JsonOutputMode.RelaxedExtendedJson };

    // Sign-in fields only; the game sections are read and written on their own.
    private static readonly ProjectionDefinition<BsonDocument, BsonDocument> s_accountFields =
        Builders<BsonDocument>.Projection.Exclude("settings").Exclude("inventory").Exclude("settingsVersion").Exclude("inventoryVersion");
    private readonly MongoClient _client;
    private readonly IMongoCollection<BsonDocument> _reservations;
    private readonly IMongoCollection<BsonDocument> _accounts;

    /// <summary>Connects to the configured MongoDB service.</summary>
    public HostDatabase(string connectionString, string databaseName)
    {
        ValidateConfiguration(connectionString, databaseName);
        MongoClientSettings settings = MongoClientSettings.FromConnectionString(connectionString);
        settings.ServerSelectionTimeout = TimeSpan.FromSeconds(5);
        settings.ConnectTimeout = TimeSpan.FromSeconds(5);
        settings.SocketTimeout = TimeSpan.FromSeconds(10);
        settings.ReadPreference = ReadPreference.Primary;
        settings.WriteConcern = WriteConcern.WMajority.With(journal: true, wTimeout: TimeSpan.FromSeconds(10));
        _client = new MongoClient(settings);
        _reservations = _client.GetDatabase(databaseName).GetCollection<BsonDocument>("raidReservations");
        _accounts = _client.GetDatabase(databaseName).GetCollection<BsonDocument>("accounts");
    }

    /// <summary>Checks connection URI syntax and database naming rules.</summary>
    public static void ValidateConfiguration(string connectionString, string databaseName)
    {
        try
        {
            _ = MongoUrl.Create(connectionString);
        }
        catch (Exception error) when (error is ArgumentException or FormatException or MongoConfigurationException)
        {
            throw new ArgumentException("Invalid MongoDB connection URI");
        }

        if (databaseName.Length is < 1 or > 63 || databaseName.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('_' or '-'))
            || databaseName is "admin" or "local" or "config")
        {
            throw new ArgumentException("MongoDB database name must be 1-63 ASCII letters, digits, underscores or hyphens, and cannot be admin, local or config");
        }
    }

    /// <summary>Checks that MongoDB can do what ARES needs, and creates the indexes the account table relies on.</summary>
    /// <exception cref="PersistenceException">MongoDB is unreachable, or runs without a replica set.</exception>
    public void Initialize()
    {
        RequireReplicaSet(Execute(() => _client.GetDatabase("admin").RunCommand<BsonDocument>(new BsonDocument("hello", 1))));
        Execute(() => _accounts.Indexes.CreateMany(
        [
            new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending("nameKey"), new CreateIndexOptions { Unique = true }),
            new CreateIndexModel<BsonDocument>(Builders<BsonDocument>.IndexKeys.Ascending("launchKey.hash"), new CreateIndexOptions { Sparse = true }),
        ]));
        InitializeSocial();
        InitializeInvites();
        InitializeExpeditions();
    }

    /// <summary>Checks that MongoDB has transactions. A single server has none, and that would only show once a player changes something.</summary>
    /// <param name="hello">Its answer to the command <c>hello</c>.</param>
    /// <exception cref="PersistenceException">It has none; the message says what to do.</exception>
    internal static void RequireReplicaSet(BsonDocument hello)
    {
        if (hello.Contains("setName") || hello.GetValue("msg", "") == "isdbgrid")
        {
            return;
        }

        throw new PersistenceException(hello.Contains("isreplicaset")
            ? "MongoDB has a replica set that was never started. Run rs.initiate() once in mongosh, as the README of ARES-Server shows"
            : "MongoDB runs without a replica set, which ARES needs, also with a single server. Set replSetName in its configuration, restart it "
                + "and run rs.initiate() once in mongosh, as the README of ARES-Server shows");
    }

    /// <summary>Stores a new account with empty game settings and inventory.</summary>
    /// <param name="userId">Its user id.</param>
    /// <param name="account">The account.</param>
    /// <param name="firstStart">Whether it takes the first start of a new player (<see cref="AccountStore.HasFirstStart"/>).</param>
    /// <returns>False when the user id or the account name is already taken.</returns>
    internal bool InsertAccount(long userId, AccountRecord account, bool firstStart = false)
    {
        BsonDocument document = NewAccountDocument(userId, account, firstStart);
        return Execute(() =>
        {
            try
            {
                _accounts.InsertOne(document);
                return true;
            }
            catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey)
            {
                return false;
            }
        });
    }

    private static BsonDocument NewAccountDocument(long userId, AccountRecord account, bool firstStart)
    {
        BsonDocument document = Encode(account, AccountDirectory.SerializationOptions);
        document.InsertAt(0, new BsonElement("_id", PlayerId(userId)));
        document.AddRange(new BsonDocument
        {
            ["settingsVersion"] = 0L,
            ["inventoryVersion"] = 0L,
            ["settings"] = Encode(AccountStateDocument.Empty with { FirstStart = firstStart }, AccountStore.SerializationOptions),
            ["inventory"] = Encode(PlayerInventory.Empty, InventoryStore.SerializationOptions),
        });
        return document;
    }

    /// <summary>Removes an account with its game data, its raid reservations and what plugins keep for it.</summary>
    internal bool DeleteAccount(long userId)
    {
        string id = PlayerId(userId);
        return Execute(() =>
        {
            using IClientSessionHandle session = _client.StartSession();
            return session.WithTransaction((transaction, cancellationToken) =>
            {
                bool deleted = _accounts.DeleteOne(transaction, new BsonDocument("_id", id), cancellationToken: cancellationToken).DeletedCount == 1;
                _reservations.DeleteMany(transaction, new BsonDocument("playerId", id), cancellationToken: cancellationToken);
                DeleteSocial(transaction, id, cancellationToken);
                DeletePluginPlayerData(transaction, id, cancellationToken);
                DeleteExpeditionCopies(transaction, id, cancellationToken);
                return deleted;
            });
        });
    }

    /// <summary>The account with <paramref name="nameKey"/>, or null.</summary>
    internal (long UserId, AccountRecord Account)? FindAccountByName(string nameKey) => FindAccount(new BsonDocument("nameKey", nameKey));

    /// <summary>The account with <paramref name="userId"/>, or null.</summary>
    internal AccountRecord? FindAccount(long userId) => FindAccount(new BsonDocument("_id", PlayerId(userId)))?.Account;

    /// <summary>The account holding the launch key with <paramref name="hash"/>, or null.</summary>
    internal (long UserId, AccountRecord Account)? FindAccountByLaunchKey(string hash) => FindAccount(new BsonDocument("launchKey.hash", hash));

    /// <summary>Every account, ordered by name.</summary>
    internal IReadOnlyList<(long UserId, AccountRecord Account)> ListAccounts()
    {
        List<BsonDocument> records = Execute(() => _accounts.Find(FilterDefinition<BsonDocument>.Empty).Project(s_accountFields)
            .Sort(new BsonDocument("nameKey", 1)).ToList());
        return [.. records.Select(DecodeAccount)];
    }

    /// <summary>Replaces one account field.</summary>
    /// <returns>False when the account does not exist.</returns>
    internal bool UpdateAccount<T>(long userId, string field, T value)
    {
        UpdateDefinition<BsonDocument> update = value is null
            ? Builders<BsonDocument>.Update.Unset(field)
            : Builders<BsonDocument>.Update.Set(field, EncodeValue(JsonSerializer.SerializeToElement(value, AccountDirectory.SerializationOptions)));
        return Execute(() => _accounts.UpdateOne(new BsonDocument("_id", PlayerId(userId)), update)).MatchedCount == 1;
    }

    /// <summary>Sets an account's name and lookup key.</summary>
    /// <returns>False when another account has the name.</returns>
    internal bool RenameAccount(long userId, string name, string nameKey)
    {
        UpdateDefinition<BsonDocument> update = Builders<BsonDocument>.Update.Set("name", name).Set("nameKey", nameKey);
        return Execute(() =>
        {
            try
            {
                return _accounts.UpdateOne(new BsonDocument("_id", PlayerId(userId)), update).MatchedCount == 1;
            }
            catch (MongoWriteException error) when (error.WriteError.Category == ServerErrorCategory.DuplicateKey)
            {
                return false;
            }
        });
    }

    /// <summary>Players that hold a raid reservation.</summary>
    internal IReadOnlyList<long> ReservationOwners()
    {
        List<string> owners = Execute(() => _reservations.Distinct<string>("playerId", FilterDefinition<BsonDocument>.Empty).ToList());
        return [.. owners.Select(owner => long.Parse(owner, NumberStyles.None, CultureInfo.InvariantCulture))];
    }

    /// <summary>Every player who is not banned, with what they have of the Trials. This reads all accounts.</summary>
    internal IReadOnlyList<TrialPlayer> TrialPlayers() => TrialPlayers(FilterDefinition<BsonDocument>.Empty);

    /// <summary>The same of some players.</summary>
    internal IReadOnlyList<TrialPlayer> TrialPlayers(IEnumerable<long> userIds) => TrialPlayers(Builders<BsonDocument>.Filter.In("_id", userIds.Select(PlayerId)));

    private IReadOnlyList<TrialPlayer> TrialPlayers(FilterDefinition<BsonDocument> who)
    {
        List<BsonDocument> records = Execute(() => _accounts.Find(who & Builders<BsonDocument>.Filter.Ne("banned", true))
            .Project(Builders<BsonDocument>.Projection.Include("name").Include("inventory.trials")).ToList());
        return [.. records.Select(record => new TrialPlayer(long.Parse(record["_id"].AsString, NumberStyles.None, CultureInfo.InvariantCulture), record["name"].AsString,
            record["inventory"].AsBsonDocument.TryGetValue("trials", out BsonValue? trials) ? Trials(trials) : null))];

        // What one player has must not keep the others from their table: that player's own requests say what is wrong with it.
        static PlayerTrials? Trials(BsonValue value)
        {
            try
            {
                return Decode<PlayerTrials>(value, InventoryStore.SerializationOptions);
            }
            catch (InvalidDataException)
            {
                return null;
            }
        }
    }

    private (long UserId, AccountRecord Account)? FindAccount(BsonDocument filter)
    {
        BsonDocument? record = Execute(() => _accounts.Find(filter).Project(s_accountFields).FirstOrDefault());
        return record is null ? null : DecodeAccount(record);
    }

    private static (long UserId, AccountRecord Account) DecodeAccount(BsonDocument record)
    {
        if (!record.TryGetValue("_id", out BsonValue? id) || !id.IsString
            || !long.TryParse(id.AsString, NumberStyles.None, CultureInfo.InvariantCulture, out long userId))
        {
            throw new InvalidDataException("Invalid account id");
        }

        BsonDocument fields = record.DeepClone().AsBsonDocument;
        fields.Remove("_id");
        return (userId, AccountDirectory.Validate(Decode<AccountRecord>(fields, AccountDirectory.SerializationOptions)));
    }

    internal InventoryReservation? ReadReservation(InventoryCatalog catalog, long userId, string? ticketId)
    {
        if (ticketId is null)
        {
            return null;
        }

        BsonDocument record = Execute(() => _reservations.Find(new BsonDocument("_id", ReservationId(ticketId, userId))).FirstOrDefault())
            ?? throw new InvalidDataException("Referenced raid reservation is missing");
        return new InventoryReservation(ticketId, ReservationLoadout(catalog, userId, record), Is("isFreeLoadout")) { IsOnboarding = Is("isOnboarding") };

        // Only a raid that is one says so.
        bool Is(string kind) => record.TryGetValue(kind, out BsonValue? flag) && flag.IsBoolean && flag.AsBoolean;
    }

    private static PlayerLoadout ReservationLoadout(InventoryCatalog catalog, long userId, BsonDocument record)
    {
        if (record["playerId"] != PlayerId(userId))
        {
            throw new InvalidDataException("Invalid raid reservation owner");
        }

        PlayerLoadoutState loadout = Decode<PlayerLoadoutState>(record["loadout"], InventoryStore.SerializationOptions);
        // What lost its slot since is in the player's stash and no longer part of the loadout.
        PlayerInventory inventory = InventoryFit.Of(catalog, userId, new PlayerInventory(record["inventoryRevision"].AsInt64, new PlayerStash(0, []), loadout)).Inventory;
        // A player without skills, recipe unlocks, accepted quests, locked Codex texts or a buff has none in the record either.
        IReadOnlyList<SkillRank> skills = record.TryGetValue("skills", out BsonValue? ranks) ? Decode<ReservedSkills>(ranks, InventoryStore.SerializationOptions).Ranks : [];
        IReadOnlyList<long> unlocks = record.TryGetValue("recipeUnlocks", out BsonValue? recipes) ? [.. recipes.AsBsonArray.Select(recipe => recipe.AsInt64)] : [];
        ReservedQuests quests = record.TryGetValue("quests", out BsonValue? accepted) ? Decode<ReservedQuests>(accepted, InventoryStore.SerializationOptions) : new ReservedQuests([], []);
        IReadOnlyDictionary<long, long> equippedItemSkins = record.TryGetValue("equippedItemSkins", out BsonValue? skins) && skins.IsBsonDocument
            ? skins.AsBsonDocument.Elements.ToDictionary(
                element => long.Parse(element.Name, CultureInfo.InvariantCulture),
                element => element.Value.AsInt64)
            : new Dictionary<long, long>();
        return InventorySnapshots.Loadout(InventoryProjection.Create(catalog, userId, inventory with { Stash = new PlayerStash(0, []) }).Snapshot, skills, unlocks) with
        {
            Quests = quests.Accepted,
            QuestItemsInStash = quests.ItemsInStash,
            EquippedItemSkins = equippedItemSkins,
            LockedCodexTexts = record.TryGetValue("lockedCodexTexts", out BsonValue? texts) ? [.. texts.AsBsonArray.Select(text => text.AsInt32)] : [],
            Bonuses = record.TryGetValue("bonuses", out BsonValue? bonuses) ? Decode<RaidBonuses>(bonuses, InventoryStore.SerializationOptions) : RaidBonuses.None,
        };
    }

    internal void SaveInventory(InventoryCatalog catalog, long userId, PlayerInventory inventory, long version, InventoryReservation? reservation, string? previousTicket,
        JsonElement? encodedInventory = null, ExpeditionCopy? copy = null)
    {
        BsonDocument document = encodedInventory is { } element ? EncodeValue(element).AsBsonDocument : Encode(inventory, InventoryStore.SerializationOptions);
        if (inventory.RaidTicketId == previousTicket && copy is null)
        {
            SaveDocument(userId, "inventory", document, version);
            return;
        }

        ExecuteWithRetry(() =>
        {
            using IClientSessionHandle session = _client.StartSession();
            return session.WithTransaction((transaction, cancellationToken) =>
            {
                string playerId = PlayerId(userId);
                if (reservation is not null)
                {
                    StoreReservation(transaction, catalog, userId, reservation, inventory, cancellationToken);
                }

                FilterDefinition<BsonDocument> filter = Builders<BsonDocument>.Filter.Eq("_id", playerId)
                    & Builders<BsonDocument>.Filter.Eq("inventoryVersion", version);
                UpdateDefinition<BsonDocument> update = Builders<BsonDocument>.Update.Set("inventory", document)
                    .Set("inventoryVersion", checked(version + 1));
                if (_accounts.UpdateOne(transaction, filter, update, cancellationToken: cancellationToken).MatchedCount != 1)
                {
                    throw new PersistenceConflictException();
                }

                if (copy is not null)
                {
                    InsertExpeditionCopy(transaction, playerId, copy, cancellationToken);
                }

                if (previousTicket is not null && previousTicket != inventory.RaidTicketId)
                {
                    _reservations.DeleteOne(transaction, new BsonDocument("_id", ReservationId(previousTicket, userId)), cancellationToken: cancellationToken);
                }

                return true;
            });
        });
    }

    private void StoreReservation(IClientSessionHandle session, InventoryCatalog catalog, long userId, InventoryReservation reservation, PlayerInventory inventory,
        CancellationToken cancellationToken)
    {
        string playerId = PlayerId(userId);
        BsonDocument? existing = _reservations.Find(session, new BsonDocument("_id", ReservationId(reservation.TicketId, userId))).FirstOrDefault(cancellationToken);
        if (existing is not null)
        {
            if (existing["playerId"] != playerId || !InventorySnapshots.Same(reservation.Loadout,
                    ReservationLoadout(catalog, userId, existing)))
            {
                throw new PersistenceConflictException();
            }

            return;
        }

        BsonDocument document = new()
        {
            ["_id"] = ReservationId(reservation.TicketId, userId),
            ["ticketId"] = reservation.TicketId,
            ["playerId"] = playerId,
            ["inventoryRevision"] = inventory.Revision,
            ["loadout"] = Encode(reservation.SeparateLoadout ?? inventory.Loadout, InventoryStore.SerializationOptions),
        };
        if (reservation.IsFreeLoadout)
        {
            document["isFreeLoadout"] = true;
        }

        if (reservation.IsOnboarding)
        {
            document["isOnboarding"] = true;
        }

        if (reservation.Loadout.Skills is [_, ..] skills)
        {
            document["skills"] = Encode(new ReservedSkills(skills), InventoryStore.SerializationOptions);
        }

        if (reservation.Loadout.RecipeUnlocks is [_, ..] unlocks)
        {
            document["recipeUnlocks"] = new BsonArray(unlocks);
        }

        if (reservation.Loadout.Quests is [_, ..] quests)
        {
            document["quests"] = Encode(new ReservedQuests(quests, reservation.Loadout.QuestItemsInStash), InventoryStore.SerializationOptions);
        }

        if (reservation.Loadout.EquippedItemSkins.Count > 0)
        {
            document["equippedItemSkins"] = new BsonDocument(reservation.Loadout.EquippedItemSkins.Select(pair =>
                new BsonElement(pair.Key.ToString(CultureInfo.InvariantCulture), new BsonInt64(pair.Value))));
        }

        if (reservation.Loadout.LockedCodexTexts is [_, ..] texts)
        {
            document["lockedCodexTexts"] = new BsonArray(texts);
        }

        if (reservation.Loadout.Bonuses != RaidBonuses.None)
        {
            document["bonuses"] = Encode(reservation.Loadout.Bonuses, InventoryStore.SerializationOptions);
        }

        _reservations.InsertOne(session, document, cancellationToken: cancellationToken);
    }

    // One reservation per ticket and player: every member of a party ticket reserves their own loadout.
    private static string ReservationId(string ticketId, long userId) => ticketId + ":" + PlayerId(userId);

    internal (T State, long Version) Read<T>(long userId, string section, JsonSerializerOptions options)
    {
        ProjectionDefinition<BsonDocument, BsonDocument> projection = Builders<BsonDocument>.Projection.Include(section).Include(section + "Version");
        BsonDocument document = Execute(() => _accounts.Find(new BsonDocument("_id", PlayerId(userId))).Project(projection).FirstOrDefault())
            ?? throw new InvalidDataException("Account document is missing");
        ValidateSection(document, section);
        BsonValue value = document[section];
        if (section == "settings" && value.IsBsonDocument)
        {
            value = TransformPersistentPlayerKeys(value.AsBsonDocument, DecodePersistentKey);
        }

        return (Decode<T>(value, options), document[section + "Version"].AsInt64);
    }

    private static T Decode<T>(BsonValue value, JsonSerializerOptions options)
    {
        string what = typeof(T).Name;
        if (!value.IsBsonDocument)
        {
            throw new InvalidDataException($"The saved {what} is no document");
        }

        try
        {
            return JsonSerializer.Deserialize<T>(value.AsBsonDocument.ToJson(s_json), options)
                ?? throw new InvalidDataException($"The saved {what} is empty");
        }
        catch (JsonException error)
        {
            // The member says where the problem is, and holds nothing of the player. The game chose the names of an account's settings.
            string place = typeof(T) == typeof(AccountStateDocument) ? "" : $" at {error.Path}";
            throw new InvalidDataException($"The saved {what} has a member that is missing, unknown or of another kind{place}", error);
        }
    }

    internal void Save<T>(long userId, string section, T state, long expectedVersion, JsonSerializerOptions options)
    {
        BsonDocument encoded = Encode(state, options);
        if (section == "settings")
        {
            encoded = TransformPersistentPlayerKeys(encoded, EncodePersistentKey);
        }

        SaveDocument(userId, section, encoded, expectedVersion);
    }

    private static BsonDocument TransformPersistentPlayerKeys(BsonDocument settings, Func<string, string> transform)
    {
        if (!settings.TryGetValue("persistentPlayerKeys", out BsonValue? rawKeys) || rawKeys is not BsonDocument keys)
        {
            return settings;
        }

        BsonDocument rewritten = [.. keys.Select(element => new BsonElement(transform(element.Name), element.Value))];
        BsonDocument copy = (BsonDocument)settings.DeepClone();
        copy["persistentPlayerKeys"] = rewritten;
        return copy;
    }

    private static string EncodePersistentKey(string key) =>
        key.StartsWith('$') || key.StartsWith('~') ? "~" + key : key;

    private static string DecodePersistentKey(string key) =>
        key.StartsWith("~$", StringComparison.Ordinal) || key.StartsWith("~~", StringComparison.Ordinal) ? key[1..] : key;

    private void SaveDocument(long userId, string section, BsonDocument encoded, long expectedVersion)
    {
        FilterDefinition<BsonDocument> filter = Builders<BsonDocument>.Filter.Eq("_id", PlayerId(userId))
            & Builders<BsonDocument>.Filter.Eq(section + "Version", expectedVersion);
        UpdateDefinition<BsonDocument> update = Builders<BsonDocument>.Update.Set(section, encoded)
            .Set(section + "Version", checked(expectedVersion + 1));
        if (Execute(() => _accounts.UpdateOne(filter, update)).MatchedCount != 1)
        {
            throw new PersistenceConflictException();
        }
    }

    /// <summary>Sends a lightweight <c>ping</c> command to MongoDB, respecting <paramref name="cancellationToken"/>.</summary>
    /// <returns><see langword="true"/> when MongoDB answers; <see langword="false"/> if unreachable, rejected, or cancelled.</returns>
    public async Task<bool> PingAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            _ = await _client.GetDatabase("admin")
                .RunCommandAsync<BsonDocument>(new BsonDocument("ping", 1), cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return true;
        }
        catch (Exception error) when (error is OperationCanceledException or MongoException or TimeoutException)
        {
            return false;
        }
    }

    /// <summary>Releases this Host's MongoDB client connections.</summary>
    public void Dispose() => _client.Dispose();

    private const int WriteConflictCode = 112;
    private const int DefaultRetryAttempts = 5;

    private static bool IsTransientWriteConflict(Exception error) => error switch
    {
        MongoCommandException command => command.Code == WriteConflictCode
            || command.HasErrorLabel("TransientTransactionError")
            || command.HasErrorLabel("UnknownTransactionCommitResult"),
        MongoWriteException write => write.WriteError?.Code == WriteConflictCode
            || write.HasErrorLabel("TransientTransactionError")
            || write.HasErrorLabel("UnknownTransactionCommitResult"),
        MongoException mongo => mongo.HasErrorLabel("TransientTransactionError")
            || mongo.HasErrorLabel("UnknownTransactionCommitResult"),
        _ => false,
    };

    internal static T ExecuteWithRetry<T>(Func<T> operation, Action<TimeSpan>? delay = null, int maxAttempts = DefaultRetryAttempts)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);
        Action<TimeSpan> wait = delay ?? Thread.Sleep;
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return operation();
            }
            catch (Exception error) when (attempt < maxAttempts && IsTransientWriteConflict(error))
            {
                int backoffMs = Math.Min(500, 20 << (attempt - 1));
                wait(TimeSpan.FromMilliseconds(backoffMs));
            }
            catch (Exception error) when (error is MongoConnectionException or TimeoutException)
            {
                throw new PersistenceException($"MongoDB is unreachable or stopped responding ({error.GetType().Name}); check that mongod is running and the connection URI", error);
            }
            catch (MongoException error)
            {
                throw new PersistenceException($"MongoDB rejected the operation: {error.Message}", error);
            }
        }
    }

    private static T Execute<T>(Func<T> operation)
    {
        try
        {
            return operation();
        }
        catch (Exception error) when (error is MongoConnectionException or TimeoutException)
        {
            throw new PersistenceException($"MongoDB is unreachable or stopped responding ({error.GetType().Name}); check that mongod is running and the connection URI", error);
        }
        catch (MongoException error)
        {
            throw new PersistenceException($"MongoDB rejected the operation: {error.Message}", error);
        }
    }

    // Encode JSON values by their declared types, preserving literal player-key names
    // such as "$date" and the full precision of integral IDs.
    private static BsonDocument Encode<T>(T value, JsonSerializerOptions options) => EncodeValue(JsonSerializer.SerializeToElement(value, options)).AsBsonDocument;

    private static BsonValue EncodeValue(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.Object => new BsonDocument(value.EnumerateObject().Select(property => new BsonElement(property.Name, EncodeValue(property.Value)))),
            JsonValueKind.Array => new BsonArray(value.EnumerateArray().Select(EncodeValue)),
            JsonValueKind.String => new BsonString(value.GetString()!),
            JsonValueKind.Number when value.TryGetInt64(out long integer) => new BsonInt64(integer),
            JsonValueKind.Number => new BsonDouble(value.GetDouble()),
            JsonValueKind.True => BsonBoolean.True,
            JsonValueKind.False => BsonBoolean.False,
            JsonValueKind.Null => BsonNull.Value,
            JsonValueKind.Undefined => throw new InvalidDataException("Undefined account document value"),
            _ => throw new InvalidDataException("Unsupported account document value"),
        };
    }

    private static string PlayerId(long userId) => userId.ToString(CultureInfo.InvariantCulture);

    private static void ValidateSection(BsonDocument document, string section)
    {
        if (!document.TryGetValue(section + "Version", out BsonValue? version) || !version.IsInt64 || version.AsInt64 < 0
            || !document.Contains(section))
        {
            throw new InvalidDataException("Unsupported or malformed Host database schema");
        }
    }
}
