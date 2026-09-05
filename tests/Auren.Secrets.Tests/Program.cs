using Auren.Contracts;
using Auren.Contracts.Sqlite;
using Auren.Secrets;

// Same no-framework approach as Auren.Core.Tests: plain functions, PASS/FAIL
// summary, non-zero exit on failure.

var results = new List<(string Name, bool Passed, string Detail)>();

{
    var (passed, detail) = TestNominalRoundtripAndEncryptionAtRest();
    results.Add(("nominal: set/get roundtrips, ciphertext never contains plaintext", passed, detail));
}
{
    var (passed, detail) = TestPermissionRefusal();
    results.Add(("permission refusal: unauthorized role denied, authorized role works", passed, detail));
}
{
    var (passed, detail) = TestCrashMidRotation();
    results.Add(("crash + recovery: interrupted rotation leaves vault readable, not corrupt", passed, detail));
}
{
    var (passed, detail) = TestObservabilityNoLeak();
    results.Add(("observability: audit logs are valid JSON and never contain the secret value", passed, detail));
}
{
    var (passed, detail) = TestUndoNominalRestoresPreviousValue();
    results.Add(("undo nominal: reverting a write restores the exact previous value", passed, detail));
}
{
    var (passed, detail) = TestUndoPermissionRefusal();
    results.Add(("undo refusal: caller without undo grant is denied even though the record exists", passed, detail));
}
{
    var (passed, detail) = TestUndoAntiReplayAcrossRestart();
    results.Add(("undo crash + recovery: consumption persists across restart — no double-undo", passed, detail));
}
{
    var (passed, detail) = TestUndoExpiry();
    results.Add(("undo observability: an expired undo record is denied, distinctly from a consumed one", passed, detail));
}

Console.WriteLine();
Console.WriteLine("=== Test summary ===");
var allPassed = true;
foreach (var (name, passed, detail) in results)
{
    Console.WriteLine($"[{(passed ? "PASS" : "FAIL")}] {name}{(detail.Length > 0 ? $" — {detail}" : "")}");
    allPassed &= passed;
}

return allPassed ? 0 : 1;

// ---- helpers ----

static string NewTempDir()
{
    var dir = Path.Combine(Path.GetTempPath(), $"auren-secrets-test-{Guid.NewGuid():N}");
    Directory.CreateDirectory(dir);
    return dir;
}

static (SecretsVault Vault, KeyRing KeyRing, PolicyEngine Policy, AuditLog AuditLog, string Dir) NewVault(
    IEnumerable<(ProcessRole Subject, string ResourcePattern, string[] Actions, RiskLevel MaxRisk)> grants,
    StructuredLogger? logger = null,
    string? existingDir = null,
    TimeSpan? undoWindow = null)
{
    var dir = existingDir ?? NewTempDir();
    var log = logger ?? new StructuredLogger(ProcessRole.Core);

    var policyDb = new SqliteDatabase(Path.Combine(dir, "policy.db"));
    CoreMigrations.ApplyAll(policyDb, log);
    var policy = new PolicyEngine(policyDb, log, new KillSwitch(policyDb, log), new EmergencyFreeze(policyDb, log));
    foreach (var g in grants)
        policy.GrantPermanent(g.Subject, g.ResourcePattern, g.Actions, g.MaxRisk, "test");

    var auditLog = new AuditLog(Path.Combine(dir, "audit.jsonl"), log);
    var protector = MasterKeyProtectorFactory.Create(dir, log);
    var keyRing = new KeyRing(Path.Combine(dir, "keyring.json"), protector, log);
    var vault = new SecretsVault(Path.Combine(dir, "vault.json"), keyRing, log, policy, auditLog, undoWindow);
    return (vault, keyRing, policy, auditLog, dir);
}

(bool, string) TestNominalRoundtripAndEncryptionAtRest()
{
    var (vault, _, _, _, dir) = NewVault([(ProcessRole.Core, "vault:llm/*", new[] { "read", "write" }, RiskLevel.High)]);

    const string secretName = "llm/openai_api_key";
    const string secretValue = "sk-test-abcdef123456";

    var setResult = vault.Set(ProcessRole.Core, secretName, secretValue, Guid.NewGuid().ToString("N"));
    var getResult = vault.Get(ProcessRole.Core, secretName, Guid.NewGuid().ToString("N"));

    var rawVaultFile = File.ReadAllText(Path.Combine(dir, "vault.json"));
    var rawKeyRingFile = File.ReadAllText(Path.Combine(dir, "keyring.json"));

    var ok = setResult.Success
        && getResult.Success
        && getResult.Value == secretValue
        && !rawVaultFile.Contains(secretValue)
        && !rawKeyRingFile.Contains(secretValue);

    return (ok, ok ? "" :
        $"set.Success={setResult.Success} get.Success={getResult.Success} get.Value={getResult.Value} " +
        $"vaultFileLeaks={rawVaultFile.Contains(secretValue)} keyRingFileLeaks={rawKeyRingFile.Contains(secretValue)}");
}

(bool, string) TestPermissionRefusal()
{
    // Core can read+write "vault:llm/*"; Tools has no grant at all for it.
    var (vault, _, _, _, _) = NewVault([(ProcessRole.Core, "vault:llm/*", new[] { "read", "write" }, RiskLevel.High)]);

    var correlationId = Guid.NewGuid().ToString("N");
    var setByCore = vault.Set(ProcessRole.Core, "llm/api_key", "sk-real-value", correlationId);
    var readByTools = vault.Get(ProcessRole.Tools, "llm/api_key", correlationId);
    var readByCore = vault.Get(ProcessRole.Core, "llm/api_key", correlationId);

    var ok = setByCore.Success
        && !readByTools.Success && (readByTools.Error?.StartsWith("policy_denied") ?? false) && readByTools.Value is null
        && readByCore.Success && readByCore.Value == "sk-real-value";

    return (ok, ok ? "" :
        $"setByCore={setByCore.Success} readByTools.Success={readByTools.Success} readByTools.Error={readByTools.Error} " +
        $"readByCore.Success={readByCore.Success} readByCore.Value={readByCore.Value}");
}

(bool, string) TestCrashMidRotation()
{
    var grants = new (ProcessRole, string, string[], RiskLevel)[]
    {
        (ProcessRole.Core, "vault:llm/*", new[] { "read", "write" }, RiskLevel.High)
    };
    var (vault, keyRing, _, _, dir) = NewVault(grants);

    const string secretName = "llm/api_key";
    const string secretValue = "sk-before-rotation";
    vault.Set(ProcessRole.Core, secretName, secretValue, Guid.NewGuid().ToString("N"));
    var versionBefore = keyRing.CurrentVersion;

    var crashed = false;
    try
    {
        vault.RotateKey(injectCrashAfterKeyRingPersist: true);
    }
    catch (InvalidOperationException)
    {
        crashed = true; // expected: simulates the process dying at this exact point
    }

    // Fresh instances loaded from disk, as if the process had actually
    // restarted after the crash above — including the policy grants,
    // which must survive the restart just like the vault does.
    var log2 = new StructuredLogger(ProcessRole.Core);
    var policyDb2 = new SqliteDatabase(Path.Combine(dir, "policy.db"));
    CoreMigrations.ApplyAll(policyDb2, log2);
    var policy2 = new PolicyEngine(policyDb2, log2, new KillSwitch(policyDb2, log2), new EmergencyFreeze(policyDb2, log2));
    var auditLog2 = new AuditLog(Path.Combine(dir, "audit.jsonl"), log2);
    var protector2 = MasterKeyProtectorFactory.Create(dir, log2);
    var keyRing2 = new KeyRing(Path.Combine(dir, "keyring.json"), protector2, log2);
    var vault2 = new SecretsVault(Path.Combine(dir, "vault.json"), keyRing2, log2, policy2, auditLog2);

    var stillReadable = vault2.Get(ProcessRole.Core, secretName, Guid.NewGuid().ToString("N"));

    var ok = crashed
        && keyRing2.CurrentVersion == versionBefore + 1 // new key WAS persisted (that's the point we crashed after)
        && vault2.HasPendingRotation                     // and the vault correctly knows rotation is incomplete
        && stillReadable.Success && stillReadable.Value == secretValue; // and nothing is lost

    return (ok, ok ? "" :
        $"crashed={crashed} keyRingVersion={keyRing2.CurrentVersion} (expected {versionBefore + 1}) " +
        $"pendingRotation={vault2.HasPendingRotation} stillReadable.Success={stillReadable.Success} value={stillReadable.Value}");
}

(bool, string) TestObservabilityNoLeak()
{
    var sink = new StringWriter();
    var logger = new StructuredLogger(ProcessRole.Core, sink);
    var grants = new (ProcessRole, string, string[], RiskLevel)[]
    {
        (ProcessRole.Core, "vault:llm/*", new[] { "read", "write" }, RiskLevel.High)
    };
    var (vault, _, _, _, _) = NewVault(grants, logger);

    const string canary = "wiretap-canary-98765";
    var correlationId = Guid.NewGuid().ToString("N");
    vault.Set(ProcessRole.Core, "llm/api_key", canary, correlationId);
    vault.Get(ProcessRole.Core, "llm/api_key", correlationId);
    vault.Get(ProcessRole.Tools, "llm/api_key", correlationId); // denied, also must not leak anything

    var logText = sink.ToString();
    var lines = logText.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    var allValidJson = lines.All(line =>
    {
        try { System.Text.Json.JsonDocument.Parse(line); return true; }
        catch { return false; }
    });

    var hasCorrelationId = logText.Contains(correlationId);
    var leaksCanary = logText.Contains(canary);

    var ok = allValidJson && hasCorrelationId && !leaksCanary && lines.Length >= 3;

    return (ok, ok ? "" : $"allValidJson={allValidJson} hasCorrelationId={hasCorrelationId} leaksCanary={leaksCanary} lineCount={lines.Length}");
}

// ---- Undo tests (capability 013) ----

(bool, string) TestUndoNominalRestoresPreviousValue()
{
    var grants = new (ProcessRole, string, string[], RiskLevel)[]
    {
        (ProcessRole.Core, "vault:llm/*", new[] { "read", "write", "undo" }, RiskLevel.High)
    };
    var (vault, _, _, _, _) = NewVault(grants);

    const string name = "llm/rotating_key";
    var firstCorrelationId = Guid.NewGuid().ToString("N");
    vault.Set(ProcessRole.Core, name, "original-value", firstCorrelationId);

    var secondCorrelationId = Guid.NewGuid().ToString("N");
    vault.Set(ProcessRole.Core, name, "overwritten-value", secondCorrelationId);

    var beforeUndo = vault.Get(ProcessRole.Core, name, Guid.NewGuid().ToString("N"));
    var undoResult = vault.Undo(ProcessRole.Core, secondCorrelationId, Guid.NewGuid().ToString("N"));
    var afterUndo = vault.Get(ProcessRole.Core, name, Guid.NewGuid().ToString("N"));

    var ok = beforeUndo.Value == "overwritten-value"
        && undoResult.Success
        && afterUndo.Value == "original-value";

    return (ok, ok ? "" :
        $"beforeUndo.Value={beforeUndo.Value} undoResult.Success={undoResult.Success} undoResult.Error={undoResult.Error} afterUndo.Value={afterUndo.Value}");
}

(bool, string) TestUndoPermissionRefusal()
{
    // Core can write but is deliberately NOT granted "undo" — being able
    // to cause a change must not automatically grant the power to revert
    // one (e.g. reverting someone else's deliberate delete).
    var grants = new (ProcessRole, string, string[], RiskLevel)[]
    {
        (ProcessRole.Core, "vault:llm/*", new[] { "read", "write" }, RiskLevel.High)
    };
    var (vault, _, _, _, _) = NewVault(grants);

    const string name = "llm/no_undo_rights";
    var writeCorrelationId = Guid.NewGuid().ToString("N");
    vault.Set(ProcessRole.Core, name, "value-1", writeCorrelationId);
    vault.Set(ProcessRole.Core, name, "value-2", Guid.NewGuid().ToString("N"));

    var undoResult = vault.Undo(ProcessRole.Core, writeCorrelationId, Guid.NewGuid().ToString("N"));
    var stillValue2 = vault.Get(ProcessRole.Core, name, Guid.NewGuid().ToString("N"));

    var ok = !undoResult.Success
        && (undoResult.Error?.StartsWith("policy_denied") ?? false)
        && stillValue2.Value == "value-2"; // the denied undo must have had zero effect

    return (ok, ok ? "" :
        $"undoResult.Success={undoResult.Success} undoResult.Error={undoResult.Error} stillValue2.Value={stillValue2.Value}");
}

(bool, string) TestUndoAntiReplayAcrossRestart()
{
    var grants = new (ProcessRole, string, string[], RiskLevel)[]
    {
        (ProcessRole.Core, "vault:llm/*", new[] { "read", "write", "undo" }, RiskLevel.High)
    };
    var (vault, _, _, _, dir) = NewVault(grants);

    const string name = "llm/replay_target";
    vault.Set(ProcessRole.Core, name, "value-1", Guid.NewGuid().ToString("N"));
    var overwriteCorrelationId = Guid.NewGuid().ToString("N");
    vault.Set(ProcessRole.Core, name, "value-2", overwriteCorrelationId);

    var firstUndo = vault.Undo(ProcessRole.Core, overwriteCorrelationId, Guid.NewGuid().ToString("N"));

    // Simulate a restart: fresh instances loaded from the same directory.
    var log2 = new StructuredLogger(ProcessRole.Core);
    var policyDb2 = new SqliteDatabase(Path.Combine(dir, "policy.db"));
    CoreMigrations.ApplyAll(policyDb2, log2);
    var policy2 = new PolicyEngine(policyDb2, log2, new KillSwitch(policyDb2, log2), new EmergencyFreeze(policyDb2, log2));
    var auditLog2 = new AuditLog(Path.Combine(dir, "audit.jsonl"), log2);
    var protector2 = MasterKeyProtectorFactory.Create(dir, log2);
    var keyRing2 = new KeyRing(Path.Combine(dir, "keyring.json"), protector2, log2);
    var vault2 = new SecretsVault(Path.Combine(dir, "vault.json"), keyRing2, log2, policy2, auditLog2);

    // Replay attempt: same original correlation id, after "restart".
    var replayUndo = vault2.Undo(ProcessRole.Core, overwriteCorrelationId, Guid.NewGuid().ToString("N"));
    var finalValue = vault2.Get(ProcessRole.Core, name, Guid.NewGuid().ToString("N"));

    var ok = firstUndo.Success
        && !replayUndo.Success && replayUndo.Error == "already_consumed"
        && finalValue.Value == "value-1"; // the one legitimate undo took effect; the replay did nothing further

    return (ok, ok ? "" :
        $"firstUndo.Success={firstUndo.Success} replayUndo.Success={replayUndo.Success} replayUndo.Error={replayUndo.Error} finalValue.Value={finalValue.Value}");
}

(bool, string) TestUndoExpiry()
{
    var grants = new (ProcessRole, string, string[], RiskLevel)[]
    {
        (ProcessRole.Core, "vault:llm/*", new[] { "read", "write", "undo" }, RiskLevel.High)
    };
    // A near-zero undo window: anything recorded is expired almost immediately.
    var (vault, _, _, auditLog, _) = NewVault(grants, undoWindow: TimeSpan.FromMilliseconds(1));

    const string name = "llm/expiring_target";
    vault.Set(ProcessRole.Core, name, "value-1", Guid.NewGuid().ToString("N"));
    var overwriteCorrelationId = Guid.NewGuid().ToString("N");
    vault.Set(ProcessRole.Core, name, "value-2", overwriteCorrelationId);

    Thread.Sleep(50); // comfortably past the 1ms window

    var undoResult = vault.Undo(ProcessRole.Core, overwriteCorrelationId, Guid.NewGuid().ToString("N"));
    var stillValue2 = vault.Get(ProcessRole.Core, name, Guid.NewGuid().ToString("N"));

    var integrity = auditLog.VerifyIntegrity();

    var ok = !undoResult.Success
        && undoResult.Error == "expired"
        && stillValue2.Value == "value-2"
        && integrity.Intact;

    return (ok, ok ? "" :
        $"undoResult.Success={undoResult.Success} undoResult.Error={undoResult.Error} stillValue2.Value={stillValue2.Value} integrity.Intact={integrity.Intact}");
}
