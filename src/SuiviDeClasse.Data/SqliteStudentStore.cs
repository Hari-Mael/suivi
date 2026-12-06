using System;
using System.Collections.Generic;
using System.Data.SQLite;
using Newtonsoft.Json;
using SuiviDeClasse.Core.Models;
using SuiviDeClasse.Core.Persistence;

namespace SuiviDeClasse.Data
{
    public sealed class SqliteStudentStore : IStudentStore, IDisposable
    {
        private readonly SQLiteConnection connection;
        private SQLiteTransaction transaction;

        public SqliteStudentStore(string databasePath)
        {
            var builder = new SQLiteConnectionStringBuilder
            {
                DataSource = databasePath,
                Version = 3,
                ForeignKeys = true
            };
            connection = new SQLiteConnection(builder.ToString());
            connection.Open();

            ExecuteNonQuery("CREATE TABLE IF NOT EXISTS students (id TEXT PRIMARY KEY, cl TEXT NOT NULL, payload TEXT NOT NULL)");
            ExecuteNonQuery("CREATE INDEX IF NOT EXISTS idx_students_cl ON students (cl)");
        }

        public int CountTotal()
        {
            return Convert.ToInt32(ExecuteScalar("SELECT COUNT(*) FROM students"));
        }

        public int CountInClass(string className)
        {
            return Convert.ToInt32(ExecuteScalar("SELECT COUNT(*) FROM students WHERE cl = @cl",
                new SQLiteParameter("@cl", className)));
        }

        public IReadOnlyList<Student> ListByClass(string className)
        {
            var students = new List<Student>();
            using (SQLiteCommand command = CreateCommand("SELECT payload FROM students WHERE cl = @cl",
                new SQLiteParameter("@cl", className)))
            using (SQLiteDataReader reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    students.Add(JsonConvert.DeserializeObject<Student>(reader.GetString(0)));
                }
            }
            return students;
        }

        public Student Get(string id)
        {
            object payload = ExecuteScalar("SELECT payload FROM students WHERE id = @id",
                new SQLiteParameter("@id", id));
            return payload == null ? null : JsonConvert.DeserializeObject<Student>((string)payload);
        }

        public void Insert(Student student)
        {
            ExecuteNonQuery("INSERT INTO students (id, cl, payload) VALUES (@id, @cl, @payload)", StudentParameters(student));
        }

        public void Replace(Student student)
        {
            ExecuteNonQuery("UPDATE students SET cl = @cl, payload = @payload WHERE id = @id", StudentParameters(student));
        }

        public void Delete(string id)
        {
            ExecuteNonQuery("DELETE FROM students WHERE id = @id", new SQLiteParameter("@id", id));
        }

        public void RunInTransaction(Action work)
        {
            if (transaction != null)
            {
                throw new InvalidOperationException("Une transaction est déjà ouverte.");
            }
            transaction = connection.BeginTransaction();
            try
            {
                work();
                transaction.Commit();
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
            finally
            {
                transaction.Dispose();
                transaction = null;
            }
        }

        public void Dispose()
        {
            connection.Dispose();
        }

        private SQLiteCommand CreateCommand(string sql, params SQLiteParameter[] parameters)
        {
            var command = new SQLiteCommand(sql, connection, transaction);
            command.Parameters.AddRange(parameters);
            return command;
        }

        private void ExecuteNonQuery(string sql, params SQLiteParameter[] parameters)
        {
            using (SQLiteCommand command = CreateCommand(sql, parameters))
            {
                command.ExecuteNonQuery();
            }
        }

        private object ExecuteScalar(string sql, params SQLiteParameter[] parameters)
        {
            using (SQLiteCommand command = CreateCommand(sql, parameters))
            {
                return command.ExecuteScalar();
            }
        }

        private static SQLiteParameter[] StudentParameters(Student student)
        {
            return new[]
            {
                new SQLiteParameter("@id", student.Id),
                new SQLiteParameter("@cl", student.Cl),
                new SQLiteParameter("@payload", JsonConvert.SerializeObject(student))
            };
        }
    }
}
