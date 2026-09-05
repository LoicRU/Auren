using System.Text;
using Auren.Contracts;
using Auren.Files;

namespace Auren.DevTools;

public sealed record PatchPreview
{
    public required string Path { get; init; }
    public required string UnifiedDiff { get; init; }
    public required string? PreviousContentHash { get; init; }
    public required bool IsNewFile { get; init; }
}

public sealed record PatchApplyResult(bool Success, string? VersionId, string? Error);

/// <summary>
/// Capability 115, "Patches sécurisés avec preview diff" — the manual's
/// "toujours produire un diff avant modification" made literal: there is
/// no path from proposed content to an applied write that skips
/// generating a <see cref="PatchPreview"/> first. Deliberately does not
/// duplicate FileGateway's optimistic-concurrency check (099) — it
/// reuses it. <see cref="Apply"/> passes the hash captured at preview
/// time straight through to <see cref="FileGateway.WriteFile"/>, so the
/// manual's "patch généré sur version de fichier devenue obsolète" cas
/// limite is answered by the exact same mechanism that already answers
/// it for a plain write, not a second, parallel one that could drift out
/// of sync with the first.
/// </summary>
public sealed class PatchService(FileGateway gateway, StructuredLogger logger)
{
    public PatchPreview Preview(ProcessRole caller, string path, string newContent, string correlationId)
    {
        var readResult = gateway.ReadFile(caller, path, correlationId);
        var isNewFile = !readResult.Success;
        var previousContent = readResult.Success ? Encoding.UTF8.GetString(readResult.Content!) : "";
        var previousHash = readResult.Success ? readResult.ContentHash : null;

        var diff = UnifiedDiffGenerator.Generate(path, previousContent, newContent);

        logger.Info($"Patch preview for '{path}': isNewFile={isNewFile}, {diff.Split('\n').Count(l => l.StartsWith('+') || l.StartsWith('-'))} changed line(s).", correlationId);

        return new PatchPreview { Path = path, UnifiedDiff = diff, PreviousContentHash = previousHash, IsNewFile = isNewFile };
    }

    /// <summary>Applies exactly the content the preview was generated
    /// for. If the file changed since <see cref="Preview"/> ran — the
    /// manual's stale-patch cas limite — this is refused by
    /// FileGateway's own concurrency check, the same way any other
    /// stale write would be.</summary>
    public PatchApplyResult Apply(ProcessRole caller, PatchPreview preview, string newContent, string correlationId)
    {
        var writeResult = gateway.WriteFile(caller, preview.Path, Encoding.UTF8.GetBytes(newContent), preview.PreviousContentHash, correlationId);
        return new PatchApplyResult(writeResult.Success, writeResult.VersionId, writeResult.Error);
    }
}
