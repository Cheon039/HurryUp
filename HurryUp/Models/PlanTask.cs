namespace HurryUp.Models
{
    public sealed class PlanTask
    {
        public long Id { get; set; }
        public long? OriginTaskId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Memo { get; set; } = string.Empty;

        // 모든 타임스탬프는 UTC Unix Milliseconds 기준 (created_at은 불변)
        public long CreatedAt { get; set; }
        public long DeadlineAt { get; set; }
        public long? CompletedAt { get; set; }
        public long? FailedAt { get; set; }

        public PlanTaskStatus Status { get; set; } = PlanTaskStatus.Active;
        public int AttemptCount { get; set; } = 1;
        public bool IsUnreadFail { get; set; }

        // 완료 시점 회고 박제 데이터
        public long? EarlyFinishMs { get; set; }
        public double? FinishPercent { get; set; }
    }

    public readonly record struct MedalCounts(int Gold, int Silver, int Bronze);
}