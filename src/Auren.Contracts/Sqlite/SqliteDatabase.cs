using System.Text;

namespace Auren.Contracts.Sqlite;

/// <summary>
/// A thin, honest wrapper — not a full ORM. Parameters are positional
/// (?1, ?2, ...) rather than named, which covers every real query this
/// codebase needs without the extra P/Invoke surface named-parameter
/// binding would require. Every write goes through WAL journal mode
/// (capability 016's "journal/WAL ou transaction pour état critique"),
/// set once when the connection opens.
/// </summary>
public sealed class SqliteDatabase : IDisposable
{
    private readonly IntPtr _db;
    private bool _disposed;

    public string Path { get; }

    public SqliteDatabase(string path)
    {
        NativeSqlite.EnsureInitialized();
        Path = path;

        var rc = NativeSqlite.sqlite3_open_v2(Nt(path), out _db, NativeSqlite.SQLITE_OPEN_READWRITE | NativeSqlite.SQLITE_OPEN_CREATE, IntPtr.Zero);
        // A constructor that throws leaves the caller nothing to Dispose, so the
        // handle has to be closed here. Left open, it locks the file on Windows
        // and a corrupt database cannot be renamed into quarantine.
        try
        {
            if (rc != NativeSqlite.SQLITE_OK)
                throw new SqliteException($"Failed to open database at '{path}': rc={rc}");

            // Wait up to 5s for a lock instead of failing immediately with
            // SQLITE_BUSY — this is what makes concurrent writers from
            // multiple processes/threads serialize safely instead of racing.
            NativeSqlite.sqlite3_busy_timeout(_db, 5000);

            ExecuteNonQuery("PRAGMA journal_mode=WAL;");
            ExecuteNonQuery("PRAGMA foreign_keys=ON;");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public long UserVersion
    {
        get => ExecuteScalar<long>("PRAGMA user_version;");
        set => ExecuteRaw($"PRAGMA user_version={value};"); // PRAGMA doesn't accept bound parameters
    }

    /// <summary>Capability 018: SQLite's own built-in corruption detector.
    /// "ok" means healthy; anything else is one problem description per
    /// row, in SQLite's own words — not reinterpreted or summarized,
    /// since a diagnostic tool losing fidelity defeats its own purpose.</summary>
    public IntegrityCheckResult CheckIntegrity()
    {
        var rows = Query("PRAGMA integrity_check;");
        var messages = rows.Select(r => (string)r["integrity_check"]!).ToList();
        var ok = messages.Count == 1 && messages[0] == "ok";
        return new IntegrityCheckResult(ok, ok ? [] : messages);
    }

    /// <summary>Capability 019: a complete, internally-consistent copy of
    /// the live database in one atomic operation — safe to call even with
    /// concurrent readers/writers active, unlike a raw file copy which
    /// could race with WAL activity and capture a torn state. SQLite's own
    /// <c>VACUUM INTO</c> guarantees this; there's no reason to reimplement
    /// it. The destination must not already exist — SQLite refuses to
    /// overwrite, which is the right default for a backup target.</summary>
    public void SnapshotTo(string destinationPath)
    {
        if (File.Exists(destinationPath))
            throw new SqliteException($"Snapshot destination '{destinationPath}' already exists; refusing to overwrite.");

        // VACUUM INTO takes its target as a string literal, not a bindable
        // parameter — escape single quotes defensively even though every
        // caller in this codebase supplies its own temp path today.
        var escaped = destinationPath.Replace("'", "''");
        ExecuteRaw($"VACUUM INTO '{escaped}';");
    }

    public SqliteTransaction BeginTransaction() => new(this);

    public void ExecuteNonQuery(string sql, params object?[] args)
    {
        using var stmt = Prepare(sql, args);
        var rc = NativeSqlite.sqlite3_step(stmt.Handle);
        if (rc != NativeSqlite.SQLITE_DONE && rc != NativeSqlite.SQLITE_ROW)
            throw new SqliteException($"Step failed (rc={rc}): {LastError()}\nSQL: {sql}");
    }

    public T? ExecuteScalar<T>(string sql, params object?[] args)
    {
        using var stmt = Prepare(sql, args);
        var rc = NativeSqlite.sqlite3_step(stmt.Handle);
        if (rc == NativeSqlite.SQLITE_DONE) return default;
        if (rc != NativeSqlite.SQLITE_ROW)
            throw new SqliteException($"Step failed (rc={rc}): {LastError()}\nSQL: {sql}");

        var value = ReadColumn(stmt.Handle, 0);
        return value is null ? default : (T)Convert.ChangeType(value, typeof(T));
    }

    public List<Dictionary<string, object?>> Query(string sql, params object?[] args)
    {
        using var stmt = Prepare(sql, args);
        var results = new List<Dictionary<string, object?>>();
        var columnCount = NativeSqlite.sqlite3_column_count(stmt.Handle);
        var columnNames = new string[columnCount];
        for (var i = 0; i < columnCount; i++)
            columnNames[i] = Marshal(NativeSqlite.sqlite3_column_name(stmt.Handle, i)) ?? $"col{i}";

        while (true)
        {
            var rc = NativeSqlite.sqlite3_step(stmt.Handle);
            if (rc == NativeSqlite.SQLITE_DONE) break;
            if (rc != NativeSqlite.SQLITE_ROW)
                throw new SqliteException($"Step failed (rc={rc}): {LastError()}\nSQL: {sql}");

            var row = new Dictionary<string, object?>(columnCount);
            for (var i = 0; i < columnCount; i++)
                row[columnNames[i]] = ReadColumn(stmt.Handle, i);
            results.Add(row);
        }

        return results;
    }

    public int Changes() => NativeSqlite.sqlite3_changes(_db);

    /// <summary>For statements PRAGMA doesn't let us parameterize (like
    /// setting user_version). Never use this with untrusted input.</summary>
    internal void ExecuteRaw(string sql)
    {
        var rc = NativeSqlite.sqlite3_exec(_db, Nt(sql), IntPtr.Zero, IntPtr.Zero, out var errPtr);
        if (rc != NativeSqlite.SQLITE_OK)
            throw new SqliteException($"exec failed (rc={rc}): {Marshal(errPtr)}\nSQL: {sql}");
    }

    internal string LastError() => Marshal(NativeSqlite.sqlite3_errmsg(_db)) ?? "(no message)";

    private SqliteStatement Prepare(string sql, object?[] args)
    {
        var rc = NativeSqlite.sqlite3_prepare_v2(_db, Nt(sql), -1, out var stmt, IntPtr.Zero);
        if (rc != NativeSqlite.SQLITE_OK)
            throw new SqliteException($"prepare failed (rc={rc}): {LastError()}\nSQL: {sql}");

        for (var i = 0; i < args.Length; i++)
            BindParameter(stmt, i + 1, args[i]);

        return new SqliteStatement(stmt);
    }

    private static void BindParameter(IntPtr stmt, int index, object? value)
    {
        int rc = value switch
        {
            null => NativeSqlite.sqlite3_bind_null(stmt, index),
            string s => NativeSqlite.sqlite3_bind_text(stmt, index, Utf8NoNull(s), Encoding.UTF8.GetByteCount(s), NativeSqlite.SQLITE_TRANSIENT),
            bool b => NativeSqlite.sqlite3_bind_int64(stmt, index, b ? 1 : 0),
            int i => NativeSqlite.sqlite3_bind_int64(stmt, index, i),
            long l => NativeSqlite.sqlite3_bind_int64(stmt, index, l),
            double d => NativeSqlite.sqlite3_bind_double(stmt, index, d),
            DateTimeOffset dto => NativeSqlite.sqlite3_bind_text(stmt, index, Utf8NoNull(dto.ToString("O")), Encoding.UTF8.GetByteCount(dto.ToString("O")), NativeSqlite.SQLITE_TRANSIENT),
            byte[] blob => NativeSqlite.sqlite3_bind_blob(stmt, index, blob, blob.Length, NativeSqlite.SQLITE_TRANSIENT),
            _ => NativeSqlite.sqlite3_bind_text(stmt, index, Utf8NoNull(value.ToString() ?? ""), Encoding.UTF8.GetByteCount(value.ToString() ?? ""), NativeSqlite.SQLITE_TRANSIENT)
        };

        if (rc != NativeSqlite.SQLITE_OK)
            throw new SqliteException($"bind failed at index {index} (rc={rc})");
    }

    private static object? ReadColumn(IntPtr stmt, int col)
    {
        var type = NativeSqlite.sqlite3_column_type(stmt, col);
        return type switch
        {
            NativeSqlite.SQLITE_NULL => null,
            NativeSqlite.SQLITE_INTEGER => NativeSqlite.sqlite3_column_int64(stmt, col),
            NativeSqlite.SQLITE_FLOAT => NativeSqlite.sqlite3_column_double(stmt, col),
            NativeSqlite.SQLITE_TEXT => Marshal(NativeSqlite.sqlite3_column_text(stmt, col)),
            NativeSqlite.SQLITE_BLOB => ReadBlob(stmt, col),
            _ => null
        };
    }

    private static byte[] ReadBlob(IntPtr stmt, int col)
    {
        var len = NativeSqlite.sqlite3_column_bytes(stmt, col);
        var ptr = NativeSqlite.sqlite3_column_blob(stmt, col);
        if (len == 0 || ptr == IntPtr.Zero) return [];
        var buffer = new byte[len];
        System.Runtime.InteropServices.Marshal.Copy(ptr, buffer, 0, len);
        return buffer;
    }

    private static byte[] Nt(string s) => Encoding.UTF8.GetBytes(s + "\0");
    private static byte[] Utf8NoNull(string s) => Encoding.UTF8.GetBytes(s);

    private static string? Marshal(IntPtr utf8Ptr) =>
        utf8Ptr == IntPtr.Zero ? null : System.Runtime.InteropServices.Marshal.PtrToStringUTF8(utf8Ptr);

    public void Dispose()
    {
        if (_disposed) return;
        NativeSqlite.sqlite3_close_v2(_db);
        _disposed = true;
    }

    /// <summary>Wraps a prepared statement handle so `using` always finalizes it,
    /// even if execution throws partway through.</summary>
    private sealed class SqliteStatement(IntPtr handle) : IDisposable
    {
        public IntPtr Handle { get; } = handle;
        public void Dispose() => NativeSqlite.sqlite3_finalize(Handle);
    }
}

public sealed class SqliteException(string message) : Exception(message);

/// <summary>
/// Equality overridden deliberately: the record-synthesized equality for
/// a reference-type member like IReadOnlyList&lt;string&gt; compares by
/// reference, not content — two structurally-identical-but-distinct empty
/// lists would count as unequal, silently breaking any code (like
/// capability 029's reproducibility check) that compares two of these for
/// value equality. Structural comparison of Problems is what "equal"
/// should actually mean here.
/// </summary>
public sealed record IntegrityCheckResult(bool Ok, IReadOnlyList<string> Problems)
{
    public bool Equals(IntegrityCheckResult? other) =>
        other is not null && Ok == other.Ok && Problems.SequenceEqual(other.Problems);

    public override int GetHashCode() => HashCode.Combine(Ok, Problems.Count);
}

/// <summary>BEGIN on construction, ROLLBACK on Dispose unless Commit() was
/// called first — a transaction abandoned by an exception (including our
/// own crash-injection tests) rolls back automatically, never left half
/// applied. This is what makes "crash au milieu d'une transaction" safe
/// by construction rather than by careful ordering, unlike the hand-rolled
/// atomic-file pattern used elsewhere in this codebase.</summary>
public sealed class SqliteTransaction : IDisposable
{
    private readonly SqliteDatabase _db;
    private bool _completed;

    internal SqliteTransaction(SqliteDatabase db)
    {
        _db = db;
        _db.ExecuteRaw("BEGIN IMMEDIATE;");
    }

    public void Commit()
    {
        if (_completed) return;
        _db.ExecuteRaw("COMMIT;");
        _completed = true;
    }

    public void Rollback()
    {
        if (_completed) return;
        _db.ExecuteRaw("ROLLBACK;");
        _completed = true;
    }

    public void Dispose()
    {
        if (!_completed) Rollback();
    }
}
