namespace Auren.Contracts.Context;

public sealed record ScorableBlock
{
    public required string Identifier { get; init; }
    public required string Content { get; init; }
    /// <summary>0.0-1.0, e.g. a search hit's own relevance score
    /// (UnifiedSearchService already computes one).</summary>
    public required double RelevanceScore { get; init; }
    /// <summary>When this content was created or last confirmed true —
    /// older content scores lower on freshness, all else equal.</summary>
    public required DateTimeOffset CreatedUtc { get; init; }
    /// <summary>0.0-1.0, e.g. an episodic memory's own stated
    /// importance (EpisodicMemoryStore already tracks one per item).</summary>
    public required double Importance { get; init; }
    /// <summary>0.0-1.0 — how sure the source is (a file read is
    /// certain; a low-confidence memory match is not).</summary>
    public required double Confidence { get; init; }
}

public sealed record ScoredBlock
{
    public required ScorableBlock Block { get; init; }
    public required double CompositeScore { get; init; }
    public required int EstimatedTokens { get; init; }
}

/// <summary>
/// Capability 054, "Context relevance scoring" — the manual names five
/// specific factors ("pertinence, fraîcheur, importance, confiance et
/// coût en tokens"), not just one score. This scores all five and
/// combines them, rather than collapsing everything into the single
/// RelevanceScore UnifiedSearchService (082) already produces — that
/// score becomes one INPUT to this one, not a replacement for it.
/// </summary>
public static class ContextRelevanceScorer
{
    /// <summary>Weights sum to 1.0 for the four quality factors; token
    /// cost is applied as a penalty afterward, not blended into the same
    /// weighted sum, since it's a cost to divide by rather than a
    /// quality signal to average in.</summary>
    public static ScoredBlock Score(ScorableBlock block, DateTimeOffset nowUtc, TimeSpan freshnessHalfLife)
    {
        var ageRatio = Math.Max(0, (nowUtc - block.CreatedUtc).TotalSeconds) / Math.Max(1, freshnessHalfLife.TotalSeconds);
        var freshness = Math.Pow(0.5, ageRatio); // exponential decay: exactly 0.5 at one half-life, matching the name

        var qualityScore =
            0.40 * Clamp01(block.RelevanceScore) +
            0.20 * Clamp01(freshness) +
            0.25 * Clamp01(block.Importance) +
            0.15 * Clamp01(block.Confidence);

        var estimatedTokens = TokenEstimator.EstimateTokens(block.Content);
        // Cost penalty: a block twice as expensive for the same quality
        // is worth less per token spent — dividing by a token-scaled
        // factor rather than subtracting keeps the score non-negative
        // and keeps cheap-but-decent blocks competitive with
        // expensive-but-excellent ones.
        var costPenalty = 1.0 + (estimatedTokens / 500.0);
        var composite = qualityScore / costPenalty;

        return new ScoredBlock { Block = block, CompositeScore = composite, EstimatedTokens = estimatedTokens };
    }

    public static IReadOnlyList<ScoredBlock> RankBySorted(IEnumerable<ScorableBlock> blocks, DateTimeOffset nowUtc, TimeSpan freshnessHalfLife) =>
        blocks.Select(b => Score(b, nowUtc, freshnessHalfLife)).OrderByDescending(s => s.CompositeScore).ToList();

    private static double Clamp01(double value) => Math.Clamp(value, 0.0, 1.0);
}
