using Ares.Common.Game.Identity;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>The characters' appearance component: its exports, its content when it opens, and a changed skin selection.</summary>
public sealed partial class WorldState
{
    /// <summary>Class of the players' characters. Their calls are numbered within it, so everything to and from a character goes by it.</summary>
    public string PawnClass { get; }

    /// <summary>Exports naming the character's appearance component.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports and the component id.</returns>
    public (ObjectExports Exports, ulong Root) AppearanceExports(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        DefaultAppearance appearance = CharacterDefaults.Appearance;
        return (new ObjectExports([
            new DynamicActorExport(player.Pawn),
            new StableSubobjectExport(player.Appearance, player.Pawn, appearance.ComponentName, Replication.Catalog.Class(appearance.ComponentClass).Checksum),
        ]), player.Appearance);
    }

    /// <summary>
    /// The appearance component's content: the player's skin selection, or the default skin when the player has none
    /// or theirs was built against another customization registry or points outside it. In the onboarding raid clients dress the
    /// character themselves (<see cref="OnboardingRaid.Look"/>), which a selection would undo.
    /// </summary>
    /// <param name="player">The character's player.</param>
    /// <param name="selection">That player's own appearance (<see cref="RaidPlayer.Appearance"/>).</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent AppearanceContent(WorldPlayer player, PlayerAppearance? selection)
    {
        ArgumentNullException.ThrowIfNull(player);
        Dictionary<string, object?> values = _onboarding ? [] : SkinSelection(selection);
        values[PropertyNames.Replicates] = true;
        values[PropertyNames.IsActive] = true;
        values[PropertyNames.IsOnboardingCharacter] = _onboarding;
        return new StableSubobjectContent(player.Appearance, Replication.Encode(CharacterDefaults.Appearance.ComponentClass, values, Objects([])));
    }

    /// <summary>
    /// The skin selection alone, for an appearance component the client already has after the player's look changed;
    /// a look the raid cannot show falls back to the default skin as in <see cref="AppearanceContent"/>.
    /// </summary>
    /// <param name="player">The character's player.</param>
    /// <param name="selection">That player's new appearance.</param>
    /// <returns>The content.</returns>
    public StableSubobjectContent SkinSelectionContent(WorldPlayer player, PlayerAppearance? selection)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new StableSubobjectContent(player.Appearance, Replication.Encode(CharacterDefaults.Appearance.ComponentClass, SkinSelection(selection), Objects([])));
    }

    // The skin selection's members for a look, or for the default skin when the look does not fit the registry.
    private static Dictionary<string, object?> SkinSelection(PlayerAppearance? selection)
    {
        DefaultAppearance appearance = CharacterDefaults.Appearance;
        (ushort hash, IReadOnlyList<ushort> indices) = selection is not null && selection.RegistryHash == appearance.RegistryHash
            && selection.SkinIndices.All(index => index == DefaultAppearance.DefaultSelection || index < appearance.RegistryCount)
                ? (selection.RegistryHash, selection.SkinIndices)
                : (appearance.RegistryHash, appearance.SlotSelections);
        const string Skin = PropertyNames.SkinSelection;
        return new Dictionary<string, object?>
        {
            [$"{Skin}.{PropertyNames.RegistryHash}"] = hash,
            [$"{Skin}.{PropertyNames.ChosenSkinNetIndices}"] = indices.Select(index => (object?)index).ToArray(),
        };
    }
}
