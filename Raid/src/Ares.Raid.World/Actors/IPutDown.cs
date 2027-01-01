using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.World;
using Ares.Structs.Net.Session;

namespace Ares.Raid.World.Actors;

/// <summary>A raider who takes back something that was put down, such as one who disarms a mine.</summary>
/// <param name="Player">User id of the raider.</param>
/// <param name="PressedAt">Raid world time of the press.</param>
public readonly record struct TakeBackHold(long Player, double PressedAt);

/// <summary>Something a raider put down that stands in the raid until it is taken back, destroyed or used up.</summary>
public interface IPutDown
{
    /// <summary>Its index among those of its kind in the raid.</summary>
    int Index { get; }

    /// <summary>Who put it down, as they were then.</summary>
    RoundShooter Owner { get; }

    /// <summary>Where it is, in world centimetres.</summary>
    Vector3D Location { get; }

    /// <summary>How it stands.</summary>
    Rotator Rotation { get; }

    /// <summary>Whether it is gone.</summary>
    bool Gone { get; }

    /// <summary>What a raider does to take it back; null for one that nobody can take back.</summary>
    BunkerInteraction? TakingBack { get; }

    /// <summary>Where the prompt for that is, relative to where it stands and faces, in centimetres.</summary>
    Vector3D Prompt { get; }

    /// <summary>State of the interaction that takes it back.</summary>
    CurrentInteractionState Interaction { get; }

    /// <summary>The raider who is taking it back now, or null.</summary>
    TakeBackHold? Hold { get; }
}

/// <summary>What clients are sent about the things of one kind that raiders put down.</summary>
/// <typeparam name="TThing">The kind.</typeparam>
public interface IPutDownBunches<in TThing>
    where TThing : IPutDown
{
    /// <summary>The class default of one, which a client needs before it.</summary>
    /// <param name="thing">The one.</param>
    /// <returns>Its static id.</returns>
    ulong Archetype(TThing thing);

    /// <summary>Exports a class default by name; the client loads it.</summary>
    /// <param name="archetype">The class default (<see cref="Archetype"/>).</param>
    /// <returns>The bunch.</returns>
    ChannelBunch ExportBunch(ulong archetype);

    /// <summary>Opens the channel of one: spawns it where it is, as it is now.</summary>
    /// <param name="thing">The one.</param>
    /// <param name="channel">Channel index.</param>
    /// <param name="sequence">Reliable sequence number.</param>
    /// <param name="named">Whether the client has the character of who put it down, so that it can be named.</param>
    /// <returns>The bunch.</returns>
    ChannelBunch OpenBunch(TThing thing, int channel, int sequence, bool named);

    /// <summary>Names the components of one that can be taken back (<see cref="IPutDown.TakingBack"/>).</summary>
    /// <param name="thing">The one.</param>
    /// <returns>The bunch.</returns>
    ChannelBunch ComponentBunch(TThing thing);

    /// <summary>The interaction that takes one back: whether it is usable, and since when somebody holds it.</summary>
    /// <param name="thing">The one.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    ChannelBunch InteractionBunch(TThing thing, int channel);

    /// <summary>Names who put one down, once the client has their character.</summary>
    /// <param name="thing">The one.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The bunch.</returns>
    ChannelBunch OwnerBunch(TThing thing, int channel);
}
