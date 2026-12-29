using System.Runtime.InteropServices;

namespace Auren.Contracts.Sqlite;

/// <summary>
/// Capability 016, "Base de données locale et schéma versionné". Direct
/// P/Invoke against libsqlite3 rather than Microsoft.Data.Sqlite: that
/// package (and every other .NET SQLite binding) is itself just a P/Invoke
/// wrapper around the same native library — pulling it in would need
/// nuget.org, unavailable here. This is the same technique already used
/// for Windows DPAPI in the secrets vault, applied to SQLite instead of
/// crypt32.dll.
///
/// On Linux this resolves against libsqlite3.so.0, already present as
/// part of the base OS. On Windows this resolves against winsqlite3.dll —
/// a real, ABI-compatible SQLite build Windows itself has shipped in
/// System32 since Windows 10 1809, tried as a fallback after sqlite3.dll
/// (which a real packaged deployment would ship next to the executable,
/// but which nothing provides here). Confirmed: a real Windows run hit a real
/// DllNotFoundException on his Windows machine before this fallback was
/// added, 2026-10-16.
/// </summary>
internal static class NativeSqlite
{
    private const string LibraryName = "sqlite3";

    public const int SQLITE_OK = 0;
    public const int SQLITE_ROW = 100;
    public const int SQLITE_DONE = 101;
    public const int SQLITE_BUSY = 5;
    public const int SQLITE_CONSTRAINT = 19;

    public const int SQLITE_OPEN_READWRITE = 0x00000002;
    public const int SQLITE_OPEN_CREATE = 0x00000004;

    public const int SQLITE_INTEGER = 1;
    public const int SQLITE_FLOAT = 2;
    public const int SQLITE_TEXT = 3;
    public const int SQLITE_BLOB = 4;
    public const int SQLITE_NULL = 5;

    /// <summary>Tells sqlite3_bind_text/blob to copy the buffer immediately
    /// rather than assume it stays valid — required since we free/reuse
    /// our managed buffers right after the call.</summary>
    public static readonly IntPtr SQLITE_TRANSIENT = new(-1);

    static NativeSqlite()
    {
        NativeLibrary.SetDllImportResolver(typeof(NativeSqlite).Assembly, Resolve);
    }

    private static IntPtr Resolve(string libraryName, System.Reflection.Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (libraryName != LibraryName) return IntPtr.Zero;

        if (OperatingSystem.IsWindows())
        {
            // sqlite3.dll: what a real packaged deployment would ship next
            // to the executable. winsqlite3.dll: Windows's own built-in,
            // ABI-compatible SQLite (System32, present since Windows 10
            // 1809) — the fallback that actually exists on a developer's
            // machine with nothing special installed.
            //
            // Both are loaded by full path. DllImportSearchPath.AssemblyDirectory
            // does not restrict a bare name: when the file is missing there,
            // .NET searches again in the default order, PATH included. GitHub's
            // Windows runners have their own sqlite3.dll on PATH, and every
            // SQLite-backed suite crashed with an access violation. Loading
            // whatever DLL is on PATH is also a hijacking risk.
            if (NativeLibrary.TryLoad(Path.Combine(AppContext.BaseDirectory, "sqlite3.dll"), out var bundled))
                return bundled;
            if (NativeLibrary.TryLoad(Path.Combine(Environment.SystemDirectory, "winsqlite3.dll"), out var system))
                return system;

            // Returning IntPtr.Zero would hand the name back to the default
            // search, and so to PATH again.
            throw new DllNotFoundException("No sqlite3.dll next to the application and no winsqlite3.dll in System32.");
        }
        else
        {
            foreach (var candidate in new[] { "libsqlite3.so.0", "libsqlite3.so", "libsqlite3.dylib", "sqlite3" })
                if (NativeLibrary.TryLoad(candidate, assembly, null, out var handle))
                    return handle;
        }

        return IntPtr.Zero;
    }

    // Ensures the static constructor (and therefore the resolver) has run
    // before any P/Invoke call below is ever made.
    public static void EnsureInitialized() { }

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr vfs);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_close_v2(IntPtr db);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr callback, IntPtr callbackArg, out IntPtr errMsg);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int nByte, out IntPtr stmt, IntPtr tail);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_step(IntPtr stmt);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_finalize(IntPtr stmt);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_reset(IntPtr stmt);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_text(IntPtr stmt, int index, byte[] value, int nBytes, IntPtr destructor);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_int64(IntPtr stmt, int index, long value);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_double(IntPtr stmt, int index, double value);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_null(IntPtr stmt, int index);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_blob(IntPtr stmt, int index, byte[] value, int n, IntPtr destructor);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_column_type(IntPtr stmt, int col);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_column_text(IntPtr stmt, int col);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern long sqlite3_column_int64(IntPtr stmt, int col);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern double sqlite3_column_double(IntPtr stmt, int col);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_column_blob(IntPtr stmt, int col);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_column_bytes(IntPtr stmt, int col);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_column_count(IntPtr stmt);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_column_name(IntPtr stmt, int col);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_errmsg(IntPtr db);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_changes(IntPtr db);

    [DllImport(LibraryName, CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_busy_timeout(IntPtr db, int ms);
}
