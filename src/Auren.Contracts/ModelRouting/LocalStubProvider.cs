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
        HandlesConfidentialData = true,
        // Not an invented market price: a structural fact about this
        // specific class — CompleteAsync above makes no network call and
        // no external request of any kind, so every rate is genuinely,
        // verifiably zero, not merely unmeasured.
        Pricing = new ModelPricing
        {
            InputUsdPerMillionTokens = 0, OutputUsdPerMillionTokens = 0,
            CacheReadUsdPerMillionTokens = 0, CacheCreationUsdPerMillionTokens = 0,
            SourceAndDate = "Structural: LocalStubProvider makes no network call, 2026-10-13"
        }
    };

    public Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        // Mirrors the same reassembly OllamaProvider does for
        // StableSystemPrompt, so the reported length reflects what a
        // real provider would actually have received — this stub stays
        // honest about input size even though it never reads the content.
        var effectiveLength = (request.StableSystemPrompt?.Length ?? 0) + request.Prompt.Length;
        var output = $"[local-stub] Acknowledged a {effectiveLength}-character prompt. " +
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
