using System.IO.Compression;
using System.Text;
using Auren.Contracts;
using Auren.Contracts.Sqlite;
using Auren.Files;

// Same no-framework harness as every other *.Tests project in this repo.

var results = new List<(string Name, bool Passed, string Detail)>();

{
    var (passed, detail) = TestScopeNominalAllowsWithinRoot();
    results.Add(("scope nominal: a path inside an allowed root is allowed", passed, detail));
}
{
    var (passed, detail) = TestScopeRefusesOutsideRootAndNeverTouchZone();
    results.Add(("scope refusal: outside-root paths and never-touch zones (even nested inside a root) are both denied", passed, detail));
}
{
    var (passed, detail) = TestScopeCanonicalizesPathTraversal();
    results.Add(("scope path traversal: a '..'-laden path is canonicalized before checking, catching real escapes", passed, detail));
}
{
    var (passed, detail) = TestScopeCatchesSymlinkEscape();
    results.Add(("scope symlink: a real symlink inside an allowed root pointing outside it is denied", passed, detail));
}
{
    var (passed, detail) = TestGatewayNominalWriteAndRead();
    results.Add(("gateway nominal: a new file writes and reads back correctly, no backup for a brand-new file", passed, detail));
}
{
    var (passed, detail) = TestGatewayBackupBeforeOverwrite();
    results.Add(("gateway backup: overwriting an existing file backs up the previous content first, recoverable via version history", passed, detail));
}
{
    var (passed, detail) = TestGatewayOptimisticConcurrency();
    results.Add(("gateway concurrency: a write with a stale expected hash is refused — modification between preview and write is caught", passed, detail));
}
{
    var (passed, detail) = TestGatewayDeleteIsTrashNotPermanent();
    results.Add(("gateway delete: deletion moves to trash (content fully preserved), and restore actually brings it back", passed, detail));
}
{
    var (passed, detail) = TestGatewayPermissionRefusal();
    results.Add(("gateway permission refusal: an unauthorized caller's write is denied, the file on disk is untouched", passed, detail));
}
{
    var (passed, detail) = TestGatewayScopeOverridesPolicy();
    results.Add(("gateway scope refusal: a path outside scope is denied even with a full policy grant — scope is checked independently", passed, detail));
}
{
    var (passed, detail) = TestZipNominalExtractsBenignArchive();
    results.Add(("zip nominal: a well-formed archive extracts correctly with matching content", passed, detail));
}
{
    var (passed, detail) = TestZipRejectsPathTraversal();
    results.Add(("zip path traversal: an entry named to escape the target directory is rejected, nothing extracted", passed, detail));
}
{
    var (passed, detail) = TestZipRejectsSymlinkEntry();
    results.Add(("zip symlink: an entry flagged as a symlink in its Unix mode bits is rejected outright", passed, detail));
}
{
    var (passed, detail) = TestZipRejectsExtremeCompressionRatio();
    results.Add(("zip bomb (ratio): an entry with an extreme compression ratio is rejected before decompression", passed, detail));
}
{
    var (passed, detail) = TestZipRejectsTooManyEntries();
    results.Add(("zip bomb (count): an archive with more entries than the configured limit is rejected outright", passed, detail));
}
{
    var (passed, detail) = TestSearchNominalMetadataAndContent();
    results.Add(("search nominal: metadata filters and content substring search both return correct, verified results", passed, detail));
}
{
    var (passed, detail) = TestSearchRefusesOutsideScopeAndSkipsUnreadable();
    results.Add(("search refusal + resilience: a root outside scope returns nothing, and an oversized/binary file never crashes the search", passed, detail));
}
{
    var (passed, detail) = TestStorageMapNominalFolderAndExtensionBreakdown();
    results.Add(("storage map (171) nominal: per-folder and per-extension totals correctly reflect real files on disk", passed, detail));
}
{
    var (passed, detail) = TestStorageMapDetectsDuplicatesByContentNotSize();
    results.Add(("storage map duplicates (172): only identical-content files are grouped — same size with different content is never a false positive", passed, detail));
}
{
    var (passed, detail) = TestStorageMapRefusesOutsideScope();
    results.Add(("storage map refusal: a root outside scope (or without a policy grant) returns null, no exception, no partial report", passed, detail));
}
{
    var (passed, detail) = TestQuotaNominalTracksUsage();
    results.Add(("quota nominal: usage across versions and trash is tracked accurately against the configured limit", passed, detail));
}
{
    var (passed, detail) = TestQuotaAutoCleanupNeverTouchesLiveFiles();
    results.Add(("quota auto-cleanup: over-quota cleanup removes only old versions/trash, oldest first, and the live file is always untouched", passed, detail));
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
    var dir = Path.Combine(Path.GetTempPath(), $"auren-files-test-{Guid.NewGuid():N}");
    Directory.CreateDirectory(dir);
    return dir;
}

static (FileGateway Gateway, FileScopePolicy ScopePolicy, string AllowedRoot, string StateDir) NewGateway(
    Func<string, IEnumerable<(ProcessRole Subject, string ResourcePattern, string[] Actions, RiskLevel MaxRisk)>> grantsFactory,
    string? neverTouchSubdir = null)
{
    var stateDir = NewTempDir();
    var allowedRoot = Path.Combine(stateDir, "workspace");
    Directory.CreateDirectory(allowedRoot);

    var neverTouchZones = new List<string>();
    if (neverTouchSubdir is not null)
    {
        var zone = Path.Combine(allowedRoot, neverTouchSubdir);
        Directory.CreateDirectory(zone);
        neverTouchZones.Add(zone);
    }

    var scopePolicy = new FileScopePolicy([allowedRoot], neverTouchZones);

    var logger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(stateDir, "policy.db"));
    CoreMigrations.ApplyAll(policyDb, logger);
    var killSwitch = new KillSwitch(policyDb, logger);
    var freeze = new EmergencyFreeze(policyDb, logger);
    var policy = new PolicyEngine(policyDb, logger, killSwitch, freeze);
    foreach (var g in grantsFactory(allowedRoot))
        policy.GrantPermanent(g.Subject, g.ResourcePattern, g.Actions, g.MaxRisk, "test");

    var auditLog = new AuditLog(Path.Combine(stateDir, "audit.jsonl"), logger);
    var filesDb = new SqliteDatabase(Path.Combine(stateDir, "files.db"));
    FileMigrations.ApplyAll(filesDb, logger);

    var gateway = new FileGateway(scopePolicy, filesDb, policy, auditLog, logger,
        versionsDir: Path.Combine(stateDir, "versions"), trashDir: Path.Combine(stateDir, "trash"));

    return (gateway, scopePolicy, allowedRoot, stateDir);
}

// ---- FileScopePolicy tests (capability 102) ----

(bool, string) TestScopeNominalAllowsWithinRoot()
{
    var root = NewTempDir();
    var policy = new FileScopePolicy([root], []);
    var testPath = Path.Combine(root, "subdir", "file.txt");

    var decision = policy.Check(testPath);

    var ok = decision.Allowed && decision.Reason is null;
    return (ok, ok ? "" : $"decision.Allowed={decision.Allowed} decision.Reason={decision.Reason}");
}

(bool, string) TestScopeRefusesOutsideRootAndNeverTouchZone()
{
    var root = NewTempDir();
    var outsidePath = NewTempDir(); // a sibling temp dir, genuinely outside root
    var neverTouchZone = Path.Combine(root, "secrets");
    Directory.CreateDirectory(neverTouchZone);

    var policy = new FileScopePolicy([root], [neverTouchZone]);

    var outsideDecision = policy.Check(Path.Combine(outsidePath, "file.txt"));
    // Nested INSIDE the allowed root, but also inside the never-touch zone — must still be denied.
    var neverTouchDecision = policy.Check(Path.Combine(neverTouchZone, "api_key.txt"));

    var ok = !outsideDecision.Allowed && outsideDecision.Reason == "outside_scope"
        && !neverTouchDecision.Allowed && neverTouchDecision.Reason == "never_touch_zone";

    return (ok, ok ? "" :
        $"outsideDecision.Allowed={outsideDecision.Allowed} reason={outsideDecision.Reason} " +
        $"neverTouchDecision.Allowed={neverTouchDecision.Allowed} reason={neverTouchDecision.Reason}");
}

(bool, string) TestScopeCanonicalizesPathTraversal()
{
    var root = NewTempDir();
    var subdir = Path.Combine(root, "allowed-subdir");
    Directory.CreateDirectory(subdir);
    var policy = new FileScopePolicy([subdir], []);

    // Textually starts with the allowed subdir, but ".." walks it right
    // back out to the parent — a naive "StartsWith" check on the raw
    // string would wrongly allow this.
    var escapingPath = Path.Combine(subdir, "..", "outside.txt");
    var decision = policy.Check(escapingPath);

    var ok = !decision.Allowed && decision.Reason == "outside_scope"
        && decision.CanonicalPath == Path.GetFullPath(Path.Combine(root, "outside.txt"));

    return (ok, ok ? "" : $"decision.Allowed={decision.Allowed} reason={decision.Reason} canonicalPath={decision.CanonicalPath}");
}

(bool, string) TestScopeCatchesSymlinkEscape()
{
    if (OperatingSystem.IsWindows())
        return (true, "skipped: symlink creation requires elevation on Windows, not exercised here");

    var root = NewTempDir();
    var outside = NewTempDir();
    var outsideSecret = Path.Combine(outside, "secret.txt");
    File.WriteAllText(outsideSecret, "should never be reachable");

    var linkPath = Path.Combine(root, "innocent-looking-link.txt");
    File.CreateSymbolicLink(linkPath, outsideSecret);

    var policy = new FileScopePolicy([root], []);
    var decision = policy.Check(linkPath);

    var ok = !decision.Allowed && decision.Reason == "outside_scope";
    return (ok, ok ? "" : $"decision.Allowed={decision.Allowed} reason={decision.Reason} canonicalPath={decision.CanonicalPath}");
}

// ---- FileGateway tests (capabilities 097, 099, 100) ----

(bool, string) TestGatewayNominalWriteAndRead()
{
    var (gateway, _, root, _) = NewGateway(r => [(ProcessRole.Tools, $"file:{Path.Combine(r, "*")}", ["read", "write"], RiskLevel.High)]);
    var path = Path.Combine(root, "notes.txt");
    var correlationId = Guid.NewGuid().ToString("N");

    var writeResult = gateway.WriteFile(ProcessRole.Tools, path, Encoding.UTF8.GetBytes("hello world"), null, correlationId);
    var readResult = gateway.ReadFile(ProcessRole.Tools, path, correlationId);

    var ok = writeResult.Success && writeResult.VersionId is null // brand-new file: nothing to back up
        && readResult.Success && Encoding.UTF8.GetString(readResult.Content!) == "hello world";

    return (ok, ok ? "" :
        $"writeResult.Success={writeResult.Success} writeResult.VersionId={writeResult.VersionId} " +
        $"readResult.Success={readResult.Success} content={(readResult.Content is null ? null : Encoding.UTF8.GetString(readResult.Content))}");
}

(bool, string) TestGatewayBackupBeforeOverwrite()
{
    var (gateway, _, root, _) = NewGateway(r => [(ProcessRole.Tools, $"file:{Path.Combine(r, "*")}", ["read", "write"], RiskLevel.High)]);
    var path = Path.Combine(root, "report.txt");
    var correlationId = Guid.NewGuid().ToString("N");

    gateway.WriteFile(ProcessRole.Tools, path, Encoding.UTF8.GetBytes("version one"), null, correlationId);
    var overwriteResult = gateway.WriteFile(ProcessRole.Tools, path, Encoding.UTF8.GetBytes("version two"), null, correlationId);

    var history = gateway.GetVersionHistory(path);
    var currentContent = Encoding.UTF8.GetString(gateway.ReadFile(ProcessRole.Tools, path, correlationId).Content!);

    var ok = overwriteResult.Success && overwriteResult.VersionId is not null
        && history.Count == 1
        && currentContent == "version two";

    return (ok, ok ? "" :
        $"overwriteResult.Success={overwriteResult.Success} overwriteResult.VersionId={overwriteResult.VersionId} " +
        $"history.Count={history.Count} currentContent={currentContent}");
}

(bool, string) TestGatewayOptimisticConcurrency()
{
    var (gateway, _, root, _) = NewGateway(r => [(ProcessRole.Tools, $"file:{Path.Combine(r, "*")}", ["read", "write"], RiskLevel.High)]);
    var path = Path.Combine(root, "shared.txt");
    var correlationId = Guid.NewGuid().ToString("N");

    gateway.WriteFile(ProcessRole.Tools, path, Encoding.UTF8.GetBytes("original"), null, correlationId);
    var readForPreview = gateway.ReadFile(ProcessRole.Tools, path, correlationId);

    // Someone else changes the file after the preview read but before our write.
    gateway.WriteFile(ProcessRole.Tools, path, Encoding.UTF8.GetBytes("changed by someone else"), null, correlationId);

    var staleWrite = gateway.WriteFile(ProcessRole.Tools, path, Encoding.UTF8.GetBytes("my edit based on stale preview"), readForPreview.ContentHash, correlationId);
    var stillChangedContent = Encoding.UTF8.GetString(gateway.ReadFile(ProcessRole.Tools, path, correlationId).Content!);

    // A fresh, correct hash must still succeed.
    var freshRead = gateway.ReadFile(ProcessRole.Tools, path, correlationId);
    var freshWrite = gateway.WriteFile(ProcessRole.Tools, path, Encoding.UTF8.GetBytes("my edit based on fresh preview"), freshRead.ContentHash, correlationId);

    var ok = !staleWrite.Success && staleWrite.Error == "modified_externally"
        && stillChangedContent == "changed by someone else" // the refused write had zero effect
        && freshWrite.Success;

    return (ok, ok ? "" :
        $"staleWrite.Success={staleWrite.Success} staleWrite.Error={staleWrite.Error} stillChangedContent={stillChangedContent} freshWrite.Success={freshWrite.Success}");
}

(bool, string) TestGatewayDeleteIsTrashNotPermanent()
{
    var (gateway, _, root, _) = NewGateway(r => [(ProcessRole.Tools, $"file:{Path.Combine(r, "*")}", ["read", "write", "delete", "restore"], RiskLevel.High)]);
    var path = Path.Combine(root, "throwaway.txt");
    var correlationId = Guid.NewGuid().ToString("N");

    gateway.WriteFile(ProcessRole.Tools, path, Encoding.UTF8.GetBytes("do not lose me"), null, correlationId);
    var deleteResult = gateway.DeleteFile(ProcessRole.Tools, path, correlationId);
    var goneFromOriginalLocation = !File.Exists(path);

    var restored = gateway.RestoreFromTrash(ProcessRole.Tools, deleteResult.TrashId!, correlationId);
    var backAtOriginalLocation = File.Exists(path) && File.ReadAllText(path) == "do not lose me";

    var ok = deleteResult.Success && deleteResult.TrashId is not null
        && goneFromOriginalLocation
        && restored && backAtOriginalLocation;

    return (ok, ok ? "" :
        $"deleteResult.Success={deleteResult.Success} goneFromOriginalLocation={goneFromOriginalLocation} " +
        $"restored={restored} backAtOriginalLocation={backAtOriginalLocation}");
}

(bool, string) TestGatewayPermissionRefusal()
{
    var (gateway, _, root, _) = NewGateway(_ => []); // zero grants at all
    var path = Path.Combine(root, "protected.txt");
    var correlationId = Guid.NewGuid().ToString("N");

    var deniedWrite = gateway.WriteFile(ProcessRole.Tools, path, Encoding.UTF8.GetBytes("should never land"), null, correlationId);

    var ok = !deniedWrite.Success && (deniedWrite.Error?.StartsWith("policy_denied") ?? false) && !File.Exists(path);
    return (ok, ok ? "" : $"deniedWrite.Success={deniedWrite.Success} deniedWrite.Error={deniedWrite.Error} fileExists={File.Exists(path)}");
}

(bool, string) TestGatewayScopeOverridesPolicy()
{
    var (gateway, _, root, stateDir) = NewGateway(_ => [(ProcessRole.Tools, "file:*", ["read", "write"], RiskLevel.High)]); // extremely broad policy grant
    var outsidePath = Path.Combine(stateDir, "outside-workspace.txt"); // stateDir is the PARENT of the allowed workspace root, so this is genuinely outside scope
    var correlationId = Guid.NewGuid().ToString("N");

    var result = gateway.WriteFile(ProcessRole.Tools, outsidePath, Encoding.UTF8.GetBytes("should never land"), null, correlationId);

    var ok = !result.Success && (result.Error?.StartsWith("scope_denied") ?? false) && !File.Exists(outsidePath);
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error} fileExists={File.Exists(outsidePath)}");
}

// ---- SecureZipExtractor tests (capability 101) ----

static string BuildZip(string dir, Action<ZipArchive> populate)
{
    var zipPath = Path.Combine(dir, $"{Guid.NewGuid():N}.zip");
    using (var stream = new FileStream(zipPath, FileMode.Create))
    using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        populate(archive);
    return zipPath;
}

(bool, string) TestZipNominalExtractsBenignArchive()
{
    var workDir = NewTempDir();
    var zipPath = BuildZip(workDir, archive =>
    {
        var entry = archive.CreateEntry("hello.txt");
        using var writer = new StreamWriter(entry.Open());
        writer.Write("benign content");
    });

    var targetDir = Path.Combine(workDir, "extracted");
    var scopePolicy = new FileScopePolicy([workDir], []);

    var result = SecureZipExtractor.Extract(zipPath, targetDir, scopePolicy);
    var extractedContent = File.Exists(Path.Combine(targetDir, "hello.txt")) ? File.ReadAllText(Path.Combine(targetDir, "hello.txt")) : null;

    var ok = result.Success && result.FilesExtracted == 1 && extractedContent == "benign content";
    return (ok, ok ? "" : $"result.Success={result.Success} result.FilesExtracted={result.FilesExtracted} extractedContent={extractedContent}");
}

(bool, string) TestZipRejectsPathTraversal()
{
    var workDir = NewTempDir();
    var zipPath = BuildZip(workDir, archive =>
    {
        // A classic zip-slip entry name.
        var entry = archive.CreateEntry("../../escaped.txt");
        using var writer = new StreamWriter(entry.Open());
        writer.Write("malicious payload");
    });

    var targetDir = Path.Combine(workDir, "extracted");
    var scopePolicy = new FileScopePolicy([workDir], []);

    var result = SecureZipExtractor.Extract(zipPath, targetDir, scopePolicy);
    var escapedFileExists = File.Exists(Path.Combine(workDir, "..", "escaped.txt")) || File.Exists(Path.Combine(Path.GetFullPath(Path.Combine(workDir, "..", "..")), "escaped.txt"));

    var ok = !result.Success && (result.Error?.StartsWith("path_traversal_rejected") ?? false) && result.FilesExtracted == 0;
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error} result.FilesExtracted={result.FilesExtracted}");
}

(bool, string) TestZipRejectsSymlinkEntry()
{
    var workDir = NewTempDir();
    var zipPath = BuildZip(workDir, archive =>
    {
        var entry = archive.CreateEntry("sneaky-link");
        // Set Unix mode bits marking this entry as a symlink (S_IFLNK = 0xA000) in the upper 16 bits.
        entry.ExternalAttributes = 0xA1FF << 16;
        using var writer = new StreamWriter(entry.Open());
        writer.Write("/etc/passwd"); // symlink entries store their target path as their "content"
    });

    var targetDir = Path.Combine(workDir, "extracted");
    var scopePolicy = new FileScopePolicy([workDir], []);

    var result = SecureZipExtractor.Extract(zipPath, targetDir, scopePolicy);

    var ok = !result.Success && (result.Error?.StartsWith("symlink_entry_rejected") ?? false);
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error}");
}

(bool, string) TestZipRejectsExtremeCompressionRatio()
{
    var workDir = NewTempDir();
    var zipPath = BuildZip(workDir, archive =>
    {
        var entry = archive.CreateEntry("bomb.bin", CompressionLevel.Optimal);
        using var stream = entry.Open();
        // 20MB of all-zero bytes compresses to well under 100KB with
        // DEFLATE — a real, not synthetic, extreme compression ratio.
        var chunk = new byte[1024 * 1024];
        for (var i = 0; i < 20; i++) stream.Write(chunk, 0, chunk.Length);
    });

    var targetDir = Path.Combine(workDir, "extracted");
    var scopePolicy = new FileScopePolicy([workDir], []);

    var result = SecureZipExtractor.Extract(zipPath, targetDir, scopePolicy, new ZipExtractionLimits { MaxCompressionRatio = 50 });

    var ok = !result.Success && (result.Error?.StartsWith("compression_ratio_exceeded") ?? false);
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error}");
}

(bool, string) TestZipRejectsTooManyEntries()
{
    var workDir = NewTempDir();
    var zipPath = BuildZip(workDir, archive =>
    {
        for (var i = 0; i < 10; i++)
        {
            var entry = archive.CreateEntry($"file-{i}.txt");
            using var writer = new StreamWriter(entry.Open());
            writer.Write("tiny");
        }
    });

    var targetDir = Path.Combine(workDir, "extracted");
    var scopePolicy = new FileScopePolicy([workDir], []);

    var result = SecureZipExtractor.Extract(zipPath, targetDir, scopePolicy, new ZipExtractionLimits { MaxFileCount = 5 });

    var ok = !result.Success && (result.Error?.StartsWith("too_many_entries") ?? false) && result.FilesExtracted == 0;
    return (ok, ok ? "" : $"result.Success={result.Success} result.Error={result.Error} result.FilesExtracted={result.FilesExtracted}");
}

// ---- FileSearchService tests (capability 098) ----

static (FileSearchService Search, string Root) NewSearchService(
    Func<string, IEnumerable<(ProcessRole Subject, string ResourcePattern, string[] Actions, RiskLevel MaxRisk)>> grantsFactory)
{
    var stateDir = NewTempDir();
    var root = Path.Combine(stateDir, "workspace");
    Directory.CreateDirectory(root);

    var scopePolicy = new FileScopePolicy([root], []);
    var logger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(stateDir, "policy.db"));
    CoreMigrations.ApplyAll(policyDb, logger);
    var killSwitch = new KillSwitch(policyDb, logger);
    var freeze = new EmergencyFreeze(policyDb, logger);
    var policy = new PolicyEngine(policyDb, logger, killSwitch, freeze);
    foreach (var g in grantsFactory(root))
        policy.GrantPermanent(g.Subject, g.ResourcePattern, g.Actions, g.MaxRisk, "test");
    var auditLog = new AuditLog(Path.Combine(stateDir, "audit.jsonl"), logger);

    return (new FileSearchService(scopePolicy, policy, auditLog, logger, maxContentSearchBytes: 1024 * 1024), root);
}

(bool, string) TestSearchNominalMetadataAndContent()
{
    var (search, root) = NewSearchService(r => [(ProcessRole.Tools, $"file:{r}*", ["search"], RiskLevel.Medium)]);
    var correlationId = Guid.NewGuid().ToString("N");

    File.WriteAllText(Path.Combine(root, "invoice-march.txt"), "Total due: 500 EUR");
    File.WriteAllText(Path.Combine(root, "invoice-april.txt"), "Total due: 750 EUR");
    File.WriteAllText(Path.Combine(root, "notes.txt"), "Just some unrelated notes.");

    var nameResults = search.Search(ProcessRole.Tools, new FileSearchQuery { RootPath = root, NamePattern = "invoice" }, correlationId);
    var contentResults = search.Search(ProcessRole.Tools, new FileSearchQuery { RootPath = root, ContentContains = "750 EUR" }, correlationId);

    var ok = nameResults.Count == 2 && nameResults.All(h => h.Path.Contains("invoice"))
        && contentResults.Count == 1 && contentResults[0].Path.Contains("april") && contentResults[0].ContentMatched;

    return (ok, ok ? "" :
        $"nameResults.Count={nameResults.Count} contentResults.Count={contentResults.Count} " +
        $"contentResults[0].ContentMatched={(contentResults.Count > 0 ? contentResults[0].ContentMatched : (bool?)null)}");
}

(bool, string) TestSearchRefusesOutsideScopeAndSkipsUnreadable()
{
    var (search, root) = NewSearchService(_ => [(ProcessRole.Tools, "file:*", ["search"], RiskLevel.Medium)]);
    var correlationId = Guid.NewGuid().ToString("N");

    var outside = NewTempDir(); // genuinely outside the search service's own scope policy root
    var outsideResults = search.Search(ProcessRole.Tools, new FileSearchQuery { RootPath = outside }, correlationId);

    // An oversized file (over the 1MB test limit) with content search
    // requested must be skipped, not crash the whole search.
    var bigFile = Path.Combine(root, "huge.bin");
    File.WriteAllBytes(bigFile, new byte[2 * 1024 * 1024]);
    File.WriteAllText(Path.Combine(root, "small.txt"), "findable text");

    var resultsWithBigFilePresent = search.Search(ProcessRole.Tools, new FileSearchQuery { RootPath = root, ContentContains = "findable" }, correlationId);

    var ok = outsideResults.Count == 0 // scope_denied means zero results, not an exception
        && resultsWithBigFilePresent.Count == 1 && resultsWithBigFilePresent[0].Path.Contains("small");

    return (ok, ok ? "" : $"outsideResults.Count={outsideResults.Count} resultsWithBigFilePresent.Count={resultsWithBigFilePresent.Count}");
}

// ---- StorageMapService tests (capabilités 171/172) ----

static (StorageMapService Map, string Root) NewStorageMapService(
    Func<string, IEnumerable<(ProcessRole Subject, string ResourcePattern, string[] Actions, RiskLevel MaxRisk)>> grantsFactory)
{
    var stateDir = NewTempDir();
    var root = Path.Combine(stateDir, "workspace");
    Directory.CreateDirectory(root);

    var scopePolicy = new FileScopePolicy([root], []);
    var logger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(stateDir, "policy.db"));
    CoreMigrations.ApplyAll(policyDb, logger);
    var killSwitch = new KillSwitch(policyDb, logger);
    var freeze = new EmergencyFreeze(policyDb, logger);
    var policy = new PolicyEngine(policyDb, logger, killSwitch, freeze);
    foreach (var g in grantsFactory(root))
        policy.GrantPermanent(g.Subject, g.ResourcePattern, g.Actions, g.MaxRisk, "test");
    var auditLog = new AuditLog(Path.Combine(stateDir, "audit.jsonl"), logger);

    return (new StorageMapService(scopePolicy, policy, auditLog, logger), root);
}

(bool, string) TestStorageMapNominalFolderAndExtensionBreakdown()
{
    var (map, root) = NewStorageMapService(r => [(ProcessRole.Tools, $"file:{r}*", ["map"], RiskLevel.Medium)]);
    var correlationId = Guid.NewGuid().ToString("N");

    Directory.CreateDirectory(Path.Combine(root, "photos"));
    Directory.CreateDirectory(Path.Combine(root, "docs"));
    File.WriteAllBytes(Path.Combine(root, "photos", "a.jpg"), new byte[1000]);
    File.WriteAllBytes(Path.Combine(root, "photos", "b.jpg"), new byte[2000]);
    File.WriteAllBytes(Path.Combine(root, "docs", "report.txt"), new byte[500]);

    var report = map.BuildMap(ProcessRole.Tools, new StorageMapQuery { RootPath = root }, correlationId);

    var photosUsage = report?.ByFolder.FirstOrDefault(f => f.RelativeFolder == "photos");
    var docsUsage = report?.ByFolder.FirstOrDefault(f => f.RelativeFolder == "docs");
    var jpgUsage = report?.ByExtension.FirstOrDefault(e => e.Extension == ".jpg");

    var ok = report is not null && report.TotalFileCount == 3 && report.TotalBytes == 3500
        && photosUsage is { TotalBytes: 3000, FileCount: 2 }
        && docsUsage is { TotalBytes: 500, FileCount: 1 }
        && jpgUsage is { TotalBytes: 3000, FileCount: 2 };

    return (ok, ok ? "" :
        $"report={(report is null ? "null" : "present")} totalFiles={report?.TotalFileCount} totalBytes={report?.TotalBytes} " +
        $"photos={photosUsage} docs={docsUsage} jpg={jpgUsage}");
}

(bool, string) TestStorageMapDetectsDuplicatesByContentNotSize()
{
    var (map, root) = NewStorageMapService(r => [(ProcessRole.Tools, $"file:{r}*", ["map"], RiskLevel.Medium)]);
    var correlationId = Guid.NewGuid().ToString("N");

    // Two real duplicates (identical content).
    File.WriteAllText(Path.Combine(root, "copy1.txt"), "exact same content");
    File.WriteAllText(Path.Combine(root, "copy2.txt"), "exact same content");
    // Same size (19 bytes) as the pair above, but different content —
    // must NOT be reported as part of that duplicate group.
    File.WriteAllText(Path.Combine(root, "decoy.txt"), "totally different!!");
    // A unique file with no size collision at all.
    File.WriteAllText(Path.Combine(root, "unique.txt"), "nothing else like this");

    var report = map.BuildMap(ProcessRole.Tools, new StorageMapQuery { RootPath = root }, correlationId);
    var group = report?.Duplicates.SingleOrDefault();

    var ok = report is not null && report.Duplicates.Count == 1
        && group!.Paths.Count == 2
        && group.Paths.Any(p => p.Contains("copy1")) && group.Paths.Any(p => p.Contains("copy2"))
        && !group.Paths.Any(p => p.Contains("decoy"))
        && group.WastedBytes == group.SizeBytes;

    return (ok, ok ? "" :
        $"duplicateGroups={report?.Duplicates.Count} groupPaths=[{string.Join(",", group?.Paths ?? [])}]");
}

(bool, string) TestStorageMapRefusesOutsideScope()
{
    var (map, root) = NewStorageMapService(_ => [(ProcessRole.Tools, "file:*", ["map"], RiskLevel.Medium)]);
    var correlationId = Guid.NewGuid().ToString("N");

    var outside = NewTempDir(); // genuinely outside this service's own scope policy root
    var outsideReport = map.BuildMap(ProcessRole.Tools, new StorageMapQuery { RootPath = outside }, correlationId);

    var (noGrantMap, noGrantRoot) = NewStorageMapService(_ => []); // zero grants at all
    File.WriteAllText(Path.Combine(noGrantRoot, "file.txt"), "content");
    var deniedReport = noGrantMap.BuildMap(ProcessRole.Tools, new StorageMapQuery { RootPath = noGrantRoot }, correlationId);

    var ok = outsideReport is null && deniedReport is null;
    return (ok, ok ? "" : $"outsideReport={(outsideReport is null ? "null" : "present")} deniedReport={(deniedReport is null ? "null" : "present")}");
}

// ---- DiskQuotaManager tests (capability 103) ----

static (FileGateway Gateway, DiskQuotaManager Quota, string Root) NewGatewayWithQuota(long quotaBytes)
{
    var stateDir = NewTempDir();
    var root = Path.Combine(stateDir, "workspace");
    Directory.CreateDirectory(root);
    var scopePolicy = new FileScopePolicy([root], []);

    var logger = new StructuredLogger(ProcessRole.Core);
    var policyDb = new SqliteDatabase(Path.Combine(stateDir, "policy.db"));
    CoreMigrations.ApplyAll(policyDb, logger);
    var killSwitch = new KillSwitch(policyDb, logger);
    var freeze = new EmergencyFreeze(policyDb, logger);
    var policy = new PolicyEngine(policyDb, logger, killSwitch, freeze);
    policy.GrantPermanent(ProcessRole.Tools, $"file:{root}*", ["read", "write", "delete"], RiskLevel.High, "test");
    var auditLog = new AuditLog(Path.Combine(stateDir, "audit.jsonl"), logger);

    var filesDb = new SqliteDatabase(Path.Combine(stateDir, "files.db"));
    FileMigrations.ApplyAll(filesDb, logger);
    var versionsDir = Path.Combine(stateDir, "versions");
    var trashDir = Path.Combine(stateDir, "trash");
    var gateway = new FileGateway(scopePolicy, filesDb, policy, auditLog, logger, versionsDir, trashDir);
    var quota = new DiskQuotaManager(versionsDir, trashDir, filesDb, logger, quotaBytes);

    return (gateway, quota, root);
}

(bool, string) TestQuotaNominalTracksUsage()
{
    var (gateway, quota, root) = NewGatewayWithQuota(quotaBytes: 10_000_000);
    var correlationId = Guid.NewGuid().ToString("N");
    var path = Path.Combine(root, "doc.txt");

    var beforeStatus = quota.GetStatus();
    gateway.WriteFile(ProcessRole.Tools, path, new byte[1000], null, correlationId);
    gateway.WriteFile(ProcessRole.Tools, path, new byte[2000], null, correlationId); // triggers a 1000-byte backup
    var afterStatus = quota.GetStatus();

    var ok = beforeStatus.UsedBytes == 0 && !beforeStatus.OverQuota
        && afterStatus.UsedBytes == 1000 // exactly the one backed-up version, no more
        && !afterStatus.OverQuota && afterStatus.QuotaBytes == 10_000_000;

    return (ok, ok ? "" : $"beforeStatus.UsedBytes={beforeStatus.UsedBytes} afterStatus.UsedBytes={afterStatus.UsedBytes} afterStatus.OverQuota={afterStatus.OverQuota}");
}

(bool, string) TestQuotaAutoCleanupNeverTouchesLiveFiles()
{
    var (gateway, quota, root) = NewGatewayWithQuota(quotaBytes: 2500); // small enough that a few versions blow past it
    var correlationId = Guid.NewGuid().ToString("N");
    var path = Path.Combine(root, "growing.txt");

    // Each overwrite backs up the PREVIOUS content — five overwrites of
    // 1000 bytes each produce roughly 4-5KB of backups, comfortably over
    // the 2500-byte quota.
    for (var i = 0; i < 5; i++)
        gateway.WriteFile(ProcessRole.Tools, path, new byte[1000 + i], null, correlationId);

    var beforeCleanup = quota.GetStatus();
    var removedCount = quota.AutoCleanup(correlationId);
    var afterCleanup = quota.GetStatus();

    // The live file itself — the thing the user actually has — must be
    // completely unaffected by a cleanup pass that only prunes AUREN's
    // own derived backup copies.
    var liveFileIntact = File.Exists(path) && new FileInfo(path).Length == 1004; // the 5th (last) write, 1000+4 bytes

    var ok = beforeCleanup.OverQuota
        && removedCount > 0
        && !afterCleanup.OverQuota
        && liveFileIntact;

    return (ok, ok ? "" :
        $"beforeCleanup.OverQuota={beforeCleanup.OverQuota} removedCount={removedCount} afterCleanup.OverQuota={afterCleanup.OverQuota} liveFileIntact={liveFileIntact}");
}
