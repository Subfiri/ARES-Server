using System.Collections.Immutable;
using Ares.Common.GameData;
using Ares.Structs.Game.Characters;

namespace Ares.Raid.World.Players;

/// <summary>
/// The emotes a raid plays: each character's emote list, which the server sends the character's client and the index the
/// client picks an emote by points into (the emotes of the player's wheel, or the game's default wheel; without one, the
/// character's fallback list without sprays, as clients that are sent no list have it); the selfie emotes; the animation
/// sequences of the default list and the selfie emotes; and the spec handle of the emote ability among the abilities a
/// character is granted.
/// </summary>
public sealed class RaidEmotes
{
    private readonly EmoteCatalog _emotes;

    /// <summary>Builds the lists from the game's emotes.</summary>
    /// <param name="emotes">The game's emotes and default lists.</param>
    public RaidEmotes(EmoteCatalog emotes)
    {
        ArgumentNullException.ThrowIfNull(emotes);
        _emotes = emotes;
        EmoteDefinition[] wheel = [.. emotes.DefaultWheel.OfType<EmoteDefinition>()];
        List = wheel.Length != 0 ? [.. wheel] : [.. emotes.DefaultEmotes.Where(emote => emote.EmoteType != EmoteProtocol.SprayType)];
        Selfies = [.. emotes.DefaultSelfieEmotes.Where(emote => emote.EmoteType == EmoteProtocol.SelfieType)];
        Animations = [.. List.Concat(Selfies).SelectMany(Sequences).Distinct(StringComparer.Ordinal)];
        OtherAnimations = [.. emotes.All.SelectMany(Sequences).Except(Animations, StringComparer.Ordinal)];
    }

    /// <summary>
    /// Spec handle of the emote ability: abilities are granted in <see cref="DefaultAbilities.Raider"/> order with handles
    /// counted from 1.
    /// </summary>
    public static int AbilityHandle { get; } = DefaultAbilityIndex() + 1;

    /// <summary>The emotes the client of a player without a wheel of their own picks by index, in list order.</summary>
    public ImmutableArray<EmoteDefinition> List { get; }

    /// <summary>
    /// The emotes a client picks by index while its camera is turned to the raider, in list order. Every client has this list
    /// from the game's files, so it is never sent.
    /// </summary>
    public ImmutableArray<EmoteDefinition> Selfies { get; }

    /// <summary>Object paths of the animation sequences of <see cref="List"/> and <see cref="Selfies"/>, each once: what every client is named once.</summary>
    public ImmutableArray<string> Animations { get; }

    /// <summary>Object paths of the animation sequences only other emotes play, each once: a client is named those of the emotes it may show.</summary>
    public ImmutableArray<string> OtherAnimations { get; }

    /// <summary>The emote list of a player's wheel.</summary>
    /// <param name="wheel">Asset ids of the wheel's emotes in slot order; null for the default list.</param>
    /// <returns>The emotes the game data knows, in the same order; a client leaves the others out of its list as well.</returns>
    public IReadOnlyList<EmoteDefinition> ListOf(IReadOnlyList<long>? wheel) => wheel is null ? List : [.. wheel.Select(_emotes.Find).OfType<EmoteDefinition>()];

    /// <summary>The animation sequences an emote names, in member order (enter, loop, single sequence).</summary>
    /// <param name="emote">The emote.</param>
    /// <returns>Object paths of the sequences it sets.</returns>
    public static IEnumerable<string> Sequences(EmoteDefinition emote)
    {
        ArgumentNullException.ThrowIfNull(emote);
        return ((string?[])[emote.Animation.Enter, emote.Animation.Loop, emote.Animation.AnimSequence]).OfType<string>();
    }

    private static int DefaultAbilityIndex()
    {
        int index = DefaultAbilities.Raider.ToList().FindIndex(grant => grant is { Package: EmoteProtocol.AbilityPackage, ClassName: EmoteProtocol.AbilityClassName });
        return index >= 0 ? index : throw new InvalidOperationException("The Raider is granted no emote ability");
    }
}
