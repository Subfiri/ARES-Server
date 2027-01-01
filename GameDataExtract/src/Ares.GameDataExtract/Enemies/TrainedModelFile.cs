using System.Buffers.Binary;
using System.Formats.Tar;
using System.Runtime.InteropServices;
using System.Text;
using Ares.GameDataExtract.Archives;

namespace Ares.GameDataExtract.Enemies;

/// <summary>
/// A trained neural network as the game stores it in an asset (<c>/Script/HiveML.MLModelData</c>): a tar archive with the
/// network's graph as text and a file for each of its tensors, then what the one who trained it wrote down about it.
/// </summary>
internal sealed class TrainedModelFile
{
    /// <summary>The script class of the assets.</summary>
    public const string ModelClass = "/Script/HiveML.MLModelData";

    private const string GraphFile = "graph.nnef";
    private const string TensorExtension = ".dat";
    private const int TensorHeader = 128;
    private const int MaxTensorRank = 8;
    private const int MaxNotes = 64;
    private const ushort TensorMagic = 0xEF4E;

    private readonly Dictionary<string, byte[]> _files;

    private TrainedModelFile(Dictionary<string, byte[]> files, string graph, IReadOnlyDictionary<string, string> notes)
    {
        _files = files;
        Graph = graph;
        Notes = notes;
    }

    /// <summary>The network's graph, as text.</summary>
    public string Graph { get; }

    /// <summary>What was written down about the network, by name.</summary>
    public IReadOnlyDictionary<string, string> Notes { get; }

    /// <summary>Reads a network.</summary>
    /// <param name="data">The asset's serialized bytes.</param>
    /// <returns>The network.</returns>
    /// <exception cref="InvalidDataException">The bytes are not a network, or one stored in another way.</exception>
    public static TrainedModelFile Read(byte[] data)
    {
        ByteReader reader = new(data);
        reader.Skip(sizeof(uint));
        int length = reader.ReadCount(data.Length);

        // A marker and a version.
        reader.Skip(2 * sizeof(uint));
        int start = reader.Position;
        reader.Skip(length);
        Dictionary<string, byte[]> files = Unpack(new MemoryStream(data, start, length, writable: false));
        string graph = files.TryGetValue(GraphFile, out byte[]? text) ? Encoding.UTF8.GetString(text) : throw new InvalidDataException($"The network has no {GraphFile}");

        // Who made it, with which version, a number, whose it is and a description.
        _ = reader.ReadString();
        _ = reader.ReadString();
        reader.Skip(sizeof(long));
        _ = reader.ReadString();
        _ = reader.ReadString();
        reader.Skip(sizeof(uint));
        Dictionary<string, string> notes = new(StringComparer.Ordinal);
        for (int left = reader.ReadCount(MaxNotes); left > 0; left--)
        {
            string name = reader.ReadString();
            notes[name] = reader.ReadString();
        }

        return new TrainedModelFile(files, graph, notes);
    }

    /// <summary>The numbers of a tensor.</summary>
    /// <param name="name">Its name in the graph.</param>
    /// <param name="shape">Its sizes; those of 1 are left out.</param>
    /// <returns>The numbers, the last size changing fastest.</returns>
    /// <exception cref="InvalidDataException">The network has no such tensor of 32-bit floats, or it has other sizes.</exception>
    public float[] Tensor(string name, params int[] shape)
    {
        if (!_files.TryGetValue(name + TensorExtension, out byte[]? data) || data.Length < TensorHeader || BinaryPrimitives.ReadUInt16LittleEndian(data) != TensorMagic)
        {
            throw new InvalidDataException($"The network has no tensor {name}");
        }

        ByteReader reader = new(data, sizeof(uint));
        int length = reader.ReadCount(data.Length - TensorHeader);
        int rank = reader.ReadCount(MaxTensorRank);
        List<int> sizes = [];
        for (int dimension = 0; dimension < MaxTensorRank; dimension++)
        {
            int size = reader.ReadInt32();
            if (dimension < rank && size != 1)
            {
                sizes.Add(size);
            }
        }

        int bits = reader.ReadInt32();
        int packed = reader.ReadInt32();
        int count = shape.Aggregate(1, static (count, size) => count * size);
        return bits == 8 * sizeof(float) && packed == 0 && shape.SequenceEqual(sizes) && length == count * sizeof(float)
            ? [.. MemoryMarshal.Cast<byte, float>(data.AsSpan(TensorHeader, length))]
            : throw new InvalidDataException($"The tensor {name} has the sizes {string.Join(" x ", sizes)} and {bits} bits, not {string.Join(" x ", shape)} and 32");
    }

    private static Dictionary<string, byte[]> Unpack(Stream stream)
    {
        Dictionary<string, byte[]> files = new(StringComparer.Ordinal);
        using TarReader tar = new(stream);
        while (tar.GetNextEntry() is { } entry)
        {
            if (entry.DataStream is not { } content)
            {
                continue;
            }

            byte[] file = new byte[content.Length];
            content.ReadExactly(file);
            files[entry.Name] = file;
        }

        return files;
    }
}
