namespace Auren.Contracts.Context;

/// <summary>Capability 059: large tool outputs are compressed before
/// entering context, reusing HierarchicalSummarizer (055) rather than a
/// separate mechanism. Below the threshold, output passes through
/// untouched — compression only when it's actually needed.</summary>
public static class ToolResultCompressor
{
    public static async Task<string> CompressAsync(HierarchicalSummarizer summarizer, string toolOutput, int maxTokens, CancellationToken ct)
    {
        if (TokenEstimator.EstimateTokens(toolOutput) <= maxTokens)
            return toolOutput;
        var result = await summarizer.SummarizeAsync(toolOutput, maxTokens, ct);
        return result.Summary;
    }
}
