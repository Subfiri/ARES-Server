using System.Text.Json.Serialization;
using Ares.Structs.Net.Replication;

namespace Ares.Common.Game.Identity;

/// <summary>
/// A raider's look as the character's skin selection: the hash of the customization item registry it was built
/// against and one registry index per visited slot, in the order the client walks the slots; and the emotes the raider
/// takes along.
/// </summary>
/// <param name="UserId">Tenancy user id of the player.</param>
/// <param name="RegistryHash">Hash of the customization item registry.</param>
/// <param name="SkinIndices">Registry index per slot; 0xFFFF picks the slot's authored default.</param>
public sealed record PlayerAppearance(long UserId, ushort RegistryHash, IReadOnlyList<ushort> SkinIndices)
{
    /// <summary>Most slot indices one selection can hold: the longest array a property delta carries.</summary>
    public const int MaximumSkinIndices = PropertyCodec.MaxArrayElements;

    /// <summary>Most emotes a player can take along: the longest array a call carries.</summary>
    public const int MaximumEmotes = PropertyCodec.MaxArrayElements;

    /// <summary>Asset ids of the emotes of the player's wheel, in slot order without the empty slots; null for the game's default wheel.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<long>? Emotes { get; init; }

    /// <summary>Same player, registry hash, and indices and emotes in the same order.</summary>
    /// <param name="other">The other appearance.</param>
    /// <returns>Whether both select the same look and emotes for the same player.</returns>
    public bool Equals(PlayerAppearance? other) => other is not null && SameLook(this, other)
        && (Emotes is null ? other.Emotes is null : other.Emotes is not null && Emotes.SequenceEqual(other.Emotes));

    /// <summary>Whether two selections show the same look for the same player, whatever their emotes.</summary>
    /// <param name="first">The first appearance; null for the default look.</param>
    /// <param name="second">The second appearance; null for the default look.</param>
    /// <returns>Whether both show the same look.</returns>
    public static bool SameLook(PlayerAppearance? first, PlayerAppearance? second) => ReferenceEquals(first, second)
        || first is not null && second is not null && first.UserId == second.UserId && first.RegistryHash == second.RegistryHash
        && first.SkinIndices.SequenceEqual(second.SkinIndices);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add(UserId);
        hash.Add(RegistryHash);
        foreach (ushort index in SkinIndices)
        {
            hash.Add(index);
        }

        foreach (long emote in Emotes ?? [])
        {
            hash.Add(emote);
        }

        return hash.ToHashCode();
    }
}

/// <summary>Validates and freezes the appearances of a reservation.</summary>
public static class PlayerAppearances
{
    /// <summary>Copies the appearances of the reserved players; requests may omit them.</summary>
    /// <param name="players">Reserved tenancy ids.</param>
    /// <param name="appearances">One appearance per reserved player, in any order, or null.</param>
    /// <returns>A read-only copy ordered by user id, or null when omitted.</returns>
    /// <exception cref="InvalidDataException">The list does not hold one non-empty selection per reserved player, or one has too many emotes.</exception>
    public static IReadOnlyList<PlayerAppearance>? ForPlayers(IReadOnlyList<long> players, IReadOnlyList<PlayerAppearance?>? appearances)
    {
        ArgumentNullException.ThrowIfNull(players);
        if (appearances is null)
        {
            return null;
        }

        PlayerAppearance[] copy = [.. appearances.OfType<PlayerAppearance>()];
        if (copy.Length != appearances.Count || copy.Length != players.Count
            || copy.Any(appearance => appearance is not { UserId: > 0, SkinIndices.Count: > 0 and <= PlayerAppearance.MaximumSkinIndices, Emotes: null or { Count: <= PlayerAppearance.MaximumEmotes } })
            || !copy.Select(appearance => appearance.UserId).Order().SequenceEqual(players.Order()))
        {
            throw new InvalidDataException("Appearances do not match the reserved players");
        }

        return Array.AsReadOnly<PlayerAppearance>([.. copy
            .Select(appearance => appearance with
            {
                SkinIndices = Array.AsReadOnly([.. appearance.SkinIndices]),
                Emotes = appearance.Emotes is { } emotes ? Array.AsReadOnly([.. emotes]) : null,
            })
            .OrderBy(appearance => appearance.UserId)]);
    }

    /// <summary>Validates and freezes one player's appearance by the rules <see cref="ForPlayers"/> applies to each.</summary>
    /// <param name="appearance">The appearance.</param>
    /// <returns>A read-only copy.</returns>
    /// <exception cref="InvalidDataException">The appearance is missing or not a non-empty selection of a player.</exception>
    public static PlayerAppearance ForPlayer(PlayerAppearance? appearance) =>
        appearance is null ? throw new InvalidDataException("Missing appearance") : ForPlayers([appearance.UserId], [appearance])![0];
}
