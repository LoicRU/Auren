using System.Diagnostics;

namespace Auren.Contracts.ModelRouting;

/// <summary>
/// A genuinely local provider: no network call, no external dependency,
/// runs entirely in-process. Deliberately NOT pretending to be a real
/// local LLM (that would need something like llama.cpp integration,
/// out of scope here) — it's a clearly-labeled deterministic stand-in,
/// so the router's behavior around it is honest to test against rather
/// than built on a fiction. What this proves is real: the routing,
/// failover, and policy-gating mechanics around a provider, exercised
/// against an actual IModelProvider implementation that actually runs.
/// </summary>
public sealed class LocalStubProvider : IModelProvider
{
    public static readonly ModelProviderProfile Profile = new()
    {
        Name = "local-stub",
        Location = ProviderLocation.Local,
        QualityScore = 0.4,
        CostPerCall = 0.0,
        TypicalLatency = TimeSpan.FromMilliseconds(20),
        HandlesConfidentialData = true
    };

    public Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var output = $"[local-stub] Acknowledged a {request.Prompt.Length}-character prompt. " +
                     "This is a deterministic placeholder response, not a real model completion.";
        sw.Stop();

        return Task.FromResult(new ModelResponse
        {
            Success = true,
            Output = output,
            ProviderUsed = Profile.Name,
            Duration = sw.Elapsed
        });
    }
}
