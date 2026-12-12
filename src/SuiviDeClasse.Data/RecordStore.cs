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

    public sealed class RecordStore : IDisposable
    {
        private readonly SQLiteConnection connection;

        public RecordStore(string databasePath)
        {
            var builder = new SQLiteConnectionStringBuilder
            {
                DataSource = databasePath,
                Version = 3
            };
            connection = new SQLiteConnection(builder.ToString());
            connection.Open();

            using (var command = new SQLiteCommand(
                "CREATE TABLE IF NOT EXISTS records (" +
                "type TEXT NOT NULL, " +
                "id TEXT NOT NULL, " +
                "data TEXT, " +
                "updated_at INTEGER NOT NULL, " +
                "deleted INTEGER NOT NULL DEFAULT 0, " +
                "PRIMARY KEY (type, id))",
                connection))
            {
                command.ExecuteNonQuery();
            }
        }

        public List<RecordRow> GetActive()
        {
            var rows = new List<RecordRow>();
            using (var command = new SQLiteCommand(
                "SELECT type, id, data FROM records WHERE deleted = 0 ORDER BY rowid",
                connection))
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

        public void Apply(IEnumerable<RecordOp> operations)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            using (var transaction = connection.BeginTransaction())
            {
                foreach (RecordOp op in operations)
                {
                    if (string.IsNullOrEmpty(op.Type) || string.IsNullOrEmpty(op.Id))
                    {
                        throw new ArgumentException("Enregistrement incomplet.");
                    }

                    if (op.Deleted)
                    {
                        using (var command = new SQLiteCommand(
                            "INSERT INTO records (type, id, data, updated_at, deleted) " +
                            "VALUES (@t, @i, NULL, @at, 1) " +
                            "ON CONFLICT(type, id) DO UPDATE SET data = NULL, updated_at = excluded.updated_at, deleted = 1",
                            connection, transaction))
                        {
                            command.Parameters.AddWithValue("@t", op.Type);
                            command.Parameters.AddWithValue("@i", op.Id);
                            command.Parameters.AddWithValue("@at", now);
                            command.ExecuteNonQuery();
                        }
                    }
                    else
                    {
                        using (var command = new SQLiteCommand(
                            "INSERT INTO records (type, id, data, updated_at, deleted) " +
                            "VALUES (@t, @i, @d, @at, 0) " +
                            "ON CONFLICT(type, id) DO UPDATE SET data = excluded.data, updated_at = excluded.updated_at, deleted = 0",
                            connection, transaction))
                        {
                            command.Parameters.AddWithValue("@t", op.Type);
                            command.Parameters.AddWithValue("@i", op.Id);
                            command.Parameters.AddWithValue("@d", op.Data ?? string.Empty);
                            command.Parameters.AddWithValue("@at", now);
                            command.ExecuteNonQuery();
                        }
                    }
                }
                transaction.Commit();
            }
        }

        public void Dispose()
        {
            connection.Dispose();
        }
    }
}
