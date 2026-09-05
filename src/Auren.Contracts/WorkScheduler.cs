using System.Diagnostics;

namespace Auren.Contracts;

/// <summary>Named to avoid colliding with the BCL's own
/// System.Threading.Tasks.TaskScheduler, which this is not related to.</summary>
public enum TaskPriority
{
    Low,
    Normal,
    High,
    Critical
}

/// <summary>
/// Capabilities 022 (Scheduler / Priority Engine), 023 (Resource Governor,
/// scoped honestly — see below), 024 (Verrous de ressources et prévention
/// des races), and 025 (Backpressure et files de tâches bornées), built
/// as one component because in practice they're one mechanism: a bounded
/// priority queue, workers gated by a concurrency limit, and a per-resource
/// lock so two tasks that touch the same thing never race regardless of
/// how many workers are free.
///
/// Capability 023 honestly scoped: this environment has no native access
/// to real CPU/GPU/VRAM telemetry (that needs OS-specific APIs — perf
/// counters on Windows, nvml for GPU, etc.), so "Resource Governor" here
/// means a concurrency limit — capping how many tasks execute at once —
/// rather than measuring actual hardware utilization. The mechanism a
/// real resource governor would plug into (a gate that admits work only
/// when capacity allows) is exactly what's built; the signal it reacts to
/// (a fixed worker count today, live GPU/CPU telemetry in a real system)
/// is what's simplified.
/// </summary>
public sealed class WorkScheduler : IAsyncDisposable
{
    public sealed record SubmitResult(bool Accepted, string? RejectReason);

    private sealed class QueuedTask
    {
        public required string TaskId { get; init; }
        public required ProcessRole Subject { get; init; }
        public required string ResourceKey { get; init; }
        public required TaskPriority Priority { get; init; }
        public required Func<CancellationToken, Task<CommandResultPayload>> Work { get; init; }
        public required TaskCompletionSource<CommandResultPayload> Completion { get; init; }
        public required DateTimeOffset EnqueuedAtUtc { get; init; }
        public string? CorrelationId { get; init; }
    }

    private readonly int _capacity;
    private readonly StructuredLogger _logger;

    private readonly object _queueLock = new();
    private readonly PriorityQueue<QueuedTask, (int NegPriority, long Sequence)> _queue = new();
    private long _sequence;
    private int _queuedCount;

    private readonly SemaphoreSlim _workAvailable = new(0, int.MaxValue);
    private readonly SemaphoreSlim _concurrencyGate;

    private readonly object _resourceLocksLock = new();
    private readonly Dictionary<string, SemaphoreSlim> _resourceLocks = [];

    private readonly CancellationTokenSource _shutdownCts = new();
    private readonly List<Task> _workers;

    public int CurrentConcurrentExecutions => _maxConcurrency - _concurrencyGate.CurrentCount;
    private readonly int _maxConcurrency;

    public WorkScheduler(int capacity, int maxConcurrency, StructuredLogger logger)
    {
        _capacity = capacity;
        _maxConcurrency = maxConcurrency;
        _logger = logger;
        _concurrencyGate = new SemaphoreSlim(maxConcurrency, maxConcurrency);
        _workers = Enumerable.Range(0, maxConcurrency)
            .Select(_ => Task.Run(() => WorkerLoopAsync(_shutdownCts.Token)))
            .ToList();
    }

    /// <summary>
    /// Enqueues work and returns a task that completes with the eventual
    /// result. Capability 025's backpressure: if the queue is already at
    /// capacity, the submission is rejected immediately (Success=false,
    /// Error="queue_full") rather than growing without bound or blocking
    /// the caller indefinitely — a caller that can't get in gets a clear,
    /// fast answer instead of an unbounded wait.
    /// </summary>
    public Task<CommandResultPayload> SubmitAsync(
        ProcessRole subject, string resourceKey, TaskPriority priority,
        Func<CancellationToken, Task<CommandResultPayload>> work, string? correlationId = null)
    {
        QueuedTask task;
        lock (_queueLock)
        {
            if (_queuedCount >= _capacity)
            {
                _logger.Warn($"Scheduler queue full (capacity={_capacity}); rejecting task for {subject} (resource={resourceKey}).", correlationId);
                var rejectedTcs = new TaskCompletionSource<CommandResultPayload>();
                rejectedTcs.SetResult(new CommandResultPayload { Success = false, Error = "queue_full" });
                return rejectedTcs.Task;
            }

            task = new QueuedTask
            {
                TaskId = Guid.NewGuid().ToString("N"),
                Subject = subject,
                ResourceKey = resourceKey,
                Priority = priority,
                Work = work,
                Completion = new TaskCompletionSource<CommandResultPayload>(TaskCreationOptions.RunContinuationsAsynchronously),
                EnqueuedAtUtc = DateTimeOffset.UtcNow,
                CorrelationId = correlationId
            };

            _queue.Enqueue(task, (-(int)priority, _sequence++));
            _queuedCount++;
        }

        _logger.Info($"Scheduler: task {task.TaskId} enqueued for {subject} (resource={resourceKey}, priority={priority}).", correlationId);
        _workAvailable.Release();
        return task.Completion.Task;
    }

    private async Task WorkerLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _workAvailable.WaitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            QueuedTask? task;
            lock (_queueLock)
            {
                if (!_queue.TryDequeue(out task, out _)) continue;
                _queuedCount--;
            }

            // Capability 023 (scoped): admit only up to maxConcurrency
            // tasks executing at once, system-wide.
            await _concurrencyGate.WaitAsync(ct);
            try
            {
                // Capability 024: two tasks naming the same resource key
                // never execute concurrently, regardless of how many
                // workers or how much concurrency budget is free.
                var resourceLock = GetOrCreateResourceLock(task.ResourceKey);
                await resourceLock.WaitAsync(ct);
                try
                {
                    var queueWait = DateTimeOffset.UtcNow - task.EnqueuedAtUtc;
                    var sw = Stopwatch.StartNew();
                    CommandResultPayload result;
                    try
                    {
                        result = await task.Work(ct);
                    }
                    catch (Exception ex)
                    {
                        // A task's own failure must never take the worker
                        // loop down with it — the next task still gets a
                        // chance, and this caller still gets a real answer
                        // instead of hanging forever.
                        result = new CommandResultPayload { Success = false, Error = ex.Message };
                    }
                    sw.Stop();

                    _logger.Info(
                        $"Scheduler: task {task.TaskId} completed (success={result.Success}, queueWaitMs={queueWait.TotalMilliseconds:F0}, execMs={sw.Elapsed.TotalMilliseconds:F0}).",
                        task.CorrelationId);
                    task.Completion.TrySetResult(result);
                }
                finally
                {
                    resourceLock.Release();
                }
            }
            finally
            {
                _concurrencyGate.Release();
            }
        }
    }

    private SemaphoreSlim GetOrCreateResourceLock(string resourceKey)
    {
        lock (_resourceLocksLock)
        {
            if (!_resourceLocks.TryGetValue(resourceKey, out var sem))
            {
                sem = new SemaphoreSlim(1, 1);
                _resourceLocks[resourceKey] = sem;
            }
            return sem;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _shutdownCts.CancelAsync();
        // Release enough permits that every blocked worker wakes up, sees
        // cancellation, and exits — rather than leaking blocked tasks.
        _workAvailable.Release(_maxConcurrency);
        try { await Task.WhenAll(_workers); } catch (OperationCanceledException) { /* expected */ }
    }
}
