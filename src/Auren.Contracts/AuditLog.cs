using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Auren.Contracts;

/// <summary>
/// Capability 011, "Action provenance et journal d'audit", and capability
/// 012, "Action Receipts et preuve de résultat" — one journal, two entry
/// kinds, because a receipt only means something in relation to the
/// decision that authorized it.
///
/// Deliberately NOT built on AtomicFile: that pattern rewrites the whole
/// file on every save, which is wrong for an audit trail (it would mean
/// briefly holding the entire history in memory just to add one line, and
/// touches every historical byte on every append — expensive, and it
/// makes "what changed" harder to reason about). Instead this is a true
/// append-only JSONL file: each entry is written once, forced to disk,
/// and never rewritten. Tamper-evidence comes from a SHA-256 hash chain,
/// not from file permissions — even Core itself can't quietly edit an
/// old entry without VerifyIntegrity() noticing.
/// </summary>
public sealed class AuditLog
{
    private const string GenesisHash = "GENESIS";

    // No BOM: this file is meant to be readable by any external tool
    // (grep, jq, a SIEM, a future dashboard) as plain line-delimited
    // JSON — a leading byte-order-mark would silently break naive
    // line-based parsers on the very first line.
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };

    private readonly string _path;
    private readonly StructuredLogger _logger;
    private readonly object _lock = new();
    private long _nextSequenceNumber;
    private string _lastEntryHash;

    public AuditLog(string path, StructuredLogger logger)
    {
        _path = path;
        _logger = logger;
        (_nextSequenceNumber, _lastEntryHash) = RecoverTail();
    }

    public AuditEntry AppendPolicyDecision(string correlationId, ProcessRole subject, string resource, string action, bool allowed, string? denyReason) =>
        Append(AuditEntryKind.PolicyDecision, correlationId, subject, resource, action, allowed, denyReason, null, null);

    public AuditEntry AppendActionReceipt(string correlationId, ProcessRole subject, string resource, string action, bool success, string? resultSummary) =>
        Append(AuditEntryKind.ActionReceipt, correlationId, subject, resource, action, null, null, success, resultSummary is null ? null : StructuredLogger.Redact(resultSummary));

    private AuditEntry Append(
        AuditEntryKind kind, string correlationId, ProcessRole subject, string resource, string action,
        bool? policyAllowed, string? policyDenyReason, bool? resultSuccess, string? resultSummary)
    {
        lock (_lock)
        {
            var seq = _nextSequenceNumber;
            var entryId = Guid.NewGuid().ToString("N");
            var timestamp = DateTimeOffset.UtcNow;

            var hash = ComputeHash(_lastEntryHash, seq, entryId, timestamp, kind, correlationId, subject, resource, action, policyAllowed, policyDenyReason, resultSuccess, resultSummary);

            var entry = new AuditEntry
            {
                SequenceNumber = seq,
                EntryId = entryId,
                TimestampUtc = timestamp,
                Kind = kind,
                CorrelationId = correlationId,
                Subject = subject,
                Resource = resource,
                Action = action,
                PolicyAllowed = policyAllowed,
                PolicyDenyReason = policyDenyReason,
                ResultSuccess = resultSuccess,
                ResultSummary = resultSummary,
                PreviousEntryHash = _lastEntryHash,
                EntryHash = hash
            };

            var json = JsonSerializer.Serialize(entry, JsonOptions);

            // Append-only, forced to disk — a crash right after this call
            // returns has genuinely durable data, not just OS-buffered data.
            using (var stream = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(stream, Utf8NoBom))
            {
                writer.Write(json);
                writer.Write('\n');
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            _nextSequenceNumber = seq + 1;
            _lastEntryHash = hash;
            return entry;
        }
    }

    /// <summary>
    /// Re-derives (NextSequenceNumber, LastEntryHash) from disk on
    /// startup. If the last line is malformed — a torn write from a crash
    /// mid-append — it is discarded and the file truncated to the last
    /// fully-durable entry, rather than the whole log being rejected.
    /// This is the capability's "crash au milieu d'une transaction"
    /// requirement made concrete: recovery degrades gracefully to "lose
    /// at most the one unfinished entry", never to corruption or data loss
    /// of anything that was actually durable.
    /// </summary>
    private (long NextSeq, string LastHash) RecoverTail()
    {
        if (!File.Exists(_path))
            return (0, GenesisHash);

        var lines = File.ReadAllLines(_path);
        var validCount = 0;
        long lastSeq = -1;
        var lastHash = GenesisHash;

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) { validCount++; continue; }

            AuditEntry? entry;
            try
            {
                entry = JsonSerializer.Deserialize<AuditEntry>(line, JsonOptions);
            }
            catch (JsonException)
            {
                entry = null;
            }

            if (entry is null) break; // torn write or corruption: stop here, don't trust anything from this point on

            lastSeq = entry.SequenceNumber;
            lastHash = entry.EntryHash;
            validCount++;
        }

        if (validCount < lines.Length)
        {
            _logger.Warn($"AuditLog: discarded {lines.Length - validCount} malformed trailing line(s) on recovery (likely a torn write from a prior crash). {validCount} entries kept.");
            File.WriteAllLines(_path, lines.Take(validCount));
        }

        return (lastSeq + 1, lastHash);
    }

    /// <summary>Walks the entire chain from genesis, recomputing every
    /// hash. Returns the first point of disagreement, if any — either the
    /// chain link (PreviousEntryHash mismatch, meaning an entry was
    /// deleted or reordered) or the entry's own hash (meaning its content
    /// was edited in place).</summary>
    public AuditIntegrityResult VerifyIntegrity()
    {
        if (!File.Exists(_path))
            return AuditIntegrityResult.Ok();

        var expectedPrevious = GenesisHash;

        foreach (var line in File.ReadLines(_path))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            AuditEntry? entry;
            try
            {
                entry = JsonSerializer.Deserialize<AuditEntry>(line, JsonOptions);
            }
            catch (JsonException)
            {
                return AuditIntegrityResult.Broken(-1, "Unparseable entry (not valid JSON).");
            }

            if (entry is null)
                return AuditIntegrityResult.Broken(-1, "Null entry.");

            if (entry.PreviousEntryHash != expectedPrevious)
                return AuditIntegrityResult.Broken(entry.SequenceNumber, "PreviousEntryHash does not match the prior entry — an entry was deleted, inserted, or reordered.");

            var recomputed = ComputeHash(
                entry.PreviousEntryHash, entry.SequenceNumber, entry.EntryId, entry.TimestampUtc, entry.Kind,
                entry.CorrelationId, entry.Subject, entry.Resource, entry.Action,
                entry.PolicyAllowed, entry.PolicyDenyReason, entry.ResultSuccess, entry.ResultSummary);

            if (recomputed != entry.EntryHash)
                return AuditIntegrityResult.Broken(entry.SequenceNumber, "EntryHash does not match recomputed hash — this entry's content was modified after being written.");

            expectedPrevious = entry.EntryHash;
        }

        return AuditIntegrityResult.Ok();
    }

    public IReadOnlyList<AuditEntry> ReadAll()
    {
        if (!File.Exists(_path)) return [];

        var results = new List<AuditEntry>();
        foreach (var line in File.ReadLines(_path))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var entry = JsonSerializer.Deserialize<AuditEntry>(line, JsonOptions);
            if (entry is not null) results.Add(entry);
        }
        return results;
    }

    private static string ComputeHash(
        string previousHash, long sequenceNumber, string entryId, DateTimeOffset timestamp, AuditEntryKind kind,
        string correlationId, ProcessRole subject, string resource, string action,
        bool? policyAllowed, string? policyDenyReason, bool? resultSuccess, string? resultSummary)
    {
        // Simple delimited canonical form rather than a full canonical-JSON
        // library (unavailable without NuGet access here): deterministic,
        // and every field that matters is included, which is what a hash
        // chain actually needs — not RFC-grade JSON canonicalization.
        var canonical = string.Join("|",
            previousHash, sequenceNumber, entryId, timestamp.ToString("O"), kind,
            correlationId, subject, resource, action,
            policyAllowed, policyDenyReason, resultSuccess, resultSummary);

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
