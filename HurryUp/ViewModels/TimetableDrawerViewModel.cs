using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using HurryUp.Models;
using HurryUp.Services;

namespace HurryUp.ViewModels
{
    public sealed class TimetableDrawerViewModel : INotifyPropertyChanged
    {
        private static readonly string[] DayFullNames = { "월요일", "화요일", "수요일", "목요일", "금요일", "토요일", "일요일" };
        private static readonly string[] DayShortNames = { "월", "화", "수", "목", "금", "토", "일" };

        // 큐레이션된 5색 파스텔 팔레트 (4단계 전체 시간표 윙에서도 그대로 재사용)
        private static readonly Dictionary<string, SolidColorBrush> BlockPalette = new(StringComparer.OrdinalIgnoreCase)
        {
            ["peach"] = CreateFrozenBrush("#F4A59C"),
            ["butter"] = CreateFrozenBrush("#F2D272"),
            ["mint"] = CreateFrozenBrush("#8FD3B6"),
            ["sky"] = CreateFrozenBrush("#91C4EC"),
            ["lavender"] = CreateFrozenBrush("#BFA7E6")
        };

        private readonly TimetableService _service;
        private List<TimetableBlock> _cachedBlocks = new();
        private string? _lastActiveKey;
        private bool _hasInitialized;

        public event PropertyChangedEventHandler? PropertyChanged;
        public event Action<double>? WaveRefillRequested;

        private bool _isDrawerOpen;
        public bool IsDrawerOpen
        {
            get => _isDrawerOpen;
            set
            {
                if (SetField(ref _isDrawerOpen, value))
                    RefreshHandleSummary();
            }
        }

        private string _handleSummaryText = "▼ 시간표";
        public string HandleSummaryText
        {
            get => _handleSummaryText;
            private set => SetField(ref _handleSummaryText, value);
        }

        private string _todayHeaderText = "오늘 시간표";
        public string TodayHeaderText
        {
            get => _todayHeaderText;
            private set => SetField(ref _todayHeaderText, value);
        }

        private string _currentTimeRangeText = "";
        public string CurrentTimeRangeText
        {
            get => _currentTimeRangeText;
            private set => SetField(ref _currentTimeRangeText, value);
        }

        private string _currentTitleText = "진행 중인 일정 없음";
        public string CurrentTitleText
        {
            get => _currentTitleText;
            private set => SetField(ref _currentTitleText, value);
        }

        private string _currentMemoText = "";
        public string CurrentMemoText
        {
            get => _currentMemoText;
            private set
            {
                if (SetField(ref _currentMemoText, value))
                    OnPropertyChanged(nameof(HasCurrentMemo));
            }
        }

        public bool HasCurrentMemo => !string.IsNullOrWhiteSpace(CurrentMemoText);

        private string _currentRemainingText = "";
        public string CurrentRemainingText
        {
            get => _currentRemainingText;
            private set => SetField(ref _currentRemainingText, value);
        }

        private double _remainingRatio;
        public double RemainingRatio
        {
            get => _remainingRatio;
            private set => SetField(ref _remainingRatio, value);
        }

        private Brush? _currentBarBrush;
        public Brush? CurrentBarBrush
        {
            get => _currentBarBrush;
            private set => SetField(ref _currentBarBrush, value);
        }

        private string _barOverlayText = "등록된 시간표가 없습니다";
        public string BarOverlayText
        {
            get => _barOverlayText;
            private set => SetField(ref _barOverlayText, value);
        }

        private bool _hasGapStrip;
        public bool HasGapStrip
        {
            get => _hasGapStrip;
            private set => SetField(ref _hasGapStrip, value);
        }

        private string _gapStripText = "";
        public string GapStripText
        {
            get => _gapStripText;
            private set => SetField(ref _gapStripText, value);
        }

        private bool _hasNext;
        public bool HasNext
        {
            get => _hasNext;
            private set => SetField(ref _hasNext, value);
        }

        private string _nextScheduleText = "";
        public string NextScheduleText
        {
            get => _nextScheduleText;
            private set => SetField(ref _nextScheduleText, value);
        }

        private string _nextSubText = "";
        public string NextSubText
        {
            get => _nextSubText;
            private set => SetField(ref _nextSubText, value);
        }

        private string _collapsedHint = "";

        public TimetableDrawerViewModel(TimetableService service)
        {
            _service = service;
        }

        public static Brush? ResolveColorBrush(string colorKey)
        {
            if (string.IsNullOrWhiteSpace(colorKey) || colorKey.Equals("auto", StringComparison.OrdinalIgnoreCase))
                return null;
            return BlockPalette.TryGetValue(colorKey, out var brush) ? brush : null;
        }

        // DB에서 전체 시간표 재로드 (앱 시작 및 추가/수정/삭제 직후 호출)
        public void ReloadFromDb()
        {
            _cachedBlocks = _service.GetAllBlocks();
            Refresh(DateTime.Now);
        }

        // 무상태 실시간 계산 (타이머 / 절전 복귀 / 시간 변경 시 호출)
        public void Refresh(DateTime now)
        {
            int todayIdx = TimetableBlock.ToTimetableDay(now.DayOfWeek);
            string todayName = DayFullNames[todayIdx];

            var snap = _service.GetCurrentSnapshot(now, _cachedBlocks);

            switch (snap.Mode)
            {
                case TimetableStateMode.Empty:
                    TodayHeaderText = $"{todayName} · 시간표 비어 있음";
                    CurrentTimeRangeText = "";
                    CurrentTitleText = "시간표를 등록해 보세요";
                    CurrentMemoText = "";
                    CurrentRemainingText = "";
                    CurrentBarBrush = null;
                    RemainingRatio = 0.0;
                    BarOverlayText = "등록된 시간표가 없습니다";
                    HasGapStrip = false;
                    GapStripText = "";
                    HasNext = false;
                    NextScheduleText = "";
                    NextSubText = "";
                    _collapsedHint = "";
                    _lastActiveKey = null;
                    break;

                case TimetableStateMode.Active when snap.Current != null:
                    {
                        var cur = snap.Current;
                        int remMinCeil = Math.Max(1, (int)Math.Ceiling(snap.RemainingMinutes));

                        TodayHeaderText = $"{todayName} · 진행 중";
                        CurrentTimeRangeText = $"{TimetableService.FormatTime(cur.LogicalStartMin)}~{TimetableService.FormatTime(cur.LogicalEndMin)}";
                        CurrentTitleText = cur.Title;
                        CurrentMemoText = cur.Memo;
                        CurrentRemainingText = $"-{FormatShortDuration(remMinCeil)}";
                        CurrentBarBrush = ResolveColorBrush(cur.ColorKey);
                        RemainingRatio = snap.RemainingRatio;
                        BarOverlayText = "";

                        // 직후 갭(쉬는 시간 / 여유 시간) — 0분(연강)이면 아예 숨김
                        if (snap.Next != null && snap.GapAfterCurrentMinutes > 0)
                        {
                            HasGapStrip = true;
                            GapStripText = snap.GapAfterCurrentMinutes <= 30
                                ? $"쉬는 시간 {snap.GapAfterCurrentMinutes}분"
                                : $"여유 시간 {FormatKoreanDuration(snap.GapAfterCurrentMinutes)}";
                        }
                        else
                        {
                            HasGapStrip = false;
                            GapStripText = "";
                        }

                        ApplyNextInfo(snap.Next, todayIdx, isActiveNow: true, snap.GapAfterCurrentMinutes, 0);
                        _collapsedHint = $" · {cur.Title} (-{FormatShortDuration(remMinCeil)})";

                        // 새 일정 시작(또는 앱 실행 직후 진행 중 진입) 감지 -> 파도 리필 발동
                        string activeKey = $"{cur.PrimaryId}:{cur.StartDayOfWeek}:{cur.LogicalStartMin}";
                        if (!_hasInitialized || _lastActiveKey != activeKey)
                        {
                            _lastActiveKey = activeKey;
                            WaveRefillRequested?.Invoke(snap.RemainingRatio);
                        }
                        break;
                    }

                case TimetableStateMode.Break:
                case TimetableStateMode.Free:
                    {
                        bool isBreak = snap.Mode == TimetableStateMode.Break;
                        int waitMin = Math.Max(1, (int)Math.Ceiling(snap.MinutesUntilNext));

                        TodayHeaderText = isBreak ? $"{todayName} · 쉬는 시간" : $"{todayName} · 여유 시간";
                        CurrentTimeRangeText = "";
                        CurrentTitleText = isBreak ? "잠깐 쉬는 시간" : "진행 중인 일정 없음";
                        CurrentMemoText = "";
                        CurrentRemainingText = "";
                        CurrentBarBrush = null;
                        RemainingRatio = 0.0;
                        BarOverlayText = isBreak
                            ? $"쉬는 시간 · {FormatKoreanDuration(waitMin)} 뒤 시작"
                            : $"여유 시간 · {FormatKoreanDuration(waitMin)} 뒤 시작";

                        HasGapStrip = false;
                        GapStripText = "";

                        ApplyNextInfo(snap.Next, todayIdx, isActiveNow: false, 0, waitMin);
                        _collapsedHint = isBreak ? $" · 쉬는 시간 ({FormatShortDuration(waitMin)})" : " · 여유 시간";
                        _lastActiveKey = null;
                        break;
                    }
            }

            _hasInitialized = true;
            RefreshHandleSummary();
        }

        private void ApplyNextInfo(
            LogicalScheduleInfo? next, int todayIdx, bool isActiveNow, int gapAfterCurMin, int waitMin)
        {
            if (next == null)
            {
                HasNext = false;
                NextScheduleText = "";
                NextSubText = "";
                return;
            }

            HasNext = true;
            string dayPrefix = next.StartDayOfWeek == todayIdx ? "" : $"{DayShortNames[next.StartDayOfWeek]} ";
            string timeRange = $"{TimetableService.FormatTime(next.LogicalStartMin)}~{TimetableService.FormatTime(next.LogicalEndMin)}";
            NextScheduleText = $"{dayPrefix}{timeRange}  {next.Title}";

            if (isActiveNow)
                NextSubText = gapAfterCurMin == 0 ? "바로 이어짐" : "";
            else
                NextSubText = $"{FormatShortDuration(waitMin)} 후";
        }

        private void RefreshHandleSummary()
        {
            HandleSummaryText = IsDrawerOpen
                ? "▲ 시간표 접기"
                : $"▼ 시간표{_collapsedHint}";
        }

        private static string FormatShortDuration(int totalMin)
        {
            if (totalMin < 60) return $"{totalMin}m";
            int days = totalMin / 1440;
            int hours = (totalMin % 1440) / 60;
            int mins = totalMin % 60;

            if (days > 0) return hours > 0 ? $"{days}d {hours}h" : $"{days}d";
            return mins > 0 ? $"{hours}h {mins}m" : $"{hours}h";
        }

        private static string FormatKoreanDuration(int totalMin)
        {
            if (totalMin < 60) return $"{totalMin}분";
            int days = totalMin / 1440;
            int hours = (totalMin % 1440) / 60;
            int mins = totalMin % 60;

            if (days > 0) return hours > 0 ? $"{days}일 {hours}시간" : $"{days}일";
            return mins > 0 ? $"{hours}시간 {mins}분" : $"{hours}시간";
        }

        private static SolidColorBrush CreateFrozenBrush(string hex)
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            brush.Freeze();
            return brush;
        }

        private bool SetField<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(name);
            return true;
        }

        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}