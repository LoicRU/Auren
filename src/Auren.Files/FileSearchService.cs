using Auren.Contracts;

namespace Auren.Files;

public sealed record FileSearchQuery
{
    public required string RootPath { get; init; }
    public string? NamePattern { get; init; }
    public string? ContentContains { get; init; }
    public long? MinSizeBytes { get; init; }
    public long? MaxSizeBytes { get; init; }
    public DateTimeOffset? ModifiedAfterUtc { get; init; }
    public int MaxResults { get; init; } = 100;
}

public sealed record FileSearchHit
{
    public required string Path { get; init; }
    public required long SizeBytes { get; init; }
    public required DateTimeOffset ModifiedUtc { get; init; }
    public bool ContentMatched { get; init; }
}

/// <summary>
/// Capability 098, "Recherche de fichiers par métadonnées et contenu" —
/// scoped honestly. The manual's own guidance says to index metadata,
/// text, and embeddings SEPARATELY to avoid re-injecting whole files —
/// the embeddings half needs real vector search this codebase doesn't
/// have (same reasoning as capability 069's short-term memory retrieval
/// and the memory cluster's deliberate absence of capability 071). What
/// this class does honestly: metadata filtering (size, name, modified
/// date) plus a straightforward substring search through text file
/// content — real search, not semantic search.
/// </summary>
public sealed class FileSearchService(FileScopePolicy scopePolicy, PolicyEngine policy, AuditLog auditLog, StructuredLogger logger, long maxContentSearchBytes = 5 * 1024 * 1024)
{
    public IReadOnlyList<FileSearchHit> Search(ProcessRole caller, FileSearchQuery query, string correlationId)
    {
        var rootScope = scopePolicy.Check(query.RootPath);
        if (!rootScope.Allowed)
        {
            logger.Warn($"File search denied by scope policy: '{query.RootPath}' ({rootScope.Reason}).", correlationId);
            auditLog.AppendActionReceipt(correlationId, caller, $"file:{rootScope.CanonicalPath}", "search", false, rootScope.Reason);
            return [];
        }

        var resource = $"file:{rootScope.CanonicalPath}";
        var decision = policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = "search", Risk = RiskLevel.Medium }, correlationId);
        auditLog.AppendPolicyDecision(correlationId, caller, resource, "search", decision.Allowed, decision.Reason);
        if (!decision.Allowed)
        {
            auditLog.AppendActionReceipt(correlationId, caller, resource, "search", false, "policy_denied");
            return [];
        }

        var hits = new List<FileSearchHit>();
        IEnumerable<string> candidates;
        try
        {
            candidates = Directory.EnumerateFiles(rootScope.CanonicalPath, "*", SearchOption.AllDirectories);
        }
        catch (IOException ex)
        {
            logger.Warn($"File search in '{rootScope.CanonicalPath}' failed to enumerate: {ex.Message}.", correlationId);
            auditLog.AppendActionReceipt(correlationId, caller, resource, "search", false, "enumeration_failed");
            return [];
        }

        foreach (var candidate in candidates)
        {
            // Every candidate is independently re-checked against scope —
            // defense in depth against a symlinked subdirectory leading
            // outside the intended root even though the root itself
            // passed. Same principle as FileGateway's own checks.
            var candidateScope = scopePolicy.Check(candidate);
            if (!candidateScope.Allowed) continue;

            FileInfo info;
            try { info = new FileInfo(candidateScope.CanonicalPath); }
            catch (IOException) { continue; }

            if (query.MinSizeBytes is { } min && info.Length < min) continue;
            if (query.MaxSizeBytes is { } max && info.Length > max) continue;
            if (query.ModifiedAfterUtc is { } after && info.LastWriteTimeUtc < after) continue;
            if (query.NamePattern is { } pattern && !info.Name.Contains(pattern, StringComparison.OrdinalIgnoreCase)) continue;

            var contentMatched = false;
            if (query.ContentContains is { } needle)
            {
                if (info.Length > maxContentSearchBytes) continue; // honest limit, not a silent full scan of huge files
                try
                {
                    var text = File.ReadAllText(candidateScope.CanonicalPath);
                    if (!text.Contains(needle, StringComparison.OrdinalIgnoreCase)) continue;
                    contentMatched = true;
                }
                catch (IOException) { continue; } // locked file: skip, don't abort the whole search
                catch (System.Text.DecoderFallbackException) { continue; } // binary file: skip, not a match
            }

            hits.Add(new FileSearchHit
            {
                Path = candidateScope.CanonicalPath,
                SizeBytes = info.Length,
                ModifiedUtc = info.LastWriteTimeUtc,
                ContentMatched = contentMatched
            });

            if (hits.Count >= query.MaxResults) break;
        }

        logger.Info($"File search in '{rootScope.CanonicalPath}' by {caller}: {hits.Count} hit(s).", correlationId);
        auditLog.AppendActionReceipt(correlationId, caller, resource, "search", true, $"hits={hits.Count}");
        return hits;
    }
}
