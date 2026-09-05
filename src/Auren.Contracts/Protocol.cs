using System.Text.Json.Serialization;

namespace Auren.Contracts;

/// <summary>
/// Every process in the AUREN architecture. Matches capability 001:
/// "Architecture multi-processus Core / Session Agent / Audio / Tools / UI".
/// </summary>
public enum ProcessRole
{
    Core,
    SessionAgent,
    Audio,
    Tools,
    UI
}

/// <summary>
/// The kind of an IPC message. Kept as a small closed set on purpose —
/// the contract must be explicit and typed (per "Contrats de données
/// typés et validation de schéma", capability 003), not a free-form blob.
/// </summary>
public enum IpcMessageType
{
    Hello,          // child -> core: process announces itself
    HelloAck,       // core -> child: handshake accepted
    Heartbeat,      // child -> core: liveness ping
    HeartbeatAck,   // core -> child
    Command,        // core -> child: "do this"
    CommandResult,  // child -> core: result of a Command
    PolicyDenied,   // core -> child: a Command was rejected before dispatch
    Shutdown        // core -> child: graceful stop request
}

/// <summary>
/// The envelope for every message that crosses a process boundary.
/// CorrelationId is mandatory: capability 004 (Event Bus + corrélation)
/// and capability 011 (Action provenance et journal d'audit) both
/// depend on being able to trace one logical action across processes.
/// </summary>
public sealed record IpcMessage
{
    public required string CorrelationId { get; init; }
    public required IpcMessageType Type { get; init; }
    public required ProcessRole From { get; init; }
    public required ProcessRole To { get; init; }
    public required DateTimeOffset Timestamp { get; init; }

    /// <summary>Free-form payload, serialized as JSON text. Kept as a string
    /// (rather than object) so the envelope itself never needs a polymorphic
    /// JSON converter — only the payload does, and only when a handler
    /// actually needs to read it.</summary>
    public string? PayloadJson { get; init; }

    public static IpcMessage New(ProcessRole from, ProcessRole to, IpcMessageType type, string? payloadJson = null) =>
        new()
        {
            CorrelationId = Guid.NewGuid().ToString("N"),
            Type = type,
            From = from,
            To = to,
            Timestamp = DateTimeOffset.UtcNow,
            PayloadJson = payloadJson
        };
}

/// <summary>Payload for IpcMessageType.Command.</summary>
public sealed record CommandPayload
{
    public required string Action { get; init; }
    public string? ArgsJson { get; init; }
    /// <summary>Risk level drives Policy Engine evaluation — capability 009,
    /// "Niveaux de risque et matrice de permissions".</summary>
    public required RiskLevel Risk { get; init; }
}

public enum RiskLevel
{
    Low,
    Medium,
    High
}

/// <summary>Payload for IpcMessageType.CommandResult.</summary>
public sealed record CommandResultPayload
{
    public required bool Success { get; init; }
    public string? ResultJson { get; init; }
    public string? Error { get; init; }
}

/// <summary>Payload for IpcMessageType.PolicyDenied.</summary>
public sealed record PolicyDeniedPayload
{
    public required string Reason { get; init; }
}

/// <summary>
/// A process's self-reported health, polled by the Core supervisor.
/// Capability 027, "Health checks et watchdog".
/// </summary>
public sealed record HealthStatus
{
    public required ProcessRole Role { get; init; }
    public required bool Healthy { get; init; }
    public required DateTimeOffset LastHeartbeatUtc { get; init; }
    public string? Detail { get; init; }
}

[JsonSerializable(typeof(IpcMessage))]
[JsonSerializable(typeof(CommandPayload))]
[JsonSerializable(typeof(CommandResultPayload))]
[JsonSerializable(typeof(PolicyDeniedPayload))]
[JsonSerializable(typeof(HealthStatus))]
public partial class AurenJsonContext : JsonSerializerContext
{
}
