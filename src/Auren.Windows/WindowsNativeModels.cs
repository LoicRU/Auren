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

public sealed record WindowInfo
{
    public required int ProcessId { get; init; }
    public required string Title { get; init; }
    public required bool IsVisible { get; init; }
    public int Left { get; init; }
    public int Top { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
}

public sealed record WindowListResult
{
    public required bool Success { get; init; }
    public IReadOnlyList<WindowInfo>? Windows { get; init; }
    public string? Error { get; init; }
}

public sealed record MonitorInfo
{
    public required int Index { get; init; }
    public required bool IsPrimary { get; init; }
    public required int Left { get; init; }
    public required int Top { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
}

public sealed record MonitorListResult
{
    public required bool Success { get; init; }
    public IReadOnlyList<MonitorInfo>? Monitors { get; init; }
    public string? Error { get; init; }
}

public sealed record WindowMoveResult
{
    public required bool Success { get; init; }
    public string? Error { get; init; }
}

public sealed record VolumeResult
{
    public required bool Success { get; init; }
    public float? Level { get; init; }
    public bool? Muted { get; init; }
    /// <summary>Non-null uniquement pour les résultats de volume par application (089) ; null pour le volume global.</summary>
    public int? ProcessId { get; init; }
    public string? Error { get; init; }
}

public sealed record AudioSessionInfo
{
    public required int ProcessId { get; init; }
    public string? ProcessName { get; init; }
    public required float Level { get; init; }
    public required bool Muted { get; init; }
}

public sealed record AudioSessionListResult
{
    public required bool Success { get; init; }
    public IReadOnlyList<AudioSessionInfo>? Sessions { get; init; }
    public string? Error { get; init; }
}

public sealed record PowerProfileResult
{
    public required bool Success { get; init; }
    public PowerProfile? Profile { get; init; }
    public string? Error { get; init; }
}

public sealed record PrivilegeActionResult
{
    public required bool Success { get; init; }
    public int? ExitCode { get; init; }
    public string? Error { get; init; }
}

public enum WindowsHelloResult { Verified, DeviceNotPresent, NotConfiguredForUser, DisabledByPolicy, DeviceBusy, RetriesExhausted, Canceled }

public sealed record WindowsHelloResultInfo
{
    public required bool Success { get; init; }
    public WindowsHelloResult? Result { get; init; }
    public string? Error { get; init; }
}

public sealed record DesktopStateResult
{
    public required bool Success { get; init; }
    public string? DesktopName { get; init; }
    public bool? IsSecureOrLocked { get; init; }
    public string? Error { get; init; }
}

public sealed record SessionInfo
{
    public required int SessionId { get; init; }
    public required string StationName { get; init; }
    public required string State { get; init; }
    public string? UserName { get; init; }
}

public sealed record SessionListResult
{
    public required bool Success { get; init; }
    public IReadOnlyList<SessionInfo>? Sessions { get; init; }
    public string? Error { get; init; }
}

public sealed record ScreenCaptureResult
{
    public required bool Success { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public byte[]? Bmp { get; init; }
    public int RedactedRegionCount { get; init; }
    public string? Error { get; init; }
}

public sealed record OcrLine
{
    public required string Text { get; init; }
    public required int X { get; init; }
    public required int Y { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
}

public sealed record OcrTextResult
{
    public required bool Success { get; init; }
    public string? FullText { get; init; }
    public IReadOnlyList<OcrLine>? Lines { get; init; }
    public string? Error { get; init; }
}

public sealed record AccessibilityNode
{
    public required string Name { get; init; }
    public required string ControlType { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public IReadOnlyList<AccessibilityNode>? Children { get; init; }
}

public sealed record AccessibilityTreeResult
{
    public required bool Success { get; init; }
    public AccessibilityNode? Root { get; init; }
    public string? Error { get; init; }
}
