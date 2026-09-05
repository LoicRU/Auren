using Auren.Contracts;

namespace Auren.Core;

/// <summary>
/// Deliberately minimal pub/sub used inside Core to decouple the
/// supervisor from anything that reacts to process lifecycle events
/// (diagnostics, future UI, audit journal capability 011, etc.).
/// Every event carries the correlation id of whatever caused it.
/// </summary>
public sealed class EventBus
{
    public sealed record Event(string Name, string? CorrelationId, DateTimeOffset AtUtc, object? Data);

    private readonly List<Action<Event>> _subscribers = [];
    private readonly object _lock = new();
    private readonly StructuredLogger _logger = new(ProcessRole.Core);

    public void Subscribe(Action<Event> handler)
    {
        lock (_lock) _subscribers.Add(handler);
    }

    public void Publish(string name, string? correlationId, object? data = null)
    {
        var evt = new Event(name, correlationId, DateTimeOffset.UtcNow, data);

        Action<Event>[] snapshot;
        lock (_lock) snapshot = [.. _subscribers];

        foreach (var sub in snapshot)
        {
            try
            {
                sub(evt);
            }
            catch (Exception ex)
            {
                // A subscriber must never be able to take down the bus or
                // the publisher — isolate failures per capability 001's
                // "état, permissions et erreurs visibles" requirement.
                _logger.Error($"EventBus subscriber threw: {ex.Message}", correlationId);
            }
        }
    }
}
