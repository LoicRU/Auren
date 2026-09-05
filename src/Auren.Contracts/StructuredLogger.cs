using System.Text.Json;
using System.Text.RegularExpressions;

namespace Auren.Contracts;

/// <summary>
/// Minimal structured logger: one JSON line per event, always carries
/// correlation_id when available, always redacts known secret patterns
/// before the line ever reaches stdout or disk.
///
/// Capability 028, "Logs structurés et redaction de secrets" — the doc is
/// explicit that this is not optional and applies everywhere, so it lives
/// in Contracts rather than being reimplemented per process.
/// </summary>
public sealed class StructuredLogger
{
    private readonly ProcessRole _role;
    private readonly TextWriter _sink;
    private readonly object _lock = new();

    // Deliberately conservative: better to over-redact than leak a secret.
    // Matches "secret:", "password=", "api_key:", bearer tokens, etc.
    private static readonly Regex[] SecretPatterns =
    [
        new Regex(@"(?i)(secret|password|token|api[_-]?key)\s*[:=]\s*(\S+)", RegexOptions.Compiled),
        new Regex(@"(?i)bearer\s+[a-z0-9\-_\.]+", RegexOptions.Compiled),
    ];

    public StructuredLogger(ProcessRole role, TextWriter? sink = null)
    {
        _role = role;
        _sink = sink ?? Console.Out;
    }

    public void Info(string message, string? correlationId = null, object? data = null) =>
        Write("info", message, correlationId, data);

    public void Warn(string message, string? correlationId = null, object? data = null) =>
        Write("warn", message, correlationId, data);

    public void Error(string message, string? correlationId = null, object? data = null) =>
        Write("error", message, correlationId, data);

    private void Write(string level, string message, string? correlationId, object? data)
    {
        var redactedMessage = Redact(message);
        var dataJson = data is null ? null : Redact(JsonSerializer.Serialize(data));

        var line = JsonSerializer.Serialize(new
        {
            ts = DateTimeOffset.UtcNow.ToString("O"),
            level,
            role = _role.ToString(),
            correlation_id = correlationId,
            message = redactedMessage,
            data = dataJson
        });

        lock (_lock)
        {
            _sink.WriteLine(line);
        }
    }

    public static string Redact(string input)
    {
        var output = input;
        foreach (var pattern in SecretPatterns)
            output = pattern.Replace(output, m => m.Value[..Math.Min(12, m.Value.Length)] + "***REDACTED***");
        return output;
    }
}
