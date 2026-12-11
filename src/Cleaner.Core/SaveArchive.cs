using System.Buffers.Binary;
using System.IO.Compression;
using System.IO.Hashing;
using System.Runtime.InteropServices;
using Keen.VRage.Library.Serialization;
using Keen.VRage.Library.Serialization.Binary;
using Keen.VRage.Library.Serialization.Binary.Archive;
using Keen.VRage.Library.Serialization.Binary.Reflection;
using Keen.VRage.Library.Serialization.Binary.TypeModel.Reflection;

namespace SentrysFirearms.Cleaner;

internal sealed class SaveArchive : IDisposable
{
    private const int HeaderSize = 192;
    private readonly byte[] original;
    private readonly SerializationContext context;
    private readonly BinaryArchiveParser parser;
    private readonly ArchiveHeader header;
    private readonly List<KeyValuePair<string, ChunkArchiveEntry>> named = [];
    private ReflectedTypeModel? typeModel;

    internal SaveArchive(string label, byte[] bytes)
    {
        GameInstallation.PrepareReader();
        original = bytes;
        context = new SerializationContext(new MemoryStream(bytes, writable: false), label);
        parser = new BinaryArchiveParser(context);
        try
        {
            header = parser.ReadHeader();
            if (header.HasChunkTable)
                parser.ReadChunkTable(in header, named);
        }
        catch
        {
            context.Dispose();
            throw;
        }
    }

    internal IEnumerable<KeyValuePair<string, ChunkArchiveEntry>> Chunks =>
        named.Prepend(KeyValuePair.Create("[Main]", header.MainChunk));

    internal byte[] Payload(string name, ChunkArchiveEntry chunk)
    {
        var buffer = new byte[checked((int)chunk.UncompressedSize)];
        parser.ReadChunk(in chunk, buffer, name);
        return buffer;
    }

    internal SerializedField Parse(string name, ChunkArchiveEntry chunk, byte[] payload)
    {
        typeModel ??= parser.ReadReflectionTypeTable(in header);
        var schema = typeModel.GetEntry(chunk.RootType)
            ?? throw new InvalidDataException($"Missing root type for {name}.");
        var result = new ReflectionBinaryParser(context, new VRageBinaryReader(payload), typeModel,
            schema, name, chunk.DeltaEncoded).Parse();
        return result;
    }

    internal byte[] Rebuild(IReadOnlyDictionary<string, byte[]> replacements)
    {
        using var output = new MemoryStream(original.Length);
        output.Write(new byte[HeaderSize]);
        var updated = header;
        updated.MainChunk = WriteChunk(output, "[Main]", header.MainChunk, replacements);
        var tableEntries = new List<ChunkArchiveEntry>(named.Count);
        foreach (var (name, entry) in named)
            tableEntries.Add(WriteChunk(output, name, entry, replacements));
        updated.BundleTable = CopyEntry(output, header.BundleTable);
        updated.TypeTable = CopyEntry(output, header.TypeTable);
        if (header.HasChunkTable)
        {
            var table = new ChunkArchiveEntry(header.ChunkTable, default, false);
            var tableBytes = Payload("[Chunk Table]", table);
            var reader = new VRageBinaryReader(tableBytes);
            foreach (var newEntry in tableEntries)
            {
                int position = reader.Position;
                reader.Read<ChunkArchiveEntry>();
                reader.ReadUtf16StringAsString();
                MemoryMarshal.Write(tableBytes.AsSpan(position), in newEntry);
            }
            updated.ChunkTable = WriteEntry(output, tableBytes, header.ChunkTable.CompressionType);
        }

        Span<byte> headerBytes = stackalloc byte[HeaderSize];
        updated.Checksum = 0;
        MemoryMarshal.Write(headerBytes, in updated);
        updated.Checksum = Checksum(headerBytes);
        MemoryMarshal.Write(headerBytes, in updated);
        output.Position = 0;
        output.Write(headerBytes);
        return output.ToArray();
    }

    private ChunkArchiveEntry WriteChunk(Stream output, string name, ChunkArchiveEntry entry,
        IReadOnlyDictionary<string, byte[]> replacements)
    {
        var rewritten = replacements.TryGetValue(name, out byte[]? payload)
            ? WriteEntry(output, payload, entry.CompressionType)
            : CopyEntry(output, entry.Entry);
        return new ChunkArchiveEntry(rewritten, entry.RootType, entry.DeltaEncoded);
    }

    private ArchiveEntry CopyEntry(Stream output, ArchiveEntry entry)
    {
        if (entry.Offset == 0)
            return entry;
        var stored = original.AsSpan(checked((int)entry.Offset), checked((int)entry.EntrySize));
        if (Checksum(stored) != entry.Checksum)
            throw new InvalidDataException("An archive entry checksum failed.");
        entry.Offset = output.Position;
        output.Write(stored);
        return entry;
    }

    private static ArchiveEntry WriteEntry(Stream output, byte[] payload, CompressionType compression)
    {
        using var buffer = new MemoryStream();
        if (compression == CompressionType.None)
            buffer.Write(payload);
        else
        {
            using Stream codec = compression switch
            {
                CompressionType.Brotli => new BrotliStream(buffer, CompressionLevel.Optimal, leaveOpen: true),
                CompressionType.ZLib => new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true),
                _ => throw new InvalidDataException($"Unsupported VRB compression {compression}.")
            };
            codec.Write(payload);
        }

        var encoded = buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length));
        var entry = new ArchiveEntry(output.Position, Checksum(encoded),
            encoded.Length, payload.Length, compression);
        output.Write(encoded);
        return entry;
    }

    private static ulong Checksum(ReadOnlySpan<byte> bytes) =>
        XxHash64.HashToUInt64(bytes, BinaryPrimitives.ReadUInt32LittleEndian("VR3B"u8));

    public void Dispose() => context.Dispose();
}
