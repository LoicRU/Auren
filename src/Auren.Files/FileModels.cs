namespace Auren.Files;

public sealed record FileReadResult(bool Success, byte[]? Content, string? ContentHash, string? Error);

public sealed record FileWriteResult(bool Success, string? VersionId, string? Error);

public sealed record FileDeleteResult(bool Success, string? TrashId, string? Error);

public sealed record FileVersionInfo
{
    public required string VersionId { get; init; }
    public required string OriginalPath { get; init; }
    public required string ContentHash { get; init; }
    public required DateTimeOffset CreatedUtc { get; init; }
    public required string CreatedBy { get; init; }
}

public sealed record TrashItem
{
    public required string TrashId { get; init; }
    public required string OriginalPath { get; init; }
    public required DateTimeOffset DeletedUtc { get; init; }
    public required string DeletedBy { get; init; }
    public required bool Restored { get; init; }
}
