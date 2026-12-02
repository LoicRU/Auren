using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Auren.Contracts.Diagnostics;

public sealed record HardwareProfile
{
    public required int LogicalProcessorCount { get; init; }
    public required long AvailableMemoryBytes { get; init; }
    public required long AvailableDiskBytes { get; init; }
    public required long TotalDiskBytes { get; init; }
    public required string OSDescription { get; init; }
    public required Architecture ProcessArchitecture { get; init; }
}

public sealed record BenchmarkResult
{
    public required TimeSpan CpuBenchmarkDuration { get; init; }
    public required double DiskWriteThroughputMBps { get; init; }
}

/// <summary>
/// Capability 032, "Détection et benchmark du matériel" — every number
/// here is measured on the machine this actually runs on, not asserted.
/// Cross-platform on purpose (Environment/RuntimeInformation/DriveInfo/GC
/// APIs, not /proc parsing) since AUREN targets Windows first but this dev environment is Linux — the same code path must produce honest numbers on
/// either.
/// </summary>
public static class HardwareInspector
{
    public static HardwareProfile DetectProfile(string diskPathToCheck)
    {
        var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(diskPathToCheck)) ?? "/");
        var gcInfo = GC.GetGCMemoryInfo();

        return new HardwareProfile
        {
            LogicalProcessorCount = Environment.ProcessorCount,
            AvailableMemoryBytes = gcInfo.TotalAvailableMemoryBytes,
            AvailableDiskBytes = drive.AvailableFreeSpace,
            TotalDiskBytes = drive.TotalSize,
            OSDescription = RuntimeInformation.OSDescription,
            ProcessArchitecture = RuntimeInformation.ProcessArchitecture
        };
    }

    /// <summary>Real, measured numbers: a fixed chain of actual SHA-256
    /// hashing for CPU (each round hashes the previous round's output, so
    /// the work can't be optimized away), and a real file write+flush for
    /// disk — not looked up from a table, not simulated.</summary>
    public static BenchmarkResult RunBenchmark(string tempDir)
    {
        var cpuSw = Stopwatch.StartNew();
        var hash = new byte[32];
        RandomNumberGenerator.Fill(hash);
        for (var i = 0; i < 200_000; i++)
            hash = SHA256.HashData(hash);
        cpuSw.Stop();

        Directory.CreateDirectory(tempDir);
        var benchFilePath = Path.Combine(tempDir, $"bench-{Guid.NewGuid():N}.tmp");
        const int diskTestSizeBytes = 20 * 1024 * 1024;
        var diskBuffer = new byte[diskTestSizeBytes];
        RandomNumberGenerator.Fill(diskBuffer);

        var diskSw = Stopwatch.StartNew();
        using (var stream = new FileStream(benchFilePath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 1 << 20, FileOptions.WriteThrough))
        {
            stream.Write(diskBuffer);
            stream.Flush(flushToDisk: true);
        }
        diskSw.Stop();
        File.Delete(benchFilePath);

        var throughputMBps = (diskTestSizeBytes / (1024.0 * 1024.0)) / diskSw.Elapsed.TotalSeconds;

        return new BenchmarkResult { CpuBenchmarkDuration = cpuSw.Elapsed, DiskWriteThroughputMBps = throughputMBps };
    }
}
