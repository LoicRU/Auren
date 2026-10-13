using Auren.Contracts;
using Auren.Contracts.ModelRouting;

namespace Auren.Core;

/// <summary>Lets anything expecting a single <see cref="IModelProvider"/>
/// (like HierarchicalSummarizer) transparently use the full ModelRouter
/// instead — real tier selection, real failover, real circuit breakers
/// all still apply; the summarizer itself never needs to know routing
/// exists.</summary>
public sealed class DelegatingProvider(ModelRouter router, ProcessRole caller) : IModelProvider
{
    public Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken ct) =>
        router.RouteAsync(caller, request, ct);
}
