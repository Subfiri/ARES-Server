using System.Text.RegularExpressions;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Core.Serialization;
using Ares.Structs.Net.Control;
using Ares.Structs.Net.GameplayTags;

namespace Ares.Structs.Net.Replication;

/// <summary>
/// Property values shared by property layouts and network function parameters. Values are typed by
/// property kind: <see cref="bool"/>; <see cref="float"/>, <see cref="double"/>, <see cref="int"/>,
/// <see cref="uint"/>, <see cref="long"/>, <see cref="ulong"/>, <see cref="sbyte"/>, <see cref="short"/>, <see cref="ushort"/>
/// for numbers; <see cref="ulong"/> for bytes, enums, objects and classes (object and class ids must be
/// mapped); <see cref="string"/>, also for the object path of a soft reference; <see cref="NetworkName"/>; <see cref="LocalizedText"/> for texts; <see cref="Vector3D"/>; <see cref="Rotator"/>;
/// <see cref="Quaternion"/>; <see cref="GameplayTag"/>; <see cref="GameplayTagContainer"/>; <see cref="PredictionKey"/>; <see cref="UniqueNetId"/>; <see cref="LevelVisibility"/>;
/// <see cref="VisibilityTransaction"/>; <see cref="PackedMovementBits"/>; <see cref="TenancyUserId"/>;
/// <see cref="CompactPlayerProfile"/>; <see cref="RepMovement"/>; <see cref="ReplicatedTransform"/>; <see cref="ComponentOrStyle"/>; <see cref="DateTime"/>; and lists of level visibilities, tenancy ids, profiles, 64-bit integers or objects.
/// </summary>
public sealed partial class ValueCodec
{
    /// <summary>Level visibility report struct.</summary>
    public const string LevelVisibilityStruct = "/Script/Engine.UpdateLevelVisibilityLevelInfo";

    /// <summary>Level visibility transaction struct.</summary>
    public const string VisibilityTransactionStruct = "/Script/Engine.NetLevelVisibilityTransactionId";

    /// <summary>Vector struct.</summary>
    public const string VectorStruct = "/Script/CoreUObject.Vector";

    /// <summary>Rotation struct, replicated in 65536ths of a turn.</summary>
    public const string RotatorStruct = "/Script/CoreUObject.Rotator";

    /// <summary>Rotation quaternion struct, replicated as the first three components of the unit quaternion whose last one is not negative.</summary>
    public const string QuaternionStruct = "/Script/CoreUObject.Quat";

    /// <summary>Gameplay tag struct.</summary>
    public const string GameplayTagStruct = "/Script/GameplayTags.GameplayTag";

    /// <summary>Gameplay tag container struct.</summary>
    public const string GameplayTagContainerStruct = "/Script/GameplayTags.GameplayTagContainer";

    /// <summary>Player unique id struct.</summary>
    public const string UniqueNetIdStruct = "/Script/Engine.UniqueNetIdRepl";

    /// <summary>Tenancy user id struct path.</summary>
    public const string TenancyUserIdStruct = "/Script/EmbarkCore.TenancyUserId";

    /// <summary>Compact player profile struct path.</summary>
    public const string CompactPlayerProfileStruct = "/Script/EmbarkGameplay.CompactPlayerProfile";

    /// <summary>Vector quantized to whole units.</summary>
    public const string QuantizedVectorStruct = "/Script/Engine.Vector_NetQuantize";

    /// <summary>Vector quantized to hundredths.</summary>
    public const string QuantizedVector100Struct = "/Script/Engine.Vector_NetQuantize100";

    /// <summary>A component of an actor, or a style.</summary>
    public const string ComponentOrStyleStruct = "/Script/EmbarkConstructable.ComponentOrStyle";

    /// <summary>An actor's replicated movement.</summary>
    public const string RepMovementStruct = "/Script/Engine.RepMovement";

    /// <summary>The place of an actor clients move smoothly themselves (<see cref="ReplicatedTransform"/>).</summary>
    public const string ReplicatedTransformStruct = "/Script/EmbarkGameplay.ReplicatedTransform";

    /// <summary>Hit result struct (<see cref="HitResult"/>).</summary>
    public const string HitResultStruct = "/Script/Engine.HitResult";

    /// <summary>A date and time, replicated as its ticks (100 ns since 0001-01-01, the same count as <see cref="DateTime.Ticks"/>).</summary>
    public const string DateTimeStruct = "/Script/CoreUObject.DateTime";

    /// <summary>A gameplay ability prediction key (<see cref="PredictionKey"/>).</summary>
    public const string PredictionKeyStruct = "/Script/GameplayAbilities.PredictionKey";

    /// <summary>Character movement RPC bit containers.</summary>
    public static IReadOnlySet<string> MovementStructs { get; } =
        new HashSet<string>(StringComparer.Ordinal) { "/Script/Engine.CharacterServerMovePackedBits", "/Script/Engine.CharacterMoveResponsePackedBits" };

    private const string ObjectClass = "/Script/CoreUObject.Object";
    private const string SceneComponentClass = "/Script/Engine.SceneComponent";
    private const string ActorClass = "/Script/Engine.Actor";
    private const int MaxTagLength = 1024;
    private const double UnitTolerance = 1e-6;

    /// <summary>Most elements of an array value.</summary>
    internal const int MaxArrayElements = 128;

    private readonly Dictionary<string, ulong> _enumMaxima;
    private readonly Dictionary<ulong, string> _mappedObjects;
    private readonly Dictionary<ulong, string> _mappedClasses;

    /// <summary>Creates a codec.</summary>
    /// <param name="catalog">Replication schemas.</param>
    /// <param name="enums">Enums whose wire width is known.</param>
    /// <param name="mappedObjects">
    /// Object ids the client knows, with their classes: classes with a replication schema, or classes known by
    /// ancestry (such as data assets).
    /// </param>
    /// <param name="mappedClasses">Class ids (static) the client knows, with the class they name.</param>
    public ValueCodec(
        ReplicationCatalog catalog,
        IEnumerable<EnumDefinition> enums,
        IReadOnlyDictionary<ulong, string>? mappedObjects = null,
        IReadOnlyDictionary<ulong, string>? mappedClasses = null)
    {
        ArgumentNullException.ThrowIfNull(enums);
        Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _enumMaxima = new Dictionary<string, ulong>(StringComparer.Ordinal);
        foreach (EnumDefinition definition in enums)
        {
            _enumMaxima[definition.Path] = (ulong)definition.MaxValue;
        }

        _mappedClasses = new Dictionary<ulong, string>(mappedClasses ?? new Dictionary<ulong, string>());
        foreach ((ulong guid, string path) in _mappedClasses)
        {
            if (guid < 3 || !NetGuid.IsStatic(guid) || !catalog.IsA(path, ObjectClass))
            {
                throw new InvalidPacketException("Invalid mapped class");
            }
        }

        _mappedObjects = CheckedObjects(mappedObjects);
    }

    // The same schemas, enums and classes for a client that knows other objects.
    private ValueCodec(ValueCodec other, IReadOnlyDictionary<ulong, string> mappedObjects)
    {
        Catalog = other.Catalog;
        _enumMaxima = other._enumMaxima;
        _mappedClasses = other._mappedClasses;
        _mappedObjects = CheckedObjects(mappedObjects);
    }

    /// <summary>The replication schemas.</summary>
    public ReplicationCatalog Catalog { get; }

    /// <summary>This codec for other mapped objects; it shares the schemas, the enums and the mapped classes.</summary>
    /// <param name="mappedObjects">Object ids the client knows, with their classes.</param>
    /// <returns>The codec.</returns>
    public ValueCodec WithObjects(IReadOnlyDictionary<ulong, string> mappedObjects)
    {
        ArgumentNullException.ThrowIfNull(mappedObjects);
        return new ValueCodec(this, mappedObjects);
    }

    private Dictionary<ulong, string> CheckedObjects(IReadOnlyDictionary<ulong, string>? mappedObjects)
    {
        Dictionary<ulong, string> objects = new(mappedObjects?.Count ?? 0);
        foreach ((ulong guid, string path) in mappedObjects ?? new Dictionary<ulong, string>())
        {
            if (_mappedClasses.ContainsKey(guid))
            {
                throw new InvalidPacketException("Class and object ids cannot overlap");
            }

            if (guid < 2 || (!Catalog.Classes.ContainsKey(path) && !Catalog.ReferenceClasses.ContainsKey(path)))
            {
                throw new InvalidPacketException("Invalid mapped object");
            }

            objects[guid] = path;
        }

        return objects;
    }

    /// <summary>Writes a value of a property.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="property">The property.</param>
    /// <param name="value">The value, typed as described on the class.</param>
    public void Write(BitWriter writer, PropertyDefinition property, object? value)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(property);
        switch (property.Kind)
        {
            case PropertyKind.StructProperty when property.TypePath == ComponentOrStyleStruct:
                ComponentOrStyle reference = value as ComponentOrStyle ?? throw Invalid();
                CheckObject(reference.Component, reference.IsStyle ? ActorClass : SceneComponentClass);
                reference.Write(writer);
                return;
            case PropertyKind.StructProperty:
                WriteStruct(writer, property, value);
                return;
            case PropertyKind.ArrayProperty when IsSupportedArray(property):
                IReadOnlyList<object?> reports = value as IReadOnlyList<object?> ?? throw Invalid();
                if (reports.Count > MaxArrayElements)
                {
                    throw new InvalidPacketException("Too many array elements");
                }

                writer.WriteBits((uint)reports.Count, 16);
                foreach (object? report in reports)
                {
                    Write(writer, Catalog.Property(property.Inner!), report);
                }

                return;
            case PropertyKind.BoolProperty:
                writer.WriteBit(value as bool? ?? throw Invalid());
                return;
            case PropertyKind.ObjectProperty or PropertyKind.WeakObjectProperty:
                ulong objectGuid = value as ulong? ?? throw Invalid();
                CheckObject(objectGuid, property.TypePath!);
                NetGuid.Write(writer, objectGuid);
                return;
            case PropertyKind.ClassProperty:
                ulong classGuid = value as ulong? ?? throw Invalid();
                CheckClass(classGuid, property);
                NetGuid.Write(writer, classGuid);
                return;
            case PropertyKind.ByteProperty or PropertyKind.EnumProperty:
                (int width, ulong maximum) = EnumRange(property);
                ulong number = value as ulong? ?? throw Invalid();
                writer.WriteBits(number <= maximum ? number : throw Invalid(), width);
                return;
            case PropertyKind.StrProperty:
                writer.WriteString(value as string ?? throw Invalid());
                return;
            case PropertyKind.SoftObjectProperty:
                // The clear bit would be for an object without a lasting name, sent by its id.
                writer.WriteBit(true);
                writer.WriteString(value as string ?? throw Invalid());
                return;
            case PropertyKind.NameProperty:
                (value as NetworkName ?? throw Invalid()).Write(writer);
                return;
            case PropertyKind.TextProperty:
                (value as LocalizedText ?? throw Invalid()).Write(writer);
                return;
            default:
                WriteNumber(writer, property.Kind, value);
                return;
        }
    }

    /// <summary>Reads a value of a property.</summary>
    /// <param name="reader">Source.</param>
    /// <param name="property">The property.</param>
    /// <returns>The value, typed as described on the class.</returns>
    public object Read(BitReader reader, PropertyDefinition property)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(property);
        switch (property.Kind)
        {
            case PropertyKind.StructProperty when property.TypePath == ComponentOrStyleStruct:
                return ComponentOrStyle.Read(reader);
            case PropertyKind.StructProperty:
                return ReadStruct(reader, property);
            case PropertyKind.ArrayProperty when IsSupportedArray(property):
                int count = (int)reader.ReadBits(16);
                if (count > MaxArrayElements)
                {
                    throw new InvalidPacketException("Too many array elements");
                }

                PropertyDefinition inner = Catalog.Property(property.Inner!);
                object[] reports = new object[count];
                for (int index = 0; index < count; index++)
                {
                    reports[index] = Read(reader, inner);
                }

                return reports;
            case PropertyKind.BoolProperty:
                return reader.ReadBit();
            case PropertyKind.ObjectProperty or PropertyKind.WeakObjectProperty:
                ulong guid = NetGuid.Read(reader);
                CheckObject(guid, property.TypePath!);
                return guid;
            case PropertyKind.ClassProperty:
                ulong classGuid = NetGuid.Read(reader);
                CheckClass(classGuid, property);
                return classGuid;
            case PropertyKind.ByteProperty or PropertyKind.EnumProperty:
                (int width, ulong maximum) = EnumRange(property);
                ulong number = reader.ReadBits(width);
                return number <= maximum ? number : throw new InvalidPacketException("Enum value out of range");
            case PropertyKind.StrProperty:
                return reader.ReadString();
            case PropertyKind.SoftObjectProperty:
                return reader.ReadBit() ? reader.ReadString() : throw new InvalidPacketException("Unsupported form of a soft reference");
            case PropertyKind.NameProperty:
                return NetworkName.Read(reader);
            case PropertyKind.TextProperty:
                return LocalizedText.Read(reader);
            default:
                return ReadNumber(reader, property.Kind);
        }
    }

    private static void WriteStruct(BitWriter writer, PropertyDefinition property, object? value)
    {
        switch (property.TypePath)
        {
            case VisibilityTransactionStruct:
                (value as VisibilityTransaction ?? throw Invalid()).Write(writer);
                return;
            case LevelVisibilityStruct:
                (value as LevelVisibility ?? throw Invalid()).Write(writer);
                return;
            case VectorStruct:
                WriteDoubles(writer, value as Vector3D? ?? throw Invalid());
                return;
            case RotatorStruct:
                Rotator rotation = value as Rotator? ?? throw Invalid();
                CompressedRotator.Write(writer, double.IsFinite(rotation.Pitch + rotation.Yaw + rotation.Roll) ? rotation : throw Invalid());
                return;
            case QuaternionStruct:
                Quaternion turn = value as Quaternion? ?? throw Invalid();
                if (Math.Abs((turn.X * turn.X) + (turn.Y * turn.Y) + (turn.Z * turn.Z) + (turn.W * turn.W) - 1) > UnitTolerance)
                {
                    throw Invalid();
                }

                WriteDoubles(writer, turn.W < 0 ? new Vector3D(-turn.X, -turn.Y, -turn.Z) : new Vector3D(turn.X, turn.Y, turn.Z));
                return;
            case QuantizedVectorStruct:
                QuantizedVector.Write(writer, value as Vector3D? ?? throw Invalid(), QuantizedVector.Whole);
                return;
            case QuantizedVector100Struct:
                QuantizedVector.Write(writer, value as Vector3D? ?? throw Invalid(), QuantizedVector.Hundredths);
                return;
            case GameplayTagStruct:
                WriteTag(writer, value as GameplayTag ?? throw Invalid());
                return;
            case GameplayTagContainerStruct:
                WriteTags(writer, value as GameplayTagContainer ?? throw Invalid());
                return;
            case TenancyUserIdStruct:
                (value as TenancyUserId ?? throw Invalid()).Write(writer);
                return;
            case CompactPlayerProfileStruct:
                (value as CompactPlayerProfile ?? throw Invalid()).Write(writer);
                return;
            case UniqueNetIdStruct:
                (value as UniqueNetId ?? throw Invalid()).Write(writer);
                return;
            case HitResultStruct:
                (value as HitResult ?? throw Invalid()).Write(writer);
                return;
            case RepMovementStruct:
                (value as RepMovement ?? throw Invalid()).Write(writer);
                return;
            case ReplicatedTransformStruct:
                (value as ReplicatedTransform ?? throw Invalid()).Write(writer);
                return;
            case DateTimeStruct:
                writer.WriteBits(unchecked((ulong)(value as DateTime? ?? throw Invalid()).Ticks), 64);
                return;
            case PredictionKeyStruct:
                (value as PredictionKey ?? throw Invalid()).Write(writer);
                return;
            case { } path when MovementStructs.Contains(path):
                (value as PackedMovementBits ?? throw Invalid()).Write(writer);
                return;
            default:
                throw new InvalidPacketException("Struct needs a serializer that is not implemented");
        }
    }

    private static object ReadStruct(BitReader reader, PropertyDefinition property)
    {
        switch (property.TypePath)
        {
            case VisibilityTransactionStruct:
                return VisibilityTransaction.Read(reader);
            case LevelVisibilityStruct:
                return LevelVisibility.Read(reader);
            case VectorStruct:
                return new Vector3D(ReadDouble(reader), ReadDouble(reader), ReadDouble(reader));
            case RotatorStruct:
                return CompressedRotator.Read(reader);
            case QuaternionStruct:
                (double x, double y, double z) = (ReadDouble(reader), ReadDouble(reader), ReadDouble(reader));
                double rest = 1 - ((x * x) + (y * y) + (z * z));
                return rest >= -UnitTolerance ? new Quaternion(x, y, z, Math.Sqrt(Math.Max(rest, 0))) : throw new InvalidPacketException("Quaternion is not a rotation");
            case QuantizedVectorStruct:
                return QuantizedVector.Read(reader, QuantizedVector.Whole);
            case QuantizedVector100Struct:
                return QuantizedVector.Read(reader, QuantizedVector.Hundredths);
            case GameplayTagStruct:
                return ReadTag(reader);
            case GameplayTagContainerStruct:
                return ReadTags(reader);
            case TenancyUserIdStruct:
                return TenancyUserId.Read(reader);
            case CompactPlayerProfileStruct:
                return CompactPlayerProfile.Read(reader);
            case UniqueNetIdStruct:
                return UniqueNetId.Read(reader);
            case HitResultStruct:
                return HitResult.Read(reader);
            case RepMovementStruct:
                return RepMovement.Read(reader);
            case ReplicatedTransformStruct:
                return ReplicatedTransform.Read(reader);
            case DateTimeStruct:
                long ticks = unchecked((long)reader.ReadBits(64));
                return ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks ? new DateTime(ticks, DateTimeKind.Utc) : throw new InvalidPacketException("Date out of range");
            case PredictionKeyStruct:
                return PredictionKey.Read(reader);
            case { } path when MovementStructs.Contains(path):
                return PackedMovementBits.Read(reader);
            default:
                throw new InvalidPacketException("Struct needs a serializer that is not implemented");
        }
    }

    private static void WriteDoubles(BitWriter writer, Vector3D vector)
    {
        foreach (double component in (ReadOnlySpan<double>)[vector.X, vector.Y, vector.Z])
        {
            writer.WriteBits(BitConverter.DoubleToUInt64Bits(double.IsFinite(component) ? component : throw Invalid()), 64);
        }
    }

    private static void WriteNumber(BitWriter writer, PropertyKind kind, object? value)
    {
        switch (kind, value)
        {
            case (PropertyKind.FloatProperty, float number) when float.IsFinite(number):
                writer.WriteBits(BitConverter.SingleToUInt32Bits(number), 32);
                return;
            case (PropertyKind.DoubleProperty, double number) when double.IsFinite(number):
                writer.WriteBits(BitConverter.DoubleToUInt64Bits(number), 64);
                return;
            case (PropertyKind.IntProperty, int number):
                writer.WriteBits((uint)number, 32);
                return;
            case (PropertyKind.UInt32Property, uint number):
                writer.WriteBits(number, 32);
                return;
            case (PropertyKind.Int64Property, long number):
                writer.WriteBits((ulong)number, 64);
                return;
            case (PropertyKind.UInt64Property, ulong number):
                writer.WriteBits(number, 64);
                return;
            case (PropertyKind.Int8Property, sbyte number):
                writer.WriteBits((byte)number, 8);
                return;
            case (PropertyKind.Int16Property, short number):
                writer.WriteBits((ushort)number, 16);
                return;
            case (PropertyKind.UInt16Property, ushort number):
                writer.WriteBits(number, 16);
                return;
            default:
                throw new InvalidPacketException("Value does not match its property kind, or the kind needs a serializer that is not implemented");
        }
    }

    private static object ReadNumber(BitReader reader, PropertyKind kind)
    {
        switch (kind)
        {
            case PropertyKind.FloatProperty:
                float single = BitConverter.UInt32BitsToSingle((uint)reader.ReadBits(32));
                return float.IsFinite(single) ? single : throw new InvalidPacketException("Non-finite number");
            case PropertyKind.DoubleProperty:
                return ReadDouble(reader);
            case PropertyKind.IntProperty:
                return (int)(uint)reader.ReadBits(32);
            case PropertyKind.UInt32Property:
                return (uint)reader.ReadBits(32);
            case PropertyKind.Int64Property:
                return (long)reader.ReadBits(64);
            case PropertyKind.UInt64Property:
                return reader.ReadBits(64);
            case PropertyKind.Int8Property:
                return (sbyte)(byte)reader.ReadBits(8);
            case PropertyKind.Int16Property:
                return (short)(ushort)reader.ReadBits(16);
            case PropertyKind.UInt16Property:
                return (ushort)reader.ReadBits(16);
            default:
                throw new InvalidPacketException("Property kind needs a serializer that is not implemented");
        }
    }

    private static double ReadDouble(BitReader reader)
    {
        double value = BitConverter.UInt64BitsToDouble(reader.ReadBits(64));
        return double.IsFinite(value) ? value : throw new InvalidPacketException("Non-finite number");
    }

    /// <summary>Whether an array property's elements have a value of their own here, some structs' among them.</summary>
    /// <param name="property">The array property.</param>
    /// <returns>True when the codec writes and reads the array.</returns>
    internal bool IsSupportedArray(PropertyDefinition property) =>
        property.Inner is { } inner && (Catalog.Property(inner).TypePath is LevelVisibilityStruct or TenancyUserIdStruct or CompactPlayerProfileStruct or UniqueNetIdStruct
            || Catalog.Property(inner).Kind is PropertyKind.IntProperty or PropertyKind.Int64Property or PropertyKind.ObjectProperty);

    private (int Width, ulong Maximum) EnumRange(PropertyDefinition property)
    {
        if (property.TypePath is null && property.Kind == PropertyKind.ByteProperty)
        {
            return (8, byte.MaxValue);
        }

        if (property.TypePath is null || !_enumMaxima.TryGetValue(property.TypePath, out ulong maximum))
        {
            throw new InvalidPacketException("Enum width is not known");
        }

        int storage = property.Kind == PropertyKind.EnumProperty ? StorageBits(Catalog.Property(property.Underlying!).Kind) : 8;
        int width = Math.Min(64 - System.Numerics.BitOperations.LeadingZeroCount(maximum), storage);
        return (width, Math.Min(maximum, width == 64 ? ulong.MaxValue : (1UL << width) - 1));
    }

    private static int StorageBits(PropertyKind kind) => kind switch
    {
        PropertyKind.ByteProperty or PropertyKind.Int8Property => 8,
        PropertyKind.UInt16Property or PropertyKind.Int16Property => 16,
        PropertyKind.IntProperty or PropertyKind.UInt32Property => 32,
        _ => 64,
    };

    private void CheckObject(ulong guid, string expected)
    {
        if (guid == 1)
        {
            throw new InvalidPacketException("Invalid object id");
        }

        if (guid != 0 && (!_mappedObjects.TryGetValue(guid, out string? path) || !Catalog.IsA(path, expected)))
        {
            throw new InvalidPacketException("Unmapped object, or one of the wrong class");
        }
    }

    private void CheckClass(ulong guid, PropertyDefinition property)
    {
        if (guid == 1)
        {
            throw new InvalidPacketException("Invalid class id");
        }

        if (guid != 0 && (property.MetaClassPath is not { } expected || !_mappedClasses.TryGetValue(guid, out string? path) || !Catalog.IsA(path, expected)))
        {
            throw new InvalidPacketException("Unmapped class, or one of the wrong kind");
        }
    }

    private static void WriteTag(BitWriter writer, GameplayTag value)
    {
        string tag = value.Name;
        CheckTag(tag.Equals("none", StringComparison.OrdinalIgnoreCase) ? "!" : tag);
        writer.WriteBits(0, 2);
        new NetworkName(tag.Length == 0 ? "None" : tag, 0).Write(writer);
    }

    private static GameplayTag ReadTag(BitReader reader)
    {
        if (reader.ReadBits(2) != 0)
        {
            throw new InvalidPacketException("Compressed or dynamic gameplay tags are not supported");
        }

        NetworkName name = NetworkName.Read(reader);
        if (name.Number != 0)
        {
            throw new InvalidPacketException("Numbered gameplay tag names are not supported");
        }

        string tag = name.Text.Equals("none", StringComparison.OrdinalIgnoreCase) ? "" : name.Text;
        CheckTag(tag);
        return new GameplayTag(tag);
    }

    // A bit says that the container is empty; the number of its tags and the tags follow otherwise.
    private static void WriteTags(BitWriter writer, GameplayTagContainer value)
    {
        int count = value.Tags.Count <= GameplayTagContainer.MaxTags ? value.Tags.Count : throw Invalid();
        writer.WriteBit(count == 0);
        if (count == 0)
        {
            return;
        }

        writer.WriteBits((ulong)count, GameplayTagContainer.CountBits);
        foreach (GameplayTag tag in value.Tags)
        {
            WriteTag(writer, tag);
        }
    }

    private static GameplayTagContainer ReadTags(BitReader reader)
    {
        GameplayTag[] tags = reader.ReadBit() ? [] : new GameplayTag[(int)reader.ReadBits(GameplayTagContainer.CountBits)];
        for (int index = 0; index < tags.Length; index++)
        {
            tags[index] = ReadTag(reader);
        }

        return new GameplayTagContainer(tags);
    }

    private static void CheckTag(string tag)
    {
        if (tag.Length > MaxTagLength || (tag.Length != 0 && !TagPattern().IsMatch(tag)))
        {
            throw new InvalidPacketException("Invalid gameplay tag");
        }
    }

    private static InvalidPacketException Invalid() => new("Value does not match its property");

    [GeneratedRegex("^[A-Za-z_][A-Za-z_0-9]*(?:\\.[A-Za-z_][A-Za-z_0-9]*)*$")]
    private static partial Regex TagPattern();
}
