using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Security.Cryptography;
using System.Text;

namespace SuiviDeClasse.Data
{
    public sealed class DeviceInfo
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public long CreatedAt { get; set; }
        public long LastSeen { get; set; }
    }

    public sealed class DeviceStore : IDisposable
    {
        private readonly SQLiteConnection connection;
        private readonly object gate = new object();

        public DeviceStore(string databasePath)
        {
            var builder = new SQLiteConnectionStringBuilder
            {
                DataSource = databasePath,
                Version = 3
            };
            connection = new SQLiteConnection(builder.ToString());
            connection.Open();

            using (var command = new SQLiteCommand(
                "CREATE TABLE IF NOT EXISTS devices (" +
                "id TEXT PRIMARY KEY, " +
                "name TEXT NOT NULL, " +
                "token_hash TEXT NOT NULL UNIQUE, " +
                "created_at INTEGER NOT NULL, " +
                "last_seen INTEGER NOT NULL)",
                connection))
            {
                command.ExecuteNonQuery();
            }
        }

        public static string HashToken(string token)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(token));
                var builder = new StringBuilder();
                foreach (byte b in hash)
                {
                    builder.Append(b.ToString("x2"));
                }
                return builder.ToString();
            }
        }

        public string Add(string name, string tokenHash)
        {
            lock (gate)
            {
                string id = Guid.NewGuid().ToString("N");
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                using (var command = new SQLiteCommand(
                    "INSERT INTO devices (id, name, token_hash, created_at, last_seen) " +
                    "VALUES (@id, @name, @hash, @now, @now)",
                    connection))
                {
                    command.Parameters.AddWithValue("@id", id);
                    command.Parameters.AddWithValue("@name", name);
                    command.Parameters.AddWithValue("@hash", tokenHash);
                    command.Parameters.AddWithValue("@now", now);
                    command.ExecuteNonQuery();
                }
                return id;
            }
        }

        public bool Touch(string tokenHash)
        {
            lock (gate)
            {
                using (var command = new SQLiteCommand(
                    "UPDATE devices SET last_seen = @now WHERE token_hash = @hash",
                    connection))
                {
                    command.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                    command.Parameters.AddWithValue("@hash", tokenHash);
                    return command.ExecuteNonQuery() > 0;
                }
            }
        }

        public List<DeviceInfo> List()
        {
            lock (gate)
            {
                var devices = new List<DeviceInfo>();
                using (var command = new SQLiteCommand(
                    "SELECT id, name, created_at, last_seen FROM devices ORDER BY created_at",
                    connection))
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        devices.Add(new DeviceInfo
                        {
                            Id = reader.GetString(0),
                            Name = reader.GetString(1),
                            CreatedAt = reader.GetInt64(2),
                            LastSeen = reader.GetInt64(3)
                        });
                    }
                }
                return devices;
            }
        }

        public bool Remove(string id)
        {
            lock (gate)
            {
                using (var command = new SQLiteCommand("DELETE FROM devices WHERE id = @id", connection))
                {
                    command.Parameters.AddWithValue("@id", id);
                    return command.ExecuteNonQuery() > 0;
                }
            }
        }

        public void Dispose()
        {
            connection.Dispose();
        }
    }
}
