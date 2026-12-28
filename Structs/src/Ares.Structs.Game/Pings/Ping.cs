using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.GameplayTags;
using Ares.Structs.Net.Replication;

namespace Ares.Structs.Game.Pings;

/// <summary>What a ping is attached to (<c>FComponentOrStyle</c>, which here may also name nothing).</summary>
/// <param name="Object">The component, or the ARC when <paramref name="Part"/> is given.</param>
/// <param name="Part">The ARC's part.</param>
public sealed record PingAnchor(NetObjectReference Object, ushort? Part = null)
{
    private const int PartBits = 16;

    /// <summary>Writes an anchor: whether there is one and whether it names a part, then what it names.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="anchor">The anchor.</param>
    public static void Write(BitWriter writer, PingAnchor? anchor)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteBit(anchor is not null);
        writer.WriteBit(anchor?.Part is not null);
        if (anchor is null)
        {
            return;
        }

        anchor.Object.Write(writer);
        if (anchor.Part is { } part)
        {
            writer.WriteBits(part, PartBits);
        }
    }

    /// <summary>Reads an anchor.</summary>
    /// <param name="reader">Source.</param>
    /// <returns>The anchor, or null for none.</returns>
    public static PingAnchor? Read(BitReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        bool anchored = reader.ReadBit();
        bool part = reader.ReadBit();
        if (!anchored)
        {
            return part ? throw new InvalidPacketException("A ping names a part of nothing") : null;
        }

        NetObjectReference named = NetObjectReference.Read(reader);
        return new PingAnchor(named, part ? (ushort)reader.ReadBits(PartBits) : null);
    }
}

/// <summary>What a ping shows and says (<c>FPingInformation</c>); its members servers leave empty are not kept.</summary>
/// <param name="Category">What the description is about.</param>
/// <param name="Description">The name it shows, or null for none.</param>
/// <param name="Icon">Object path of its icon; empty for the icon of the ping's kind.</param>
/// <param name="ObjectTag">The tag the spoken line names the object by, or null.</param>
/// <param name="DialogueTag">The tag that adds to the spoken line, or null.</param>
public sealed record PingInformation(PingCategory Category, LocalizedText? Description, string Icon, NetGameplayTag? ObjectTag, NetGameplayTag? DialogueTag)
{
    /// <summary>Longest icon path.</summary>
    internal const int MaxIconLength = 512;

    private const int CategoryBits = 4;
    private const int ColorBits = 6;
    private const int CountingBits = 2;

    // The struct's default colour (EUIColorState).
    private const uint DefaultColor = 12;

    /// <summary>Nothing.</summary>
    public static PingInformation Empty { get; } = new(PingCategory.None, null, "", null, null);

    internal void Write(BitWriter writer, int tagCount)
    {
        writer.WriteBits((uint)Category, CategoryBits);
        PingWire.WriteText(writer, Description);
        PingWire.WriteText(writer, null);
        PingWire.WriteText(writer, null);
        PingWire.WriteIcon(writer, Icon);
        writer.WriteBits(DefaultColor, ColorBits);
        PingWire.WriteTag(writer, ObjectTag, tagCount);
        PingWire.WriteTag(writer, DialogueTag, tagCount);
        PingWire.WriteTags(writer, []);
        writer.WriteBits(0, CountingBits);
        writer.WriteBit(false);
        writer.WriteBit(false);
    }

    internal static PingInformation Read(BitReader reader, int tagCount)
    {
        PingCategory category = (PingCategory)reader.ReadBits(CategoryBits);
        LocalizedText? description = PingWire.ReadText(reader);
        _ = PingWire.ReadText(reader);
        _ = PingWire.ReadText(reader);
        string icon = PingWire.ReadIcon(reader);
        _ = reader.ReadBits(ColorBits);
        NetGameplayTag? objectTag = PingWire.ReadTag(reader, tagCount);
        NetGameplayTag? dialogueTag = PingWire.ReadTag(reader, tagCount);
        _ = PingWire.ReadTags(reader, tagCount);
        _ = reader.ReadBits(CountingBits);
        _ = reader.ReadBit();
        _ = reader.ReadBit();
        return new PingInformation(category, description, icon, objectTag, dialogueTag);
    }
}

/// <summary>
/// A ping as clients are given it (<c>FPioneerPing</c>): its members one after another, without presence bits. Replies to a
/// ping and its removal are pings too.
/// </summary>
/// <param name="Id">Its number in the raid.</param>
/// <param name="Creator">Unique id of the player who made it.</param>
/// <param name="Intent">Its kind.</param>
/// <param name="Position">Where it is, in centimetres.</param>
/// <param name="Normal">Which way the surface it is on faces.</param>
/// <param name="CreatorId">The maker's player id, by which clients tell whose ping it is.</param>
/// <param name="Squad">The maker's squad.</param>
/// <param name="Broadcast">Who hears its line.</param>
/// <param name="Information">What it shows and says.</param>
/// <param name="Anchor">What it is attached to, or null when it stays where it is.</param>
/// <param name="Pawn">The maker's character; clients remove the pings of characters their squad no longer has.</param>
public sealed record Ping(
    int Id,
    UniqueNetId Creator,
    PingIntent Intent,
    Vector3D Position,
    Vector3D Normal,
    int CreatorId,
    ulong Squad,
    PingBroadcast Broadcast,
    PingInformation Information,
    PingAnchor? Anchor,
    ulong Pawn)
{
    /// <summary>The width of <see cref="PingIntent"/>.</summary>
    internal const int IntentBits = 5;

    /// <summary>The width of <see cref="PingBroadcast"/>.</summary>
    internal const int BroadcastBits = 2;

    /// <summary>Whether it stays attached only while its maker sees the target; the maker's client asks to detach it.</summary>
    public bool RequiresSight { get; init; }

    /// <summary>Seconds it stays attached; the maker's client asks to detach it then. Null for no limit.</summary>
    public double? AttachedLimit { get; init; }

    /// <summary>Whether it was detached from its target already.</summary>
    public bool Detached { get; init; }

    /// <summary>Tags that add to the spoken line.</summary>
    public IReadOnlyList<NetGameplayTag> Tags { get; init; } = [];

    /// <summary>Whether its target may be a wreck.</summary>
    public bool OnWreck { get; init; }

    /// <summary>Whether it is a reply.</summary>
    public bool IsReply { get; init; }

    /// <summary>Whether its target is a player of another squad.</summary>
    public bool OnStranger { get; init; }

    /// <summary>How far above the target it floats, in centimetres.</summary>
    public double VerticalOffset { get; init; }

    /// <summary>Whether it keeps to the target's own place, <see cref="VerticalOffset"/> above it.</summary>
    public bool FollowsPlace { get; init; }

    /// <summary>Writes the ping.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="tagCount">Tags in the game's network tag list.</param>
    public void Write(BitWriter writer, int tagCount)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteBits((uint)Id, 32);
        Creator.Write(writer);
        writer.WriteBits((uint)Intent, IntentBits);
        PingWire.WriteVector(writer, Position);
        PingWire.WriteVector(writer, Normal);
        writer.WriteBits((uint)CreatorId, 32);
        NetGuid.Write(writer, Squad);
        writer.WriteBits((uint)Broadcast, BroadcastBits);
        Information.Write(writer, tagCount);
        PingAnchor.Write(writer, Anchor);
        NetGuid.Write(writer, Pawn);
        writer.WriteBit(RequiresSight);
        writer.WriteBit(AttachedLimit is not null);
        PingWire.WriteDouble(writer, AttachedLimit ?? double.MaxValue);
        PingWire.WriteDouble(writer, 0);
        writer.WriteBit(Detached);
        PingWire.WriteTags(writer, Tags);
        writer.WriteBit(false);
        writer.WriteBit(OnWreck);
        writer.WriteBit(IsReply);
        writer.WriteBit(OnStranger);
        PingWire.WriteDouble(writer, VerticalOffset);
        writer.WriteBit(FollowsPlace);
    }

    /// <summary>Reads a ping.</summary>
    /// <param name="reader">Source.</param>
    /// <param name="tagCount">Tags in the game's network tag list.</param>
    /// <returns>The ping.</returns>
    public static Ping Read(BitReader reader, int tagCount)
    {
        ArgumentNullException.ThrowIfNull(reader);
        Ping ping = new(
            (int)(uint)reader.ReadBits(32),
            UniqueNetId.Read(reader),
            (PingIntent)reader.ReadBits(IntentBits),
            PingWire.ReadVector(reader),
            PingWire.ReadVector(reader),
            (int)(uint)reader.ReadBits(32),
            NetGuid.Read(reader),
            (PingBroadcast)reader.ReadBits(BroadcastBits),
            PingInformation.Read(reader, tagCount),
            PingAnchor.Read(reader),
            NetGuid.Read(reader));
        bool sight = reader.ReadBit();
        bool limited = reader.ReadBit();
        double limit = PingWire.ReadDouble(reader);
        _ = PingWire.ReadDouble(reader);
        bool detached = reader.ReadBit();
        IReadOnlyList<NetGameplayTag> tags = PingWire.ReadTags(reader, tagCount);
        _ = reader.ReadBit();
        return ping with
        {
            RequiresSight = sight,
            AttachedLimit = limited ? limit : null,
            Detached = detached,
            Tags = tags,
            OnWreck = reader.ReadBit(),
            IsReply = reader.ReadBit(),
            OnStranger = reader.ReadBit(),
            VerticalOffset = PingWire.ReadDouble(reader),
            FollowsPlace = reader.ReadBit(),
        };
    }
}

/// <summary>A ping's spoken line for a player outside the maker's squad (<c>FDialoguePing</c>).</summary>
/// <param name="PingId">Its number in the raid.</param>
/// <param name="Intent">The dialogue intent tag for the line.</param>
/// <param name="Object">The dialogue object tag for what was pinged.</param>
/// <param name="Position">Where it is, in centimetres.</param>
/// <param name="Pinger">The speaker's character.</param>
/// <param name="PingedActor">The target actor if the listener has it, else 0.</param>
/// <param name="PingerSquad">The speaker's squad.</param>
/// <param name="ParameterTags">Additional tags that shape the line.</param>
public sealed record DialoguePing(
    int PingId,
    NetGameplayTag? Intent,
    NetGameplayTag? Object,
    Vector3D Position,
    ulong Pinger,
    ulong PingedActor,
    ulong PingerSquad,
    IReadOnlyList<NetGameplayTag> ParameterTags)
{
    /// <summary>Writes the dialogue ping.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="tagCount">Tags in the game's network tag list.</param>
    public void Write(BitWriter writer, int tagCount)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteBits((uint)PingId, 32);
        PingWire.WriteTag(writer, Intent, tagCount);
        PingWire.WriteTag(writer, Object, tagCount);
        PingWire.WriteVector(writer, Position);
        NetGuid.Write(writer, Pinger);
        NetGuid.Write(writer, PingedActor);
        NetGuid.Write(writer, PingerSquad);
        PingWire.WriteTags(writer, ParameterTags);
    }

    /// <summary>Reads a dialogue ping.</summary>
    /// <param name="reader">Source.</param>
    /// <param name="tagCount">Tags in the game's network tag list.</param>
    /// <returns>The dialogue ping.</returns>
    public static DialoguePing Read(BitReader reader, int tagCount)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return new DialoguePing(
            (int)(uint)reader.ReadBits(32),
            PingWire.ReadTag(reader, tagCount),
            PingWire.ReadTag(reader, tagCount),
            PingWire.ReadVector(reader),
            NetGuid.Read(reader),
            NetGuid.Read(reader),
            NetGuid.Read(reader),
            PingWire.ReadTags(reader, tagCount));
    }
}
