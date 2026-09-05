using System.IO.Compression;

namespace Auren.Files;

public sealed record ZipExtractionLimits
{
    public long MaxTotalUncompressedBytes { get; init; } = 500 * 1024 * 1024; // 500 MB
    public int MaxFileCount { get; init; } = 10_000;
    public double MaxCompressionRatio { get; init; } = 100.0; // uncompressed/compressed
}

public sealed record ZipExtractionResult(bool Success, int FilesExtracted, string? Error);

/// <summary>
/// Capability 101, "ZIP / archives avec protection path traversal et zip
/// bombs" — the manual names the exact three attacks to defend against,
/// and this class defends against exactly those three, deterministically,
/// before extracting a single byte:
///
/// 1. Path traversal ("zip slip"): every entry's destination is
///    canonicalized and checked to still be inside the target directory.
///    A ".." in an entry name is the classic form, but this check catches
///    any escape, not just that literal pattern.
/// 2. Symlink entries: rejected outright rather than followed — a
///    malicious archive could otherwise contain a symlink that, once
///    followed, writes outside the target directory even with an
///    innocent-looking entry name.
/// 3. Zip bombs: total uncompressed size, per-entry compression ratio,
///    and total entry count are all checked against the ZIP's own
///    declared metadata (via ZipArchiveEntry.Length/CompressedLength)
///    BEFORE any entry is actually decompressed — a bomb is refused for
///    what it claims to contain, not discovered by running out of disk
///    mid-extraction.
/// </summary>
public static class SecureZipExtractor
{
    public static ZipExtractionResult Extract(string zipPath, string targetDirectory, FileScopePolicy scopePolicy, ZipExtractionLimits? limits = null)
    {
        limits ??= new ZipExtractionLimits();

        var targetScope = scopePolicy.Check(targetDirectory);
        if (!targetScope.Allowed)
            return new ZipExtractionResult(false, 0, $"scope_denied: {targetScope.Reason}");

        var canonicalTarget = targetScope.CanonicalPath;
        Directory.CreateDirectory(canonicalTarget);

        using var archive = ZipFile.OpenRead(zipPath);

        if (archive.Entries.Count > limits.MaxFileCount)
            return new ZipExtractionResult(false, 0, $"too_many_entries: {archive.Entries.Count} exceeds limit of {limits.MaxFileCount}");

        long totalUncompressed = 0;
        var plannedExtractions = new List<(ZipArchiveEntry Entry, string DestinationPath)>();

        foreach (var entry in archive.Entries)
        {
            // A directory entry has an empty Name and a trailing slash in
            // FullName — nothing to extract, and nothing to validate as a
            // file destination.
            if (string.IsNullOrEmpty(entry.Name))
                continue;

            // Symlink entries are flagged via the Unix file-mode bits ZIP
            // stores in the upper 16 bits of ExternalAttributes; a mode
            // whose file-type bits equal S_IFLNK (0xA000) is a symlink.
            const int unixSymlinkTypeMask = 0xA000 << 16;
            const int unixFileTypeMask = 0xF000 << 16;
            if ((entry.ExternalAttributes & unixFileTypeMask) == unixSymlinkTypeMask)
                return new ZipExtractionResult(false, 0, $"symlink_entry_rejected: {entry.FullName}");

            // Zip-slip defense: resolve where this entry WOULD land, and
            // refuse the whole archive if that's outside the target dir —
            // computed from the ZIP's own path text, not by trusting it.
            var destinationPath = Path.GetFullPath(Path.Combine(canonicalTarget, entry.FullName));
            if (!destinationPath.StartsWith(canonicalTarget + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                return new ZipExtractionResult(false, 0, $"path_traversal_rejected: {entry.FullName}");

            // Zip-bomb defense: check the ratio and running total against
            // the archive's own declared sizes before decompressing anything.
            if (entry.CompressedLength > 0)
            {
                var ratio = (double)entry.Length / entry.CompressedLength;
                if (ratio > limits.MaxCompressionRatio)
                    return new ZipExtractionResult(false, 0, $"compression_ratio_exceeded: entry '{entry.FullName}' has ratio {ratio:F0}:1");
            }

            totalUncompressed += entry.Length;
            if (totalUncompressed > limits.MaxTotalUncompressedBytes)
                return new ZipExtractionResult(false, 0, $"total_size_exceeded: uncompressed total exceeds {limits.MaxTotalUncompressedBytes} bytes");

            plannedExtractions.Add((entry, destinationPath));
        }

        // Only once every entry in the whole archive has passed every
        // check do we extract anything — an archive that's 99% fine and
        // 1% malicious is rejected in full, not partially extracted.
        foreach (var (entry, destinationPath) in plannedExtractions)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            entry.ExtractToFile(destinationPath, overwrite: true);
        }

        return new ZipExtractionResult(true, plannedExtractions.Count, null);
    }
}
