namespace Auren.Contracts.Diagnostics;

public enum CapabilityAvailability { Full, Degraded, Unavailable }

public sealed record CapabilityCompatibility
{
    public required string CapabilityName { get; init; }
    public required CapabilityAvailability Availability { get; init; }
    public required string Reason { get; init; }
}

public sealed record RecommendedConfiguration
{
    public required int SchedulerMaxConcurrency { get; init; }
    public required long DiskQuotaBytes { get; init; }
}

/// <summary>
/// Capability 033, "Matrice de compatibilité et fallbacks automatiques" —
/// turns capability 032's real measurements into real, actionable
/// decisions: how many workers WorkScheduler (022-025) should actually
/// run, how large a disk quota DiskQuotaManager (103) should actually
/// enforce. Not advisory text — Core wires these numbers directly into
/// the components they describe.
/// </summary>
public static class CompatibilityMatrix
{
    public static IReadOnlyList<CapabilityCompatibility> Evaluate(HardwareProfile profile, BenchmarkResult benchmark)
    {
        var results = new List<CapabilityCompatibility>
        {
            EvaluateScheduler(profile),
            EvaluateDiskOperations(profile, benchmark),
            EvaluateMemoryIntensiveWork(profile)
        };
        return results;
    }

    public static RecommendedConfiguration Recommend(HardwareProfile profile)
    {
        // Leave one core free for the OS/other processes — a classic,
        // defensible default rather than saturating every core.
        var maxConcurrency = Math.Max(1, profile.LogicalProcessorCount - 1);

        // Reserve headroom: never recommend using more than half of what's
        // actually free, and never recommend zero for a real disk.
        var quotaBytes = Math.Max(10 * 1024 * 1024, profile.AvailableDiskBytes / 2);

        return new RecommendedConfiguration { SchedulerMaxConcurrency = maxConcurrency, DiskQuotaBytes = quotaBytes };
    }

    private static CapabilityCompatibility EvaluateScheduler(HardwareProfile profile) => profile.LogicalProcessorCount switch
    {
        >= 4 => new CapabilityCompatibility { CapabilityName = "WorkScheduler concurrency", Availability = CapabilityAvailability.Full, Reason = $"{profile.LogicalProcessorCount} logical processors available" },
        >= 2 => new CapabilityCompatibility { CapabilityName = "WorkScheduler concurrency", Availability = CapabilityAvailability.Degraded, Reason = $"only {profile.LogicalProcessorCount} logical processors — concurrency capped low" },
        _ => new CapabilityCompatibility { CapabilityName = "WorkScheduler concurrency", Availability = CapabilityAvailability.Unavailable, Reason = "fewer than 2 logical processors — effectively single-threaded" }
    };

    private static CapabilityCompatibility EvaluateDiskOperations(HardwareProfile profile, BenchmarkResult benchmark)
    {
        if (profile.AvailableDiskBytes < 10 * 1024 * 1024)
            return new CapabilityCompatibility { CapabilityName = "File operations (097-103)", Availability = CapabilityAvailability.Unavailable, Reason = "less than 10MB free disk space" };

        if (profile.AvailableDiskBytes < 500 * 1024 * 1024 || benchmark.DiskWriteThroughputMBps < 5.0)
            return new CapabilityCompatibility { CapabilityName = "File operations (097-103)", Availability = CapabilityAvailability.Degraded, Reason = $"low free space ({profile.AvailableDiskBytes / (1024 * 1024)}MB) or slow disk ({benchmark.DiskWriteThroughputMBps:F1}MB/s)" };

        return new CapabilityCompatibility { CapabilityName = "File operations (097-103)", Availability = CapabilityAvailability.Full, Reason = $"{profile.AvailableDiskBytes / (1024 * 1024)}MB free, {benchmark.DiskWriteThroughputMBps:F1}MB/s measured write throughput" };
    }

    private static CapabilityCompatibility EvaluateMemoryIntensiveWork(HardwareProfile profile)
    {
        const long oneGb = 1024L * 1024 * 1024;
        return profile.AvailableMemoryBytes switch
        {
            >= 2 * oneGb => new CapabilityCompatibility { CapabilityName = "Memory-intensive operations", Availability = CapabilityAvailability.Full, Reason = $"{profile.AvailableMemoryBytes / oneGb}GB available" },
            >= oneGb / 2 => new CapabilityCompatibility { CapabilityName = "Memory-intensive operations", Availability = CapabilityAvailability.Degraded, Reason = $"{profile.AvailableMemoryBytes / (1024 * 1024)}MB available — keep batch sizes small" },
            _ => new CapabilityCompatibility { CapabilityName = "Memory-intensive operations", Availability = CapabilityAvailability.Unavailable, Reason = "less than 512MB available" }
        };
    }
}
