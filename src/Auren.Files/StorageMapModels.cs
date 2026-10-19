namespace Auren.Files;

public sealed record StorageMapQuery
{
    public required string RootPath { get; init; }

    /// <summary>How many path segments under the root to keep distinct in
    /// <see cref="StorageMapReport.ByFolder"/> before collapsing deeper
    /// subtrees into their ancestor at this depth — e.g. depth 1 reports
    /// "photos" as one bucket even if it has nested year/month folders.</summary>
    public int MaxFolderDepth { get; init; } = 1;
}

public sealed record FolderUsage
{
    public required string RelativeFolder { get; init; }
    public required long TotalBytes { get; init; }
    public required int FileCount { get; init; }
}

public sealed record ExtensionUsage
{
    /// <summary>Lowercase, including the leading dot ("" for an extensionless file).</summary>
    public required string Extension { get; init; }
    public required long TotalBytes { get; init; }
    public required int FileCount { get; init; }
}

public sealed record DuplicateGroup
{
    public required string ContentHash { get; init; }
    public required long SizeBytes { get; init; }
    public required IReadOnlyList<string> Paths { get; init; }

    /// <summary>Bytes that would be freed by keeping only one copy — (count - 1) × size.</summary>
    public long WastedBytes => SizeBytes * (Paths.Count - 1);
}

public sealed record StorageMapReport
{
    public required string RootPath { get; init; }
    public required long TotalBytes { get; init; }
    public required int TotalFileCount { get; init; }
    public required IReadOnlyList<FolderUsage> ByFolder { get; init; }
    public required IReadOnlyList<ExtensionUsage> ByExtension { get; init; }
    public required IReadOnlyList<DuplicateGroup> Duplicates { get; init; }
    public long DuplicateWastedBytes => Duplicates.Sum(d => d.WastedBytes);
}
