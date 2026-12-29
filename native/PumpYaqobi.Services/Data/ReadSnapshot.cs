using Microsoft.Data.Sqlite;

namespace PumpYaqobi.Services.Data;

// Only valid for a read-only, already pinned snapshot in a fresh context.
// data_version detects commits from other connections. total_changes detects
// writes on this same pooled connection, including raw SQL. Neither counter
// can be compared between different SQLite handles.
internal sealed class ReadSnapshot
{
    private readonly WeakReference<object> _handle;
    private readonly long _external;
    private readonly long _local;

    public ReadSnapshot(SqliteTransaction snapshot)
    {
        using var cmd = snapshot.Connection!.CreateCommand();
        cmd.Transaction = snapshot;
        _handle = new(cmd.Connection!.Handle!);
        cmd.CommandText = "PRAGMA main.data_version";
        _external = (long)cmd.ExecuteScalar()!;
        cmd.CommandText = "SELECT total_changes()";
        _local = (long)cmd.ExecuteScalar()!;
    }

    public bool Matches(ReadSnapshot other) =>
        _external == other._external && _local == other._local &&
        _handle.TryGetTarget(out var left) && other._handle.TryGetTarget(out var right) &&
        ReferenceEquals(left, right);
}
