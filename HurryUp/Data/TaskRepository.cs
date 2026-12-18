using System;
using System.Collections.Generic;
using System.Linq;
using Dapper;
using HurryUp.Models;
using Microsoft.Data.Sqlite;

namespace HurryUp.Data
{
    public sealed class TaskRepository
    {
        static TaskRepository()
        {
            // snake_case 컬럼(created_at) <-> PascalCase 속성(CreatedAt) 자동 매핑
            DefaultTypeMap.MatchNamesWithUnderscores = true;
        }

        private static SqliteConnection OpenConnection()
        {
            var conn = new SqliteConnection(DatabaseInitializer.ConnectionString);
            conn.Open();
            return conn;
        }

        public List<PlanTask> GetByStatus(PlanTaskStatus status)
        {
            using var conn = OpenConnection();
            const string sql = @"
                SELECT id, origin_task_id, title, memo, created_at, deadline_at,
                       completed_at, failed_at, status, attempt_count, is_unread_fail,
                       early_finish_ms, finish_percent
                FROM tasks
                WHERE status = @Status;";

            return conn.Query<PlanTask>(sql, new { Status = (long)status }).ToList();
        }

        public long Insert(PlanTask task)
        {
            using var conn = OpenConnection();
            const string sql = @"
                INSERT INTO tasks (
                    origin_task_id, title, memo, created_at, deadline_at,
                    completed_at, failed_at, status, attempt_count, is_unread_fail,
                    early_finish_ms, finish_percent
                )
                VALUES (
                    @OriginTaskId, @Title, @Memo, @CreatedAt, @DeadlineAt,
                    @CompletedAt, @FailedAt, @Status, @AttemptCount, @IsUnreadFail,
                    @EarlyFinishMs, @FinishPercent
                );
                SELECT last_insert_rowid();";

            return conn.ExecuteScalar<long>(sql, new
            {
                task.OriginTaskId,
                task.Title,
                task.Memo,
                task.CreatedAt,
                task.DeadlineAt,
                task.CompletedAt,
                task.FailedAt,
                Status = (long)task.Status,
                task.AttemptCount,
                IsUnreadFail = task.IsUnreadFail ? 1 : 0,
                task.EarlyFinishMs,
                task.FinishPercent
            });
        }

        /// <summary>
        /// 제목·메모·마감기한 수정 (created_at은 절대 변경하지 않음 -> 연장 시 100% 리셋 방지)
        /// </summary>
        public void UpdateDetails(long id, string title, string memo, long deadlineAt)
        {
            using var conn = OpenConnection();
            const string sql = @"
                UPDATE tasks
                SET title = @Title, memo = @Memo, deadline_at = @DeadlineAt
                WHERE id = @Id;";

            conn.Execute(sql, new { Id = id, Title = title, Memo = memo, DeadlineAt = deadlineAt });
        }

        public void UpdateMemo(long id, string memo)
        {
            using var conn = OpenConnection();
            conn.Execute("UPDATE tasks SET memo = @Memo WHERE id = @Id;", new { Id = id, Memo = memo });
        }

        public void MarkCompleted(long id, long completedAt, long earlyFinishMs, double finishPercent)
        {
            using var conn = OpenConnection();
            const string sql = @"
                UPDATE tasks
                SET status = @Status,
                    completed_at = @CompletedAt,
                    early_finish_ms = @EarlyFinishMs,
                    finish_percent = @FinishPercent
                WHERE id = @Id;";

            conn.Execute(sql, new
            {
                Id = id,
                Status = (long)PlanTaskStatus.Completed,
                CompletedAt = completedAt,
                EarlyFinishMs = earlyFinishMs,
                FinishPercent = finishPercent
            });
        }

        public void RestoreToActive(long id)
        {
            using var conn = OpenConnection();
            const string sql = @"
                UPDATE tasks
                SET status = @Status,
                    completed_at = NULL,
                    early_finish_ms = NULL,
                    finish_percent = NULL
                WHERE id = @Id;";

            conn.Execute(sql, new { Id = id, Status = (long)PlanTaskStatus.Active });
        }

        public void MarkFailed(long id, long failedAt, bool isUnread)
        {
            using var conn = OpenConnection();
            const string sql = @"
                UPDATE tasks
                SET status = @Status,
                    failed_at = @FailedAt,
                    is_unread_fail = @IsUnread
                WHERE id = @Id;";

            conn.Execute(sql, new
            {
                Id = id,
                Status = (long)PlanTaskStatus.Failed,
                FailedAt = failedAt,
                IsUnread = isUnread ? 1 : 0
            });
        }

        public void MarkAllFailuresRead()
        {
            using var conn = OpenConnection();
            conn.Execute(
                "UPDATE tasks SET is_unread_fail = 0 WHERE status = @Status AND is_unread_fail = 1;",
                new { Status = (long)PlanTaskStatus.Failed });
        }

        public int GetUnreadFailCount()
        {
            using var conn = OpenConnection();
            return conn.ExecuteScalar<int>(
                "SELECT COUNT(*) FROM tasks WHERE status = @Status AND is_unread_fail = 1;",
                new { Status = (long)PlanTaskStatus.Failed });
        }

        public void Delete(long id)
        {
            using var conn = OpenConnection();
            conn.Execute("DELETE FROM tasks WHERE id = @Id;", new { Id = id });
        }

        /// <summary>
        /// 완료 DB에서 실시간 집계 -> 복구·삭제 시 메달 정합성 100% 보장
        /// </summary>
        public MedalCounts GetMedalCounts()
        {
            using var conn = OpenConnection();
            const string sql = @"
                SELECT
                    COALESCE(SUM(CASE WHEN attempt_count = 1 THEN 1 ELSE 0 END), 0) AS Gold,
                    COALESCE(SUM(CASE WHEN attempt_count = 2 THEN 1 ELSE 0 END), 0) AS Silver,
                    COALESCE(SUM(CASE WHEN attempt_count >= 3 THEN 1 ELSE 0 END), 0) AS Bronze
                FROM tasks
                WHERE status = @Status;";

            var row = conn.QuerySingle<(int Gold, int Silver, int Bronze)>(
                sql, new { Status = (long)PlanTaskStatus.Completed });

            return new MedalCounts(row.Gold, row.Silver, row.Bronze);
        }
    }
}