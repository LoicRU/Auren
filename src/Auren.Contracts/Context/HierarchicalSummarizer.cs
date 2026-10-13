using Auren.Contracts.ModelRouting;

namespace Auren.Contracts.Context;

/// <summary>
/// Capability 055, "Hierarchical summarization" — genuinely possible now
/// that this codebase has real model providers (AnthropicCloudProvider,
/// OllamaProvider) rather than only the deterministic stub. Takes any
/// <see cref="IModelProvider"/>, so it works with whichever tier the
/// caller already resolved through routing — this class doesn't pick a
/// provider itself. If the summarization call fails for any reason
/// (unconfigured key, unreachable local model), the original content is
/// returned unshortened rather than silently losing information — a
/// failed summary should never look like a successful, shorter one.
///
/// "Hierarchical": large content is split into chunks, each summarized
/// independently, and if the combined chunk summaries still don't fit
/// the final budget, they're summarized again — genuinely recursive
/// compression, not a single flat pass.
/// </summary>
public sealed class HierarchicalSummarizer(IModelProvider provider)
{
    public async Task<SummarizationResult> SummarizeAsync(string content, int targetTokens, CancellationToken ct)
    {
        var approxTargetChars = targetTokens * 4;
        // Token-optimization audit finding B-6: the instruction text below
        // is identical across every call that shares the same
        // targetTokens — which is every oversized block in one
        // ContextBuilder request (same SummarizeAboveTokens), and every
        // regular chunk in one SummarizeHierarchicallyAsync pass (same
        // targetTokensPerChunk). Sent as StableSystemPrompt rather than
        // concatenated into Prompt, a provider that supports real prompt
        // caching (AnthropicCloudProvider) can serve repeat calls within
        // the same batch from cache instead of re-billing this fixed
        // instruction as fresh input tokens every time. Providers without
        // caching (Ollama, the local stub) still receive the exact same
        // combined text as before — they just reassemble it themselves.
        var instruction = $"Summarize the following text in approximately {approxTargetChars} characters, preserving the key facts. Return only the summary, nothing else.";
        var response = await provider.CompleteAsync(
            new ModelRequest { Prompt = content, StableSystemPrompt = instruction, Priority = RoutingPriority.Cost }, ct);

        return response.Success
            ? new SummarizationResult { Summary = response.Output!, WasSummarized = true, Error = null }
            : new SummarizationResult { Summary = content, WasSummarized = false, Error = response.Error };
    }

    public async Task<SummarizationResult> SummarizeHierarchicallyAsync(
        IReadOnlyList<string> chunks, int targetTokensPerChunk, int finalTargetTokens, CancellationToken ct)
    {
        var chunkSummaries = new List<string>();
        var anyChunkFailed = false;
        foreach (var chunk in chunks)
        {
            var chunkResult = await SummarizeAsync(chunk, targetTokensPerChunk, ct);
            chunkSummaries.Add(chunkResult.Summary);
            anyChunkFailed |= !chunkResult.WasSummarized;
        }

        var combined = string.Join("\n", chunkSummaries);
        if (TokenEstimator.EstimateTokens(combined) <= finalTargetTokens)
            return new SummarizationResult { Summary = combined, WasSummarized = !anyChunkFailed, Error = anyChunkFailed ? "one_or_more_chunks_failed" : null };

        // Still too big after the first pass: summarize the summaries —
        // the actual "hierarchical" step, not just chunking.
        var finalPass = await SummarizeAsync(combined, finalTargetTokens, ct);
        return new SummarizationResult
        {
            Summary = finalPass.Summary,
            WasSummarized = finalPass.WasSummarized && !anyChunkFailed,
            Error = finalPass.Error ?? (anyChunkFailed ? "one_or_more_chunks_failed" : null)
        };
    }
}

public sealed record SummarizationResult
{
    public required string Summary { get; init; }
    /// <summary>False means <see cref="Summary"/> is the original,
    /// unshortened content — the model call failed, and the honest
    /// fallback is to keep everything rather than fabricate a shorter
    /// version or silently drop content.</summary>
    public required bool WasSummarized { get; init; }
    public string? Error { get; init; }
}
