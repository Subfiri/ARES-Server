using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ares.Host.Services.Content;
using Ares.Host.Services.Persistence;
using Ares.Structs.Backend.Accounts;
using Ares.Structs.Backend.Bootstrap;

namespace Ares.Host.Services.Accounts;

/// <summary>
/// One account's persistent game settings (the game's persistent player keys), stored in
/// MongoDB. Writes are atomic and check the version read by the operation.
/// </summary>
public sealed class AccountStore
{
    /// <summary>ETag of keys that still have their preset value.</summary>
    private const string InitialETag = "ares-host-initial";

    /// <summary>
    /// Longest stored key value. The client keeps lists of item ids in keys, such as the customization items it has shown,
    /// which reach about 30,000 characters when every cosmetic is owned.
    /// </summary>
    public const int MaximumKeyValueLength = 65536;

    /// <summary>Maximum attempts when a concurrent write updates the account settings version.</summary>
    private const int MaxConflictAttempts = 12;

    internal static JsonSerializerOptions SerializationOptions { get; } = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly HostDatabase _database;
    private readonly long _userId;
    private long _version;
    private long _transientRevision;
    private Dictionary<string, StoredKey> _transientKeys = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();

    /// <summary>Opens the settings of player <paramref name="userId"/>.</summary>
    public AccountStore(HostDatabase database, long userId)
    {
        _database = database;
        _userId = userId;
        _ = Read();
    }

    /// <summary>All persistent keys: presets first overridden by stored values, sorted by key.</summary>
    public IReadOnlyList<PersistentPlayerKey> GetKeys()
    {
        lock (_lock)
        {
            AccountStateDocument state = Read();
            SortedDictionary<string, PersistentPlayerKey> keys = new(StringComparer.Ordinal);
            foreach (string name in state.FirstStart ? BackendContent.PresetKeys : BackendContent.PresetKeys.Concat(BackendContent.FirstStartKeys))
            {
                keys[name] = new PersistentPlayerKey(name, "true", InitialETag);
            }

            foreach ((string name, StoredKey stored) in state.PersistentPlayerKeys ?? AccountStateDocument.NoKeys)
            {
                keys[name] = new PersistentPlayerKey(name, stored.Value, stored.ETag);
            }

            foreach ((string name, StoredKey entry) in _transientKeys)
            {
                keys[name] = new PersistentPlayerKey(name, entry.Value, entry.ETag);
            }

            return [.. keys.Values];
        }
    }

    /// <summary>Stores keys. Returns the stored entries, or an error code for invalid input.</summary>
    public (IReadOnlyList<PersistentPlayerKey>? Updated, string? Error) SetKeys(IReadOnlyList<PersistentPlayerKeyWrite?>? rows)
    {
        if (rows is null || rows.Count > 1024)
        {
            return (null, "invalid_local_keys");
        }

        foreach (PersistentPlayerKeyWrite? row in rows)
        {
            if (row?.Key is null || row.Value is null || string.IsNullOrWhiteSpace(row.Key))
            {
                return (null, "invalid_local_key");
            }

            if (row.Key.Length is < 1 or > 256 || row.Value.Length > MaximumKeyValueLength)
            {
                return (null, "local_key_too_large");
            }
        }

        lock (_lock)
        {
            bool durable = rows.Any(row => !IsTransientKey(row!.Key!));
            for (int attempt = 1; ; attempt++)
            {
                AccountStateDocument state = durable ? Read() : AccountStateDocument.Empty;
                Dictionary<string, StoredKey> stored = new(state.PersistentPlayerKeys ?? AccountStateDocument.NoKeys, StringComparer.Ordinal);
                Dictionary<string, StoredKey> transient = new(_transientKeys, StringComparer.Ordinal);
                List<PersistentPlayerKey> updated = [];
                long revision = state.Revision;
                long sessionRevision = _transientRevision;
                foreach (PersistentPlayerKeyWrite? row in rows)
                {
                    bool ephemeral = IsTransientKey(row!.Key!);
                    string etag;
                    if (ephemeral)
                    {
                        sessionRevision = checked(sessionRevision + 1);
                        etag = "ares-host-session-key-" + sessionRevision.ToString(CultureInfo.InvariantCulture);
                    }
                    else
                    {
                        revision = checked(revision + 1);
                        etag = "ares-host-key-" + revision.ToString(CultureInfo.InvariantCulture);
                    }

                    StoredKey entry = new(row.Value!, etag);
                    (ephemeral ? transient : stored)[row.Key!] = entry;
                    updated.Add(new PersistentPlayerKey(row.Key!, entry.Value, entry.ETag));
                }

                if (durable)
                {
                    try
                    {
                        Save(state with { PersistentPlayerKeys = stored, Revision = revision });
                    }
                    catch (PersistenceConflictException) when (attempt < MaxConflictAttempts)
                    {
                        Thread.Yield();
                        continue;
                    }
                }

                _transientKeys = transient;
                _transientRevision = sessionRevision;
                return (updated, null);
            }
        }
    }

    /// <summary>
    /// Whether the account takes the first start of a new player: the client gets the onboarding (<see cref="ClientFeatureFlagNames.Onboarding"/>)
    /// and only the steps it stored itself as done. It stays so after the last step, because the menu's introductions come later.
    /// </summary>
    public bool HasFirstStart
    {
        get
        {
            lock (_lock)
            {
                return Read().FirstStart;
            }
        }
    }

    /// <summary>
    /// Whether the account still has its onboarding raid to play: it takes the first start and has not extracted from that raid. Only a
    /// finished raid ends this; the rest of the first start goes on after it.
    /// </summary>
    public bool HasOnboardingRaid
    {
        get
        {
            lock (_lock)
            {
                AccountStateDocument state = Read();
                return state.FirstStart && !IsExtracted(state);
            }
        }
    }

    /// <summary>
    /// The player extracted from the onboarding raid. The client stores the same step by itself; storing it here too keeps the raid from
    /// starting again when it does not.
    /// </summary>
    public void FinishOnboardingRaid()
    {
        lock (_lock)
        {
            AccountStateDocument state = Read();
            if (!state.FirstStart || IsExtracted(state))
            {
                return;
            }

            long revision = checked(state.Revision + 1);
            Dictionary<string, StoredKey> stored = new(state.PersistentPlayerKeys ?? AccountStateDocument.NoKeys, StringComparer.Ordinal)
            {
                [PersistentPlayerKeyNames.FirstStartupExtracted] = new StoredKey("true", "ares-host-key-" + revision.ToString(CultureInfo.InvariantCulture)),
            };
            Save(state with { PersistentPlayerKeys = stored, Revision = revision });
        }
    }

    /// <summary>
    /// Has the account go through its first start from the beginning, again if it did before: the stored keys of its steps and of the menu's
    /// introductions are removed. The client reads both when it signs in.
    /// </summary>
    public void BeginFirstStart()
    {
        lock (_lock)
        {
            AccountStateDocument state = Read();
            Save(WithoutKeys(state, PersistentPlayerKeyNames.FirstStartupPrefix, PersistentPlayerKeyNames.MenuIntroductionPrefix) with { FirstStart = true });
        }
    }

    /// <summary>Has every step of the first start count as done, however far the player got.</summary>
    /// <returns>False when the account has no first start; nothing changes then.</returns>
    public bool SkipFirstStart()
    {
        lock (_lock)
        {
            AccountStateDocument state = Read();
            if (!state.FirstStart)
            {
                return false;
            }

            Save(WithoutKeys(state, PersistentPlayerKeyNames.FirstStartupPrefix) with { FirstStart = false });
            return true;
        }
    }

    private static bool IsExtracted(AccountStateDocument state) =>
        state.PersistentPlayerKeys?.TryGetValue(PersistentPlayerKeyNames.FirstStartupExtracted, out StoredKey? key) == true
        && string.Equals(key.Value, "true", StringComparison.OrdinalIgnoreCase);

    private static AccountStateDocument WithoutKeys(AccountStateDocument state, params IReadOnlyList<string> prefixes) => state with
    {
        PersistentPlayerKeys = (state.PersistentPlayerKeys ?? AccountStateDocument.NoKeys)
            .Where(key => !prefixes.Any(prefix => key.Key.StartsWith(prefix, StringComparison.Ordinal))).ToDictionary(StringComparer.Ordinal),
    };

    private AccountStateDocument Read()
    {
        (AccountStateDocument state, long version) = _database.Read<AccountStateDocument>(_userId, "settings", SerializationOptions);
        _version = version;
        return Validate(state);
    }

    private static AccountStateDocument Validate(AccountStateDocument state)
    {
        if (state.Revision < 0
            || state.PersistentPlayerKeys?.Any(pair => pair.Key.Length is < 1 or > 256
                || IsTransientKey(pair.Key) || pair.Value is not { Value.Length: <= MaximumKeyValueLength, ETag.Length: > 0 }) == true)
        {
            throw new InvalidDataException("Invalid account document");
        }

        return state;
    }

    private static bool IsTransientKey(string key) => key is MatchmakingPreferenceKeys.SearchSettings or MatchmakingPreferenceKeys.MapSelection;

    /// <summary>
    /// Returns true when <see cref="MatchmakingPreferenceKeys.SearchSettings"/> contains <c>"generatedLoadout": true</c>;
    /// returns false when absent, malformed, or false.
    /// </summary>
    public bool IsFreeLoadoutSelected()
    {
        lock (_lock)
        {
            if (!_transientKeys.TryGetValue(MatchmakingPreferenceKeys.SearchSettings, out StoredKey? entry))
            {
                return false;
            }

            try
            {
                using JsonDocument document = JsonDocument.Parse(entry.Value);
                return document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty("generatedLoadout", out JsonElement flag)
                    && flag.ValueKind == JsonValueKind.True;
            }
            catch (JsonException)
            {
                return false;
            }
        }
    }

    private void Save(AccountStateDocument state)
    {
        _database.Save(_userId, "settings", Validate(state), _version, SerializationOptions);
        _version = checked(_version + 1);
    }
}

/// <summary>A stored persistent player key.</summary>
public sealed record StoredKey(
    [property: JsonPropertyName("value")] string Value,
    [property: JsonPropertyName("etag")] string ETag);

/// <summary>The game-settings section of an account document.</summary>
/// <param name="PersistentPlayerKeys">The stored keys, by name.</param>
/// <param name="Revision">Counts the stored keys' changes.</param>
/// <param name="FirstStart">Whether the account takes the first start of a new player (<see cref="AccountStore.HasFirstStart"/>); left out when not.</param>
public sealed record AccountStateDocument(
    [property: JsonPropertyName("persistentPlayerKeys")] IReadOnlyDictionary<string, StoredKey>? PersistentPlayerKeys,
    [property: JsonPropertyName("revision")] long Revision,
    [property: JsonPropertyName("firstStart"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool FirstStart = false)
{
    /// <summary>The initial persistent-key collection.</summary>
    public static IReadOnlyDictionary<string, StoredKey> NoKeys { get; } = new Dictionary<string, StoredKey>();

    /// <summary>A new account.</summary>
    public static AccountStateDocument Empty { get; } = new(NoKeys, 0);
}
