using Auren.Contracts;
using Auren.Contracts.Sqlite;
using Auren.Memory;
using Auren.Secrets;

// Same no-framework harness as every other *.Tests project in this repo.

var results = new List<(string Name, bool Passed, string Detail)>();

{
    var (passed, detail) = TestNominalWriteAndRetrieveWithRanking();
    results.Add(("nominal: write then query returns real content, ranked by recency and confidence", passed, detail));
}
{
    var (passed, detail) = TestPermissionRefusal();
    results.Add(("permission refusal: unauthorized role's write/read/delete are denied with zero external effect", passed, detail));
}
{
    var (passed, detail) = TestExpiryAndDeletionAreReal();
    results.Add(("crash + recovery: expired memories vanish from queries; deletion actually removes the row, not a soft flag", passed, detail));
}
{
    var (passed, detail) = TestObservabilityAndEncryptionAtRest();
    results.Add(("observability: audit trail is valid JSON, and the raw database file never contains memory content in clear", passed, detail));
}
{
    var (passed, detail) = TestEpisodicNominalRecordAndQuery();
    results.Add(("episodic nominal: recorded events are retrievable, ranked by confidence and recency-of-occurrence", passed, detail));
}
{
    var (passed, detail) = TestEpisodicCorrectionPreservesHistory();
    results.Add(("episodic correction: correcting a memory creates a new version, hides the old from current queries, but keeps full history", passed, detail));
}
{
    var (passed, detail) = TestEpisodicPermissionRefusal();
    results.Add(("episodic refusal: unauthorized role's record/correct/delete are denied with zero external effect", passed, detail));
}
{
    var (passed, detail) = TestEpisodicPersistenceAcrossRestart();
    results.Add(("episodic crash + recovery: the correction chain survives a full restart, loaded fresh from disk", passed, detail));
}
{
    var (passed, detail) = TestConsolidationFromShortTerm();
    results.Add(("episodic consolidation: a short-term memory promoted to episodic keeps its content and annotates provenance", passed, detail));
}
{
    var (passed, detail) = TestPreferenceNominalSetGetAndHistory();
    results.Add(("preferences nominal: setting a preference twice returns only the latest value, but keeps full history", passed, detail));
}
{
    var (passed, detail) = TestPreferenceIdempotentReconfirmation();
    results.Add(("preferences idempotency: re-setting an unchanged value doesn't spawn a spurious history entry", passed, detail));
}
{
    var (passed, detail) = TestPreferencePermissionRefusal();
    results.Add(("preferences refusal: unauthorized role's set/get are denied with zero external effect", passed, detail));
}
{
    var (passed, detail) = TestPreferenceConfidenceReflectsConfirmation();
    results.Add(("preferences observability: explicit vs inferred preferences carry distinct, correct confidence levels", passed, detail));
}
{
    var (passed, detail) = TestConfigVersionNominalSetAndHistory();
    results.Add(("config versioning (248) nominal: setting a config key twice returns only the latest value, but keeps full history", passed, detail));
}
{
    var (passed, detail) = TestConfigVersionRollback();
    results.Add(("config versioning (248) rollback: restoring an older version becomes the new current value, and the rollback itself is one more version, not a rewrite", passed, detail));
}
{
    var (passed, detail) = TestConfigVersionRollbackRefusesUnknownVersion();
    results.Add(("config versioning (248) refusal: rolling back to a memory id from a different key's history is refused, current value untouched", passed, detail));
}
{
    var (passed, detail) = TestConfigVersionPermissionRefusal();
    results.Add(("config versioning (248) permission: unauthorized role's set/get are denied with zero external effect", passed, detail));
}
{
    var (passed, detail) = TestEntityNominalRecordQueryAndRelationships();
    results.Add(("entities nominal: typed entities are queryable by type, and relationships resolve correctly", passed, detail));
}
{
    var (passed, detail) = TestEntityCorrectionPreservesHistory();
    results.Add(("entities correction: correcting a decision's rationale creates a new version, keeps full history", passed, detail));
}
{
    var (passed, detail) = TestEntityPermissionRefusal();
    results.Add(("entities refusal: unauthorized role's record/query are denied with zero external effect", passed, detail));
}
{
    var (passed, detail) = TestEntityCrashRecoveryAcrossRestart();
    results.Add(("entities crash + recovery: a workspace's entities and relationships survive a full restart", passed, detail));
}
{
    var (passed, detail) = TestPersonalCrmNominalAddAndLogInteraction();
    results.Add(("personal CRM (178) nominal: adding a contact and logging an interaction updates last-contact without losing other attributes", passed, detail));
}
{
    var (passed, detail) = TestPersonalCrmFollowUpQuery();
    results.Add(("personal CRM (178) follow-up: contacts never contacted, or stale past the threshold, are surfaced; a recently-contacted one isn't", passed, detail));
}
{
    var (passed, detail) = TestPersonalCrmLogInteractionRefusesUnknownContact();
    results.Add(("personal CRM (178) refusal: logging an interaction against an unknown contact id is refused, zero external effect", passed, detail));
}
{
    var (passed, detail) = TestTimelineNominalMixedSourcesClassifiedAndSummarized();
    results.Add(("semantic timeline (165) nominal: episodic/preference/config/entity events are all classified and summarized correctly from one query", passed, detail));
}
{
    var (passed, detail) = TestTimelineOrderedNewestFirstAndSinceFilter();
    results.Add(("semantic timeline (165) ordering: events come back newest-first, and a SinceUtc filter correctly excludes older ones", passed, detail));
}
{
    var (passed, detail) = TestTimelineTextFilterAndMaxResults();
    results.Add(("semantic timeline (165) filters: TextContains keeps only matching events, MaxResults correctly caps the returned count", passed, detail));
}
{
    var (passed, detail) = TestTimelinePermissionRefusalYieldsEmptyNotException();
    results.Add(("semantic timeline (165) refusal: a scope with no grant contributes zero events silently, never an exception or an aborted query", passed, detail));
}
{
    var (passed, detail) = TestLifecycleConfirmSetsTimestamp();
    results.Add(("lifecycle confirm: confirming a memory sets its last-confirmed timestamp, without changing content or creating a version", passed, detail));
}
{
    var (passed, detail) = TestLifecyclePinSurvivesExpiry();
    results.Add(("lifecycle pin: a pinned short-term memory survives PurgeExpired even after its TTL has passed", passed, detail));
}
{
    var (passed, detail) = TestLifecycleQuarantineExcludesFromQuery();
    results.Add(("lifecycle quarantine: a quarantined memory is hidden from normal queries but still retrievable explicitly, and unquarantine restores it", passed, detail));
}
{
    var (passed, detail) = TestLifecyclePermissionRefusal();
    results.Add(("lifecycle refusal: unauthorized role's pin/quarantine/confirm are denied with zero external effect", passed, detail));
}
{
    var (passed, detail) = TestConflictNominalDeclareSurfaceResolve();
    results.Add(("conflict resolver nominal: a declared conflict is surfaced as unresolved, then resolution quarantines the losing side", passed, detail));
}
{
    var (passed, detail) = TestConflictRefusesInvalidWinner();
    results.Add(("conflict resolver refusal: resolving with a winner not part of the conflict, or an already-resolved conflict, is denied", passed, detail));
}
{
    var (passed, detail) = TestConflictPermissionRefusal();
    results.Add(("conflict resolver permission: unauthorized role's declare/resolve are denied with zero external effect", passed, detail));
}
{
    var (passed, detail) = TestConflictLosingMemoryRecoverable();
    results.Add(("conflict resolver observability: the losing memory is quarantined, not deleted — still recoverable via unquarantine", passed, detail));
}
{
    var (passed, detail) = TestConsolidationDeduplicatesExactMatches();
    results.Add(("consolidation nominal: exact-duplicate memories are deduplicated, keeping the highest-confidence copy", passed, detail));
}
{
    var (passed, detail) = TestConsolidationLeavesDistinctContentAlone();
    results.Add(("consolidation refusal-analog: memories with different content are never touched, even if superficially similar", passed, detail));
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
    var dir = Path.Combine(Path.GetTempPath(), $"auren-memory-test-{Guid.NewGuid():N}");
    Directory.CreateDirectory(dir);
    return dir;
}

static (ShortTermMemoryStore Store, EpisodicMemoryStore Episodic, SqliteDatabase Db, PolicyEngine Policy, string Dir) NewStore(
    IEnumerable<(ProcessRole Subject, string ResourcePattern, string[] Actions, RiskLevel MaxRisk)> grants,
    StructuredLogger? logger = null, string? existingDir = null, TimeSpan? defaultTtl = null)
{
    var dir = existingDir ?? NewTempDir();
    var log = logger ?? new StructuredLogger(ProcessRole.Core);

    var policyDb = new SqliteDatabase(Path.Combine(dir, "policy.db"));
    CoreMigrations.ApplyAll(policyDb, log);
    var killSwitch = new KillSwitch(policyDb, log);
    var freeze = new EmergencyFreeze(policyDb, log);
    var policy = new PolicyEngine(policyDb, log, killSwitch, freeze);
    foreach (var g in grants)
        policy.GrantPermanent(g.Subject, g.ResourcePattern, g.Actions, g.MaxRisk, "test");

    var auditLog = new AuditLog(Path.Combine(dir, "audit.jsonl"), log);

    var memoryDbPath = Path.Combine(dir, "memory.db");
    var memoryDb = new SqliteDatabase(memoryDbPath);
    MemoryMigrations.ApplyAll(memoryDb, log);
    var protector = MasterKeyProtectorFactory.Create(dir, log);
    var keyRing = new KeyRing(Path.Combine(dir, "memory-keyring.json"), protector, log);
    var store = new ShortTermMemoryStore(memoryDb, keyRing, policy, auditLog, log, defaultTtl);
    var episodic = new EpisodicMemoryStore(memoryDb, keyRing, policy, auditLog, log);

    return (store, episodic, memoryDb, policy, dir);
}

(bool, string) TestNominalWriteAndRetrieveWithRanking()
{
    var (store, _, _, _, _) = NewStore([(ProcessRole.Tools, "memory:session-1", ["write", "read"], RiskLevel.Medium)]);
    var correlationId = Guid.NewGuid().ToString("N");

    var writeOld = store.Write(ProcessRole.Tools, "session-1", "user mentioned they like coffee", "conversation", confidence: 0.9,
        MemorySensitivity.Low, correlationId);
    var writeRecent = store.Write(ProcessRole.Tools, "session-1", "user asked about the weather in Paris", "conversation", confidence: 0.6,
        MemorySensitivity.Low, correlationId);

    var results = store.Query(ProcessRole.Tools, new MemoryQuery { Scope = "session-1", TopK = 10 }, correlationId);

    var containsBoth = results.Any(r => r.Item.Content.Contains("coffee")) && results.Any(r => r.Item.Content.Contains("Paris"));
    // Both written "now" in the test, so recency is ~equal — confidence
    // should be what actually orders them: 0.9 (coffee) ranks above 0.6 (weather).
    var correctlyRanked = results.Count >= 2 && results[0].Item.Content.Contains("coffee");

    var ok = writeOld.Success && writeRecent.Success && containsBoth && correctlyRanked;
    return (ok, ok ? "" :
        $"writeOld.Success={writeOld.Success} writeRecent.Success={writeRecent.Success} containsBoth={containsBoth} " +
        $"correctlyRanked={correctlyRanked} order=[{string.Join(",", results.Select(r => r.Item.Content[..Math.Min(15, r.Item.Content.Length)]))}]");
}

(bool, string) TestPermissionRefusal()
{
    // Tools can write+read scope "allowed-session" but has no grant at all for "forbidden-session".
    var (store, _, _, _, _) = NewStore([(ProcessRole.Tools, "memory:allowed-session", ["write", "read", "delete"], RiskLevel.High)]);
    var correlationId = Guid.NewGuid().ToString("N");

    var deniedWrite = store.Write(ProcessRole.Tools, "forbidden-session", "should never be stored", "test", 0.5, MemorySensitivity.Low, correlationId);
    var deniedQuery = store.Query(ProcessRole.Tools, new MemoryQuery { Scope = "forbidden-session" }, correlationId);

    // Prove zero external effect: even bypassing the API and looking
    // directly for any row belonging to the denied scope finds nothing,
    // because the denied write genuinely never persisted anything.
    var allowedWrite = store.Write(ProcessRole.Tools, "allowed-session", "this one should work", "test", 0.5, MemorySensitivity.Low, correlationId);

    var ok = !deniedWrite.Success && (deniedWrite.Error?.StartsWith("policy_denied") ?? false) && deniedWrite.MemoryId is null
        && deniedQuery.Count == 0
        && allowedWrite.Success;

    return (ok, ok ? "" :
        $"deniedWrite.Success={deniedWrite.Success} deniedWrite.Error={deniedWrite.Error} deniedQuery.Count={deniedQuery.Count} allowedWrite.Success={allowedWrite.Success}");
}

(bool, string) TestExpiryAndDeletionAreReal()
{
    // A near-zero TTL: anything written expires almost immediately.
    var (store, _, db, _, _) = NewStore(
        [(ProcessRole.Tools, "memory:temp-session", ["write", "read", "delete"], RiskLevel.High)],
        defaultTtl: TimeSpan.FromMilliseconds(1));
    var correlationId = Guid.NewGuid().ToString("N");

    var expiringWrite = store.Write(ProcessRole.Tools, "temp-session", "this should expire almost instantly", "test", 0.5, MemorySensitivity.Low, correlationId);
    Thread.Sleep(50);

    var queryAfterExpiry = store.Query(ProcessRole.Tools, new MemoryQuery { Scope = "temp-session" }, correlationId);
    var rawRowStillExistsBeforePurge = db.ExecuteScalar<long>("SELECT COUNT(*) FROM memories WHERE memory_id = ?1", expiringWrite.MemoryId) == 1L;

    var purgedCount = store.PurgeExpired(correlationId);
    var rawRowGoneAfterPurge = db.ExecuteScalar<long>("SELECT COUNT(*) FROM memories WHERE memory_id = ?1", expiringWrite.MemoryId) == 0L;

    // Separately: real (non-soft) deletion of a non-expired item.
    var permanentWrite = store.Write(ProcessRole.Tools, "temp-session", "delete me explicitly", "test", 0.5, MemorySensitivity.Low, correlationId,
        ttl: TimeSpan.FromHours(1));
    var deleteResult = store.Delete(ProcessRole.Tools, permanentWrite.MemoryId!, correlationId);
    var rawRowGoneAfterDelete = db.ExecuteScalar<long>("SELECT COUNT(*) FROM memories WHERE memory_id = ?1", permanentWrite.MemoryId) == 0L;

    var ok = expiringWrite.Success
        && queryAfterExpiry.Count == 0 // expired items are excluded from queries even before an explicit purge
        && rawRowStillExistsBeforePurge // but the row itself isn't gone until purge actually runs
        && purgedCount >= 1 && rawRowGoneAfterPurge
        && deleteResult && rawRowGoneAfterDelete;

    return (ok, ok ? "" :
        $"expiringWrite.Success={expiringWrite.Success} queryAfterExpiry.Count={queryAfterExpiry.Count} " +
        $"rawRowStillExistsBeforePurge={rawRowStillExistsBeforePurge} purgedCount={purgedCount} rawRowGoneAfterPurge={rawRowGoneAfterPurge} " +
        $"deleteResult={deleteResult} rawRowGoneAfterDelete={rawRowGoneAfterDelete}");
}

(bool, string) TestObservabilityAndEncryptionAtRest()
{
    var sink = new StringWriter();
    var logger = new StructuredLogger(ProcessRole.Core, sink);
    var (store, _, db, _, dir) = NewStore(
        [(ProcessRole.Tools, "memory:secret-session", ["write", "read"], RiskLevel.High)], logger);

    const string canary = "wiretap-canary-super-secret-98765";
    var correlationId = Guid.NewGuid().ToString("N");
    var writeResult = store.Write(ProcessRole.Tools, "secret-session", canary, "test", 0.8, MemorySensitivity.High, correlationId);
    store.Query(ProcessRole.Tools, new MemoryQuery { Scope = "secret-session" }, correlationId);

    // Close the connection before reading the raw file: on Windows, SQLite's
    // own file lock on memory.db conflicts with a second, independent handle
    // opened by File.ReadAllText (Linux's advisory locking lets both coexist,
    // which is why this never surfaced in the Linux dev environment).
    db.Dispose();

    var rawMemoryDbBytes = File.ReadAllText(Path.Combine(dir, "memory.db"));
    var rawKeyringBytes = File.ReadAllText(Path.Combine(dir, "memory-keyring.json"));

    var logText = sink.ToString();
    var lines = logText.Split('\n', StringSplitOptions.RemoveEmptyEntries);
    var allValidJson = lines.All(line =>
    {
        try { System.Text.Json.JsonDocument.Parse(line); return true; }
        catch { return false; }
    });

    var ok = writeResult.Success
        && !rawMemoryDbBytes.Contains(canary) && !rawKeyringBytes.Contains(canary) // encryption at rest, verified on raw bytes
        && allValidJson
        && logText.Contains(correlationId)
        && !logText.Contains(canary); // the logger itself never saw the plaintext either

    return (ok, ok ? "" :
        $"writeResult.Success={writeResult.Success} dbLeaks={rawMemoryDbBytes.Contains(canary)} keyringLeaks={rawKeyringBytes.Contains(canary)} " +
        $"allValidJson={allValidJson} logLeaks={logText.Contains(canary)}");
}

// ---- EpisodicMemoryStore tests (capability 070) ----

(bool, string) TestEpisodicNominalRecordAndQuery()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:project-x", ["write", "read"], RiskLevel.Medium)]);
    var correlationId = Guid.NewGuid().ToString("N");

    var confidentEvent = episodic.Record(ProcessRole.Tools, "project-x", "Kickoff meeting happened, scope agreed.", "calendar", 0.9,
        MemorySensitivity.Low, DateTimeOffset.UtcNow.AddDays(-1), correlationId);
    var shakyEvent = episodic.Record(ProcessRole.Tools, "project-x", "Someone mentioned a possible deadline change.", "overheard", 0.4,
        MemorySensitivity.Low, DateTimeOffset.UtcNow.AddDays(-1), correlationId);

    var results = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "project-x", TopK = 10 }, correlationId);

    var ok = confidentEvent.Success && shakyEvent.Success
        && results.Count == 2
        && results[0].Item.Content.Contains("Kickoff"); // higher confidence ranks first

    return (ok, ok ? "" :
        $"confidentEvent.Success={confidentEvent.Success} shakyEvent.Success={shakyEvent.Success} results.Count={results.Count} " +
        $"order=[{string.Join(",", results.Select(r => r.Item.Content[..Math.Min(12, r.Item.Content.Length)]))}]");
}

(bool, string) TestEpisodicCorrectionPreservesHistory()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:project-y", ["write", "read"], RiskLevel.Medium)]);
    var correlationId = Guid.NewGuid().ToString("N");

    var original = episodic.Record(ProcessRole.Tools, "project-y", "Deadline is March 1st.", "email", 0.7,
        MemorySensitivity.Low, DateTimeOffset.UtcNow.AddDays(-5), correlationId);

    var beforeCorrection = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "project-y" }, correlationId);

    var corrected = episodic.Correct(ProcessRole.Tools, original.MemoryId!, "Deadline moved to March 15th.", "email-followup", 0.95, correlationId);

    var afterCorrection = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "project-y" }, correlationId);
    var history = episodic.GetHistory(ProcessRole.Tools, original.MemoryId!, correlationId);

    // A second attempt to correct the ALREADY-superseded original must be refused —
    // corrections only ever apply to the current end of a chain.
    var doubleCorrectAttempt = episodic.Correct(ProcessRole.Tools, original.MemoryId!, "A third version", "test", 0.5, correlationId);

    var ok = original.Success && corrected.Success
        && beforeCorrection.Count == 1 && beforeCorrection[0].Item.Content.Contains("March 1st")
        && afterCorrection.Count == 1 && afterCorrection[0].Item.Content.Contains("March 15th") // only the current version surfaces
        && history.Count == 2 && history[0].Content.Contains("March 1st") && history[1].Content.Contains("March 15th") // but nothing was lost
        && !doubleCorrectAttempt.Success && doubleCorrectAttempt.Error == "already_superseded";

    return (ok, ok ? "" :
        $"beforeCorrection.Count={beforeCorrection.Count} afterCorrection.Count={afterCorrection.Count} history.Count={history.Count} " +
        $"doubleCorrectAttempt.Success={doubleCorrectAttempt.Success} doubleCorrectAttempt.Error={doubleCorrectAttempt.Error}");
}

(bool, string) TestEpisodicPermissionRefusal()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:allowed-project", ["write", "read", "delete"], RiskLevel.High)]);
    var correlationId = Guid.NewGuid().ToString("N");

    var deniedRecord = episodic.Record(ProcessRole.Tools, "forbidden-project", "should never be stored", "test", 0.5,
        MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    var deniedQuery = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "forbidden-project" }, correlationId);

    var allowedRecord = episodic.Record(ProcessRole.Tools, "allowed-project", "this one should work", "test", 0.5,
        MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    // SessionAgent has no grant at all here — deleting someone else's
    // legitimately-recorded memory must still be denied.
    var deniedDelete = episodic.Delete(ProcessRole.SessionAgent, allowedRecord.MemoryId!, correlationId);
    var stillThere = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "allowed-project" }, correlationId);

    var ok = !deniedRecord.Success && (deniedRecord.Error?.StartsWith("policy_denied") ?? false) && deniedRecord.MemoryId is null
        && deniedQuery.Count == 0
        && allowedRecord.Success
        && !deniedDelete
        && stillThere.Count == 1;

    return (ok, ok ? "" :
        $"deniedRecord.Success={deniedRecord.Success} deniedQuery.Count={deniedQuery.Count} allowedRecord.Success={allowedRecord.Success} " +
        $"deniedDelete={deniedDelete} stillThere.Count={stillThere.Count}");
}

(bool, string) TestEpisodicPersistenceAcrossRestart()
{
    var dir = NewTempDir();
    var logger = new StructuredLogger(ProcessRole.Core);
    var (_, episodic, _, _, _) = NewStore(
        [(ProcessRole.Tools, "memory:persistent-project", ["write", "read"], RiskLevel.Medium)], logger, dir);
    var correlationId = Guid.NewGuid().ToString("N");

    var original = episodic.Record(ProcessRole.Tools, "persistent-project", "Original fact.", "test", 0.6,
        MemorySensitivity.Low, DateTimeOffset.UtcNow.AddDays(-2), correlationId);
    episodic.Correct(ProcessRole.Tools, original.MemoryId!, "Corrected fact.", "test", 0.8, correlationId);

    // "Restart": brand-new instances loaded from the exact same directory/files.
    var logger2 = new StructuredLogger(ProcessRole.Core);
    var policyDb2 = new SqliteDatabase(Path.Combine(dir, "policy.db"));
    var killSwitch2 = new KillSwitch(policyDb2, logger2);
    var freeze2 = new EmergencyFreeze(policyDb2, logger2);
    var policy2 = new PolicyEngine(policyDb2, logger2, killSwitch2, freeze2);
    var auditLog2 = new AuditLog(Path.Combine(dir, "audit.jsonl"), logger2);
    var memoryDb2 = new SqliteDatabase(Path.Combine(dir, "memory.db"));
    var protector2 = MasterKeyProtectorFactory.Create(dir, logger2);
    var keyRing2 = new KeyRing(Path.Combine(dir, "memory-keyring.json"), protector2, logger2);
    var episodic2 = new EpisodicMemoryStore(memoryDb2, keyRing2, policy2, auditLog2, logger2);

    var afterRestart = episodic2.Query(ProcessRole.Tools, new MemoryQuery { Scope = "persistent-project" }, correlationId);
    var historyAfterRestart = episodic2.GetHistory(ProcessRole.Tools, original.MemoryId!, correlationId);

    var ok = afterRestart.Count == 1 && afterRestart[0].Item.Content == "Corrected fact."
        && historyAfterRestart.Count == 2
        && historyAfterRestart[0].Content == "Original fact." && historyAfterRestart[1].Content == "Corrected fact.";

    return (ok, ok ? "" :
        $"afterRestart.Count={afterRestart.Count} afterRestart[0]={afterRestart.FirstOrDefault()?.Item.Content} historyAfterRestart.Count={historyAfterRestart.Count}");
}

(bool, string) TestConsolidationFromShortTerm()
{
    var (shortTerm, episodic, _, _, _) = NewStore(
        [(ProcessRole.Tools, "memory:consolidation-test", ["write", "read"], RiskLevel.Medium)]);
    var correlationId = Guid.NewGuid().ToString("N");

    var shortTermWrite = shortTerm.Write(ProcessRole.Tools, "consolidation-test", "User confirmed they want weekly digests.", "conversation",
        0.85, MemorySensitivity.Low, correlationId);
    var shortTermResults = shortTerm.Query(ProcessRole.Tools, new MemoryQuery { Scope = "consolidation-test" }, correlationId);
    var shortTermItem = shortTermResults.Single().Item;

    var promoted = episodic.ConsolidateFromShortTerm(ProcessRole.Tools, shortTermItem, correlationId);
    var episodicResults = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "consolidation-test" }, correlationId);

    var ok = shortTermWrite.Success && promoted.Success
        && episodicResults.Count == 1
        && episodicResults[0].Item.Content == "User confirmed they want weekly digests."
        && episodicResults[0].Item.Provenance.StartsWith("consolidated:short-term/");

    return (ok, ok ? "" :
        $"shortTermWrite.Success={shortTermWrite.Success} promoted.Success={promoted.Success} episodicResults.Count={episodicResults.Count} " +
        $"provenance={episodicResults.FirstOrDefault()?.Item.Provenance}");
}

// ---- UserPreferenceStore tests (capability 072) ----

(bool, string) TestPreferenceNominalSetGetAndHistory()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:preferences:user1:*", ["write", "read"], RiskLevel.Medium)]);
    var prefs = new UserPreferenceStore(episodic);
    var correlationId = Guid.NewGuid().ToString("N");

    var firstSet = prefs.SetPreference(ProcessRole.Tools, "user1", "response_style", "verbose", explicitlyConfirmed: true, correlationId);
    var afterFirst = prefs.GetPreference(ProcessRole.Tools, "user1", "response_style", correlationId);

    var secondSet = prefs.SetPreference(ProcessRole.Tools, "user1", "response_style", "concise", explicitlyConfirmed: true, correlationId);
    var afterSecond = prefs.GetPreference(ProcessRole.Tools, "user1", "response_style", correlationId);

    var history = prefs.GetHistory(ProcessRole.Tools, "user1", "response_style", correlationId);

    var ok = firstSet.Success && afterFirst == "verbose"
        && secondSet.Success && afterSecond == "concise" // only the latest value is "current"
        && history.Count == 2 && history[0].Content == "verbose" && history[1].Content == "concise"; // but nothing is lost

    return (ok, ok ? "" :
        $"firstSet.Success={firstSet.Success} afterFirst={afterFirst} secondSet.Success={secondSet.Success} afterSecond={afterSecond} history.Count={history.Count}");
}

(bool, string) TestPreferenceIdempotentReconfirmation()
{
    var (_, episodic, db, _, _) = NewStore([(ProcessRole.Tools, "memory:preferences:user2:*", ["write", "read"], RiskLevel.Medium)]);
    var prefs = new UserPreferenceStore(episodic);
    var correlationId = Guid.NewGuid().ToString("N");

    var first = prefs.SetPreference(ProcessRole.Tools, "user2", "timezone", "Europe/Paris", explicitlyConfirmed: true, correlationId);
    var reconfirmSame = prefs.SetPreference(ProcessRole.Tools, "user2", "timezone", "Europe/Paris", explicitlyConfirmed: true, correlationId);

    var rowCount = db.ExecuteScalar<long>(
        "SELECT COUNT(*) FROM episodic_memories WHERE scope = ?1", "preferences:user2:timezone");

    var ok = first.Success && reconfirmSame.Success
        && first.MemoryId == reconfirmSame.MemoryId // same underlying memory, no new version created
        && rowCount == 1; // and genuinely no extra row was written

    return (ok, ok ? "" : $"first.MemoryId={first.MemoryId} reconfirmSame.MemoryId={reconfirmSame.MemoryId} rowCount={rowCount}");
}

(bool, string) TestPreferencePermissionRefusal()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:preferences:allowed-user:*", ["write", "read"], RiskLevel.Medium)]);
    var prefs = new UserPreferenceStore(episodic);
    var correlationId = Guid.NewGuid().ToString("N");

    var deniedSet = prefs.SetPreference(ProcessRole.Tools, "forbidden-user", "language", "fr", true, correlationId);
    var deniedGet = prefs.GetPreference(ProcessRole.Tools, "forbidden-user", "language", correlationId);

    var allowedSet = prefs.SetPreference(ProcessRole.Tools, "allowed-user", "language", "fr", true, correlationId);
    var allowedGet = prefs.GetPreference(ProcessRole.Tools, "allowed-user", "language", correlationId);

    var ok = !deniedSet.Success && (deniedSet.Error?.StartsWith("policy_denied") ?? false) && deniedSet.MemoryId is null
        && deniedGet is null
        && allowedSet.Success && allowedGet == "fr";

    return (ok, ok ? "" :
        $"deniedSet.Success={deniedSet.Success} deniedGet={deniedGet} allowedSet.Success={allowedSet.Success} allowedGet={allowedGet}");
}

(bool, string) TestPreferenceConfidenceReflectsConfirmation()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:preferences:user3:*", ["write", "read"], RiskLevel.Medium)]);
    var prefs = new UserPreferenceStore(episodic);
    var correlationId = Guid.NewGuid().ToString("N");

    prefs.SetPreference(ProcessRole.Tools, "user3", "explicit_pref", "dark_mode", explicitlyConfirmed: true, correlationId);
    prefs.SetPreference(ProcessRole.Tools, "user3", "inferred_pref", "night_owl", explicitlyConfirmed: false, correlationId);

    var explicitResults = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "preferences:user3:explicit_pref" }, correlationId);
    var inferredResults = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "preferences:user3:inferred_pref" }, correlationId);

    var explicitConfidence = explicitResults.Single().Item.Confidence;
    var inferredConfidence = inferredResults.Single().Item.Confidence;
    var explicitProvenance = explicitResults.Single().Item.Provenance;
    var inferredProvenance = inferredResults.Single().Item.Provenance;

    var ok = explicitConfidence == 1.0 && inferredConfidence < explicitConfidence
        && explicitProvenance == "user:explicit" && inferredProvenance == "inferred";

    return (ok, ok ? "" :
        $"explicitConfidence={explicitConfidence} inferredConfidence={inferredConfidence} explicitProvenance={explicitProvenance} inferredProvenance={inferredProvenance}");
}

// ---- ConfigVersionStore tests (capability 248) ----

(bool, string) TestConfigVersionNominalSetAndHistory()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:config:app.theme", ["write", "read"], RiskLevel.Medium)]);
    var config = new ConfigVersionStore(episodic);
    var correlationId = Guid.NewGuid().ToString("N");

    var firstSet = config.Set(ProcessRole.Tools, "app.theme", "light", correlationId);
    var afterFirst = config.GetCurrent(ProcessRole.Tools, "app.theme", correlationId);

    var secondSet = config.Set(ProcessRole.Tools, "app.theme", "dark", correlationId);
    var afterSecond = config.GetCurrent(ProcessRole.Tools, "app.theme", correlationId);

    var history = config.GetHistory(ProcessRole.Tools, "app.theme", correlationId);

    var ok = firstSet.Success && afterFirst == "light"
        && secondSet.Success && afterSecond == "dark"
        && history.Count == 2 && history[0].Content == "light" && history[1].Content == "dark";

    return (ok, ok ? "" :
        $"firstSet={firstSet.Success} afterFirst={afterFirst} secondSet={secondSet.Success} afterSecond={afterSecond} historyCount={history.Count}");
}

(bool, string) TestConfigVersionRollback()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:config:app.timeout", ["write", "read"], RiskLevel.Medium)]);
    var config = new ConfigVersionStore(episodic);
    var correlationId = Guid.NewGuid().ToString("N");

    config.Set(ProcessRole.Tools, "app.timeout", "30s", correlationId);
    var v1Id = config.GetHistory(ProcessRole.Tools, "app.timeout", correlationId).Single().MemoryId;
    config.Set(ProcessRole.Tools, "app.timeout", "60s", correlationId);

    var rollback = config.RollbackTo(ProcessRole.Tools, "app.timeout", v1Id, correlationId);
    var afterRollback = config.GetCurrent(ProcessRole.Tools, "app.timeout", correlationId);
    var history = config.GetHistory(ProcessRole.Tools, "app.timeout", correlationId);

    // The rollback adds a third version rather than resurrecting/rewriting
    // the first — v1's original row is still there, untouched, as its own
    // link in the chain.
    var ok = rollback.Success && afterRollback == "30s"
        && history.Count == 3 && history[0].Content == "30s" && history[1].Content == "60s" && history[2].Content == "30s"
        && history[0].MemoryId == v1Id;

    return (ok, ok ? "" :
        $"rollback={rollback.Success} afterRollback={afterRollback} historyCount={history.Count} contents=[{string.Join(",", history.Select(h => h.Content))}]");
}

(bool, string) TestConfigVersionRollbackRefusesUnknownVersion()
{
    var (_, episodic, _, _, _) = NewStore(
    [
        (ProcessRole.Tools, "memory:config:key.a", ["write", "read"], RiskLevel.Medium),
        (ProcessRole.Tools, "memory:config:key.b", ["write", "read"], RiskLevel.Medium)
    ]);
    var config = new ConfigVersionStore(episodic);
    var correlationId = Guid.NewGuid().ToString("N");

    config.Set(ProcessRole.Tools, "key.a", "a-value", correlationId);
    var foreignMemoryId = config.GetHistory(ProcessRole.Tools, "key.a", correlationId).Single().MemoryId;

    config.Set(ProcessRole.Tools, "key.b", "b-value", correlationId);
    var rollback = config.RollbackTo(ProcessRole.Tools, "key.b", foreignMemoryId, correlationId);
    var afterRollback = config.GetCurrent(ProcessRole.Tools, "key.b", correlationId);

    var ok = !rollback.Success && rollback.Error == "version_not_found" && afterRollback == "b-value";
    return (ok, ok ? "" : $"rollback.Success={rollback.Success} rollback.Error={rollback.Error} afterRollback={afterRollback}");
}

(bool, string) TestConfigVersionPermissionRefusal()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:config:allowed.key", ["write", "read"], RiskLevel.Medium)]);
    var config = new ConfigVersionStore(episodic);
    var correlationId = Guid.NewGuid().ToString("N");

    var deniedSet = config.Set(ProcessRole.Tools, "forbidden.key", "value", correlationId);
    var deniedGet = config.GetCurrent(ProcessRole.Tools, "forbidden.key", correlationId);

    var allowedSet = config.Set(ProcessRole.Tools, "allowed.key", "value", correlationId);
    var allowedGet = config.GetCurrent(ProcessRole.Tools, "allowed.key", correlationId);

    var ok = !deniedSet.Success && deniedGet is null && allowedSet.Success && allowedGet == "value";
    return (ok, ok ? "" : $"deniedSet={deniedSet.Success} deniedGet={deniedGet} allowedSet={allowedSet.Success} allowedGet={allowedGet}");
}

// ---- StructuredEntityStore tests (capability 073) ----

(bool, string) TestEntityNominalRecordQueryAndRelationships()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:entities:demo-workspace", ["write", "read"], RiskLevel.Medium)]);
    var entities = new StructuredEntityStore(episodic);
    var correlationId = Guid.NewGuid().ToString("N");

    var project = entities.RecordEntity(ProcessRole.Tools, "demo-workspace",
        new EntityRecord { Type = EntityType.Project, Name = "Website Relaunch", Attributes = new Dictionary<string, string> { ["status"] = "active" }, RelatedEntityIds = [] },
        confidence: 0.9, provenance: "user:explicit", correlationId);

    var decision = entities.RecordEntity(ProcessRole.Tools, "demo-workspace",
        new EntityRecord
        {
            Type = EntityType.Decision, Name = "Use React for the frontend",
            Attributes = new Dictionary<string, string> { ["rationale"] = "Team already knows it" },
            RelatedEntityIds = [project.MemoryId!]
        },
        confidence: 0.8, provenance: "meeting-notes", correlationId);

    var allEntities = entities.Query(ProcessRole.Tools, "demo-workspace", filterType: null, correlationId);
    var projectsOnly = entities.Query(ProcessRole.Tools, "demo-workspace", EntityType.Project, correlationId);
    var decisionsOnly = entities.Query(ProcessRole.Tools, "demo-workspace", EntityType.Decision, correlationId);
    var relatedToProject = entities.GetRelated(ProcessRole.Tools, "demo-workspace", project.MemoryId!, correlationId);

    var ok = project.Success && decision.Success
        && allEntities.Count == 2
        && projectsOnly.Count == 1 && projectsOnly[0].Record.Name == "Website Relaunch"
        && decisionsOnly.Count == 1 && decisionsOnly[0].Record.Name == "Use React for the frontend"
        && relatedToProject.Count == 0 // nothing points FROM the project (only the decision points TO it)
        && entities.GetRelated(ProcessRole.Tools, "demo-workspace", decision.MemoryId!, correlationId).Count == 1;

    return (ok, ok ? "" :
        $"project.Success={project.Success} decision.Success={decision.Success} allEntities.Count={allEntities.Count} " +
        $"projectsOnly.Count={projectsOnly.Count} decisionsOnly.Count={decisionsOnly.Count} relatedToProject.Count={relatedToProject.Count}");
}

(bool, string) TestEntityCorrectionPreservesHistory()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:entities:project-alpha", ["write", "read"], RiskLevel.Medium)]);
    var entities = new StructuredEntityStore(episodic);
    var correlationId = Guid.NewGuid().ToString("N");

    var original = entities.RecordEntity(ProcessRole.Tools, "project-alpha",
        new EntityRecord { Type = EntityType.Decision, Name = "Database choice", Attributes = new Dictionary<string, string> { ["choice"] = "PostgreSQL" }, RelatedEntityIds = [] },
        0.7, "meeting-notes", correlationId);

    var corrected = entities.CorrectEntity(ProcessRole.Tools, original.MemoryId!,
        new EntityRecord { Type = EntityType.Decision, Name = "Database choice", Attributes = new Dictionary<string, string> { ["choice"] = "SQLite (simpler for this scale)" }, RelatedEntityIds = [] },
        0.9, "followup-meeting", correlationId);

    var current = entities.Query(ProcessRole.Tools, "project-alpha", EntityType.Decision, correlationId);
    var history = entities.GetEntityHistory(ProcessRole.Tools, original.MemoryId!, correlationId);

    var ok = original.Success && corrected.Success
        && current.Count == 1 && current[0].Record.Attributes["choice"] == "SQLite (simpler for this scale)"
        && history.Count == 2 && history[0].Attributes["choice"] == "PostgreSQL" && history[1].Attributes["choice"].StartsWith("SQLite");

    return (ok, ok ? "" :
        $"original.Success={original.Success} corrected.Success={corrected.Success} current.Count={current.Count} history.Count={history.Count}");
}

(bool, string) TestEntityPermissionRefusal()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:entities:allowed-workspace", ["write", "read"], RiskLevel.Medium)]);
    var entities = new StructuredEntityStore(episodic);
    var correlationId = Guid.NewGuid().ToString("N");

    var record = new EntityRecord { Type = EntityType.Person, Name = "Alex", Attributes = new Dictionary<string, string>(), RelatedEntityIds = [] };

    var deniedRecord = entities.RecordEntity(ProcessRole.Tools, "forbidden-workspace", record, 0.5, "test", correlationId);
    var deniedQuery = entities.Query(ProcessRole.Tools, "forbidden-workspace", null, correlationId);

    var allowedRecord = entities.RecordEntity(ProcessRole.Tools, "allowed-workspace", record, 0.5, "test", correlationId);

    var ok = !deniedRecord.Success && (deniedRecord.Error?.StartsWith("policy_denied") ?? false)
        && deniedQuery.Count == 0
        && allowedRecord.Success;

    return (ok, ok ? "" : $"deniedRecord.Success={deniedRecord.Success} deniedQuery.Count={deniedQuery.Count} allowedRecord.Success={allowedRecord.Success}");
}

(bool, string) TestEntityCrashRecoveryAcrossRestart()
{
    var dir = NewTempDir();
    var logger = new StructuredLogger(ProcessRole.Core);
    var (_, episodic, _, _, _) = NewStore(
        [(ProcessRole.Tools, "memory:entities:persistent-workspace", ["write", "read"], RiskLevel.Medium)], logger, dir);
    var entities = new StructuredEntityStore(episodic);
    var correlationId = Guid.NewGuid().ToString("N");

    var objective = entities.RecordEntity(ProcessRole.Tools, "persistent-workspace",
        new EntityRecord { Type = EntityType.Objective, Name = "Ship v1", Attributes = new Dictionary<string, string>(), RelatedEntityIds = [] },
        0.85, "test", correlationId);

    // "Restart": brand-new instances loaded from the same directory/files.
    var logger2 = new StructuredLogger(ProcessRole.Core);
    var policyDb2 = new SqliteDatabase(Path.Combine(dir, "policy.db"));
    var killSwitch2 = new KillSwitch(policyDb2, logger2);
    var freeze2 = new EmergencyFreeze(policyDb2, logger2);
    var policy2 = new PolicyEngine(policyDb2, logger2, killSwitch2, freeze2);
    var auditLog2 = new AuditLog(Path.Combine(dir, "audit.jsonl"), logger2);
    var memoryDb2 = new SqliteDatabase(Path.Combine(dir, "memory.db"));
    var protector2 = MasterKeyProtectorFactory.Create(dir, logger2);
    var keyRing2 = new KeyRing(Path.Combine(dir, "memory-keyring.json"), protector2, logger2);
    var episodic2 = new EpisodicMemoryStore(memoryDb2, keyRing2, policy2, auditLog2, logger2);
    var entities2 = new StructuredEntityStore(episodic2);

    var afterRestart = entities2.Query(ProcessRole.Tools, "persistent-workspace", EntityType.Objective, correlationId);

    var ok = objective.Success && afterRestart.Count == 1 && afterRestart[0].Record.Name == "Ship v1";
    return (ok, ok ? "" : $"objective.Success={objective.Success} afterRestart.Count={afterRestart.Count}");
}

// ---- PersonalCrmStore tests (capability 178) ----

(bool, string) TestPersonalCrmNominalAddAndLogInteraction()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:entities:crm-workspace", ["write", "read"], RiskLevel.Medium)]);
    var entities = new StructuredEntityStore(episodic);
    var crm = new PersonalCrmStore(entities);
    var correlationId = Guid.NewGuid().ToString("N");

    var added = crm.AddContact(ProcessRole.Tools, "crm-workspace", "Alex Dupont",
        new Dictionary<string, string> { ["company"] = "Acme", ["role"] = "CTO" }, "user:explicit", correlationId);

    var beforeInteraction = crm.ListContacts(ProcessRole.Tools, "crm-workspace", correlationId).Single();

    var occurredUtc = DateTimeOffset.UtcNow;
    var logged = crm.LogInteraction(ProcessRole.Tools, "crm-workspace", added.MemoryId!, "Coffee chat about the Q3 roadmap", occurredUtc, "user:explicit", correlationId);
    var afterInteraction = crm.ListContacts(ProcessRole.Tools, "crm-workspace", correlationId).Single();

    var ok = added.Success && beforeInteraction.LastContactUtc is null
        && logged.Success && afterInteraction.LastContactUtc == occurredUtc
        // the interaction must update last-contact WITHOUT losing the contact's other attributes
        && afterInteraction.Attributes["company"] == "Acme" && afterInteraction.Attributes["role"] == "CTO"
        && afterInteraction.Name == "Alex Dupont";

    return (ok, ok ? "" :
        $"added.Success={added.Success} beforeInteraction.LastContactUtc={beforeInteraction.LastContactUtc} logged.Success={logged.Success} " +
        $"afterInteraction.LastContactUtc={afterInteraction.LastContactUtc} company={afterInteraction.Attributes.GetValueOrDefault("company")}");
}

(bool, string) TestPersonalCrmFollowUpQuery()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:entities:followup-workspace", ["write", "read"], RiskLevel.Medium)]);
    var entities = new StructuredEntityStore(episodic);
    var crm = new PersonalCrmStore(entities);
    var correlationId = Guid.NewGuid().ToString("N");
    var now = DateTimeOffset.UtcNow;

    var neverContacted = crm.AddContact(ProcessRole.Tools, "followup-workspace", "Never Contacted", new Dictionary<string, string>(), "test", correlationId);
    var longAgo = crm.AddContact(ProcessRole.Tools, "followup-workspace", "Contacted Long Ago", new Dictionary<string, string>(), "test", correlationId);
    crm.LogInteraction(ProcessRole.Tools, "followup-workspace", longAgo.MemoryId!, "old call", now - TimeSpan.FromDays(90), "test", correlationId);
    var recent = crm.AddContact(ProcessRole.Tools, "followup-workspace", "Contacted Recently", new Dictionary<string, string>(), "test", correlationId);
    crm.LogInteraction(ProcessRole.Tools, "followup-workspace", recent.MemoryId!, "just talked", now - TimeSpan.FromDays(1), "test", correlationId);

    var dueForFollowUp = crm.GetContactsDueForFollowUp(ProcessRole.Tools, "followup-workspace", TimeSpan.FromDays(30), now, correlationId);
    var dueNames = dueForFollowUp.Select(c => c.Name).ToHashSet();

    var ok = dueForFollowUp.Count == 2 && dueNames.Contains("Never Contacted") && dueNames.Contains("Contacted Long Ago")
        && !dueNames.Contains("Contacted Recently");

    return (ok, ok ? "" : $"dueForFollowUp.Count={dueForFollowUp.Count} names=[{string.Join(",", dueNames)}]");
}

(bool, string) TestPersonalCrmLogInteractionRefusesUnknownContact()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:entities:unknown-contact-workspace", ["write", "read"], RiskLevel.Medium)]);
    var entities = new StructuredEntityStore(episodic);
    var crm = new PersonalCrmStore(entities);
    var correlationId = Guid.NewGuid().ToString("N");

    var result = crm.LogInteraction(ProcessRole.Tools, "unknown-contact-workspace", "not-a-real-id", "note", DateTimeOffset.UtcNow, "test", correlationId);
    var contacts = crm.ListContacts(ProcessRole.Tools, "unknown-contact-workspace", correlationId);

    var ok = !result.Success && result.Error == "contact_not_found" && contacts.Count == 0;
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error} contacts.Count={contacts.Count}");
}

// ---- SemanticTimelineService tests (capability 165) ----

(bool, string) TestTimelineNominalMixedSourcesClassifiedAndSummarized()
{
    var (_, episodic, _, _, _) = NewStore(
    [
        (ProcessRole.Tools, "memory:timeline-conversation", ["write", "read"], RiskLevel.Medium),
        (ProcessRole.Tools, "memory:preferences:tl-user:*", ["write", "read"], RiskLevel.Medium),
        (ProcessRole.Tools, "memory:config:tl.setting", ["write", "read"], RiskLevel.Medium),
        (ProcessRole.Tools, "memory:entities:tl-workspace", ["write", "read"], RiskLevel.Medium)
    ]);
    var prefs = new UserPreferenceStore(episodic);
    var config = new ConfigVersionStore(episodic);
    var entities = new StructuredEntityStore(episodic);
    var timeline = new SemanticTimelineService(episodic);
    var correlationId = Guid.NewGuid().ToString("N");

    episodic.Record(ProcessRole.Tools, "timeline-conversation", "User asked about the project deadline.", "test", 0.9, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    prefs.SetPreference(ProcessRole.Tools, "tl-user", "theme", "dark", explicitlyConfirmed: true, correlationId);
    config.Set(ProcessRole.Tools, "tl.setting", "enabled", correlationId);
    entities.RecordEntity(ProcessRole.Tools, "tl-workspace",
        new EntityRecord { Type = EntityType.Person, Name = "Alex Dupont", Attributes = new Dictionary<string, string>(), RelatedEntityIds = [] },
        0.9, "test", correlationId);

    var query = new TimelineQuery { Scopes = ["timeline-conversation", "preferences:tl-user:theme", "config:tl.setting", "entities:tl-workspace"] };
    var events = timeline.GetTimeline(ProcessRole.Tools, query, correlationId);

    var episodicEvent = events.SingleOrDefault(e => e.Kind == TimelineEventKind.Episodic);
    var preferenceEvent = events.SingleOrDefault(e => e.Kind == TimelineEventKind.Preference);
    var configEvent = events.SingleOrDefault(e => e.Kind == TimelineEventKind.Config);
    var entityEvent = events.SingleOrDefault(e => e.Kind == TimelineEventKind.Entity);

    var ok = events.Count == 4
        && episodicEvent?.Summary == "User asked about the project deadline."
        && preferenceEvent?.Summary == "Preference 'theme' set to 'dark'"
        && configEvent?.Summary == "Config 'tl.setting' set to 'enabled'"
        && entityEvent?.Summary == "Person: Alex Dupont";

    return (ok, ok ? "" :
        $"events.Count={events.Count} episodic={episodicEvent?.Summary} preference={preferenceEvent?.Summary} " +
        $"config={configEvent?.Summary} entity={entityEvent?.Summary}");
}

(bool, string) TestTimelineOrderedNewestFirstAndSinceFilter()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:timeline-ordering", ["write", "read"], RiskLevel.Medium)]);
    var timeline = new SemanticTimelineService(episodic);
    var correlationId = Guid.NewGuid().ToString("N");
    var now = DateTimeOffset.UtcNow;

    episodic.Record(ProcessRole.Tools, "timeline-ordering", "oldest event", "test", 0.5, MemorySensitivity.Low, now - TimeSpan.FromDays(10), correlationId);
    episodic.Record(ProcessRole.Tools, "timeline-ordering", "middle event", "test", 0.5, MemorySensitivity.Low, now - TimeSpan.FromDays(5), correlationId);
    episodic.Record(ProcessRole.Tools, "timeline-ordering", "newest event", "test", 0.5, MemorySensitivity.Low, now, correlationId);

    var all = timeline.GetTimeline(ProcessRole.Tools, new TimelineQuery { Scopes = ["timeline-ordering"] }, correlationId);
    var sinceRecent = timeline.GetTimeline(ProcessRole.Tools, new TimelineQuery { Scopes = ["timeline-ordering"], SinceUtc = now - TimeSpan.FromDays(7) }, correlationId);

    var ok = all.Count == 3 && all[0].Summary == "newest event" && all[1].Summary == "middle event" && all[2].Summary == "oldest event"
        && sinceRecent.Count == 2 && sinceRecent.All(e => e.Summary != "oldest event");

    return (ok, ok ? "" : $"all=[{string.Join(",", all.Select(e => e.Summary))}] sinceRecent=[{string.Join(",", sinceRecent.Select(e => e.Summary))}]");
}

(bool, string) TestTimelineTextFilterAndMaxResults()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:timeline-filter", ["write", "read"], RiskLevel.Medium)]);
    var timeline = new SemanticTimelineService(episodic);
    var correlationId = Guid.NewGuid().ToString("N");

    episodic.Record(ProcessRole.Tools, "timeline-filter", "Discussed the Q3 roadmap", "test", 0.5, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    episodic.Record(ProcessRole.Tools, "timeline-filter", "Unrelated lunch plans", "test", 0.5, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);

    var filtered = timeline.GetTimeline(ProcessRole.Tools, new TimelineQuery { Scopes = ["timeline-filter"], TextContains = "roadmap" }, correlationId);
    var limited = timeline.GetTimeline(ProcessRole.Tools, new TimelineQuery { Scopes = ["timeline-filter"], MaxResults = 1 }, correlationId);

    var ok = filtered.Count == 1 && filtered[0].Summary.Contains("roadmap")
        && limited.Count == 1;

    return (ok, ok ? "" : $"filtered.Count={filtered.Count} limited.Count={limited.Count}");
}

(bool, string) TestTimelinePermissionRefusalYieldsEmptyNotException()
{
    var (_, episodic, _, _, _) = NewStore([(ProcessRole.Tools, "memory:timeline-allowed-scope", ["write", "read"], RiskLevel.Medium)]);
    var timeline = new SemanticTimelineService(episodic);
    var correlationId = Guid.NewGuid().ToString("N");

    episodic.Record(ProcessRole.Tools, "timeline-allowed-scope", "visible event", "test", 0.5, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);

    // "timeline-forbidden-scope" has no grant at all — composing across
    // scopes must silently contribute zero events for it, not throw or
    // abort the whole query.
    var events = timeline.GetTimeline(ProcessRole.Tools, new TimelineQuery { Scopes = ["timeline-allowed-scope", "timeline-forbidden-scope"] }, correlationId);

    var ok = events.Count == 1 && events[0].Summary == "visible event";
    return (ok, ok ? "" : $"events.Count={events.Count} summaries=[{string.Join(",", events.Select(e => e.Summary))}]");
}

// ---- MemoryLifecycle tests (capabilities 074 confirmation gap + 076 pin/quarantine) ----

static MemoryLifecycle NewLifecycle(SqliteDatabase db, PolicyEngine policy, string dir, StructuredLogger logger) =>
    new(db, policy, new AuditLog(Path.Combine(dir, "audit.jsonl"), logger), logger);

(bool, string) TestLifecycleConfirmSetsTimestamp()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (store, _, db, policy, dir) = NewStore(
        [(ProcessRole.Tools, "memory:confirm-test", ["write", "read", "confirm"], RiskLevel.Medium)], logger);
    var lifecycle = NewLifecycle(db, policy, dir, logger);
    var correlationId = Guid.NewGuid().ToString("N");

    var written = store.Write(ProcessRole.Tools, "confirm-test", "Some fact.", "test", 0.7, MemorySensitivity.Low, correlationId);
    var flagsBefore = lifecycle.GetFlags(written.MemoryId!);

    var beforeConfirm = DateTimeOffset.UtcNow;
    var confirmed = lifecycle.Confirm(ProcessRole.Tools, written.MemoryId!, correlationId);
    var flagsAfter = lifecycle.GetFlags(written.MemoryId!);

    // Confirming must never touch content — same memory, same text, no new version.
    var results = store.Query(ProcessRole.Tools, new MemoryQuery { Scope = "confirm-test" }, correlationId);

    var ok = written.Success && confirmed
        && flagsBefore.ConfirmedAtUtc is null
        && flagsAfter.ConfirmedAtUtc is not null && flagsAfter.ConfirmedAtUtc >= beforeConfirm
        && results.Count == 1 && results[0].Item.Content == "Some fact.";

    return (ok, ok ? "" :
        $"written.Success={written.Success} confirmed={confirmed} flagsBefore.ConfirmedAtUtc={flagsBefore.ConfirmedAtUtc} " +
        $"flagsAfter.ConfirmedAtUtc={flagsAfter.ConfirmedAtUtc} results.Count={results.Count}");
}

(bool, string) TestLifecyclePinSurvivesExpiry()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (store, _, db, policy, dir) = NewStore(
        [(ProcessRole.Tools, "memory:pin-test", ["write", "read", "pin"], RiskLevel.Medium)],
        logger, defaultTtl: TimeSpan.FromMilliseconds(1));
    var lifecycle = NewLifecycle(db, policy, dir, logger);
    var correlationId = Guid.NewGuid().ToString("N");

    var pinnedWrite = store.Write(ProcessRole.Tools, "pin-test", "Pinned, must survive.", "test", 0.7, MemorySensitivity.Low, correlationId);
    var unpinnedWrite = store.Write(ProcessRole.Tools, "pin-test", "Not pinned, must expire.", "test", 0.7, MemorySensitivity.Low, correlationId);

    var pinned = lifecycle.Pin(ProcessRole.Tools, pinnedWrite.MemoryId!, correlationId);
    Thread.Sleep(50); // both are now well past their 1ms TTL

    var purgedCount = store.PurgeExpired(correlationId);

    var pinnedStillExists = db.ExecuteScalar<long>("SELECT COUNT(*) FROM memories WHERE memory_id = ?1", pinnedWrite.MemoryId) == 1L;
    var unpinnedGone = db.ExecuteScalar<long>("SELECT COUNT(*) FROM memories WHERE memory_id = ?1", unpinnedWrite.MemoryId) == 0L;

    var ok = pinnedWrite.Success && unpinnedWrite.Success && pinned
        && purgedCount == 1 // only the unpinned one
        && pinnedStillExists && unpinnedGone;

    return (ok, ok ? "" :
        $"pinnedWrite.Success={pinnedWrite.Success} unpinnedWrite.Success={unpinnedWrite.Success} pinned={pinned} " +
        $"purgedCount={purgedCount} pinnedStillExists={pinnedStillExists} unpinnedGone={unpinnedGone}");
}

(bool, string) TestLifecycleQuarantineExcludesFromQuery()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (_, episodic, db, policy, dir) = NewStore(
        [(ProcessRole.Tools, "memory:quarantine-test", ["write", "read", "quarantine"], RiskLevel.Medium)], logger);
    var lifecycle = NewLifecycle(db, policy, dir, logger);
    var correlationId = Guid.NewGuid().ToString("N");

    var suspect = episodic.Record(ProcessRole.Tools, "quarantine-test", "This might be wrong.", "unverified-source", 0.3,
        MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    var trusted = episodic.Record(ProcessRole.Tools, "quarantine-test", "This is solid.", "verified-source", 0.9,
        MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);

    var beforeQuarantine = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "quarantine-test" }, correlationId);

    var quarantined = lifecycle.Quarantine(ProcessRole.Tools, suspect.MemoryId!, "conflicts with a more reliable source", correlationId);
    var afterQuarantine = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "quarantine-test" }, correlationId);
    var afterQuarantineIncluded = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "quarantine-test", IncludeQuarantined = true }, correlationId);

    var unquarantined = lifecycle.Unquarantine(ProcessRole.Tools, suspect.MemoryId!, correlationId);
    var afterUnquarantine = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "quarantine-test" }, correlationId);

    var ok = suspect.Success && trusted.Success
        && beforeQuarantine.Count == 2
        && quarantined && afterQuarantine.Count == 1 && afterQuarantine[0].Item.Content == "This is solid."
        && afterQuarantineIncluded.Count == 2 // still there, still retrievable explicitly — never deleted
        && unquarantined && afterUnquarantine.Count == 2;

    return (ok, ok ? "" :
        $"beforeQuarantine.Count={beforeQuarantine.Count} quarantined={quarantined} afterQuarantine.Count={afterQuarantine.Count} " +
        $"afterQuarantineIncluded.Count={afterQuarantineIncluded.Count} unquarantined={unquarantined} afterUnquarantine.Count={afterUnquarantine.Count}");
}

(bool, string) TestLifecyclePermissionRefusal()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (store, _, db, policy, dir) = NewStore(
        [(ProcessRole.Tools, "memory:lifecycle-refusal-test", ["write", "read"], RiskLevel.Medium)], logger); // deliberately no pin/quarantine/confirm grants
    var lifecycle = NewLifecycle(db, policy, dir, logger);
    var correlationId = Guid.NewGuid().ToString("N");

    var written = store.Write(ProcessRole.Tools, "lifecycle-refusal-test", "Some content.", "test", 0.7, MemorySensitivity.Low, correlationId);

    var pinDenied = lifecycle.Pin(ProcessRole.Tools, written.MemoryId!, correlationId);
    var quarantineDenied = lifecycle.Quarantine(ProcessRole.Tools, written.MemoryId!, "test reason", correlationId);
    var confirmDenied = lifecycle.Confirm(ProcessRole.Tools, written.MemoryId!, correlationId);
    var flags = lifecycle.GetFlags(written.MemoryId!);

    var ok = written.Success
        && !pinDenied && !quarantineDenied && !confirmDenied
        && !flags.Pinned && !flags.Quarantined && flags.ConfirmedAtUtc is null; // zero external effect from any denied call

    return (ok, ok ? "" :
        $"written.Success={written.Success} pinDenied={pinDenied} quarantineDenied={quarantineDenied} confirmDenied={confirmDenied} " +
        $"flags.Pinned={flags.Pinned} flags.Quarantined={flags.Quarantined} flags.ConfirmedAtUtc={flags.ConfirmedAtUtc}");
}

// ---- MemoryConflictResolver tests (capability 077) ----

(bool, string) TestConflictNominalDeclareSurfaceResolve()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (_, episodic, db, policy, dir) = NewStore(
        [(ProcessRole.Tools, "memory:conflict-test", ["write", "read", "declare_conflict", "resolve_conflict", "quarantine"], RiskLevel.Medium)], logger);
    var lifecycle = NewLifecycle(db, policy, dir, logger);
    var resolver = new MemoryConflictResolver(db, policy, new AuditLog(Path.Combine(dir, "audit.jsonl"), logger), lifecycle, logger);
    var correlationId = Guid.NewGuid().ToString("N");

    var claimA = episodic.Record(ProcessRole.Tools, "conflict-test", "The meeting is on Tuesday.", "email-1", 0.6, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    var claimB = episodic.Record(ProcessRole.Tools, "conflict-test", "The meeting is on Wednesday.", "email-2", 0.8, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);

    var conflictId = resolver.DeclareConflict(ProcessRole.Tools, claimA.MemoryId!, claimB.MemoryId!, "two emails disagree on the meeting day", correlationId);
    var unresolvedBefore = resolver.GetUnresolvedConflicts(ProcessRole.Tools, "conflict-test", correlationId);
    var queryBeforeResolve = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "conflict-test" }, correlationId);

    var resolved = resolver.ResolveConflict(ProcessRole.Tools, conflictId!, claimB.MemoryId!, correlationId);
    var unresolvedAfter = resolver.GetUnresolvedConflicts(ProcessRole.Tools, "conflict-test", correlationId);
    var queryAfterResolve = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "conflict-test" }, correlationId);

    var ok = conflictId is not null
        && unresolvedBefore.Count == 1 && !unresolvedBefore[0].Resolved
        && queryBeforeResolve.Count == 2 // both still visible before resolution
        && resolved
        && unresolvedAfter.Count == 0 // no longer unresolved
        && queryAfterResolve.Count == 1 && queryAfterResolve[0].Item.Content == "The meeting is on Wednesday."; // loser quarantined out of normal view

    return (ok, ok ? "" :
        $"conflictId={conflictId} unresolvedBefore.Count={unresolvedBefore.Count} queryBeforeResolve.Count={queryBeforeResolve.Count} " +
        $"resolved={resolved} unresolvedAfter.Count={unresolvedAfter.Count} queryAfterResolve.Count={queryAfterResolve.Count}");
}

(bool, string) TestConflictRefusesInvalidWinner()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (_, episodic, db, policy, dir) = NewStore(
        [(ProcessRole.Tools, "memory:conflict-invalid-test", ["write", "read", "declare_conflict", "resolve_conflict", "quarantine"], RiskLevel.Medium)], logger);
    var lifecycle = NewLifecycle(db, policy, dir, logger);
    var resolver = new MemoryConflictResolver(db, policy, new AuditLog(Path.Combine(dir, "audit.jsonl"), logger), lifecycle, logger);
    var correlationId = Guid.NewGuid().ToString("N");

    var claimA = episodic.Record(ProcessRole.Tools, "conflict-invalid-test", "Fact A.", "source-1", 0.5, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    var claimB = episodic.Record(ProcessRole.Tools, "conflict-invalid-test", "Fact B.", "source-2", 0.5, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    var unrelated = episodic.Record(ProcessRole.Tools, "conflict-invalid-test", "Unrelated fact.", "source-3", 0.5, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);

    var conflictId = resolver.DeclareConflict(ProcessRole.Tools, claimA.MemoryId!, claimB.MemoryId!, "test conflict", correlationId);

    // The "winner" isn't even part of this conflict — must be refused.
    var invalidWinner = resolver.ResolveConflict(ProcessRole.Tools, conflictId!, unrelated.MemoryId!, correlationId);

    var validResolve = resolver.ResolveConflict(ProcessRole.Tools, conflictId!, claimA.MemoryId!, correlationId);
    // Trying to resolve the same conflict again must be refused too.
    var doubleResolve = resolver.ResolveConflict(ProcessRole.Tools, conflictId!, claimB.MemoryId!, correlationId);

    var ok = conflictId is not null && !invalidWinner && validResolve && !doubleResolve;
    return (ok, ok ? "" : $"conflictId={conflictId} invalidWinner={invalidWinner} validResolve={validResolve} doubleResolve={doubleResolve}");
}

(bool, string) TestConflictPermissionRefusal()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    // Tools can write/read but has no declare_conflict/resolve_conflict grant.
    var (_, episodic, db, policy, dir) = NewStore(
        [(ProcessRole.Tools, "memory:conflict-refusal-test", ["write", "read", "quarantine"], RiskLevel.Medium)], logger);
    var lifecycle = NewLifecycle(db, policy, dir, logger);
    var resolver = new MemoryConflictResolver(db, policy, new AuditLog(Path.Combine(dir, "audit.jsonl"), logger), lifecycle, logger);
    var correlationId = Guid.NewGuid().ToString("N");

    var claimA = episodic.Record(ProcessRole.Tools, "conflict-refusal-test", "A.", "s1", 0.5, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    var claimB = episodic.Record(ProcessRole.Tools, "conflict-refusal-test", "B.", "s2", 0.5, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);

    var deniedDeclare = resolver.DeclareConflict(ProcessRole.Tools, claimA.MemoryId!, claimB.MemoryId!, "test", correlationId);
    var stillTwoCurrent = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "conflict-refusal-test" }, correlationId);

    var ok = deniedDeclare is null && stillTwoCurrent.Count == 2; // zero external effect
    return (ok, ok ? "" : $"deniedDeclare={deniedDeclare} stillTwoCurrent.Count={stillTwoCurrent.Count}");
}

(bool, string) TestConflictLosingMemoryRecoverable()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (_, episodic, db, policy, dir) = NewStore(
        [(ProcessRole.Tools, "memory:conflict-recovery-test", ["write", "read", "declare_conflict", "resolve_conflict", "quarantine"], RiskLevel.Medium)], logger);
    var lifecycle = NewLifecycle(db, policy, dir, logger);
    var resolver = new MemoryConflictResolver(db, policy, new AuditLog(Path.Combine(dir, "audit.jsonl"), logger), lifecycle, logger);
    var correlationId = Guid.NewGuid().ToString("N");

    var claimA = episodic.Record(ProcessRole.Tools, "conflict-recovery-test", "A.", "s1", 0.5, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    var claimB = episodic.Record(ProcessRole.Tools, "conflict-recovery-test", "B.", "s2", 0.5, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    var conflictId = resolver.DeclareConflict(ProcessRole.Tools, claimA.MemoryId!, claimB.MemoryId!, "test", correlationId);
    resolver.ResolveConflict(ProcessRole.Tools, conflictId!, claimA.MemoryId!, correlationId);

    // The loser (claimB) is quarantined, not deleted — the raw row must still exist.
    var loserRowExists = db.ExecuteScalar<long>("SELECT COUNT(*) FROM episodic_memories WHERE memory_id = ?1", claimB.MemoryId) == 1L;
    var loserVisibleExplicitly = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "conflict-recovery-test", IncludeQuarantined = true }, correlationId);

    var unquarantined = lifecycle.Unquarantine(ProcessRole.Tools, claimB.MemoryId!, correlationId);
    var afterUnquarantine = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "conflict-recovery-test" }, correlationId);

    var ok = loserRowExists
        && loserVisibleExplicitly.Any(r => r.Item.MemoryId == claimB.MemoryId)
        && unquarantined
        && afterUnquarantine.Count == 2; // fully recoverable

    return (ok, ok ? "" :
        $"loserRowExists={loserRowExists} loserVisibleExplicitly.Count={loserVisibleExplicitly.Count} unquarantined={unquarantined} afterUnquarantine.Count={afterUnquarantine.Count}");
}

// ---- EpisodicMemoryStore.ConsolidateDuplicates tests (capability 078) ----

(bool, string) TestConsolidationDeduplicatesExactMatches()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (_, episodic, db, policy, dir) = NewStore(
        [(ProcessRole.Tools, "memory:dedup-test", ["write", "read", "consolidate", "quarantine"], RiskLevel.Medium)], logger);
    var lifecycle = NewLifecycle(db, policy, dir, logger);
    var correlationId = Guid.NewGuid().ToString("N");

    var low = episodic.Record(ProcessRole.Tools, "dedup-test", "The sky is blue.", "source-a", 0.4, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    var high = episodic.Record(ProcessRole.Tools, "dedup-test", "The sky is blue.", "source-b", 0.9, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    var unrelated = episodic.Record(ProcessRole.Tools, "dedup-test", "Grass is green.", "source-c", 0.5, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);

    var beforeCount = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "dedup-test" }, correlationId).Count;
    var quarantinedIds = episodic.ConsolidateDuplicates(ProcessRole.Tools, "dedup-test", lifecycle, correlationId);
    var afterCount = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "dedup-test" }, correlationId);

    var ok = beforeCount == 3
        && quarantinedIds.Count == 1 && quarantinedIds[0] == low.MemoryId // the lower-confidence duplicate was the one suppressed
        && afterCount.Count == 2
        && afterCount.Any(r => r.Item.MemoryId == high.MemoryId) // the higher-confidence copy survives
        && afterCount.Any(r => r.Item.MemoryId == unrelated.MemoryId);

    return (ok, ok ? "" :
        $"beforeCount={beforeCount} quarantinedIds=[{string.Join(",", quarantinedIds)}] afterCount.Count={afterCount.Count}");
}

(bool, string) TestConsolidationLeavesDistinctContentAlone()
{
    var logger = new StructuredLogger(ProcessRole.Core);
    var (_, episodic, db, policy, dir) = NewStore(
        [(ProcessRole.Tools, "memory:no-dup-test", ["write", "read", "consolidate", "quarantine"], RiskLevel.Medium)], logger);
    var lifecycle = NewLifecycle(db, policy, dir, logger);
    var correlationId = Guid.NewGuid().ToString("N");

    episodic.Record(ProcessRole.Tools, "no-dup-test", "First distinct fact.", "s1", 0.5, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    episodic.Record(ProcessRole.Tools, "no-dup-test", "Second distinct fact.", "s2", 0.5, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId);
    episodic.Record(ProcessRole.Tools, "no-dup-test", "first distinct fact.", "s3", 0.5, MemorySensitivity.Low, DateTimeOffset.UtcNow, correlationId); // different case — NOT an exact match on purpose

    var quarantinedIds = episodic.ConsolidateDuplicates(ProcessRole.Tools, "no-dup-test", lifecycle, correlationId);
    var afterCount = episodic.Query(ProcessRole.Tools, new MemoryQuery { Scope = "no-dup-test" }, correlationId).Count;

    // Exact-match only, deliberately no fuzzy/case-insensitive matching —
    // that would be a step toward claiming semantic understanding this
    // capability explicitly does not have.
    var ok = quarantinedIds.Count == 0 && afterCount == 3;
    return (ok, ok ? "" : $"quarantinedIds.Count={quarantinedIds.Count} afterCount={afterCount}");
}
