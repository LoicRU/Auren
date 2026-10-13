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
    public required double CostPerCall { get; init; }
    public required TimeSpan TypicalLatency { get; init; }
    public required bool HandlesConfidentialData { get; init; }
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
}

public interface IModelProvider
{
    Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken ct);
}
