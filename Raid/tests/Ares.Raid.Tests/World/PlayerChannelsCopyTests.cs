using System.Collections;
using System.Reflection;
using Ares.Raid.World.Players;
using Ares.Structs.Core.Geometry;

namespace Ares.Raid.Tests.World;

/// <summary>
/// The connections copy a player's channels for every packet and drop the copy when the packet is invalid, so a
/// collection the copy shares with the original would let a dropped packet change the committed state.
/// </summary>
public sealed class PlayerChannelsCopyTests
{
    // Collections only ever replaced as a whole, never changed in place, so a copy may share them.
    private static readonly string[] s_replacedWhole =
    [
        "_bindings",
        "_keys",
        "_inputAckKeys",
        "_abilityKeys",
        "_abilityDefaults",
        "_healingEffectDefaults",
        "_statusEffectDefaults",
        "_electrifiedEffects",
        "_grabbedEffects",
        "_loadEffects",
        "_shieldEffects",
        "_animationKeys",
        "_emoteKeys",
        "_sentEmotes",
        "_clientEmotes",
        "_groundLines",
        "_placedLevelNames",
    ];

    // The pawn frames' collections, all replaced as a whole.
    private static readonly string[] s_pawnFramesReplacedWhole = ["_blackboardKeys", "_blackboardState", "_itemObjects", "_itemObjectClasses", "_exportedItemClasses",
        "_finishEffects", "_exportedEffects", "_containersSent", "<ContainersShown>k__BackingField"];

    [Fact]
    public void A_copy_shares_no_collection_the_channels_change_in_place()
    {
        ScriptedPlayer session = new();
        Vector3D at = session.Member.Spawn.Location;
        session.Possess();
        session.Settle(30, 100, at);
        PlayerChannels channels = session.Channels;

        PlayerChannels copy = (PlayerChannels)channels.Copy();

        FieldInfo[] collections =
        [
            .. typeof(PlayerChannels).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(field => field.FieldType != typeof(string) && typeof(IEnumerable).IsAssignableFrom(field.FieldType)),
        ];
        Assert.All(s_replacedWhole, name => Assert.Contains(collections, field => field.Name == name));
        Assert.True(collections.Length > s_replacedWhole.Length);
        string[] shared =
        [
            .. collections
                .Where(field => !s_replacedWhole.Contains(field.Name))
                .Where(field => field.GetValue(channels) is { } value && ReferenceEquals(value, field.GetValue(copy)))
                .Select(field => field.Name),
        ];
        Assert.Empty(shared);

        // The world's own collections (bounded logs, actor channel pools) must copy what they hold as well.
        string[] sharedInside =
        [
            .. collections
                .Where(field => field.FieldType.Assembly == typeof(PlayerChannels).Assembly)
                .SelectMany(field => SharedCollections(field.GetValue(channels), field.GetValue(copy)).Select(inner => $"{field.Name}.{inner}")),
        ];
        Assert.Contains(collections, field => field.FieldType.Assembly == typeof(PlayerChannels).Assembly);
        Assert.Empty(sharedInside);

        // Each family of world actors (doors, ladders, pickups, ...) is copied, with everything it holds.
        (IPlayerFamily Original, IPlayerFamily Copy)[] families = [.. Families(channels).Zip(Families(copy))];
        Assert.All(families, static family => Assert.Equal(family.Original.GetType(), family.Copy.GetType()));
        Assert.All(families, static family => Assert.False(ReferenceEquals(family.Original, family.Copy), family.Original.GetType().Name));
        string[] sharedInFamilies =
        [
            .. families.SelectMany(family => SharedCollections(family.Original, family.Copy).Select(inner => $"{family.Original.GetType().Name}.{inner}")),
            .. families.SelectMany(family => FieldsOf(family.Original)
                .Where(inner => inner.FieldType.Assembly == typeof(PlayerChannels).Assembly)
                .SelectMany(inner => SharedCollections(inner.GetValue(family.Original), inner.GetValue(family.Copy))
                    .Select(nested => $"{family.Original.GetType().Name}.{inner.Name}.{nested}"))),
        ];
        Assert.Empty(sharedInFamilies);

        // The pawn frames are copied, with their character simulation.
        object? frames = Field(channels, "_frames");
        object? framesCopy = Field(copy, "_frames");
        Assert.NotNull(frames);
        Assert.False(ReferenceEquals(frames, framesCopy));
        Assert.All(s_pawnFramesReplacedWhole, name => Assert.Contains(FieldsOf(frames), field => field.Name == name));
        Assert.All(SharedCollections(frames, framesCopy), name => Assert.Contains(name, s_pawnFramesReplacedWhole));
        Assert.NotNull(Simulation(frames));
        Assert.False(ReferenceEquals(Simulation(frames), Simulation(framesCopy)));

        // The crafting, salvaging and repair calls a packet brings are copied: a dropped packet must not leave one behind.
        object? fieldWork = Field(channels, "_fieldWork");
        Assert.NotNull(fieldWork);
        Assert.False(ReferenceEquals(fieldWork, Field(copy, "_fieldWork")));
        Assert.Empty(SharedCollections(fieldWork, Field(copy, "_fieldWork")));

        // The departure is copied: a dropped packet must not start or advance the end of the round.
        object? departure = Field(channels, "_departure");
        Assert.NotNull(departure);
        Assert.False(ReferenceEquals(departure, Field(copy, "_departure")));
        Assert.Empty(SharedCollections(departure, Field(copy, "_departure")));
    }

    // A type with a Copy of its own changes in place, so a field that the Copy of the channels or of a family leaves out would be
    // shared.
    [Fact]
    public void A_copy_has_its_own_of_every_part_with_a_copy_method()
    {
        PlayerChannels channels = new ScriptedPlayer().Channels;
        PlayerChannels copy = (PlayerChannels)channels.Copy();
        (object Original, object Copy)[] owners = [(channels, copy), .. Families(channels).Zip(Families(copy), static (family, copied) => ((object)family, (object)copied))];

        (string Name, bool Shared)[] parts =
        [
            .. owners.SelectMany(static owner => Fields(owner.Original.GetType())
                .Where(field => field.FieldType.IsClass && field.FieldType.GetMethod(nameof(PlayerChannels.Copy), Type.EmptyTypes) is not null)
                .Where(field => field.GetValue(owner.Original) is not null)
                .Select(field => ($"{owner.Original.GetType().Name}.{field.Name}", ReferenceEquals(field.GetValue(owner.Original), field.GetValue(owner.Copy))))),
        ];

        Assert.All((string[])["PlayerChannels._input", "PlayerChannels._effects", "PlayerLoot._reveal", "PlayerArcs._wrecks", "PlayerHusks._search"], name => Assert.Contains(parts, part => part.Name == name));
        Assert.Empty(parts.Where(static part => part.Shared).Select(static part => part.Name));
    }

    // A family that is not in the connection's list never reaches the client.
    [Fact]
    public void A_connection_has_every_family_once()
    {
        IEnumerable<string> all = typeof(IPlayerFamily).Assembly.GetTypes().Where(static type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IPlayerFamily)))
            .Select(static type => type.Name);

        Assert.Equal(all.Order(StringComparer.Ordinal), Families(new ScriptedPlayer().Channels).Select(static family => family.GetType().Name).Order(StringComparer.Ordinal));
    }

    private static IReadOnlyList<IPlayerFamily> Families(PlayerChannels channels) => ((PlayerFamilies)Field(channels, "_families")!).All;

    // Also the private ones of the classes a type is based on, which it does not list as its own.
    private static IEnumerable<FieldInfo> Fields(Type? type) => type is null ? []
        : Fields(type.BaseType).Concat(type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly));

    private static object? Field(object? owner, string name) =>
        owner?.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(owner);

    // The pawn frames' character simulation.
    private static object? Simulation(object? frames) => frames?.GetType().GetProperty("Movement")?.GetValue(frames);

    private static IEnumerable<string> SharedCollections(object? original, object? copy) =>
        original is null || copy is null
            ? []
            : FieldsOf(original)
                .Where(field => field.GetValue(original) is { } value && ReferenceEquals(value, field.GetValue(copy)))
                .Select(field => field.Name);

    // The collections an object holds in its fields (strings aside).
    private static IEnumerable<FieldInfo> FieldsOf(object? value) =>
        value is null
            ? []
            : value.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(field => field.FieldType != typeof(string) && typeof(IEnumerable).IsAssignableFrom(field.FieldType));
}
