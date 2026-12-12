using System;
using System.Collections.Generic;
using System.Data.SQLite;

namespace SuiviDeClasse.Data
{
    public sealed class KeyValueStore : IDisposable
    {
        private readonly SQLiteConnection connection;

        public KeyValueStore(string databasePath)
        {
            var builder = new SQLiteConnectionStringBuilder
            {
                DataSource = databasePath,
                Version = 3
            };
            connection = new SQLiteConnection(builder.ToString());
            connection.Open();

            using (var command = new SQLiteCommand(
                "CREATE TABLE IF NOT EXISTS app_kv (key TEXT PRIMARY KEY, value TEXT NOT NULL, updated_at INTEGER NOT NULL)",
                connection))
            {
                command.ExecuteNonQuery();
            }
        }

        public Dictionary<string, string> GetAll()
        {
            var values = new Dictionary<string, string>();
            using (var command = new SQLiteCommand("SELECT key, value FROM app_kv", connection))
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    values[reader.GetString(0)] = reader.GetString(1);
                }
            }
            return values;
        }

        public void Set(string key, string value)
        {
            using (var command = new SQLiteCommand(
                "INSERT INTO app_kv (key, value, updated_at) VALUES (@key, @value, @at) " +
                "ON CONFLICT(key) DO UPDATE SET value = excluded.value, updated_at = excluded.updated_at",
                connection))
            {
                command.Parameters.AddWithValue("@key", key);
                command.Parameters.AddWithValue("@value", value);
                command.Parameters.AddWithValue("@at", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                command.ExecuteNonQuery();
            }
        }

        public void Delete(string key)
        {
            using (var command = new SQLiteCommand("DELETE FROM app_kv WHERE key = @key", connection))
            {
                command.Parameters.AddWithValue("@key", key);
                command.ExecuteNonQuery();
            }
        }

        public void Dispose()
        {
            connection.Dispose();
        }
    }
}
