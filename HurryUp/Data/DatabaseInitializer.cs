using System;
using System.IO;
using Microsoft.Data.Sqlite;

namespace HurryUp.Data
{
    public static class DatabaseInitializer
    {
        public static string DbDirectory =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HurryUp");

        public static string DbPath => Path.Combine(DbDirectory, "hurryup.db");
        public static string ConnectionString => $"Data Source={DbPath};Cache=Shared";

        public static void Initialize()
        {
            Directory.CreateDirectory(DbDirectory);

            using var connection = new SqliteConnection(ConnectionString);
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText = @"
                PRAGMA journal_mode = WAL;
                PRAGMA synchronous = NORMAL;
                PRAGMA foreign_keys = ON;

                CREATE TABLE IF NOT EXISTS tasks (
                    id              INTEGER PRIMARY KEY AUTOINCREMENT,
                    origin_task_id  INTEGER NULL,
                    title           TEXT    NOT NULL,
                    memo            TEXT    NOT NULL DEFAULT '',
                    created_at      INTEGER NOT NULL,
                    deadline_at     INTEGER NOT NULL,
                    completed_at    INTEGER NULL,
                    failed_at       INTEGER NULL,
                    status          INTEGER NOT NULL DEFAULT 0, -- 0: Active, 1: Completed, 2: Failed
                    attempt_count   INTEGER NOT NULL DEFAULT 1,
                    is_unread_fail  INTEGER NOT NULL DEFAULT 0,
                    early_finish_ms INTEGER NULL,
                    finish_percent  REAL    NULL
                );

                CREATE INDEX IF NOT EXISTS idx_tasks_status_deadline
                    ON tasks(status, deadline_at);
            ";
            cmd.ExecuteNonQuery();
        }
    }
}