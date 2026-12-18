using System;
using System.Windows.Threading;
using HurryUp.Models;

namespace HurryUp.Services
{
    public sealed class TimeEngineService : IDisposable
    {
        private readonly DispatcherTimer _timer;
        private Action? _onTick;

        public TimeEngineService()
        {
            _timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(15)
            };
            _timer.Tick += (_, _) => _onTick?.Invoke();
        }

        public void Start(Action onTick)
        {
            _onTick = onTick;
            _timer.Start();
        }

        public void SetFastTick(bool fast)
        {
            var desired = fast ? TimeSpan.FromSeconds(1) : TimeSpan.FromSeconds(15);
            if (_timer.Interval != desired)
            {
                _timer.Interval = desired;
            }
        }

        public static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        /// <summary>
        /// 100.0% -> 0.0% 잔여 진행률 계산 (소수점 1자리 반올림)
        /// </summary>
        public static double CalculateProgressPercent(long createdAtMs, long deadlineAtMs, long nowMs)
        {
            long total = deadlineAtMs - createdAtMs;
            if (total <= 0) return 0.0;

            long remaining = deadlineAtMs - nowMs;
            if (remaining <= 0) return 0.0;

            double pct = (double)remaining / total * 100.0;
            return Math.Round(Math.Clamp(pct, 0.0, 100.0), 1);
        }

        /// <summary>
        /// 게이지 4단계 색상 기준: 초록(>60%) -> 보라(30~60%) -> 노랑(10~30%) -> 빨강(<=10%)
        /// </summary>
        public static GaugeLevel GetGaugeLevel(double percent) => percent switch
        {
            > 60.0 => GaugeLevel.Safe,
            > 30.0 => GaugeLevel.Normal,
            > 10.0 => GaugeLevel.Warning,
            _ => GaugeLevel.Danger
        };

        /// <summary>
        /// 확정된 "d h m" 포맷 (1분 미만 임박 시에만 초 단위 노출)
        /// </summary>
        public static string FormatRemaining(long remainingMs)
        {
            if (remainingMs <= 0) return "0m";

            var ts = TimeSpan.FromMilliseconds(remainingMs);
            if (ts.TotalMinutes < 1)
                return $"{Math.Max(1, (int)Math.Ceiling(ts.TotalSeconds))}s";

            if (ts.Days > 0)
                return $"{ts.Days}d {ts.Hours}h {ts.Minutes}m";

            if (ts.Hours > 0)
                return $"{ts.Hours}h {ts.Minutes}m";

            return $"{ts.Minutes}m";
        }

        public static string FormatLocalDateTime(long unixMs)
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(unixMs)
                .ToLocalTime()
                .ToString("yyyy.MM.dd HH:mm");
        }

        public static MedalType GetMedalForAttempt(int attemptCount) => attemptCount switch
        {
            <= 1 => MedalType.Gold,
            2 => MedalType.Silver,
            _ => MedalType.Bronze
        };

        public void Dispose()
        {
            _timer.Stop();
        }
    }
}