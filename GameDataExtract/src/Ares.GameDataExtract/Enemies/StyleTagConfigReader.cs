using Ares.GameDataExtract.Packages;

namespace Ares.GameDataExtract.Enemies;

/// <summary>
/// The part tags and resistance groups of a skeletal style's tag config (a <c>ConstructableSkeletalMeshStyleTagConfig</c>).
/// </summary>
/// <param name="PartTags">The gameplay tags of each bone and socket, by name, in stored order.</param>
/// <param name="ResistanceGroups">The resistance group name (<c>EPartResistanceGroup::…</c>) of each part bone, by bone name, in stored order.</param>
internal sealed record StyleTagConfig(IReadOnlyList<KeyValuePair<string, IReadOnlyList<string>>> PartTags, IReadOnlyList<KeyValuePair<string, string>> ResistanceGroups)
{
    /// <summary>The gameplay tags of each joint, by name, in stored order.</summary>
    public IReadOnlyList<KeyValuePair<string, IReadOnlyList<string>>> JointTags { get; init; } = [];
}

/// <summary>
/// Reads a skeletal style tag config, whose members belong to its native base class: six maps keyed by bone or socket
/// name, each stored as a zero count of removed keys, a count and the entries. Members 0 to 2 hold authored tags (a tag
/// container per name; those of member 1 belong to joints), member 3 a resistance group tag per bone (a one-member tag struct), member 4 the resistance group
/// per bone (an enum name) and member 5 the resulting tags per name (a tag container), which join members 0 to 3. Any
/// other stored member is refused.
/// </summary>
internal static class StyleTagConfigReader
{
    /// <summary>Script class of the tag config assets.</summary>
    public const string TagConfigClass = "/Script/Angelscript.ConstructableSkeletalMeshStyleTagConfig";

    private const int AuthoredTagsMember = 0;
    private const int JointTagsMember = 1;
    private const int LastAuthoredTagsMember = 2;
    private const int ResistanceGroupTagsMember = 3;
    private const int ResistanceGroupsMember = 4;
    private const int PartTagsMember = 5;
    private const int NameSize = 8;
    private const int MaxEntries = 4096;

    /// <summary>The tag config stored in <paramref name="export"/>.</summary>
    /// <exception cref="InvalidDataException">The export stores another member or is not laid out as described.</exception>
    public static StyleTagConfig Read(CookedPackage package, ZenExport export)
    {
        int end = CookedPackage.EndOf(export);
        UnversionedHeader header = UnversionedHeader.Read(package.Data.AsSpan(0, end), CookedPackage.StartOf(export));
        int at = header.ValuesOffset;
        List<KeyValuePair<string, IReadOnlyList<string>>> jointTags = [];
        List<KeyValuePair<string, IReadOnlyList<string>>> partTags = [];
        List<KeyValuePair<string, string>> groups = [];
        foreach (UnversionedMember member in header.Members)
        {
            if (!member.IsNonZero)
            {
                continue;
            }

            switch (member.Index)
            {
                case AuthoredTagsMember:
                case LastAuthoredTagsMember:
                    _ = ReadMap(package, ref at, end, TagContainer);
                    break;
                case JointTagsMember:
                    jointTags = ReadMap(package, ref at, end, TagContainer);
                    break;
                case ResistanceGroupTagsMember:
                    _ = ReadMap(package, ref at, end, TagStruct);
                    break;
                case ResistanceGroupsMember:
                    groups = ReadMap(package, ref at, end, Name);
                    break;
                case PartTagsMember:
                    partTags = ReadMap(package, ref at, end, TagContainer);
                    break;
                default:
                    throw new InvalidDataException($"{package.Name}: the tag config stores member {member.Index}, which is not read");
            }
        }

        if (at > end || end - at > sizeof(int) || package.Data.AsSpan(at, end - at).ContainsAnyExcept((byte)0))
        {
            throw new InvalidDataException($"{package.Name}: {end - at} unread bytes follow the tag config");
        }

        return new StyleTagConfig(partTags, groups) { JointTags = jointTags };
    }

    private static List<KeyValuePair<string, TValue>> ReadMap<TValue>(CookedPackage package, ref int at, int end, ValueReader<TValue> value)
    {
        if (package.ReadInt32(at) != 0)
        {
            throw new InvalidDataException($"{package.Name}: a tag config map removes keys");
        }

        int count = package.ReadInt32(at + sizeof(int));
        at += 2 * sizeof(int);
        if (count is < 0 or > MaxEntries)
        {
            throw new InvalidDataException($"{package.Name}: a tag config map holds {count} entries");
        }

        List<KeyValuePair<string, TValue>> entries = new(count);
        for (int i = 0; i < count; i++)
        {
            string key = Name(package, ref at, end);
            entries.Add(new KeyValuePair<string, TValue>(key, value(package, ref at, end)));
        }

        return entries;
    }

    private delegate TValue ValueReader<out TValue>(CookedPackage package, ref int at, int end);

    private static string Name(CookedPackage package, ref int at, int end)
    {
        if (at + NameSize > end)
        {
            throw new InvalidDataException($"{package.Name}: the tag config ends inside a name");
        }

        string name = package.ReadName(at);
        at += NameSize;
        return name;
    }

    private static IReadOnlyList<string> TagContainer(CookedPackage package, ref int at, int end)
    {
        int count = package.ReadInt32(at);
        at += sizeof(int);
        if (count is < 0 or > MaxEntries)
        {
            throw new InvalidDataException($"{package.Name}: a tag container holds {count} tags");
        }

        string[] tags = new string[count];
        for (int i = 0; i < count; i++)
        {
            tags[i] = Name(package, ref at, end);
        }

        return tags;
    }

    /// <summary>A gameplay tag struct: its unversioned header, then its tag name when stored.</summary>
    private static string TagStruct(CookedPackage package, ref int at, int end)
    {
        UnversionedHeader header = UnversionedHeader.Read(package.Data.AsSpan(0, end), at);
        at = header.ValuesOffset;
        if (header.Members.Any(member => member.Index != 0))
        {
            throw new InvalidDataException($"{package.Name}: a gameplay tag struct stores more than its name");
        }

        return header.IsNonZero(0) ? Name(package, ref at, end) : CookedPackage.NoneName;
    }
}
