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

            -- Deleted notifications leave only these keys (no text), so the same popup still sitting in the
            -- Windows notification center is not caught again.
            CREATE TABLE IF NOT EXISTS deleted (
                pc          TEXT NOT NULL,
                windows_id  INTEGER NOT NULL,
                created     TEXT NOT NULL,
                deleted_at  TEXT NOT NULL,
                PRIMARY KEY (pc, windows_id, created)
            );

            CREATE TABLE IF NOT EXISTS settings (
                key     TEXT PRIMARY KEY,
                value   TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS app_colours (
                app_key TEXT PRIMARY KEY,
                colour  TEXT NOT NULL
            );

            PRAGMA user_version = 2;
            """);
    }

    /// <summary>Removes notifications for good. Keeps only their Windows keys so they are not caught again.</summary>
    public void Delete(IReadOnlyCollection<Notice> notices)
    {
        lock (_gate)
        {
            using var tx = Db.BeginTransaction();
            foreach (var n in notices)
            {
                using var mark = Db.CreateCommand();
                mark.Transaction = tx;
                mark.CommandText = "INSERT OR IGNORE INTO deleted (pc, windows_id, created, deleted_at) VALUES ($pc, $wid, $created, $at);";
                mark.Parameters.AddWithValue("$pc", n.Pc);
                mark.Parameters.AddWithValue("$wid", (long)n.WindowsId);
                mark.Parameters.AddWithValue("$created", n.Created is { } c ? Iso(c) : "");
                mark.Parameters.AddWithValue("$at", Iso(DateTimeOffset.Now));
                mark.ExecuteNonQuery();

                using var del = Db.CreateCommand();
                del.Transaction = tx;
                del.CommandText = "DELETE FROM notices WHERE id = $id;";
                del.Parameters.AddWithValue("$id", n.Id);
                del.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    /// <summary>Undo of Delete: puts the notifications back as they were.</summary>
    public void Restore(IReadOnlyCollection<Notice> notices)
    {
        lock (_gate)
        {
            foreach (var n in notices)
            {
                using var unmark = Db.CreateCommand();
                unmark.CommandText = "DELETE FROM deleted WHERE pc = $pc AND windows_id = $wid AND created = $created;";
                unmark.Parameters.AddWithValue("$pc", n.Pc);
                unmark.Parameters.AddWithValue("$wid", (long)n.WindowsId);
                unmark.Parameters.AddWithValue("$created", n.Created is { } c ? Iso(c) : "");
                unmark.ExecuteNonQuery();
                TryInsert(n);
            }
        }
    }

    public string? GetSetting(string key)
    {
        lock (_gate)
        {
            using var cmd = Db.CreateCommand();
            cmd.CommandText = "SELECT value FROM settings WHERE key = $k;";
            cmd.Parameters.AddWithValue("$k", key);
            return cmd.ExecuteScalar() as string;
        }
    }

    public void SetSetting(string key, string value)
    {
        lock (_gate)
        {
            using var cmd = Db.CreateCommand();
            cmd.CommandText = "INSERT INTO settings (key, value) VALUES ($k, $v) ON CONFLICT(key) DO UPDATE SET value = excluded.value;";
            cmd.Parameters.AddWithValue("$k", key);
            cmd.Parameters.AddWithValue("$v", value);
            cmd.ExecuteNonQuery();
        }
    }

    public Dictionary<string, string> LoadAppColours()
    {
        var map = new Dictionary<string, string>();
        lock (_gate)
        {
            using var cmd = Db.CreateCommand();
            cmd.CommandText = "SELECT app_key, colour FROM app_colours;";
            using var r = cmd.ExecuteReader();
            while (r.Read()) map[r.GetString(0)] = r.GetString(1);
        }
        return map;
    }

    public void SaveAppColour(string appKey, string colourHex)
    {
        lock (_gate)
        {
            using var cmd = Db.CreateCommand();
            cmd.CommandText = "INSERT INTO app_colours (app_key, colour) VALUES ($k, $c) ON CONFLICT(app_key) DO UPDATE SET colour = excluded.colour;";
            cmd.Parameters.AddWithValue("$k", appKey);
            cmd.Parameters.AddWithValue("$c", colourHex);
            cmd.ExecuteNonQuery();
        }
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
                SELECT $id, $pc, $wid, $app, $appId, $created, $caught, $lines, $already, $problems, $state, $pinned, $changed
                WHERE NOT EXISTS (
                    SELECT 1 FROM deleted WHERE pc = $pc AND windows_id = $wid AND created = COALESCE($created, '')
                );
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
