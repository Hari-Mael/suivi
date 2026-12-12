using System;
using System.Collections.Generic;
using System.Data.SQLite;
using Newtonsoft.Json;

namespace SuiviDeClasse.Data
{
    public sealed class RecordOp
    {
        [JsonProperty("t")] public string Type { get; set; }
        [JsonProperty("i")] public string Id { get; set; }
        [JsonProperty("d")] public string Data { get; set; }
        [JsonProperty("x")] public bool Deleted { get; set; }
    }

    public sealed class RecordRow
    {
        [JsonProperty("type")] public string Type { get; set; }
        [JsonProperty("id")] public string Id { get; set; }
        [JsonProperty("data")] public string Data { get; set; }
    }

    public sealed class SyncPush
    {
        [JsonProperty("t")] public string Type { get; set; }
        [JsonProperty("i")] public string Id { get; set; }
        [JsonProperty("d")] public string Data { get; set; }
        [JsonProperty("x")] public bool Deleted { get; set; }
        [JsonProperty("base")] public long Base { get; set; }
    }

    public sealed class SyncChange
    {
        [JsonProperty("t")] public string Type { get; set; }
        [JsonProperty("i")] public string Id { get; set; }
        [JsonProperty("d")] public string Data { get; set; }
        [JsonProperty("x")] public bool Deleted { get; set; }
        [JsonProperty("v")] public long Version { get; set; }
    }

    public sealed class SyncAccepted
    {
        [JsonProperty("t")] public string Type { get; set; }
        [JsonProperty("i")] public string Id { get; set; }
        [JsonProperty("v")] public long Version { get; set; }
    }

    public sealed class SyncRequest
    {
        [JsonProperty("since")] public long Since { get; set; }
        [JsonProperty("push")] public List<SyncPush> Push { get; set; }
    }

    public sealed class SyncResponse
    {
        [JsonProperty("seq")] public long Seq { get; set; }
        [JsonProperty("accepted")] public List<SyncAccepted> Accepted { get; set; } = new List<SyncAccepted>();
        [JsonProperty("conflicts")] public List<SyncChange> Conflicts { get; set; } = new List<SyncChange>();
        [JsonProperty("changes")] public List<SyncChange> Changes { get; set; } = new List<SyncChange>();
    }

    public sealed class RecordStore : IDisposable
    {
        private readonly SQLiteConnection connection;
        private readonly object gate = new object();

        public RecordStore(string databasePath)
        {
            var builder = new SQLiteConnectionStringBuilder
            {
                DataSource = databasePath,
                Version = 3
            };
            connection = new SQLiteConnection(builder.ToString());
            connection.Open();

            Exec("CREATE TABLE IF NOT EXISTS records (" +
                 "type TEXT NOT NULL, id TEXT NOT NULL, data TEXT, " +
                 "updated_at INTEGER NOT NULL, deleted INTEGER NOT NULL DEFAULT 0, " +
                 "ver INTEGER NOT NULL DEFAULT 0, PRIMARY KEY (type, id))");
            if (!HasColumn("records", "ver"))
            {
                Exec("ALTER TABLE records ADD COLUMN ver INTEGER NOT NULL DEFAULT 0");
            }
            Exec("CREATE TABLE IF NOT EXISTS sync_meta (key TEXT PRIMARY KEY, value INTEGER NOT NULL)");
            Exec("INSERT OR IGNORE INTO sync_meta (key, value) VALUES ('seq', 0)");
        }

        public List<RecordRow> GetActive()
        {
            lock (gate)
            {
                var rows = new List<RecordRow>();
                using (var command = new SQLiteCommand(
                    "SELECT type, id, data FROM records WHERE deleted = 0 ORDER BY rowid", connection))
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        rows.Add(new RecordRow
                        {
                            Type = reader.GetString(0),
                            Id = reader.GetString(1),
                            Data = reader.GetString(2)
                        });
                    }
                }
                return rows;
            }
        }

        public void Apply(IEnumerable<RecordOp> operations)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            lock (gate)
            {
                using (SQLiteTransaction tx = connection.BeginTransaction())
                {
                    foreach (RecordOp op in operations)
                    {
                        if (string.IsNullOrEmpty(op.Type) || string.IsNullOrEmpty(op.Id))
                        {
                            throw new ArgumentException("Enregistrement incomplet.");
                        }
                        long version = NextSeq(tx);
                        Write(op.Type, op.Id, op.Data, op.Deleted, version, now, tx);
                    }
                    tx.Commit();
                }
            }
        }

        public SyncResponse Synchronize(long since, IEnumerable<SyncPush> pushes)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var response = new SyncResponse();
            lock (gate)
            {
                using (SQLiteTransaction tx = connection.BeginTransaction())
                {
                    if (pushes != null)
                    {
                        foreach (SyncPush p in pushes)
                        {
                            if (string.IsNullOrEmpty(p.Type) || string.IsNullOrEmpty(p.Id))
                            {
                                continue;
                            }

                            RecordState current = Get(p.Type, p.Id, tx);
                            if (current == null || current.Version <= p.Base)
                            {
                                long version = NextSeq(tx);
                                Write(p.Type, p.Id, p.Data, p.Deleted, version, now, tx);
                                response.Accepted.Add(new SyncAccepted { Type = p.Type, Id = p.Id, Version = version });
                            }
                            else if (current.Deleted == p.Deleted && string.Equals(current.Data, p.Data, StringComparison.Ordinal))
                            {
                                response.Accepted.Add(new SyncAccepted { Type = p.Type, Id = p.Id, Version = current.Version });
                            }
                            else
                            {
                                response.Conflicts.Add(new SyncChange
                                {
                                    Type = p.Type,
                                    Id = p.Id,
                                    Data = current.Data,
                                    Deleted = current.Deleted,
                                    Version = current.Version
                                });
                            }
                        }
                    }

                    response.Seq = ScalarLong("SELECT value FROM sync_meta WHERE key = 'seq'", tx);

                    using (SQLiteCommand command = Cmd("SELECT type, id, data, deleted, ver FROM records WHERE ver > @since ORDER BY ver", tx))
                    {
                        command.Parameters.AddWithValue("@since", since);
                        using (SQLiteDataReader reader = command.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                response.Changes.Add(new SyncChange
                                {
                                    Type = reader.GetString(0),
                                    Id = reader.GetString(1),
                                    Data = reader.IsDBNull(2) ? null : reader.GetString(2),
                                    Deleted = reader.GetInt64(3) != 0,
                                    Version = reader.GetInt64(4)
                                });
                            }
                        }
                    }

                    tx.Commit();
                }
            }
            return response;
        }

        public void Dispose()
        {
            connection.Dispose();
        }

        private sealed class RecordState
        {
            public string Data { get; set; }
            public bool Deleted { get; set; }
            public long Version { get; set; }
        }

        private SQLiteCommand Cmd(string sql, SQLiteTransaction tx)
        {
            return new SQLiteCommand(sql, connection, tx);
        }

        private void Exec(string sql)
        {
            using (var command = new SQLiteCommand(sql, connection))
            {
                command.ExecuteNonQuery();
            }
        }

        private bool HasColumn(string table, string column)
        {
            using (var command = new SQLiteCommand("PRAGMA table_info(" + table + ")", connection))
            using (SQLiteDataReader reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private long ScalarLong(string sql, SQLiteTransaction tx)
        {
            using (SQLiteCommand command = Cmd(sql, tx))
            {
                return Convert.ToInt64(command.ExecuteScalar());
            }
        }

        private long NextSeq(SQLiteTransaction tx)
        {
            using (SQLiteCommand command = Cmd("UPDATE sync_meta SET value = value + 1 WHERE key = 'seq'", tx))
            {
                command.ExecuteNonQuery();
            }
            return ScalarLong("SELECT value FROM sync_meta WHERE key = 'seq'", tx);
        }

        private RecordState Get(string type, string id, SQLiteTransaction tx)
        {
            using (SQLiteCommand command = Cmd("SELECT data, deleted, ver FROM records WHERE type = @t AND id = @i", tx))
            {
                command.Parameters.AddWithValue("@t", type);
                command.Parameters.AddWithValue("@i", id);
                using (SQLiteDataReader reader = command.ExecuteReader())
                {
                    if (!reader.Read())
                    {
                        return null;
                    }
                    return new RecordState
                    {
                        Data = reader.IsDBNull(0) ? null : reader.GetString(0),
                        Deleted = reader.GetInt64(1) != 0,
                        Version = reader.GetInt64(2)
                    };
                }
            }
        }

        private void Write(string type, string id, string data, bool deleted, long version, long nowMs, SQLiteTransaction tx)
        {
            using (SQLiteCommand command = Cmd(
                "INSERT INTO records (type, id, data, updated_at, deleted, ver) " +
                "VALUES (@t, @i, @d, @at, @x, @v) " +
                "ON CONFLICT(type, id) DO UPDATE SET data = excluded.data, updated_at = excluded.updated_at, " +
                "deleted = excluded.deleted, ver = excluded.ver", tx))
            {
                command.Parameters.AddWithValue("@t", type);
                command.Parameters.AddWithValue("@i", id);
                command.Parameters.AddWithValue("@d", deleted ? (object)DBNull.Value : (object)(data ?? string.Empty));
                command.Parameters.AddWithValue("@at", nowMs);
                command.Parameters.AddWithValue("@x", deleted ? 1 : 0);
                command.Parameters.AddWithValue("@v", version);
                command.ExecuteNonQuery();
            }
        }
    }
}
