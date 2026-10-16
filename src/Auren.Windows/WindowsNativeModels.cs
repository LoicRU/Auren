namespace Auren.Windows;

public sealed record ActiveWindowResult
{
    public required bool Success { get; init; }
    public string? Title { get; init; }
    public int ProcessId { get; init; }
    public string? ProcessName { get; init; }
    public string? Error { get; init; }
}

public sealed record AppActionResult
{
    public required bool Success { get; init; }
    public int? ProcessId { get; init; }
    public string? Error { get; init; }
}

public sealed record SystemPowerActionResult
{
    public required bool Success { get; init; }
    public string? Error { get; init; }
}

public sealed record ProcessInfoItem
{
    public required int ProcessId { get; init; }
    public required string ProcessName { get; init; }
    public string? MainWindowTitle { get; init; }
    public DateTime? StartTimeUtc { get; init; }
}

public sealed record ProcessListResult
{
    public required bool Success { get; init; }
    public IReadOnlyList<ProcessInfoItem>? Processes { get; init; }
    public string? Error { get; init; }
}

public sealed record ProcessActionResult
{
    public required bool Success { get; init; }
    public bool Forced { get; init; }
    public string? Error { get; init; }
}
