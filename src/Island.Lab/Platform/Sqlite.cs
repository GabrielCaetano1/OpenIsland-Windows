using System.Runtime.InteropServices;
using System.Text;

namespace Island.Lab.Platform;

/// <summary>
/// Reads another program's SQLite database with the SQLite that comes with Windows. Read-only: the file is opened so that
/// it cannot be written, and the program that owns it never waits for the island.
/// </summary>
public sealed class Sqlite : IDisposable
{
    nint _db;

    Sqlite(nint db) => _db = db;

    /// <summary>Null when it can't be opened right now.</summary>
    public static Sqlite? Open(string file)
    {
        if (!File.Exists(file)) return null;
        int rc = sqlite3_open_v2(Utf8(file), out nint db, 0x1 /* SQLITE_OPEN_READONLY */ | 0x8000 /* NOMUTEX */, 0);
        if (rc != 0) { if (db != 0) sqlite3_close_v2(db); return null; }
        sqlite3_busy_timeout(db, 50);
        return new Sqlite(db);
    }

    /// <summary>Every row of a question; text and whole numbers go in for its "?". Throws when the database doesn't have what is asked.</summary>
    public List<T> Query<T>(string sql, Func<Row, T> read, params object[] args)
    {
        if (sqlite3_prepare_v2(_db, Utf8(sql), -1, out nint st, 0) != 0) throw new IOException("sqlite: " + Marshal.PtrToStringUTF8(sqlite3_errmsg(_db)));
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] is string s) { var b = Encoding.UTF8.GetBytes(s); sqlite3_bind_text(st, i + 1, b, b.Length, -1 /* SQLITE_TRANSIENT */); }
                else sqlite3_bind_int64(st, i + 1, Convert.ToInt64(args[i]));
            }
            var list = new List<T>();
            int rc;
            while ((rc = sqlite3_step(st)) == 100 /* SQLITE_ROW */) list.Add(read(new Row(st)));
            if (rc != 101 /* SQLITE_DONE */) throw new IOException($"sqlite: {rc}");
            return list;
        }
        finally { sqlite3_finalize(st); }
    }

    /// <summary>A number that changes whenever another program writes to the database (asking costs next to nothing).</summary>
    public long Version() => Query("pragma data_version", r => r.Int(0)) is [var v, ..] ? v : 0;

    public readonly struct Row(nint st)
    {
        public long Int(int i) => sqlite3_column_int64(st, i);
        public string? Text(int i)
        {
            nint p = sqlite3_column_text(st, i);
            return p == 0 ? null : Marshal.PtrToStringUTF8(p, sqlite3_column_bytes(st, i));
        }
    }

    public void Dispose() { if (_db != 0) sqlite3_close_v2(_db); _db = 0; }

    static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s + "\0");

    const string Dll = "winsqlite3";
    [DllImport(Dll)] static extern int sqlite3_open_v2(byte[] file, out nint db, int flags, nint vfs);
    [DllImport(Dll)] static extern int sqlite3_close_v2(nint db);
    [DllImport(Dll)] static extern int sqlite3_busy_timeout(nint db, int ms);
    [DllImport(Dll)] static extern int sqlite3_prepare_v2(nint db, byte[] sql, int n, out nint st, nint tail);
    [DllImport(Dll)] static extern int sqlite3_step(nint st);
    [DllImport(Dll)] static extern int sqlite3_finalize(nint st);
    [DllImport(Dll)] static extern int sqlite3_bind_text(nint st, int i, byte[] s, int n, nint free);
    [DllImport(Dll)] static extern int sqlite3_bind_int64(nint st, int i, long v);
    [DllImport(Dll)] static extern long sqlite3_column_int64(nint st, int i);
    [DllImport(Dll)] static extern nint sqlite3_column_text(nint st, int i);
    [DllImport(Dll)] static extern int sqlite3_column_bytes(nint st, int i);
    [DllImport(Dll)] static extern nint sqlite3_errmsg(nint db);
}
