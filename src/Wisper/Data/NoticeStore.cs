using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Wisper.Models;

namespace Wisper.Data;

/// <summary>
/// One SQLite file per PC. Safe to call from the capture thread and the window at the same time.
/// </summary>
public sealed class NoticeStore : IDisposable
{
    private readonly string _file;
    private readonly object _gate = new();
    private SqliteConnection? _db;

    public NoticeStore(string file) => _file = file;

    public void Open()
    {
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = _file, Mode = SqliteOpenMode.ReadWriteCreate }.ToString());
        _db.Open();
        Exec("PRAGMA journal_mode=WAL;");
        Exec("""
            CREATE TABLE IF NOT EXISTS notices (
                id              TEXT PRIMARY KEY,
                pc              TEXT NOT NULL,
                windows_id      INTEGER NOT NULL,
                app_name        TEXT,
                app_id          TEXT,
                created         TEXT,
                caught          TEXT NOT NULL,
                lines           TEXT NOT NULL,
                already_there   INTEGER NOT NULL DEFAULT 0,
                problems        TEXT,
                state           TEXT NOT NULL DEFAULT 'new',
                pinned          INTEGER NOT NULL DEFAULT 0,
                state_changed   TEXT,
                UNIQUE (pc, windows_id, created)
            );
            CREATE INDEX IF NOT EXISTS notices_when ON notices (created, caught);
            PRAGMA user_version = 1;
            """);
    }

    /// <summary>Saves a notification. False when this PC already saved it (same Windows ID and time).</summary>
    public bool TryInsert(Notice n)
    {
        lock (_gate)
        {
            using var cmd = Db.CreateCommand();
            cmd.CommandText = """
                INSERT OR IGNORE INTO notices
                    (id, pc, windows_id, app_name, app_id, created, caught, lines, already_there, problems, state, pinned, state_changed)
                VALUES
                    ($id, $pc, $wid, $app, $appId, $created, $caught, $lines, $already, $problems, $state, $pinned, $changed);
                """;
            cmd.Parameters.AddWithValue("$id", n.Id);
            cmd.Parameters.AddWithValue("$pc", n.Pc);
            cmd.Parameters.AddWithValue("$wid", (long)n.WindowsId);
            cmd.Parameters.AddWithValue("$app", (object?)n.AppName ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$appId", (object?)n.AppId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$created", n.Created is { } c ? Iso(c) : DBNull.Value);
            cmd.Parameters.AddWithValue("$caught", Iso(n.Caught));
            cmd.Parameters.AddWithValue("$lines", JsonSerializer.Serialize(n.Lines));
            cmd.Parameters.AddWithValue("$already", n.WasAlreadyThere ? 1 : 0);
            cmd.Parameters.AddWithValue("$problems", (object?)n.Problems ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$state", StateKey(n.State));
            cmd.Parameters.AddWithValue("$pinned", n.Pinned ? 1 : 0);
            cmd.Parameters.AddWithValue("$changed", n.StateChanged is { } s ? Iso(s) : DBNull.Value);
            return cmd.ExecuteNonQuery() == 1;
        }
    }

    public List<Notice> LoadAll()
    {
        var list = new List<Notice>();
        lock (_gate)
        {
            using var cmd = Db.CreateCommand();
            cmd.CommandText = """
                SELECT id, pc, windows_id, app_name, app_id, created, caught, lines, already_there, problems, state, pinned, state_changed
                FROM notices;
                """;
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var lines = JsonSerializer.Deserialize<List<string>>(r.GetString(7)) ?? new List<string>();
                list.Add(new Notice
                {
                    Id = r.GetString(0),
                    Pc = r.GetString(1),
                    WindowsId = (uint)r.GetInt64(2),
                    AppName = r.IsDBNull(3) ? null : r.GetString(3),
                    AppId = r.IsDBNull(4) ? null : r.GetString(4),
                    Created = r.IsDBNull(5) ? null : ParseIso(r.GetString(5)),
                    Caught = ParseIso(r.GetString(6)),
                    Lines = lines,
                    WasAlreadyThere = r.GetInt64(8) != 0,
                    Problems = r.IsDBNull(9) ? null : r.GetString(9),
                    State = ParseState(r.GetString(10)),
                    Pinned = r.GetInt64(11) != 0,
                    StateChanged = r.IsDBNull(12) ? null : ParseIso(r.GetString(12)),
                });
            }
        }
        return list;
    }

    public void SaveState(Notice n)
    {
        lock (_gate)
        {
            using var cmd = Db.CreateCommand();
            cmd.CommandText = "UPDATE notices SET state = $state, pinned = $pinned, state_changed = $changed WHERE id = $id;";
            cmd.Parameters.AddWithValue("$state", StateKey(n.State));
            cmd.Parameters.AddWithValue("$pinned", n.Pinned ? 1 : 0);
            cmd.Parameters.AddWithValue("$changed", n.StateChanged is { } s ? Iso(s) : DBNull.Value);
            cmd.Parameters.AddWithValue("$id", n.Id);
            cmd.ExecuteNonQuery();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _db?.Dispose();
            _db = null;
        }
    }

    private SqliteConnection Db => _db ?? throw new InvalidOperationException("The store is not open.");

    private void Exec(string sql)
    {
        lock (_gate)
        {
            using var cmd = Db.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
    }

    private static string Iso(DateTimeOffset t) => t.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture);

    private static DateTimeOffset ParseIso(string s) => DateTimeOffset.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static string StateKey(NoticeState s) => s switch
    {
        NoticeState.New => "new",
        NoticeState.Read => "read",
        _ => "archived",
    };

    private static NoticeState ParseState(string s) => s switch
    {
        "read" => NoticeState.Read,
        "archived" => NoticeState.Archived,
        _ => NoticeState.New,
    };
}
