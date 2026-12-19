using System;
using System.Collections.Generic;
using System.Linq;
using HurryUp.Data;
using HurryUp.Models;

namespace HurryUp.Services
{
    public enum TimetableStateMode
    {
        Empty,  // 등록된 시간표가 아예 없음
        Active, // 현재 일정 진행 중 (게이지 100% -> 0% 감소)
        Break,  // 쉬는 시간 (직전~다음 간격 1~30분, 게이지 0% 유지)
        Free    // 여유 시간 (직전~다음 간격 31분 이상, 게이지 0% 유지)
    }

    public sealed class TimetableSaveResult
    {
        public bool Success { get; init; }
        public string ErrorMessage { get; init; } = "";

        public static TimetableSaveResult Ok() => new() { Success = true };
        public static TimetableSaveResult Fail(string msg) => new() { Success = false, ErrorMessage = msg };
    }

    public sealed class LogicalScheduleInfo
    {
        public long PrimaryId { get; init; }
        public string? GroupId { get; init; }
        public int StartDayOfWeek { get; init; }
        public int LogicalStartMin { get; init; } // 0 ~ 1439
        public int LogicalEndMin { get; init; }   // 1 ~ 1440 (자정 넘김이면 다음날 종료 시각 1~1439)
        public bool SpansMidnight { get; init; }
        public int TotalDurationMin { get; init; }
        public string Title { get; init; } = "";
        public string Memo { get; init; } = "";
        public string ColorKey { get; init; } = "auto";
    }

    public sealed class TimetableSnapshot
    {
        public TimetableStateMode Mode { get; init; }
        public LogicalScheduleInfo? Current { get; init; }
        public LogicalScheduleInfo? Next { get; init; }

        // Active일 때 1.0 -> 0.0, 그 외(Break/Free/Empty)는 0.0
        public double RemainingRatio { get; init; }
        public double RemainingMinutes { get; init; }

        // 현재 일정 끝난 뒤 다음 일정까지의 갭(분) - Active 상태에서 쉬는/여유 띠 표시용
        public int GapAfterCurrentMinutes { get; init; }

        // Break/Free 상태에서 다음 일정 시작까지 남은 시간(분)
        public double MinutesUntilNext { get; init; }
    }

    public sealed class TimetableService
    {
        private const int MinutesPerDay = 1440;
        private const int MinutesPerWeek = 7 * MinutesPerDay; // 10080
        private const int MinDurationMinutes = 15;
        private const int MaxBreakGapMinutes = 30;

        private static readonly string[] DayLabels = { "월", "화", "수", "목", "금", "토", "일" };

        private readonly TimetableRepository _repo;

        public TimetableService(TimetableRepository repo)
        {
            _repo = repo;
        }

        public List<TimetableBlock> GetAllBlocks() => _repo.GetAll();
        public List<(string Title, string ColorKey)> GetRecentPresets(int limit = 5) => _repo.GetRecentPresets(limit);
        public void Delete(long id, string? groupId) => _repo.DeleteBlockOrGroup(id, groupId);

        public LogicalScheduleInfo ResolveLogicalBlock(TimetableBlock raw, IReadOnlyList<TimetableBlock> allBlocks)
            => BuildLogicalInfo(raw, allBlocks, out _, out _);

        // 다중 요일 신규 등록 (자정 넘김 자동 분할 + 전체 충돌 검증)
        public TimetableSaveResult AddBlocks(
            IEnumerable<int> daysOfWeek, int startMin, int endMin,
            string title, string memo, string colorKey)
        {
            var days = daysOfWeek.Distinct().Where(d => d is >= 0 and <= 6).OrderBy(d => d).ToList();
            if (days.Count == 0)
                return TimetableSaveResult.Fail("요일을 하나 이상 선택해 주세요.");

            var validation = ValidateAndBuildCandidates(days, startMin, endMin, title, memo, colorKey, out var candidates);
            if (!validation.Success) return validation;

            // 1) 이번에 같이 넣는 후보 블록들끼리 겹치는지 검사 (예: 월 23:00~02:00 + 화 01:00~03:00)
            for (int i = 0; i < candidates.Count; i++)
            {
                for (int j = i + 1; j < candidates.Count; j++)
                {
                    if (candidates[i].DayOfWeek == candidates[j].DayOfWeek &&
                        candidates[i].StartMin < candidates[j].EndMin &&
                        candidates[i].EndMin > candidates[j].StartMin)
                    {
                        return TimetableSaveResult.Fail("선택한 요일들 사이에 자정 넘김 시간이 서로 겹칩니다.");
                    }
                }
            }

            // 2) 기존 DB와 충돌 검사
            foreach (var c in candidates)
            {
                var conflict = _repo.FindOverlap(c.DayOfWeek, c.StartMin, c.EndMin);
                if (conflict != null)
                    return TimetableSaveResult.Fail(FormatConflictMessage(conflict));
            }

            _repo.InsertBlocks(candidates);
            return TimetableSaveResult.Ok();
        }

        // 기존 일정 수정 (단일 <-> 자정 분할 변환 포함)
        public TimetableSaveResult UpdateBlock(
            long originalId, string? originalGroupId,
            int dayOfWeek, int startMin, int endMin,
            string title, string memo, string colorKey)
        {
            var validation = ValidateAndBuildCandidates(
                new List<int> { dayOfWeek }, startMin, endMin, title, memo, colorKey, out var candidates);
            if (!validation.Success) return validation;

            foreach (var c in candidates)
            {
                var conflict = _repo.FindOverlap(c.DayOfWeek, c.StartMin, c.EndMin, originalId, originalGroupId);
                if (conflict != null)
                    return TimetableSaveResult.Fail(FormatConflictMessage(conflict));
            }

            _repo.ReplaceBlockOrGroup(originalId, originalGroupId, candidates);
            return TimetableSaveResult.Ok();
        }

        // 무상태(Stateless) 실시간 스냅샷 계산 - 타이머/절전복귀/시간변경/편집 시 이 함수 하나만 호출
        public TimetableSnapshot GetCurrentSnapshot(DateTime now, IReadOnlyList<TimetableBlock> allBlocks)
        {
            if (allBlocks.Count == 0)
            {
                return new TimetableSnapshot { Mode = TimetableStateMode.Empty };
            }

            int today = TimetableBlock.ToTimetableDay(now.DayOfWeek);
            double nowMinExact = now.TimeOfDay.TotalMinutes; // 초 단위까지 반영된 분
            int nowMinFloor = (int)Math.Floor(nowMinExact);

            // 1) 현재 시각이 포함된 블록 탐색
            var activeRaw = allBlocks.FirstOrDefault(b =>
                b.DayOfWeek == today && b.StartMin <= nowMinFloor && nowMinFloor < b.EndMin);

            if (activeRaw != null)
            {
                var logicalCurrent = BuildLogicalInfo(activeRaw, allBlocks, out int endDay, out int endMin);

                double elapsedMin;
                if (logicalCurrent.SpansMidnight && activeRaw.StartMin == 0)
                {
                    // 자정 분할의 뒷조각(새벽) 진행 중
                    elapsedMin = (MinutesPerDay - logicalCurrent.LogicalStartMin) + nowMinExact;
                }
                else
                {
                    elapsedMin = nowMinExact - logicalCurrent.LogicalStartMin;
                }

                double remainingMin = Math.Max(0, logicalCurrent.TotalDurationMin - elapsedMin);
                double ratio = logicalCurrent.TotalDurationMin > 0
                    ? Math.Clamp(remainingMin / logicalCurrent.TotalDurationMin, 0.0, 1.0)
                    : 0.0;

                // 현재 일정의 '논리적 종료 시점' 이후 가장 가까운 다음 일정 원형 탐색
                double endWeekMin = endDay * MinutesPerDay + endMin;
                var (nextRaw, gapMin) = FindNextHeadBlock(endWeekMin, allBlocks, logicalCurrent.PrimaryId);
                var logicalNext = nextRaw != null ? BuildLogicalInfo(nextRaw, allBlocks, out _, out _) : null;

                return new TimetableSnapshot
                {
                    Mode = TimetableStateMode.Active,
                    Current = logicalCurrent,
                    Next = logicalNext,
                    RemainingRatio = ratio,
                    RemainingMinutes = remainingMin,
                    GapAfterCurrentMinutes = (int)Math.Round(gapMin)
                };
            }

            // 2) 현재 일정 없음 -> 직전 종료 시각 & 다음 시작 시각 계산으로 쉬는 시간 / 여유 시간 판별
            double nowWeekMin = today * MinutesPerDay + nowMinExact;
            var (upcomingRaw, untilNextMin) = FindNextHeadBlock(nowWeekMin, allBlocks, excludeHeadId: null);
            var logicalUpcoming = upcomingRaw != null ? BuildLogicalInfo(upcomingRaw, allBlocks, out _, out _) : null;

            double sincePrevEndMin = FindMinutesSinceLastEnd(nowWeekMin, allBlocks);
            double totalGapMin = sincePrevEndMin + untilNextMin;

            var mode = totalGapMin <= MaxBreakGapMinutes
                ? TimetableStateMode.Break
                : TimetableStateMode.Free;

            return new TimetableSnapshot
            {
                Mode = mode,
                Current = null,
                Next = logicalUpcoming,
                RemainingRatio = 0.0,
                MinutesUntilNext = untilNextMin
            };
        }

        public static string FormatTime(int totalMin)
        {
            if (totalMin == MinutesPerDay) return "24:00";
            int h = (totalMin / 60) % 24;
            int m = totalMin % 60;
            return $"{h:D2}:{m:D2}";
        }

        private static TimetableSaveResult ValidateAndBuildCandidates(
            List<int> days, int startMin, int endMin,
            string title, string memo, string colorKey,
            out List<TimetableBlock> candidates)
        {
            candidates = new List<TimetableBlock>();

            title = (title ?? "").Trim();
            memo = (memo ?? "").Trim();
            colorKey = string.IsNullOrWhiteSpace(colorKey) ? "auto" : colorKey.Trim();

            if (title.Length is < 1 or > 8)
                return TimetableSaveResult.Fail("제목은 1~8자로 입력해 주세요.");
            if (memo.Length > 30)
                return TimetableSaveResult.Fail("메모는 최대 30자까지 입력할 수 있습니다.");
            if (startMin is < 0 or >= MinutesPerDay || endMin is < 0 or > MinutesPerDay)
                return TimetableSaveResult.Fail("시간 범위가 올바르지 않습니다.");
            if (startMin == endMin)
                return TimetableSaveResult.Fail("시작 시간과 종료 시간이 같을 수 없습니다.");

            // 자정 넘김 여부: endMin < startMin (단, endMin == 0은 당일 24:00 종료로 처리)
            if (endMin == 0) endMin = MinutesPerDay;
            bool spansMidnight = endMin < startMin;
            int totalDuration = spansMidnight
                ? (MinutesPerDay - startMin) + endMin
                : endMin - startMin;

            if (totalDuration < MinDurationMinutes)
                return TimetableSaveResult.Fail($"일정은 최소 {MinDurationMinutes}분 이상이어야 합니다.");
            if (totalDuration >= MinutesPerDay)
                return TimetableSaveResult.Fail("일정은 24시간 미만으로 설정해 주세요.");

            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            foreach (int day in days)
            {
                if (!spansMidnight)
                {
                    candidates.Add(new TimetableBlock
                    {
                        GroupId = null,
                        DayOfWeek = day,
                        StartMin = startMin,
                        EndMin = endMin,
                        Title = title,
                        Memo = memo,
                        ColorKey = colorKey,
                        CreatedAt = nowMs,
                        UpdatedAt = nowMs
                    });
                }
                else
                {
                    string gid = Guid.NewGuid().ToString("N");
                    int nextDay = (day + 1) % 7;

                    // 당일 조각 (startMin ~ 24:00)
                    candidates.Add(new TimetableBlock
                    {
                        GroupId = gid,
                        DayOfWeek = day,
                        StartMin = startMin,
                        EndMin = MinutesPerDay,
                        Title = title,
                        Memo = memo,
                        ColorKey = colorKey,
                        CreatedAt = nowMs,
                        UpdatedAt = nowMs
                    });

                    // 익일 조각 (00:00 ~ endMin)
                    candidates.Add(new TimetableBlock
                    {
                        GroupId = gid,
                        DayOfWeek = nextDay,
                        StartMin = 0,
                        EndMin = endMin,
                        Title = title,
                        Memo = memo,
                        ColorKey = colorKey,
                        CreatedAt = nowMs,
                        UpdatedAt = nowMs
                    });
                }
            }

            return TimetableSaveResult.Ok();
        }

        private static LogicalScheduleInfo BuildLogicalInfo(
            TimetableBlock raw, IReadOnlyList<TimetableBlock> allBlocks,
            out int logicalEndDay, out int logicalEndMin)
        {
            if (string.IsNullOrEmpty(raw.GroupId))
            {
                logicalEndDay = raw.DayOfWeek;
                logicalEndMin = raw.EndMin;
                return new LogicalScheduleInfo
                {
                    PrimaryId = raw.Id,
                    GroupId = null,
                    StartDayOfWeek = raw.DayOfWeek,
                    LogicalStartMin = raw.StartMin,
                    LogicalEndMin = raw.EndMin,
                    SpansMidnight = false,
                    TotalDurationMin = raw.DurationMin,
                    Title = raw.Title,
                    Memo = raw.Memo,
                    ColorKey = raw.ColorKey
                };
            }

            // 자정 분할 쌍의 앞조각(EndMin == 1440)과 뒷조각(StartMin == 0) 결합
            var pair = allBlocks.Where(b => b.GroupId == raw.GroupId).ToList();
            var head = pair.FirstOrDefault(b => b.EndMin == MinutesPerDay) ?? raw;
            var tail = pair.FirstOrDefault(b => b.StartMin == 0 && b.Id != head.Id);

            if (tail == null)
            {
                logicalEndDay = head.DayOfWeek;
                logicalEndMin = head.EndMin;
                return new LogicalScheduleInfo
                {
                    PrimaryId = head.Id,
                    GroupId = head.GroupId,
                    StartDayOfWeek = head.DayOfWeek,
                    LogicalStartMin = head.StartMin,
                    LogicalEndMin = head.EndMin,
                    SpansMidnight = false,
                    TotalDurationMin = head.DurationMin,
                    Title = head.Title,
                    Memo = head.Memo,
                    ColorKey = head.ColorKey
                };
            }

            logicalEndDay = tail.DayOfWeek;
            logicalEndMin = tail.EndMin;
            return new LogicalScheduleInfo
            {
                PrimaryId = head.Id,
                GroupId = head.GroupId,
                StartDayOfWeek = head.DayOfWeek,
                LogicalStartMin = head.StartMin,
                LogicalEndMin = tail.EndMin,
                SpansMidnight = true,
                TotalDurationMin = head.DurationMin + tail.DurationMin,
                Title = head.Title,
                Memo = head.Memo,
                ColorKey = head.ColorKey
            };
        }

        // 주간 원형 탐색 (10080분 주기): 자정 분할의 뒷조각(StartMin == 0)은 시작점이 아니므로 제외
        private static (TimetableBlock? Block, double DeltaMinutes) FindNextHeadBlock(
            double cursorWeekMin, IReadOnlyList<TimetableBlock> allBlocks, long? excludeHeadId)
        {
            TimetableBlock? best = null;
            double bestDelta = double.MaxValue;

            foreach (var b in allBlocks)
            {
                if (!string.IsNullOrEmpty(b.GroupId) && b.StartMin == 0) continue;

                double startW = b.DayOfWeek * MinutesPerDay + b.StartMin;
                double delta = startW - cursorWeekMin;
                if (delta < 0) delta += MinutesPerWeek;
                if (excludeHeadId.HasValue && b.Id == excludeHeadId.Value && delta == 0)
                    delta = MinutesPerWeek;

                if (delta < bestDelta)
                {
                    bestDelta = delta;
                    best = b;
                }
            }

            return (best, best == null ? 0 : bestDelta);
        }

        // 직전 종료 시점으로부터 지난 시간(분) 탐색: 자정 분할의 앞조각(EndMin == 1440)은 종료점이 아니므로 제외
        private static double FindMinutesSinceLastEnd(double nowWeekMin, IReadOnlyList<TimetableBlock> allBlocks)
        {
            double bestSince = MinutesPerWeek;

            foreach (var b in allBlocks)
            {
                if (!string.IsNullOrEmpty(b.GroupId) && b.EndMin == MinutesPerDay) continue;

                double endW = b.DayOfWeek * MinutesPerDay + b.EndMin;
                double since = nowWeekMin - endW;
                if (since < 0) since += MinutesPerWeek;

                if (since < bestSince) bestSince = since;
            }

            return bestSince;
        }

        private static string FormatConflictMessage(TimetableBlock conflict)
        {
            string day = DayLabels[conflict.DayOfWeek];
            return $"이미 등록된 시간과 겹칩니다.\n({day} {FormatTime(conflict.StartMin)}~{FormatTime(conflict.EndMin)} · {conflict.Title})";
        }
    }
}