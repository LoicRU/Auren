namespace Auren.Contracts.ModelRouting;

/// <summary>
/// Represents what a real cloud provider's profile would look like
/// (higher quality, real cost, real latency, network-dependent) without
/// pretending to actually call one. This environment has no LLM API
/// credentials and — even if it did — Anthropic's guidance is not to
/// fabricate calls to external services credentials weren't provided
/// for. CompleteAsync always fails with a clearly-labeled configuration
/// error, which is the honest behavior and also the exact thing that
/// makes failover to a local provider genuinely testable: this isn't a
/// mocked-out success path, it's a real failure a real router has to
/// handle.
/// </summary>
public sealed class UnconfiguredCloudProvider : IModelProvider
{
    public static readonly ModelProviderProfile Profile = new()
    {
        Name = "cloud-premium",
        Location = ProviderLocation.Cloud,
        QualityScore = 0.95,
        CostPerCall = 1.0,
        TypicalLatency = TimeSpan.FromSeconds(2),
        HandlesConfidentialData = false
    };

    public Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken ct) =>
        Task.FromResult(new ModelResponse
        {
            Success = false,
            Error = "provider_not_configured: no cloud credentials available in this environment",
            ProviderUsed = Profile.Name
        });
}
