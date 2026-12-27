using Microsoft.Data.Sqlite;

namespace PumpYaqobi.Services.Data;

/// <summary>
/// A rebuildable candidate index, never the source of an account or a balance.
/// FTS stores postings only. A short writer transaction advances the cursor
/// together with each batch. Pending rows are read directly until completion.
/// </summary>
internal static class DebtorSearch
{
    internal static bool Ready(SqliteConnection c)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE name IN ('FbNames1','FbNameBuild1','FbNameIns1','FbNameDel1','FbNameUpd1')";
        if ((long)cmd.ExecuteScalar()! != 5) return false;
        cmd.CommandText = "SELECT Done FROM FbNameBuild1 WHERE Id=1";
        return cmd.ExecuteScalar() is 1L;
    }

    internal static string? Phrase(string term)
    {
        // Keep operators literal. The final comparison is always the original
        // one. For unusual Unicode folds, use the ordinary scan instead.
        if (term.Length < 3 || term.Length > 128 ||
            term.Any(ch => ch < ' ' || ch > 127 && ch is < '\u0600' or > '\u06ff')) return null;
        // A long station prefix repeated by millions of accounts is a very
        // expensive positional join. A run of six to eight digits is a
        // necessary condition too. Both consumers verify the entire original
        // term (including any punctuation, prefix and suffix) after matching.
        var run = 0;
        for (var i = term.Length - 1; i >= 0; i--)
        {
            run = char.IsAsciiDigit(term[i]) ? run + 1 : 0;
            if (run >= 6 && (run == 8 || i == 0 || !char.IsAsciiDigit(term[i - 1])))
                return "\"" + term.Substring(i, run) + "\"";
        }
        return "\"" + term.Replace("\"", "\"\"") + "\"";
    }

    internal static async Task BuildAsync(SqliteConnection c, CancellationToken ct)
    {
        if (Ready(c)) return;
        using var cmd = c.CreateCommand();
        cmd.CommandTimeout = 2;
        using (var tx = c.BeginTransaction())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                CREATE VIRTUAL TABLE IF NOT EXISTS FbNames1 USING fts5(
                    Name, Phone, content='Debtors', content_rowid='Id', tokenize='trigram', columnsize=0);
                CREATE TABLE IF NOT EXISTS FbNameBuild1(Id INTEGER PRIMARY KEY, Through INTEGER, Done INTEGER NOT NULL);
                INSERT OR IGNORE INTO FbNameBuild1 VALUES(1,NULL,0);
                CREATE TRIGGER IF NOT EXISTS FbNameIns1 AFTER INSERT ON Debtors
                WHEN (SELECT Done OR new.Id<=Through FROM FbNameBuild1 WHERE Id=1)
                BEGIN
                    INSERT INTO FbNames1(rowid,Name,Phone) VALUES(new.Id,new.Name,new.Phone);
                END;
                CREATE TRIGGER IF NOT EXISTS FbNameDel1 AFTER DELETE ON Debtors
                WHEN (SELECT Done OR old.Id<=Through FROM FbNameBuild1 WHERE Id=1)
                BEGIN
                    INSERT INTO FbNames1(FbNames1,rowid,Name,Phone) VALUES('delete',old.Id,old.Name,old.Phone);
                END;
                CREATE TRIGGER IF NOT EXISTS FbNameUpd1 AFTER UPDATE OF Id,Name,Phone ON Debtors
                WHEN old.Name IS NOT new.Name OR old.Phone IS NOT new.Phone OR old.Id<>new.Id
                BEGIN
                    INSERT INTO FbNames1(FbNames1,rowid,Name,Phone)
                        SELECT 'delete',old.Id,old.Name,old.Phone FROM FbNameBuild1 WHERE Done OR old.Id<=Through;
                    INSERT INTO FbNames1(rowid,Name,Phone)
                        SELECT new.Id,new.Name,new.Phone FROM FbNameBuild1 WHERE Done OR new.Id<=Through;
                END;
                """;
            cmd.ExecuteNonQuery();
            tx.Commit();
        }
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            using (var tx = c.BeginTransaction())
            {
                cmd.Transaction = tx;
                cmd.CommandText = "SELECT Through FROM FbNameBuild1 WHERE Id=1 AND Done=0";
                var cursor = cmd.ExecuteScalar();
                if (cursor is null) return;
                cmd.Parameters.Clear();
                var after = cursor is DBNull ? "" : "WHERE Id > $lo";
                if (cursor is long lo) cmd.Parameters.AddWithValue("$lo", lo);
                cmd.CommandText = $"SELECT max(Id) FROM (SELECT Id FROM Debtors {after} ORDER BY Id LIMIT 4096)";
                if (cmd.ExecuteScalar() is not long end)
                {
                    cmd.CommandText = "UPDATE FbNameBuild1 SET Done=1 WHERE Id=1";
                    cmd.ExecuteNonQuery();
                    tx.Commit();
                    return;
                }
                cmd.Parameters.AddWithValue("$end", end);
                cmd.CommandText = $"""
                    INSERT INTO FbNames1(rowid,Name,Phone)
                        SELECT Id,Name,Phone FROM Debtors {after} {(after.Length == 0 ? "WHERE" : "AND")} Id <= $end;
                    UPDATE FbNameBuild1 SET Through=$end WHERE Id=1;
                    """;
                cmd.ExecuteNonQuery();
                tx.Commit();
            }
            await Task.Delay(1, ct).ConfigureAwait(false);
        }
    }
}
