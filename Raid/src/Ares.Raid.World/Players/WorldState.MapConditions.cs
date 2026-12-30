using Ares.Raid.World.Actors;
using Ares.Raid.World.Replication;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Replication;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Replication;

namespace Ares.Raid.World.Players;

/// <summary>
/// What a map condition adds to the world: the actors that bring its events, which every client gets with the world, and
/// the components it grants the characters, with which each client shows what the events do to one.
/// </summary>
public sealed partial class WorldState
{
    // The script classes of the round actors whose rules the server knows. A round's other actors are left out: a client
    // would show events that do nothing.
    private static readonly string[] s_actorClasses =
        [ClassPaths.ColdSnapActor, ClassPaths.Turbulence, ClassPaths.BlizzardWind, ClassPaths.ElectromagneticLightningStorm, ClassPaths.FrigateRoundManager];

    // The components those actors work with.
    private static readonly string[] s_componentClasses =
        [ClassPaths.ColdSnapCharacterComponent, ClassPaths.TurbulenceCharacterComponent, ClassPaths.BlizzardWindCharacterComponent];

    /// <summary>The actors of a round the server brings to a raid.</summary>
    /// <param name="round">The round configuration, or null for none.</param>
    /// <returns>Those of <see cref="RoundConfiguration.Actors"/> it knows.</returns>
    public static IReadOnlyList<RoundActor> KnownActors(RoundConfiguration? round) =>
        [.. (round?.Actors ?? []).Where(actor => s_actorClasses.Contains(actor.ScriptClass))];

    /// <summary>The components of a round the server grants every character.</summary>
    /// <param name="round">The round configuration, or null for none.</param>
    /// <returns>The class paths of those of <see cref="RoundConfiguration.PlayerComponents"/> it knows.</returns>
    public static IReadOnlyList<string> KnownComponents(RoundConfiguration? round) =>
        [.. (round?.PlayerComponents ?? []).Where(component => s_componentClasses.Contains(component))];

    /// <summary>Creates the actors of a round, each to open on a channel of its own.</summary>
    /// <param name="round">The raid's map condition, or null for none.</param>
    /// <param name="channel">The channel of an actor by its index.</param>
    /// <returns>The world actors.</returns>
    public IReadOnlyList<SpawnedWorldActor> RoundActors(RoundConfiguration? round, Func<int, int> channel)
    {
        ArgumentNullException.ThrowIfNull(channel);
        IReadOnlyList<RoundActor> actors = KnownActors(round);
        return [.. actors.Select(Create)];

        SpawnedWorldActor Create(RoundActor actor, int index)
        {
            WorldActor created = Add(actor.ScriptClass, default, new Dictionary<string, object?>
            {
                [PropertyNames.Role] = (ulong)NetRole.Authority,
                [PropertyNames.RemoteRole] = (ulong)NetRole.SimulatedProxy,
            });
            switch (actor.ScriptClass)
            {
                case ClassPaths.ElectromagneticLightningStorm:
                    LightningActor = (channel(index), created.Guid);
                    break;
                case ClassPaths.FrigateRoundManager:
                    // The actor that flies the ship down and the ship open later, on the channels after the round's.
                    FrigateManager = (channel(index), created.Guid);
                    FrigateDescent = (channel(actors.Count), Next());
                    FrigateShipChannel = channel(actors.Count + 1);
                    break;
            }

            return new SpawnedWorldActor(channel(index), created.Guid, _imports.Archetypes[actor.Class], [],
                [Replication.Encode(created.ClassPath, created.Properties, Objects([]))]);
        }
    }

    /// <summary>The actor that shows the clients the raid's lightning, with its channel; null in a raid without lightning.</summary>
    public (int Channel, ulong Guid)? LightningActor { get; private set; }

    /// <summary>
    /// A bolt on its way, as <see cref="LightningActor"/> replicates it: alone in the actor's list, since a client keeps
    /// each bolt it has once been sent and all of them together may not fit in a packet. Every member is included: a client
    /// keeps what it had in a place of the list for a member left out.
    /// </summary>
    /// <param name="bolt">The bolt.</param>
    /// <returns>The actor's content.</returns>
    public ActorContentBlock LightningContent(LightningBolt bolt)
    {
        ArgumentNullException.ThrowIfNull(bolt);
        SparseElement element = new(new Dictionary<string, object?>
        {
            [PropertyNames.RelativeHitLocations] = bolt.Strikes.Select(object? (strike) =>
                new Vector3D(strike.Place.X - bolt.Center.X, strike.Place.Y - bolt.Center.Y, strike.Place.Z - bolt.Center.Z)).ToArray(),
            [PropertyNames.LightningCenter] = bolt.Center,
            [PropertyNames.ServerLightingStrikeTimestampsOffsetsInFrames] = bolt.Strikes.Select(object? (strike) => (ulong)strike.Frames).ToArray(),
            [PropertyNames.TimeStampServer] = bolt.StrikesAt,
            [PropertyNames.UniqueId] = bolt.Id,
        });
        return Replication.Encode(ClassPaths.ElectromagneticLightningStorm, new Dictionary<string, object?>
        {
            [PropertyNames.LightningRequestsReplicated] = new object?[] { element },
        });
    }

    /// <summary>The creation of the components the raid's map condition grants a character.</summary>
    /// <param name="player">The character's player.</param>
    /// <returns>The components' content on the character's channel; empty without any.</returns>
    public IReadOnlyList<DynamicSubobjectContent> RoundComponentCreation(WorldPlayer player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return [.. player.RoundComponents.Select((guid, index) =>
            new DynamicSubobjectContent(guid, _imports.Classes[_imports.RoundComponents[index]], new ActorContentBlock([], 0, false), null))];
    }
}
