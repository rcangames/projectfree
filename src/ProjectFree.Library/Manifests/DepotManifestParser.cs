using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace ProjectFree.Library.Manifests;

/// <summary>Why a depot manifest file could not be parsed.</summary>
public enum DepotManifestParseError
{
    None,
    UnsupportedFormat,
    InvalidFormat
}

/// <summary>One entry from the file list of a depot manifest. Paths are relative to the install folder.</summary>
public sealed record DepotManifestFile(
    string RelativePath,
    long SizeBytes,
    uint Flags,
    byte[]? Sha1,
    string? LinkTarget)
{
    public const uint DirectoryFlag = 64;
    public const uint SymlinkFlag = 512;

    public bool IsDirectory => (Flags & DirectoryFlag) != 0;

    public bool IsSymlink => (Flags & SymlinkFlag) != 0 || !string.IsNullOrEmpty(LinkTarget);
}

/// <summary>File list read from one Steam depot manifest file. All values come from untrusted local files.</summary>
public sealed record DepotManifest(
    uint DepotId,
    ulong ManifestId,
    bool FilenamesEncrypted,
    IReadOnlyList<DepotManifestFile> Files);

/// <summary>
/// Parses the current Steam depot manifest container: a run of little-endian sections
/// (payload, metadata, signature, end marker) with protobuf bodies, optionally wrapped in ZIP.
/// The parser never writes files, never extracts ZIP entries to disk, never follows links and
/// rejects unsafe relative paths. Legacy Steam3 binary manifests and encrypted file names are
/// reported as unsupported/unverifiable; no depot key is ever requested.
/// </summary>
public static class DepotManifestParser
{
    public const int MaxManifestBytes = 16 * 1024 * 1024;
    public const int MaxUncompressedBytes = 64 * 1024 * 1024;
    public const int MaxFilesPerManifest = 200_000;
    public const int MaxPathLength = 1024;
    public const int MaxPathSegmentLength = 255;
    public const int MaxLinkTargetLength = 1024;

    private const uint LegacyMagic = 0x16349781;
    private const uint PayloadMagic = 0x71F617D0;
    private const uint MetadataMagic = 0x1F4812BE;
    private const uint SignatureMagic = 0x1B81B817;
    private const uint EndMagic = 0x32C415AB;
    private const uint ZipLocalHeaderMagic = 0x04034B50;
    private const int Sha1Length = 20;
    private const string InvalidPathCharacters = "<>:\"|?*";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static bool TryParse(
        byte[] data,
        uint expectedDepotId,
        ulong expectedManifestId,
        out DepotManifest? manifest,
        out DepotManifestParseError error,
        out string? detail)
    {
        manifest = null;
        error = DepotManifestParseError.None;
        detail = null;

        if (data is null || data.Length == 0)
        {
            return Fail(DepotManifestParseError.InvalidFormat, "The depot manifest is empty.", out error, out detail);
        }

        if (data.Length > MaxManifestBytes)
        {
            return Fail(DepotManifestParseError.InvalidFormat, "The depot manifest is larger than the allowed size.", out error, out detail);
        }

        if (expectedDepotId == 0 || expectedManifestId == 0)
        {
            return Fail(DepotManifestParseError.InvalidFormat, "The expected depot or manifest ID is zero.", out error, out detail);
        }

        if (data.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(data) == ZipLocalHeaderMagic)
        {
            if (!TryUnwrapZip(data, out var unwrapped, out var zipError))
            {
                return Fail(DepotManifestParseError.InvalidFormat, zipError, out error, out detail);
            }

            data = unwrapped;
        }

        if (!TryReadSections(
                data,
                out var payloadBody,
                out var metadataBody,
                out var sectionError,
                out var sectionUnsupported))
        {
            return Fail(
                sectionUnsupported ? DepotManifestParseError.UnsupportedFormat : DepotManifestParseError.InvalidFormat,
                sectionError,
                out error,
                out detail);
        }

        if (!TryParseMetadata(metadataBody, out var depotId, out var manifestId, out var encrypted, out var metadataError))
        {
            return Fail(DepotManifestParseError.InvalidFormat, metadataError, out error, out detail);
        }

        if (depotId != expectedDepotId || manifestId != expectedManifestId)
        {
            return Fail(DepotManifestParseError.InvalidFormat, "The depot or manifest ID in the manifest does not match the file name.", out error, out detail);
        }

        if (encrypted)
        {
            manifest = new DepotManifest(depotId, manifestId, true, []);
            return true;
        }

        if (!TryParsePayload(payloadBody, out var files, out var payloadError))
        {
            return Fail(DepotManifestParseError.InvalidFormat, payloadError, out error, out detail);
        }

        manifest = new DepotManifest(depotId, manifestId, false, files);
        return true;
    }

    private static bool Fail(
        DepotManifestParseError parseError,
        string? message,
        out DepotManifestParseError error,
        out string? detail)
    {
        error = parseError;
        detail = message ?? "The depot manifest is invalid.";
        return false;
    }

    private static bool TryUnwrapZip(byte[] data, out byte[] unwrapped, out string? error)
    {
        unwrapped = [];
        error = null;

        try
        {
            using var archive = new ZipArchive(new MemoryStream(data, writable: false), ZipArchiveMode.Read, leaveOpen: false);
            ZipArchiveEntry? entry = null;
            foreach (var candidate in archive.Entries)
            {
                if (entry is not null)
                {
                    error = "The ZIP-wrapped depot manifest contains more than one entry.";
                    return false;
                }

                entry = candidate;
            }

            if (entry is null || entry.Length < 0 || entry.Length > MaxUncompressedBytes)
            {
                error = "The ZIP-wrapped depot manifest has an invalid entry size.";
                return false;
            }

            using var stream = entry.Open();
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + read > MaxUncompressedBytes)
                {
                    error = "The ZIP-wrapped depot manifest is larger than the allowed size.";
                    return false;
                }

                output.Write(buffer, 0, read);
            }

            unwrapped = output.ToArray();
            return unwrapped.Length > 0;
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or NotSupportedException)
        {
            error = "The ZIP-wrapped depot manifest is invalid.";
            return false;
        }
    }

    private static bool TryReadSections(
        byte[] data,
        out ReadOnlyMemory<byte> payloadBody,
        out ReadOnlyMemory<byte> metadataBody,
        out string? error,
        out bool unsupported)
    {
        payloadBody = default;
        metadataBody = default;
        error = null;
        unsupported = false;

        var offset = 0;
        var hasPayload = false;
        var hasMetadata = false;
        var sawEnd = false;

        while (offset < data.Length)
        {
            if (data.Length - offset < 4)
            {
                error = "A depot manifest section header is truncated.";
                return false;
            }

            var magic = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4));
            offset += 4;

            if (magic == EndMagic)
            {
                sawEnd = true;
                break;
            }

            if (magic == LegacyMagic)
            {
                unsupported = true;
                error = "The legacy binary depot manifest format is not supported.";
                return false;
            }

            if (magic is not (PayloadMagic or MetadataMagic or SignatureMagic))
            {
                error = "The depot manifest contains an unknown section header.";
                return false;
            }

            if (data.Length - offset < 4)
            {
                error = "A depot manifest section length is truncated.";
                return false;
            }

            var length = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4));
            offset += 4;
            if (length > MaxUncompressedBytes || length > (uint)(data.Length - offset))
            {
                error = "A depot manifest section runs past the end of the file.";
                return false;
            }

            var body = data.AsMemory(offset, (int)length);
            offset += (int)length;

            switch (magic)
            {
                case PayloadMagic:
                    if (hasPayload)
                    {
                        error = "The depot manifest contains more than one payload section.";
                        return false;
                    }

                    payloadBody = body;
                    hasPayload = true;
                    break;

                case MetadataMagic:
                    if (hasMetadata)
                    {
                        error = "The depot manifest contains more than one metadata section.";
                        return false;
                    }

                    metadataBody = body;
                    hasMetadata = true;
                    break;
            }
        }

        if (!sawEnd || !hasPayload || !hasMetadata)
        {
            error = "The depot manifest is missing a required section.";
            return false;
        }

        return true;
    }

    private static bool TryParseMetadata(
        ReadOnlyMemory<byte> data,
        out uint depotId,
        out ulong manifestId,
        out bool encrypted,
        out string? error)
    {
        depotId = 0;
        manifestId = 0;
        encrypted = false;
        error = null;

        var reader = new ProtoReader(data.Span);
        while (reader.TryReadField(out var fieldNumber, out var wireType, out var numericValue, out _, out var fieldError))
        {
            switch (fieldNumber)
            {
                case 1:
                    if (wireType != 0 || numericValue > uint.MaxValue)
                    {
                        error = "The depot ID in the manifest metadata is invalid.";
                        return false;
                    }

                    depotId = (uint)numericValue;
                    break;

                case 2:
                    if (wireType != 0)
                    {
                        error = "The manifest ID in the manifest metadata is invalid.";
                        return false;
                    }

                    manifestId = numericValue;
                    break;

                case 4:
                    if (wireType != 0)
                    {
                        error = "The encryption flag in the manifest metadata is invalid.";
                        return false;
                    }

                    encrypted = numericValue != 0;
                    break;
            }
        }

        if (reader.Error is not null)
        {
            error = reader.Error;
            return false;
        }

        if (depotId == 0 || manifestId == 0)
        {
            error = "The manifest metadata does not contain valid depot and manifest IDs.";
            return false;
        }

        return true;
    }

    private static bool TryParsePayload(
        ReadOnlyMemory<byte> data,
        out IReadOnlyList<DepotManifestFile> files,
        out string? error)
    {
        var parsedFiles = new List<DepotManifestFile>();
        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        error = null;

        var reader = new ProtoReader(data.Span);
        while (reader.TryReadField(out var fieldNumber, out var wireType, out _, out var bytes, out var fieldError))
        {
            if (fieldNumber != 1 || wireType != 2)
            {
                continue;
            }

            if (parsedFiles.Count >= MaxFilesPerManifest)
            {
                error = "The depot manifest contains too many files.";
                files = [];
                return false;
            }

            if (!TryParseFileMapping(bytes, out var file, out var fileError))
            {
                error = fileError;
                files = [];
                return false;
            }

            if (!seenPaths.Add(file!.RelativePath))
            {
                error = "The depot manifest contains a duplicate file path.";
                files = [];
                return false;
            }

            parsedFiles.Add(file);
        }

        if (reader.Error is not null)
        {
            error = reader.Error;
            files = [];
            return false;
        }

        files = parsedFiles;
        return true;
    }

    private static bool TryParseFileMapping(ReadOnlySpan<byte> data, out DepotManifestFile? file, out string? error)
    {
        file = null;
        error = null;

        string? rawName = null;
        string? linkTarget = null;
        ulong size = 0;
        uint flags = 0;
        byte[]? sha1 = null;

        var reader = new ProtoReader(data);
        while (reader.TryReadField(out var fieldNumber, out var wireType, out var numericValue, out var bytes, out _))
        {
            switch (fieldNumber)
            {
                case 1:
                    if (wireType != 2 || !TryDecodeString(bytes, MaxPathLength, out rawName))
                    {
                        error = "A file name in the depot manifest is invalid.";
                        return false;
                    }

                    break;

                case 2:
                    if (wireType != 0 || numericValue > long.MaxValue)
                    {
                        error = "A file size in the depot manifest is invalid.";
                        return false;
                    }

                    size = numericValue;
                    break;

                case 3:
                    if (wireType != 0 || numericValue > uint.MaxValue)
                    {
                        error = "A file flag in the depot manifest is invalid.";
                        return false;
                    }

                    flags = (uint)numericValue;
                    break;

                case 5:
                    if (wireType != 2 || (bytes.Length != 0 && bytes.Length != Sha1Length))
                    {
                        error = "A file hash in the depot manifest is invalid.";
                        return false;
                    }

                    if (bytes.Length == Sha1Length)
                    {
                        sha1 = bytes.ToArray();
                    }

                    break;

                case 6:
                    if (wireType != 2)
                    {
                        error = "A file chunk entry in the depot manifest is invalid.";
                        return false;
                    }

                    break;

                case 7:
                    if (wireType != 2 || !TryDecodeLinkTarget(bytes, out linkTarget))
                    {
                        error = "A link target in the depot manifest is invalid.";
                        return false;
                    }

                    break;
            }
        }

        if (reader.Error is not null)
        {
            error = reader.Error;
            return false;
        }

        if (rawName is null || !TryNormalizeRelativePath(rawName, out var normalizedPath))
        {
            error = "The depot manifest contains an unsafe or empty file path.";
            return false;
        }

        file = new DepotManifestFile(normalizedPath, (long)size, flags, sha1, linkTarget);
        return true;
    }

    private static bool TryDecodeString(ReadOnlySpan<byte> bytes, int maxLength, out string? value)
    {
        value = null;
        if (bytes.Length > maxLength * 4)
        {
            return false;
        }

        try
        {
            value = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return false;
        }

        return value.Length > 0 && value.Length <= maxLength;
    }

    private static bool TryDecodeLinkTarget(ReadOnlySpan<byte> bytes, out string? value)
    {
        if (bytes.Length == 0)
        {
            value = null;
            return true;
        }

        if (!TryDecodeString(bytes, MaxLinkTargetLength, out value))
        {
            return false;
        }

        foreach (var character in value!)
        {
            if (char.IsControl(character))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryNormalizeRelativePath(string rawPath, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(rawPath) || rawPath.Length > MaxPathLength)
        {
            return false;
        }

        if (rawPath[0] is '/' or '\\')
        {
            return false;
        }

        var segments = rawPath.Split(['\\', '/']);
        var normalizedSegments = new string[segments.Length];
        for (var index = 0; index < segments.Length; index++)
        {
            var segment = segments[index];
            if (segment.Length == 0
                || segment.Length > MaxPathSegmentLength
                || segment is "." or ".."
                || segment.EndsWith('.')
                || segment.EndsWith(' '))
            {
                return false;
            }

            foreach (var character in segment)
            {
                if (char.IsControl(character) || InvalidPathCharacters.Contains(character))
                {
                    return false;
                }
            }

            normalizedSegments[index] = segment;
        }

        normalized = string.Join('/', normalizedSegments);
        return normalized.Length > 0;
    }

    private ref struct ProtoReader
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _offset;

        public ProtoReader(ReadOnlySpan<byte> data)
        {
            _data = data;
            _offset = 0;
            Error = null;
        }

        public string? Error { get; private set; }

        public bool TryReadField(
            out int fieldNumber,
            out int wireType,
            out ulong numericValue,
            out ReadOnlySpan<byte> bytes,
            out string? error)
        {
            fieldNumber = 0;
            wireType = 0;
            numericValue = 0;
            bytes = default;
            error = null;

            if (_offset >= _data.Length)
            {
                return false;
            }

            if (!TryReadVarint(out var key) || key == 0 || (key >> 3) > int.MaxValue)
            {
                SetError("A protobuf field key in the depot manifest is invalid.");
                error = Error;
                return false;
            }

            fieldNumber = (int)(key >> 3);
            wireType = (int)(key & 7);
            switch (wireType)
            {
                case 0:
                    if (!TryReadVarint(out numericValue))
                    {
                        SetError("A protobuf value in the depot manifest is invalid.");
                        error = Error;
                        return false;
                    }

                    return true;

                case 1:
                    if (!TrySkip(8))
                    {
                        error = SetError("A protobuf field runs past the end of the section.");
                        return false;
                    }

                    return true;

                case 2:
                    if (!TryReadVarint(out var length) || length > int.MaxValue || length > (ulong)(_data.Length - _offset))
                    {
                        error = SetError("A protobuf field runs past the end of the section.");
                        return false;
                    }

                    bytes = _data.Slice(_offset, (int)length);
                    _offset += (int)length;
                    return true;

                case 5:
                    if (!TrySkip(4))
                    {
                        error = SetError("A protobuf field runs past the end of the section.");
                        return false;
                    }

                    return true;

                default:
                    error = SetError("A protobuf field uses an unsupported wire type.");
                    return false;
            }
        }

        private string SetError(string message)
        {
            Error ??= message;
            return message;
        }

        private bool TrySkip(int count)
        {
            if (_data.Length - _offset < count)
            {
                return false;
            }

            _offset += count;
            return true;
        }

        private bool TryReadVarint(out ulong value)
        {
            value = 0;
            var shift = 0;
            for (var index = 0; index < 10; index++)
            {
                if (_offset >= _data.Length)
                {
                    return false;
                }

                var current = _data[_offset++];
                if (index == 9 && current > 1)
                {
                    return false;
                }

                value |= (ulong)(current & 0x7F) << shift;
                if ((current & 0x80) == 0)
                {
                    return true;
                }

                shift += 7;
            }

            return false;
        }
    }
}
