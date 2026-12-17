using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace ProjectFree.TestSupport;

/// <summary>One synthetic entry used by tests to build a depot manifest without the Steam client.</summary>
public sealed record TestDepotEntry(
    string Path,
    byte[]? Content = null,
    uint Flags = 0,
    string? LinkTarget = null,
    long? SizeOverride = null,
    byte[]? HashOverride = null);

/// <summary>
/// Builds binary Steam depot manifest files (protobuf sections, optionally ZIP-wrapped)
/// so parsers and verifiers can be tested with synthetic data and no Steam client.
/// </summary>
public static class TestDepotManifestBuilder
{
    public const uint PayloadMagic = 0x71F617D0;
    public const uint MetadataMagic = 0x1F4812BE;
    public const uint SignatureMagic = 0x1B81B817;
    public const uint EndMagic = 0x32C415AB;
    public const uint LegacyMagic = 0x16349781;

    public static byte[] Build(
        uint depotId,
        ulong manifestId,
        IReadOnlyList<TestDepotEntry> entries,
        bool encrypted = false,
        bool compressToZip = false,
        uint? metadataDepotId = null,
        ulong? metadataManifestId = null)
    {
        var payload = BuildPayload(entries);
        var metadata = BuildMetadata(metadataDepotId ?? depotId, metadataManifestId ?? manifestId, encrypted);

        using var output = new MemoryStream();
        WriteSection(output, PayloadMagic, payload);
        WriteSection(output, MetadataMagic, metadata);
        WriteSection(output, SignatureMagic, []);
        WriteUInt32(output, EndMagic);

        var raw = output.ToArray();
        return compressToZip ? Zip(raw) : raw;
    }

    public static byte[] BuildPayload(IReadOnlyList<TestDepotEntry> entries)
    {
        using var payload = new MemoryStream();
        foreach (var entry in entries)
        {
            using var mapping = new MemoryStream();
            WriteStringField(mapping, 1, entry.Path);
            WriteVarintField(mapping, 2, (ulong)(entry.SizeOverride ?? entry.Content?.Length ?? 0));
            if (entry.Flags != 0)
            {
                WriteVarintField(mapping, 3, entry.Flags);
            }

            var hash = entry.HashOverride ?? (entry.Content is not null ? SHA1.HashData(entry.Content) : null);
            if (hash is not null)
            {
                WriteBytesField(mapping, 5, hash);
            }

            if (entry.LinkTarget is not null)
            {
                WriteStringField(mapping, 7, entry.LinkTarget);
            }

            WriteBytesField(payload, 1, mapping.ToArray());
        }

        return payload.ToArray();
    }

    public static byte[] BuildMetadata(uint depotId, ulong manifestId, bool encrypted)
    {
        using var metadata = new MemoryStream();
        WriteVarintField(metadata, 1, depotId);
        WriteVarintField(metadata, 2, manifestId);
        WriteVarintField(metadata, 3, 1_700_000_000);
        WriteVarintField(metadata, 4, encrypted ? 1UL : 0UL);
        return metadata.ToArray();
    }

    public static void WriteSection(Stream output, uint magic, ReadOnlySpan<byte> body)
    {
        WriteUInt32(output, magic);
        WriteUInt32(output, (uint)body.Length);
        output.Write(body);
    }

    public static void WriteUInt32(Stream output, uint value)
    {
        Span<byte> buffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        output.Write(buffer);
    }

    public static byte[] Zip(byte[] content, string entryName = "z")
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
            using var entryStream = entry.Open();
            entryStream.Write(content);
        }

        return output.ToArray();
    }

    private static void WriteVarintField(Stream output, int fieldNumber, ulong value)
    {
        WriteVarint(output, (ulong)((fieldNumber << 3) | 0));
        WriteVarint(output, value);
    }

    private static void WriteBytesField(Stream output, int fieldNumber, ReadOnlySpan<byte> value)
    {
        WriteVarint(output, (ulong)((fieldNumber << 3) | 2));
        WriteVarint(output, (ulong)value.Length);
        output.Write(value);
    }

    private static void WriteStringField(Stream output, int fieldNumber, string value)
    {
        WriteBytesField(output, fieldNumber, Encoding.UTF8.GetBytes(value));
    }

    private static void WriteVarint(Stream output, ulong value)
    {
        while (value >= 0x80)
        {
            output.WriteByte((byte)((value & 0x7F) | 0x80));
            value >>= 7;
        }

        output.WriteByte((byte)value);
    }
}
