namespace Auren.Contracts.Context;

public enum ContextCategory { System, Memory, History, Tools, OutputReserve }

/// <summary>~4 characters per token — the standard rough heuristic for
/// English text with GPT-style BPE tokenizers. Not a real tokenizer
/// (would need a real vocabulary/BPE table this environment can't fetch)
/// — a documented, honest approximation, never presented as an exact
/// count.</summary>
public static class TokenEstimator
{
    public static int EstimateTokens(string text) =>
        string.IsNullOrEmpty(text) ? 0 : Math.Max(1, (text.Length + 3) / 4);
}

public sealed record ContextBudgetAllocation
{
    public required ContextCategory Category { get; init; }
    public required int AllocatedTokens { get; init; }
    public required int UsedTokens { get; init; }
    public required string Content { get; init; }
    public required bool Truncated { get; init; }
}

public sealed record ContextBudgetPlan
{
    public required int SchemaVersion { get; init; }
    public required int TotalBudgetTokens { get; init; }
    public required int TotalUsedTokens { get; init; }
    public required IReadOnlyList<ContextBudgetAllocation> Allocations { get; init; }
    public required bool FellBackToRawText { get; init; }
}

public sealed record ContextBudgetRequest
{
    public required int TotalBudgetTokens { get; init; }
    public required string SystemPrompt { get; init; }
    public required IReadOnlyList<string> MemorySnippets { get; init; }
    public required IReadOnlyList<string> HistoryTurns { get; init; }
    public required IReadOnlyList<string> ToolDescriptions { get; init; }
    public int OutputReserveTokens { get; init; } = 500;
    /// <summary>Below <see cref="ConfidenceThreshold"/>, the plan is
    /// flagged as a fallback (the manual's explicit "fallback vers texte
    /// brut uniquement quand le résumé/retrieval n'atteint pas un seuil
    /// de confiance"). The content handling doesn't actually change —
    /// this codebase has no real summarizer/reranker to fall back FROM
    /// (that would need a real LLM), so memory content is always the raw
    /// snippets a caller supplied. The flag exists so a caller — or a
    /// future component that does have real summarization — has a place
    /// to signal and act on low-confidence retrieval, rather than that
    /// information being silently lost.</summary>
    public double MemoryConfidence { get; init; } = 1.0;
    public double ConfidenceThreshold { get; init; } = 0.3;
}

/// <summary>
/// Capabilities 079/081, "Context Graph / Tree" + "Versionnement du
/// Context Graph" — the manual's own distinctive requirement for this
/// pair (unlike the boilerplate shared with the rest of the Memory
/// cluster): compute a token budget per request and trace exactly how
/// many tokens went to system/memory/history/tools/output reserve. This
/// is the final assembly step that would feed a real model call —
/// connecting the Memory and Files clusters to an actual prompt, with an
/// honest, deterministic token estimate rather than a real tokenizer
/// this environment can't fetch.
///
/// SchemaVersion is 081's versioning requirement made concrete: the
/// allocation algorithm below has a version number a caller can check,
/// and rebuilding a plan from the same request is deterministic and
/// tested as such — a real "reconstruction testable" guarantee, not just
/// a claim.
/// </summary>
public static class ContextBudgetBuilder
{
    public const int SchemaVersion = 1;

    public static ContextBudgetPlan Build(ContextBudgetRequest request)
    {
        var allocations = new List<ContextBudgetAllocation>();
        var remaining = request.TotalBudgetTokens;

        // Output reserve is taken off the top, unconditionally — a
        // response that gets cut off because its reserve was raided for
        // input is a worse failure mode than trimming input further.
        var outputReserve = Math.Clamp(request.OutputReserveTokens, 0, remaining);
        remaining -= outputReserve;
        allocations.Add(new ContextBudgetAllocation { Category = ContextCategory.OutputReserve, AllocatedTokens = outputReserve, UsedTokens = 0, Content = "", Truncated = false });

        // System prompt gets a small, fixed-ceiling share — NOT the
        // entire remaining pool. A system prompt is normally short;
        // offering it the whole pool as its ceiling and then treating
        // that whole ceiling as "spent" (rather than what it actually
        // used) would starve memory/history/tools of a budget they never
        // got a chance to claim. This was a real bug, not a hypothetical:
        // the first version of this method did exactly that, and content
        // that fit in 8 real tokens was reported as truncated to nothing
        // because 9500 unused-but-offered tokens were wrongly deducted
        // from the shared pool.
        var systemBudgetCeiling = Math.Min(remaining, Math.Max(200, (int)(request.TotalBudgetTokens * 0.05)));
        var (systemAlloc, _) = AllocateCategory(ContextCategory.System, request.SystemPrompt, systemBudgetCeiling);
        allocations.Add(systemAlloc);
        remaining -= systemAlloc.UsedTokens; // only what was actually consumed leaves the shared pool

        // The rest splits across memory/history/tools by a fixed ratio —
        // memory gets the largest share since it's usually the
        // highest-value content for a given request.
        var memoryShare = (int)(remaining * 0.5);
        var historyShare = (int)(remaining * 0.3);
        var toolsShare = Math.Max(0, remaining - memoryShare - historyShare);

        var fellBack = request.MemoryConfidence < request.ConfidenceThreshold;
        var memoryContent = string.Join("\n", request.MemorySnippets);
        var (memoryAlloc, _) = AllocateCategory(ContextCategory.Memory, memoryContent, memoryShare);
        allocations.Add(memoryAlloc);

        var historyContent = string.Join("\n", request.HistoryTurns);
        var (historyAlloc, _) = AllocateCategory(ContextCategory.History, historyContent, historyShare);
        allocations.Add(historyAlloc);

        var toolsContent = string.Join("\n", request.ToolDescriptions);
        var (toolsAlloc, _) = AllocateCategory(ContextCategory.Tools, toolsContent, toolsShare);
        allocations.Add(toolsAlloc);

        var totalUsed = allocations.Sum(a => a.UsedTokens);
        return new ContextBudgetPlan
        {
            SchemaVersion = SchemaVersion,
            TotalBudgetTokens = request.TotalBudgetTokens,
            TotalUsedTokens = totalUsed,
            Allocations = allocations,
            FellBackToRawText = fellBack
        };
    }

    private static (ContextBudgetAllocation Allocation, int Used) AllocateCategory(ContextCategory category, string content, int budgetTokens)
    {
        var neededTokens = TokenEstimator.EstimateTokens(content);
        if (neededTokens <= budgetTokens)
        {
            var allocation = new ContextBudgetAllocation { Category = category, AllocatedTokens = budgetTokens, UsedTokens = neededTokens, Content = content, Truncated = false };
            return (allocation, neededTokens);
        }

        // Truncate deterministically to fit, using the same 4-chars-per-token
        // estimate the budget itself was measured with.
        var maxChars = Math.Max(0, budgetTokens * 4);
        var truncated = content.Length > maxChars ? content[..maxChars] : content;
        var usedTokens = TokenEstimator.EstimateTokens(truncated);
        var truncatedAllocation = new ContextBudgetAllocation { Category = category, AllocatedTokens = budgetTokens, UsedTokens = usedTokens, Content = truncated, Truncated = true };
        return (truncatedAllocation, usedTokens);
    }
}
