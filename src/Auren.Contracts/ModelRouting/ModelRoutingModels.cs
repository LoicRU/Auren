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
}

public sealed record ModelResponse
{
    public required bool Success { get; init; }
    public string? Output { get; init; }
    public string? ProviderUsed { get; init; }
    public string? Error { get; init; }
    public TimeSpan Duration { get; init; }
}

public interface IModelProvider
{
    Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken ct);
}
