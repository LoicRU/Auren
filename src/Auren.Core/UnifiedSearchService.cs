using Auren.Contracts;
using Auren.Files;
using Auren.Memory;

namespace Auren.Core;

public enum SearchSource
{
    File,
    ShortTermMemory,
    EpisodicMemory
}

public sealed record UnifiedSearchHit
{
    public required SearchSource Source { get; init; }
    public required string Identifier { get; init; }
    public required string Snippet { get; init; }
    public required double RelevanceScore { get; init; }
}

public sealed record UnifiedSearchResult
{
    public required IReadOnlyList<UnifiedSearchHit> Hits { get; init; }
    /// <summary>Capability 082's "état dégradé explicite" cas limite: a
    /// source that genuinely failed (threw) is named here, distinctly
    /// from a source that was queried successfully and simply had no
    /// matches. A caller can tell "nothing found" apart from "couldn't
    /// even ask" — the two are not the same outcome and shouldn't look
    /// identical.</summary>
    public required IReadOnlyList<SearchSource> UnavailableSources { get; init; }
}

/// <summary>
/// Capability 082, "Life Search dans mémoire / fichiers / conversations"
/// — composes three already-built, independently-tested search paths
/// (FileSearchService/098, ShortTermMemoryStore/069, EpisodicMemoryStore/070,
/// the latter doubling as "conversations" since that's exactly what the
/// demo scope has held throughout this project) rather than building a
/// fourth parallel index. Each source's own authorization, scope, and
/// encryption is exactly what it already was — this class adds ranking
/// and source-tagging across their results, nothing more, and never
/// bypasses what any of them individually decide.
///
/// A failure in one source is caught and reported as "unavailable"
/// rather than aborting the whole search — a locked file or a
/// momentarily-unreachable store shouldn't hide results the other two
/// sources could still provide.
/// </summary>
public sealed class UnifiedSearchService(FileSearchService fileSearch, ShortTermMemoryStore shortTermStore, EpisodicMemoryStore episodicStore, StructuredLogger logger)
{
    public UnifiedSearchResult Search(
        ProcessRole caller, string query, string fileRoot, string memoryScope, string correlationId, int maxResultsPerSource = 10)
    {
        var hits = new List<UnifiedSearchHit>();
        var unavailable = new List<SearchSource>();

        try
        {
            var fileHits = fileSearch.Search(caller, new FileSearchQuery { RootPath = fileRoot, ContentContains = query, MaxResults = maxResultsPerSource }, correlationId);
            hits.AddRange(fileHits.Select(h => new UnifiedSearchHit
            {
                Source = SearchSource.File,
                Identifier = h.Path,
                Snippet = $"{Path.GetFileName(h.Path)} ({h.SizeBytes} bytes, modified {h.ModifiedUtc:u})",
                RelevanceScore = h.ContentMatched ? 1.0 : 0.6
            }));
        }
        catch (Exception ex)
        {
            logger.Warn($"Unified search: file source unavailable ({ex.Message}).", correlationId);
            unavailable.Add(SearchSource.File);
        }

        try
        {
            var shortTermHits = shortTermStore.Query(caller, new MemoryQuery { Scope = memoryScope, TextContains = query, TopK = maxResultsPerSource }, correlationId);
            hits.AddRange(shortTermHits.Select(h => new UnifiedSearchHit
            {
                Source = SearchSource.ShortTermMemory,
                Identifier = h.Item.MemoryId,
                Snippet = Truncate(h.Item.Content),
                RelevanceScore = h.RelevanceScore
            }));
        }
        catch (Exception ex)
        {
            logger.Warn($"Unified search: short-term memory source unavailable ({ex.Message}).", correlationId);
            unavailable.Add(SearchSource.ShortTermMemory);
        }

        try
        {
            var episodicHits = episodicStore.Query(caller, new MemoryQuery { Scope = memoryScope, TextContains = query, TopK = maxResultsPerSource }, correlationId);
            hits.AddRange(episodicHits.Select(h => new UnifiedSearchHit
            {
                Source = SearchSource.EpisodicMemory,
                Identifier = h.Item.MemoryId,
                Snippet = Truncate(h.Item.Content),
                RelevanceScore = h.RelevanceScore
            }));
        }
        catch (Exception ex)
        {
            logger.Warn($"Unified search: episodic memory source unavailable ({ex.Message}).", correlationId);
            unavailable.Add(SearchSource.EpisodicMemory);
        }

        var ranked = hits.OrderByDescending(h => h.RelevanceScore).ToList();
        logger.Info(
            $"Unified search for scope '{memoryScope}': {ranked.Count} hit(s) across files/short-term/episodic; unavailable sources: {(unavailable.Count == 0 ? "none" : string.Join(",", unavailable))}.",
            correlationId);

        return new UnifiedSearchResult { Hits = ranked, UnavailableSources = unavailable };
    }

    private static string Truncate(string content) => content.Length <= 80 ? content : content[..80] + "…";
}
