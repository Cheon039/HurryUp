using System;
using System.Collections.Generic;
using HurryUp.Models;
using Microsoft.Data.Sqlite;

namespace HurryUp.Data
{
    public sealed class TimetableRepository
    {
        public List<TimetableBlock> GetAll()
        {
            var list = new List<TimetableBlock>();
            using var conn = new SqliteConnection(DatabaseInitializer.ConnectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT id, group_id, day_of_week, start_min, end_min,
                       title, memo, color_key, created_at, updated_at
                FROM timetable_blocks
                ORDER BY day_of_week ASC, start_min ASC;";

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(ReadBlock(reader));
            }
            return list;
        }

        public TimetableBlock? FindOverlap(
            int dayOfWeek, int startMin, int endMin,
            long? excludeId = null, string? excludeGroupId = null)
        {
            using var conn = new SqliteConnection(DatabaseInitializer.ConnectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT id, group_id, day_of_week, start_min, end_min,
                       title, memo, color_key, created_at, updated_at
                FROM timetable_blocks
                WHERE day_of_week = @day
                  AND start_min < @newEnd
                  AND end_min   > @newStart
                  AND (@excludeId IS NULL OR id != @excludeId)
                  AND (@excludeGroupId IS NULL OR group_id IS NULL OR group_id != @excludeGroupId)
                LIMIT 1;";

            cmd.Parameters.AddWithValue("@day", dayOfWeek);
            cmd.Parameters.AddWithValue("@newStart", startMin);
            cmd.Parameters.AddWithValue("@newEnd", endMin);
            cmd.Parameters.AddWithValue("@excludeId", (object?)excludeId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@excludeGroupId", (object?)excludeGroupId ?? DBNull.Value);

            using var reader = cmd.ExecuteReader();
            return reader.Read() ? ReadBlock(reader) : null;
        }

        public void InsertBlocks(IReadOnlyList<TimetableBlock> blocks)
        {
            using var conn = new SqliteConnection(DatabaseInitializer.ConnectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();

            foreach (var b in blocks)
            {
                InsertSingle(conn, tx, b);
            }

            tx.Commit();
        }

        // 수정 시 단일 <-> 자정 분할 전환을 안전하게 처리하기 위해 트랜잭션 안에서 기존 삭제 후 재삽입
        public void ReplaceBlockOrGroup(long oldId, string? oldGroupId, IReadOnlyList<TimetableBlock> newBlocks)
        {
            using var conn = new SqliteConnection(DatabaseInitializer.ConnectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();

            DeleteSingleOrGroup(conn, tx, oldId, oldGroupId);
            foreach (var b in newBlocks)
            {
                InsertSingle(conn, tx, b);
            }

            tx.Commit();
        }

        public void DeleteBlockOrGroup(long id, string? groupId)
        {
            using var conn = new SqliteConnection(DatabaseInitializer.ConnectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();

            DeleteSingleOrGroup(conn, tx, id, groupId);

            tx.Commit();
        }

        public List<(string Title, string ColorKey)> GetRecentPresets(int limit = 5)
        {
            var result = new List<(string, string)>();
            using var conn = new SqliteConnection(DatabaseInitializer.ConnectionString);
            conn.Open();

            using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
                SELECT title, color_key
                FROM timetable_blocks
                GROUP BY title, color_key
                ORDER BY MAX(updated_at) DESC
                LIMIT @limit;";
            cmd.Parameters.AddWithValue("@limit", limit);

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                result.Add((reader.GetString(0), reader.GetString(1)));
            }
            return result;
        }

        private static void InsertSingle(SqliteConnection conn, SqliteTransaction tx, TimetableBlock b)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                INSERT INTO timetable_blocks
                    (group_id, day_of_week, start_min, end_min, title, memo, color_key, created_at, updated_at)
                VALUES
                    (@groupId, @day, @startMin, @endMin, @title, @memo, @colorKey, @createdAt, @updatedAt);
                SELECT last_insert_rowid();";

            cmd.Parameters.AddWithValue("@groupId", (object?)b.GroupId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@day", b.DayOfWeek);
            cmd.Parameters.AddWithValue("@startMin", b.StartMin);
            cmd.Parameters.AddWithValue("@endMin", b.EndMin);
            cmd.Parameters.AddWithValue("@title", b.Title);
            cmd.Parameters.AddWithValue("@memo", b.Memo);
            cmd.Parameters.AddWithValue("@colorKey", b.ColorKey);
            cmd.Parameters.AddWithValue("@createdAt", b.CreatedAt);
            cmd.Parameters.AddWithValue("@updatedAt", b.UpdatedAt);

            b.Id = (long)(cmd.ExecuteScalar() ?? 0L);
        }

        private static void DeleteSingleOrGroup(SqliteConnection conn, SqliteTransaction tx, long id, string? groupId)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = @"
                DELETE FROM timetable_blocks
                WHERE id = @id
                   OR (@groupId IS NOT NULL AND group_id = @groupId);";

            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@groupId", (object?)groupId ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }

        private static TimetableBlock ReadBlock(SqliteDataReader r) => new()
        {
            Id = r.GetInt64(0),
            GroupId = r.IsDBNull(1) ? null : r.GetString(1),
            DayOfWeek = r.GetInt32(2),
            StartMin = r.GetInt32(3),
            EndMin = r.GetInt32(4),
            Title = r.GetString(5),
            Memo = r.GetString(6),
            ColorKey = r.GetString(7),
            CreatedAt = r.GetInt64(8),
            UpdatedAt = r.GetInt64(9)
        };
    }
}