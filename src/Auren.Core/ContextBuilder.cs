using Auren.Contracts;
using Auren.Contracts.Context;
using Auren.Contracts.ModelRouting;

namespace Auren.Core;

public sealed record ContextBuildRequest
{
    public required string Query { get; init; }
    public required string SystemPrompt { get; init; }
    public required string FileRoot { get; init; }
    public required string MemoryScope { get; init; }
    public required IReadOnlyList<string> HistoryTurns { get; init; }
    public required IReadOnlyList<string> ToolDescriptions { get; init; }
    public int TotalBudgetTokens { get; init; } = 8000;
    public int OutputReserveTokens { get; init; } = 500;
    /// <summary>Above this per-block token size, a block is summarized
    /// (055) before competing for budget, rather than being truncated
    /// blind or dropped outright.</summary>
    public int SummarizeAboveTokens { get; init; } = 300;
}

public sealed record ContextBuildResult
{
    public required ContextBudgetPlan Plan { get; init; }
    public required IReadOnlyList<SearchSource> UnavailableSources { get; init; }
    public required int BlocksFoundBeforeDedup { get; init; }
    public required int BlocksKeptAfterDedup { get; init; }
    public required int BlocksSummarized { get; init; }
}

/// <summary>
/// Capability 052, "Context Builder minimal" — the manual's own summary
/// of this whole cluster made literal: "Construire le contexte à partir
/// de sources indexées plutôt que de concaténer tout l'historique.
/// Attribuer à chaque bloc un score de pertinence, fraîcheur, importance,
/// confiance et coût en tokens. Appliquer un budget avant appel modèle
/// et réserver une marge pour la réponse." Composes, in order, every
/// piece already built for this cluster rather than re-implementing any
/// of them: UnifiedSearchService (082) for indexed retrieval,
/// ContextRelevanceScorer (054) for the five-factor score,
/// ContextDeduplicator (057) to drop redundant blocks before they
/// compete for budget, HierarchicalSummarizer (055) to compress
/// oversized survivors rather than truncating them blind, and
/// ContextBudgetBuilder (079/081) for the final token-accounted
/// assembly. Nothing here is a second implementation of any of those —
/// this class only decides the order to call them in.
/// </summary>
public sealed class ContextBuilder(
    UnifiedSearchService searchService, HierarchicalSummarizer summarizer, StructuredLogger logger)
{
    public Task<ContextBuildResult> BuildAsync(ProcessRole caller, ContextBuildRequest request, string correlationId, CancellationToken ct)
    {
        var searchResult = searchService.Search(caller, request.Query, request.FileRoot, request.MemoryScope, correlationId);
        return BuildFromSearchResultAsync(searchResult, request, correlationId, ct);
    }

    /// <summary>Capability 056: starts with a small retrieval width and
    /// only searches wider if the budget isn't well filled — avoids
    /// paying for a broad search when a narrow one already answers the
    /// request, while still reaching further when it genuinely
    /// doesn't.</summary>
    public async Task<ContextBuildResult> BuildProgressivelyAsync(ProcessRole caller, ContextBuildRequest request, string correlationId, CancellationToken ct)
    {
        int[] widths = [3, 10, 25];
        ContextBuildResult? last = null;
        foreach (var width in widths)
        {
            var searchResult = searchService.Search(caller, request.Query, request.FileRoot, request.MemoryScope, correlationId, maxResultsPerSource: width);
            last = await BuildFromSearchResultAsync(searchResult, request, correlationId, ct);

            // Budget well-filled (>=70% used) or no more results to gain
            // from a wider pass — stop expanding.
            var fillRatio = (double)last.Plan.TotalUsedTokens / Math.Max(1, last.Plan.TotalBudgetTokens);
            if (fillRatio >= 0.7 || searchResult.Hits.Count < width * 3)
                break;
        }
        return last!;
    }

    private async Task<ContextBuildResult> BuildFromSearchResultAsync(UnifiedSearchResult searchResult, ContextBuildRequest request, string correlationId, CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var scorable = searchResult.Hits.Select(hit => new ScorableBlock
        {
            Identifier = hit.Identifier,
            Content = hit.Snippet,
            RelevanceScore = hit.RelevanceScore,
            CreatedUtc = now,
            Importance = hit.Source == SearchSource.EpisodicMemory ? 0.7 : 0.5,
            Confidence = hit.Source == SearchSource.File ? 1.0 : 0.8
        }).ToList();

        var scored = ContextRelevanceScorer.RankBySorted(scorable, now, freshnessHalfLife: TimeSpan.FromDays(7));
        var deduplicated = ContextDeduplicator.Deduplicate(scored);

        var summarizedCount = 0;
        var finalSnippets = new List<string>();
        foreach (var block in deduplicated)
        {
            if (block.EstimatedTokens > request.SummarizeAboveTokens)
            {
                var summary = await summarizer.SummarizeAsync(block.Block.Content, request.SummarizeAboveTokens, ct);
                finalSnippets.Add(summary.Summary);
                if (summary.WasSummarized) summarizedCount++;
            }
            else finalSnippets.Add(block.Block.Content);
        }

        var plan = ContextBudgetBuilder.Build(new ContextBudgetRequest
        {
            TotalBudgetTokens = request.TotalBudgetTokens,
            SystemPrompt = request.SystemPrompt,
            MemorySnippets = finalSnippets,
            HistoryTurns = request.HistoryTurns,
            ToolDescriptions = request.ToolDescriptions,
            OutputReserveTokens = request.OutputReserveTokens
        });

        logger.Info(
            $"Context builder: {searchResult.Hits.Count} found -> {deduplicated.Count} after dedup -> {summarizedCount} summarized -> {plan.TotalUsedTokens}/{plan.TotalBudgetTokens} tokens used.",
            correlationId);

        return new ContextBuildResult
        {
            Plan = plan, UnavailableSources = searchResult.UnavailableSources,
            BlocksFoundBeforeDedup = searchResult.Hits.Count, BlocksKeptAfterDedup = deduplicated.Count, BlocksSummarized = summarizedCount
        };
    }
}
