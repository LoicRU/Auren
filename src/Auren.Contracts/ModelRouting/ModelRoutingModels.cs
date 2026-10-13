namespace Auren.Contracts.ModelRouting;

public enum ProviderLocation
{
    Local,
    Cloud
}

public enum RoutingPriority
{
    Quality,
    Cost,
    Latency,
    Balanced
}

/// <summary>Static facts about a provider used to rank candidates —
/// never measured live before every call (that would itself cost time
/// and money), refreshed by whatever benchmark process capability 063's
/// spec calls for.</summary>
public sealed record ModelProviderProfile
{
    public required string Name { get; init; }
    public required ProviderLocation Location { get; init; }
    public required double QualityScore { get; init; }
    /// <summary>A flat, per-call figure used ONLY for ranking candidates
    /// by Cost priority (see ModelRouter.Rank) — not a real bill. Token-
    /// optimization audit finding B-9: real Anthropic-style pricing
    /// varies by token type (input/output/cache-read/cache-write), which
    /// a single flat number cannot represent. Kept because ranking
    /// genuinely needs a single comparable number across providers
    /// before any call happens (and therefore before any real token
    /// count exists) — see <see cref="Pricing"/> for the real,
    /// token-type-aware cost computed AFTER a call actually completes.</summary>
    public required double CostPerCall { get; init; }
    public required TimeSpan TypicalLatency { get; init; }
    public required bool HandlesConfidentialData { get; init; }
    /// <summary>Optional, explicit per-token-type pricing for computing
    /// a real estimated cost from a completed call's actual token
    /// counts (see TokenCostCalculator). Null means "no real pricing
    /// configured for this provider" — the computed cost is then
    /// reported as Unknown, never silently defaulted to 0 as if free.
    /// Never set to an invented number by this codebase itself.</summary>
    public ModelPricing? Pricing { get; init; }
}

/// <summary>Prompt is deliberately never included in any log line this
/// router or its providers emit — only its length. What the model was
/// asked is not this system's business to record verbatim.</summary>
public sealed record ModelRequest
{
    public required string Prompt { get; init; }
    public bool ContainsConfidentialData { get; init; }
    public RoutingPriority Priority { get; init; } = RoutingPriority.Balanced;
    /// <summary>Capability 061: the real output token ceiling for this
    /// call — normally ContextBudgetBuilder's own OutputReserve
    /// allocation, not a hardcoded provider default. Null lets a
    /// provider fall back to its own default.</summary>
    public int? MaxOutputTokens { get; init; }
    /// <summary>Capability 058: a stable prefix (e.g. the system prompt)
    /// that rarely changes between calls — providers that support real
    /// prompt caching (Anthropic does) mark it cacheable so repeated
    /// calls with the same prefix cost and latency less. Null means no
    /// separate cacheable prefix.</summary>
    public string? StableSystemPrompt { get; init; }
}

public sealed record ModelResponse
{
    public required bool Success { get; init; }
    public string? Output { get; init; }
    public string? ProviderUsed { get; init; }
    public string? Error { get; init; }
    public TimeSpan Duration { get; init; }
    /// <summary>Real token counts reported by the provider itself, when
    /// it reports them (Anthropic's API does, in every response) — null
    /// for providers that don't (the local stub, Ollama's default
    /// response shape). Capability 062 distinguishes exact counts like
    /// these from estimates; conflating the two would misrepresent which
    /// is which.</summary>
    public int? InputTokens { get; init; }
    public int? OutputTokens { get; init; }
    /// <summary>Real cache-read/cache-creation token counts Anthropic's
    /// API reports on every response (null for providers that don't
    /// support prompt caching at all, like the local stub/Ollama) — the
    /// data capability 058's prompt caching needs to actually measure a
    /// hit rate instead of just assuming the cache helps because the
    /// request marked a prefix cacheable.</summary>
    public int? CacheReadInputTokens { get; init; }
    public int? CacheCreationInputTokens { get; init; }
}

public interface IModelProvider
{
    Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken ct);
}
