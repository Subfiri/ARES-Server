using Ares.Common.Game.Codex;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>What a player's client is told about their Codex (<see cref="PlayerCodexLog"/>).</summary>
public sealed partial class WorldState
{
    /// <summary>Names the controller's component that says what the player unlocked in the Codex.</summary>
    /// <param name="player">The player.</param>
    /// <returns>The exports.</returns>
    public ObjectExports CodexExports(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new ObjectExports([
            new DynamicActorExport(player.Controller),
            new StableSubobjectExport(player.Codex, player.Controller, PlayerClasses.CodexComponent, Replication.Catalog.Class(ClassPaths.PioneerPlayerCodexComponent).Checksum),
        ]);
    }

    /// <summary>
    /// Which texts of the Codex a player unlocked in the raid. A client reads which texts there are only once, so the first time
    /// both lists go out together, and the texts keep their order. Texts the lists have no room for are left out: the raid still
    /// unlocks them, but the client does not announce them.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="texts">The texts the player had yet to unlock when they came, in an order that stays.</param>
    /// <param name="found">Whether they unlocked each.</param>
    /// <param name="first">Whether the client has none of it yet.</param>
    /// <returns>The component's content.</returns>
    public StableSubobjectContent CodexTexts(WorldPlayer player, IReadOnlyList<CodexTextDefinition> texts, IReadOnlyList<bool> found, bool first)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(texts);
        Dictionary<string, object?> values = new()
        {
            [PropertyNames.CodexSectionUnlockValues] = found.Take(PropertyCodec.MaxArrayElements).Cast<object?>().ToArray(),
        };
        if (first)
        {
            values[PropertyNames.CodexSectionKeys] = texts.Take(PropertyCodec.MaxArrayElements).Select(object? (text) => (long)text.Id).ToArray();
        }

        return new StableSubobjectContent(player.Codex, Replication.Encode(ClassPaths.PioneerPlayerCodexComponent, values));
    }
}
