namespace HurryUp.Models
{
    // SQLite INTEGER(Int64)와 Dapper 매핑 시 언박싱 예외 방지를 위해 long 기반 지정
    public enum PlanTaskStatus : long
    {
        Active = 0,
        Completed = 1,
        Failed = 2
    }

    public enum MedalType
    {
        None = 0,
        Gold = 1,   // 1회차 성공
        Silver = 2, // 2회차 성공
        Bronze = 3  // 3회차 이상 성공
    }

    public enum TaskSortOrder
    {
        UrgentFirst = 0,  // 잔여 시간 적은 순
        RelaxedFirst = 1  // 잔여 시간 많은 순
    }

    public enum GaugeLevel
    {
        Safe = 0,    // > 60% (초록)
        Normal = 1,  // 30% ~ 60% (보라)
        Warning = 2, // 10% ~ 30% (노랑)
        Danger = 3   // <= 10% (빨강)
    }
}