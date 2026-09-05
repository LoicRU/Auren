using System.Security.Cryptography;
using System.Text;
using Auren.Contracts;

namespace Auren.Secrets;

public sealed record SecretAccessResult
{
    public required bool Success { get; init; }
    public string? Value { get; init; }
    public string? Error { get; init; }
}

/// <summary>
/// Capability 006, "Coffre-fort de secrets local". Every secret is
/// AES-256-GCM encrypted with the current DEK from a <see cref="KeyRing"/>;
/// access is deny-by-default per (role, name-prefix) — this is the
/// deterministic gate the spec insists on ("Placer la décision de
/// sécurité dans un moteur déterministe hors LLM"), not something an
/// LLM ever gets to decide. No secret value is ever passed to the
/// logger, under any code path — audit entries record who/what/when,
/// never the value itself.
/// </summary>
public sealed class SecretsVault
{
    private sealed record SecretRecord(
        string Name,
        int KeyVersion,
        byte[] Nonce,
        byte[] Ciphertext,
        byte[] Tag,
        DateTimeOffset CreatedUtc,
        DateTimeOffset UpdatedUtc);

    private sealed record VaultFile(List<SecretRecord> Secrets);

    /// <summary>
    /// Capability 013, "Universal Undo / rollback / compensation", scoped
    /// to where it has real meaning in this codebase today: reverting a
    /// secret write or delete back to its exact prior state. Deliberately
    /// NOT bolted onto ProcessSupervisor's ping/crash demo commands — those
    /// have no meaningful "previous state" to restore, and a fake undo
    /// there would just be theater. Real Tools actions (file ops, etc.)
    /// get this same treatment once they exist.
    ///
    /// The compensating data is the previous *encrypted* SecretRecord
    /// itself — capturing it costs nothing extra (no decrypt/re-encrypt
    /// needed) and never puts a plaintext value anywhere outside the
    /// vault's normal encryption boundary, unlike a generic undo registry
    /// would if it tried to store "the old value" itself.
    /// </summary>
    private sealed record UndoEntry
    {
        public required string EntryId { get; init; }
        public required string OriginalCorrelationId { get; init; }
        public required string SecretName { get; init; }
        public required string OriginalAction { get; init; } // "write" | "delete"
        public required SecretRecord? PreviousRecord { get; init; } // null = didn't exist before this action
        public required DateTimeOffset CreatedUtc { get; init; }
        public required DateTimeOffset ExpiresUtc { get; init; }
        public bool Consumed { get; init; }
    }

    private sealed record UndoFile(List<UndoEntry> Entries);

    private readonly string _undoPath;
    private readonly TimeSpan _undoWindow;
    private List<UndoEntry> _undoEntries;

    private readonly string _vaultPath;
    private readonly KeyRing _keyRing;
    private readonly StructuredLogger _logger;
    private readonly PolicyEngine _policy;
    private readonly AuditLog _auditLog;
    private Dictionary<string, SecretRecord> _secrets;

    /// <summary>True if any stored secret is encrypted under a DEK version
    /// older than the key ring's current version — i.e. a rotation was
    /// started but not finished (interrupted by a crash, most likely).
    /// Surfaced rather than hidden, per the spec's "état dégradé explicite"
    /// requirement.</summary>
    public bool HasPendingRotation => _secrets.Values.Any(s => s.KeyVersion != _keyRing.CurrentVersion);

    public SecretsVault(
        string vaultPath,
        KeyRing keyRing,
        StructuredLogger logger,
        PolicyEngine policy,
        AuditLog auditLog,
        TimeSpan? undoWindow = null)
    {
        _vaultPath = vaultPath;
        _keyRing = keyRing;
        _logger = logger;
        _policy = policy;
        _auditLog = auditLog;
        _undoPath = vaultPath + ".undo";
        _undoWindow = undoWindow ?? TimeSpan.FromHours(1);

        var loaded = AtomicFile.LoadJson<VaultFile>(_vaultPath);
        _secrets = loaded?.Secrets.ToDictionary(s => s.Name) ?? [];
        _undoEntries = AtomicFile.LoadJson<UndoFile>(_undoPath)?.Entries ?? [];

        if (HasPendingRotation)
            _logger.Warn($"Vault loaded with a pending key rotation: some secrets still under an older DEK version (current={_keyRing.CurrentVersion}).");
    }

    /// <summary>Every secret access now goes through the central
    /// PolicyEngine (capabilities 008/009/010) instead of a hardcoded ACL —
    /// this is exactly the "elle remplacera... l'ACL codée en dur du vault"
    /// step promised when 006/007 shipped. Reads are Medium risk, writes
    /// and deletes are High: modifying what a secret contains is treated
    /// as more sensitive than reading it. Every decision is also recorded
    /// in the audit journal (capability 011) before this method returns.</summary>
    private PolicyDecision Authorize(ProcessRole caller, string name, string action, RiskLevel risk, string correlationId)
    {
        var resource = $"vault:{name}";
        var decision = _policy.Evaluate(new PolicyRequest { Subject = caller, Resource = resource, Action = action, Risk = risk }, correlationId);
        _auditLog.AppendPolicyDecision(correlationId, caller, resource, action, decision.Allowed, decision.Reason);
        return decision;
    }

    public SecretAccessResult Set(ProcessRole caller, string name, string plaintextValue, string correlationId)
    {
        var decision = Authorize(caller, name, "write", RiskLevel.High, correlationId);
        if (!decision.Allowed)
            return new SecretAccessResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        var previous = _secrets.GetValueOrDefault(name);

        var (version, dek) = _keyRing.GetCurrentDek();
        try
        {
            var record = Encrypt(name, plaintextValue, version, dek);
            var now = DateTimeOffset.UtcNow;
            _secrets[name] = record with
            {
                CreatedUtc = previous?.CreatedUtc ?? now,
                UpdatedUtc = now
            };
            Persist();
            RecordUndo(correlationId, name, "write", previous);

            _logger.Info($"Secret '{name}' written by {caller}.", correlationId);
            _auditLog.AppendActionReceipt(correlationId, caller, $"vault:{name}", "write", true, "written");
            return new SecretAccessResult { Success = true };
        }
        finally
        {
            Array.Clear(dek);
        }
    }

    public SecretAccessResult Get(ProcessRole caller, string name, string correlationId)
    {
        var decision = Authorize(caller, name, "read", RiskLevel.Medium, correlationId);
        if (!decision.Allowed)
            return new SecretAccessResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (!_secrets.TryGetValue(name, out var record))
        {
            _logger.Warn($"Secret '{name}' not found (requested by {caller}).", correlationId);
            _auditLog.AppendActionReceipt(correlationId, caller, $"vault:{name}", "read", false, "not_found");
            return new SecretAccessResult { Success = false, Error = "not_found" };
        }

        var dek = _keyRing.GetDekForVersion(record.KeyVersion);
        try
        {
            var plaintext = Decrypt(record, dek);
            _logger.Info($"Secret '{name}' read by {caller}.", correlationId);
            // The receipt proves a read happened and succeeded — it never
            // carries the value itself, only the fact and its outcome.
            _auditLog.AppendActionReceipt(correlationId, caller, $"vault:{name}", "read", true, "value_returned");
            return new SecretAccessResult { Success = true, Value = plaintext };
        }
        finally
        {
            Array.Clear(dek);
        }
    }

    public SecretAccessResult Delete(ProcessRole caller, string name, string correlationId)
    {
        var decision = Authorize(caller, name, "delete", RiskLevel.High, correlationId);
        if (!decision.Allowed)
            return new SecretAccessResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        var previous = _secrets.GetValueOrDefault(name);
        var removed = _secrets.Remove(name);
        if (removed)
        {
            Persist();
            RecordUndo(correlationId, name, "delete", previous);
        }

        _logger.Info($"Secret '{name}' {(removed ? "deleted" : "delete-no-op (not found)")} by {caller}.", correlationId);
        _auditLog.AppendActionReceipt(correlationId, caller, $"vault:{name}", "delete", removed, removed ? "deleted" : "not_found");
        return new SecretAccessResult { Success = removed, Error = removed ? null : "not_found" };
    }

    /// <summary>
    /// Reverts the write or delete identified by <paramref name="originalCorrelationId"/>
    /// back to its exact prior state. Itself goes through the Policy
    /// Engine like any other action (resource "vault:{name}", action
    /// "undo") — being able to trigger a write/delete doesn't
    /// automatically grant the ability to undo one, since undo can
    /// resurrect a secret someone else just deliberately deleted.
    ///
    /// Anti-replay: each undo record can be consumed exactly once, and
    /// that consumption is persisted immediately — the same pattern as
    /// one-shot PolicyEngine grants, and for the same reason (a replayed
    /// undo must never be able to flip state back and forth).
    /// </summary>
    public SecretAccessResult Undo(ProcessRole caller, string originalCorrelationId, string undoCorrelationId)
    {
        var idx = _undoEntries.FindIndex(e => e.OriginalCorrelationId == originalCorrelationId);
        if (idx < 0)
        {
            _auditLog.AppendActionReceipt(undoCorrelationId, caller, "vault:*", "undo", false, "no_undo_record");
            return new SecretAccessResult { Success = false, Error = "no_undo_record" };
        }

        var entry = _undoEntries[idx];
        var resource = $"vault:{entry.SecretName}";

        var decision = Authorize(caller, entry.SecretName, "undo", RiskLevel.High, undoCorrelationId);
        if (!decision.Allowed)
            return new SecretAccessResult { Success = false, Error = $"policy_denied: {decision.Reason}" };

        if (entry.Consumed)
        {
            _auditLog.AppendActionReceipt(undoCorrelationId, caller, resource, "undo", false, "already_consumed");
            return new SecretAccessResult { Success = false, Error = "already_consumed" };
        }

        if (DateTimeOffset.UtcNow > entry.ExpiresUtc)
        {
            _auditLog.AppendActionReceipt(undoCorrelationId, caller, resource, "undo", false, "expired");
            return new SecretAccessResult { Success = false, Error = "expired" };
        }

        if (entry.PreviousRecord is null)
            _secrets.Remove(entry.SecretName); // it didn't exist before the original action -> undo means remove it again
        else
            _secrets[entry.SecretName] = entry.PreviousRecord;
        Persist();

        _undoEntries[idx] = entry with { Consumed = true };
        PersistUndo();

        _logger.Info($"Secret '{entry.SecretName}' undo applied by {caller}: reverted '{entry.OriginalAction}' from correlation {originalCorrelationId}.", undoCorrelationId);
        _auditLog.AppendActionReceipt(undoCorrelationId, caller, resource, "undo", true, $"reverted_{entry.OriginalAction}");
        return new SecretAccessResult { Success = true };
    }

    private void RecordUndo(string correlationId, string name, string action, SecretRecord? previous)
    {
        var now = DateTimeOffset.UtcNow;
        _undoEntries.Add(new UndoEntry
        {
            EntryId = Guid.NewGuid().ToString("N"),
            OriginalCorrelationId = correlationId,
            SecretName = name,
            OriginalAction = action,
            PreviousRecord = previous,
            CreatedUtc = now,
            ExpiresUtc = now + _undoWindow,
            Consumed = false
        });
        PersistUndo();
    }

    /// <summary>
    /// Rotates to a new DEK version and re-encrypts every stored secret
    /// under it. Ordering matters for crash safety: the new key is
    /// registered and persisted in the KeyRing FIRST — at that point old
    /// secrets are still fully readable via their existing (older) key
    /// version, so nothing is broken even if this method never returns.
    /// Only once every secret has been successfully re-encrypted in memory
    /// do we atomically persist the vault file. A crash between those two
    /// steps just leaves HasPendingRotation true; it never corrupts data.
    ///
    /// <paramref name="injectCrashAfterKeyRingPersist"/> exists purely for
    /// the automated crash-recovery test — it throws at exactly that point
    /// to prove the ordering claim above, rather than asking the test to
    /// take it on faith.
    /// </summary>
    public int RotateKey(bool injectCrashAfterKeyRingPersist = false)
    {
        var rotationCorrelationId = Guid.NewGuid().ToString("N");
        var newVersion = _keyRing.CreateNewVersion(persist: true);
        _logger.Info($"KeyRing rotated to version {newVersion}; vault re-encryption starting.");

        if (injectCrashAfterKeyRingPersist)
            throw new InvalidOperationException("Simulated crash during rotation (test-only injection point).");

        var newDek = _keyRing.GetDekForVersion(newVersion);
        try
        {
            var reencrypted = new Dictionary<string, SecretRecord>(_secrets.Count);
            foreach (var (name, record) in _secrets)
            {
                var oldDek = _keyRing.GetDekForVersion(record.KeyVersion);
                string plaintext;
                try { plaintext = Decrypt(record, oldDek); }
                finally { Array.Clear(oldDek); }

                var reencryptedRecord = Encrypt(name, plaintext, newVersion, newDek) with
                {
                    CreatedUtc = record.CreatedUtc,
                    UpdatedUtc = DateTimeOffset.UtcNow
                };
                reencrypted[name] = reencryptedRecord;
            }

            _secrets = reencrypted;
            Persist();
        }
        finally
        {
            Array.Clear(newDek);
        }

        _logger.Info($"Vault fully re-encrypted under key version {newVersion}. Rotation complete.");
        _auditLog.AppendActionReceipt(rotationCorrelationId, ProcessRole.Core, "vault:*", "rotate_key", true, $"rotated_to_v{newVersion}");
        return newVersion;
    }

    private static SecretRecord Encrypt(string name, string plaintextValue, int keyVersion, byte[] dek)
    {
        var plaintextBytes = Encoding.UTF8.GetBytes(plaintextValue);
        using var aes = new AesGcm(dek, AesGcm.TagByteSizes.MaxSize);
        var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize);
        var ciphertext = new byte[plaintextBytes.Length];
        var tag = new byte[AesGcm.TagByteSizes.MaxSize];
        aes.Encrypt(nonce, plaintextBytes, ciphertext, tag);

        var now = DateTimeOffset.UtcNow;
        return new SecretRecord(name, keyVersion, nonce, ciphertext, tag, now, now);
    }

    private static string Decrypt(SecretRecord record, byte[] dek)
    {
        using var aes = new AesGcm(dek, record.Tag.Length);
        var plaintext = new byte[record.Ciphertext.Length];
        aes.Decrypt(record.Nonce, record.Ciphertext, record.Tag, plaintext);
        return Encoding.UTF8.GetString(plaintext);
    }

    private void Persist() => AtomicFile.SaveJson(_vaultPath, new VaultFile([.. _secrets.Values]));

    private void PersistUndo() => AtomicFile.SaveJson(_undoPath, new UndoFile(_undoEntries));
}
