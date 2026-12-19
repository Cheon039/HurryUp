using System;

namespace HurryUp.Models;

public sealed class TimetableBlock
{
    public long Id { get; set; }
    public string? GroupId { get; set; }     // 자정 넘김 분할 쌍을 묶는 ID (일반 일정은 null)
    public int DayOfWeek { get; set; }       // 0(월) ~ 6(일)
    public int StartMin { get; set; }        // 시작 시각 (분 단위, 예: 09:00 = 540)
    public int EndMin { get; set; }          // 종료 시각 (분 단위, 예: 10:30 = 630)
    public string Title { get; set; } = "";  // 제목 (1~8자)
    public string Memo { get; set; } = "";   // 선택 메모 (최대 30자)
    public string ColorKey { get; set; } = "auto";
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }

    public int DurationMin => EndMin - StartMin;
    public bool IsMidnightSplit => !string.IsNullOrEmpty(GroupId);

    // C# 기본 요일(일=0, 월=1...)을 우리 시간표 기준(월=0 ... 일=6)으로 바꿔주는 함수
    public static int ToTimetableDay(DayOfWeek dow) => ((int)dow + 6) % 7;
}