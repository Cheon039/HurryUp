using System;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using HurryUp.Models;
using HurryUp.Services;

namespace HurryUp.ViewModels
{
    public sealed partial class TaskItemViewModel : ObservableObject
    {
        private static readonly Brush BrushSafe = FreezeBrush(0x63, 0xB8, 0x84);    // 초록
        private static readonly Brush BrushNormal = FreezeBrush(0x9D, 0x88, 0xD0);  // 보라
        private static readonly Brush BrushWarning = FreezeBrush(0xF0, 0xBE, 0x45); // 노랑
        private static readonly Brush BrushDanger = FreezeBrush(0xE0, 0x5A, 0x6D);  // 빨강

        private static readonly Brush GoldBg = FreezeBrush(0xF6, 0xC8, 0x4C);
        private static readonly Brush GoldBorder = FreezeBrush(0x94, 0x63, 0x08);
        private static readonly Brush SilverBg = FreezeBrush(0xD8, 0xE0, 0xEB);
        private static readonly Brush SilverBorder = FreezeBrush(0x5A, 0x65, 0x78);
        private static readonly Brush BronzeBg = FreezeBrush(0xDF, 0x93, 0x5F);
        private static readonly Brush BronzeBorder = FreezeBrush(0x7A, 0x42, 0x1D);

        private static readonly Brush[] PostItBgs =
        {
            FreezeBrush(0xFF, 0xE3, 0xE8), // 1순위 긴급 핑크
            FreezeBrush(0xFF, 0xF4, 0xC7), // 2순위 버터 옐로우
            FreezeBrush(0xDD, 0xF7, 0xEC)  // 3순위 소프트 민트
        };

        private static readonly Brush[] PostItAccents =
        {
            FreezeBrush(0x8C, 0x2D, 0x46),
            FreezeBrush(0x7A, 0x5B, 0x14),
            FreezeBrush(0x1F, 0x63, 0x4B)
        };

        public PlanTask Model { get; }

        public long Id => Model.Id;
        public string Title => Model.Title;
        public string Memo => Model.Memo;
        public bool HasMemo => !string.IsNullOrWhiteSpace(Model.Memo);
        public int AttemptCount => Model.AttemptCount;
        public bool IsRetry => Model.AttemptCount >= 2;
        public string AttemptBadgeText => Model.AttemptCount >= 2 ? $"{Model.AttemptCount}회차" : string.Empty;
        public PlanTaskStatus Status => Model.Status;

        // 포스트잇 순위(0,1,2)별 파스텔 색상
        public Brush PostItBackground { get; }
        public Brush PostItAccentBrush { get; }

        // 컬러 픽셀 메달 배지 속성 (완료 탭 전용)
        public bool HasMedal => Model.Status == PlanTaskStatus.Completed;
        public string MedalLabel => TimeEngineService.GetMedalForAttempt(Model.AttemptCount) switch
        {
            MedalType.Gold => "1",
            MedalType.Silver => "2",
            _ => "3"
        };
        public Brush MedalFillBrush => TimeEngineService.GetMedalForAttempt(Model.AttemptCount) switch
        {
            MedalType.Gold => GoldBg,
            MedalType.Silver => SilverBg,
            _ => BronzeBg
        };
        public Brush MedalBorderBrush => TimeEngineService.GetMedalForAttempt(Model.AttemptCount) switch
        {
            MedalType.Gold => GoldBorder,
            MedalType.Silver => SilverBorder,
            _ => BronzeBorder
        };

        [ObservableProperty] private string _remainingTimeText = string.Empty;
        [ObservableProperty] private double _progressPercent;
        [ObservableProperty] private string _progressText = "0.0%";
        [ObservableProperty] private GaugeLevel _gaugeLevel = GaugeLevel.Safe;
        [ObservableProperty] private Brush _gaugeBrush = BrushSafe;
        [ObservableProperty] private bool _canRestore;
        [ObservableProperty] private bool _isCompleting; // 완료 애니메이션 중 취소선 + 회색
        [ObservableProperty] private bool _isFailing;    // 실시간 0% 실패 시 붉은 경고

        public string MemoPreviewTooltip => HasMemo
            ? $"메모 미리보기\n──────────\n{Model.Memo}"
            : "메모 작성";

        public string RetrospectiveTooltip
        {
            get
            {
                string created = TimeEngineService.FormatLocalDateTime(Model.CreatedAt);
                if (Model.Status == PlanTaskStatus.Completed && Model.CompletedAt.HasValue)
                {
                    string completed = TimeEngineService.FormatLocalDateTime(Model.CompletedAt.Value);
                    string early = TimeEngineService.FormatRemaining(Model.EarlyFinishMs ?? 0);
                    string pct = $"{Model.FinishPercent ?? 0.0:0.0}%";
                    string retryNote = Model.AttemptCount >= 2 ? $"\n{Model.AttemptCount}번의 도전 끝에 성공!" : string.Empty;
                    string memoNote = HasMemo ? $"\n\n메모 미리보기\n──────────\n{Model.Memo}" : string.Empty;
                    return $"등록: {created}\n완료: {completed}\n성과: 마감 {early} 전 조기 완료 (잔여 {pct}){retryNote}{memoNote}";
                }

                if (Model.Status == PlanTaskStatus.Failed && Model.FailedAt.HasValue)
                {
                    string failed = TimeEngineService.FormatLocalDateTime(Model.FailedAt.Value);
                    return $"등록: {created}\n마감 실패: {failed}\n도전 회차: {Model.AttemptCount}회차";
                }

                return HasMemo ? $"메모 미리보기\n──────────\n{Model.Memo}" : $"등록: {created}";
            }
        }

        public TaskItemViewModel(PlanTask model, long nowMs, int postItRank = 0)
        {
            Model = model;
            int idx = Math.Clamp(postItRank, 0, PostItBgs.Length - 1);
            PostItBackground = PostItBgs[idx];
            PostItAccentBrush = PostItAccents[idx];
            RefreshTime(nowMs);
        }

        public void RefreshTime(long nowMs)
        {
            if (Model.Status == PlanTaskStatus.Active)
            {
                long remaining = Model.DeadlineAt - nowMs;
                RemainingTimeText = TimeEngineService.FormatRemaining(remaining);
                ProgressPercent = TimeEngineService.CalculateProgressPercent(Model.CreatedAt, Model.DeadlineAt, nowMs);
                ProgressText = $"{ProgressPercent:0.0}%";
                GaugeLevel = TimeEngineService.GetGaugeLevel(ProgressPercent);
                GaugeBrush = GaugeLevel switch
                {
                    GaugeLevel.Safe => BrushSafe,
                    GaugeLevel.Normal => BrushNormal,
                    GaugeLevel.Warning => BrushWarning,
                    _ => BrushDanger
                };
                CanRestore = false;
            }
            else if (Model.Status == PlanTaskStatus.Completed)
            {
                RemainingTimeText = Model.CompletedAt.HasValue
                    ? TimeEngineService.FormatLocalDateTime(Model.CompletedAt.Value)
                    : string.Empty;
                ProgressPercent = Model.FinishPercent ?? 0.0;
                ProgressText = $"{ProgressPercent:0.0}%";
                CanRestore = nowMs < Model.DeadlineAt;
            }
            else
            {
                RemainingTimeText = Model.FailedAt.HasValue
                    ? $"실패 · {TimeEngineService.FormatLocalDateTime(Model.FailedAt.Value)}"
                    : "실패";
                ProgressPercent = 0.0;
                ProgressText = "0.0%";
                CanRestore = false;
            }
        }

        private static Brush FreezeBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}