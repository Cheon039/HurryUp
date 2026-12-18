using System;

namespace HurryUp.Services
{
    public enum ToastCategory
    {
        NormalSuccess,
        EarlySuccess,
        RetrySuccess,
        Failed
    }

    public sealed class MessagePoolService
    {
        private readonly Random _rng = new();

        private static readonly string[] NormalSuccessPool =
        {
            "완료! 오늘도 계획 하나 제대로 처리했습니다.",
            "깔끔하게 끝냈어요. 다음 일도 이 리듬 그대로!",
            "해냈습니다! 체크하는 손맛이 제일 좋죠.",
            "약속한 시간 안에 완벽 클리어!",
            "미루지 않고 끝낸 것 자체가 실력입니다.",
            "하나씩 지워나가는 중. 아주 좋아요!",
            "기록 완료! 먼 훗날의 나에게 좋은 증거가 남았습니다.",
            "딱 맞춰서 성공! 수고하셨습니다."
        };

        private static readonly string[] EarlySuccessPool =
        {
            "시간을 절반 넘게 남기고 클리어! 여유가 넘치네요.",
            "압도적 속도전! 이 정도면 프로 계획러입니다.",
            "마감 한참 전에 끝내버렸네요. 대단합니다!",
            "시간 관리 레전드 갱신! 남은 시간은 편하게 쉬세요.",
            "여유롭게 조기 완료! 페이스 조절이 완벽합니다.",
            "초고속 처리 완료! 이런 날은 기분이 다르죠."
        };

        private static readonly string[] RetrySuccessPool =
        {
            "포기하지 않고 끝내 해냈습니다! 이게 진짜 실력입니다.",
            "넘어져도 다시 일어난 승리! 재도전 클리어 축하합니다!",
            "끝까지 물고 늘어져서 결국 성공시켰네요. 멋집니다!",
            "실패 기록 옆에 당당히 성공을 새겼습니다!",
            "재도전 완주 성공! 이 집념은 기록으로 남을 가치가 있어요.",
            "두 번 이상 두드려서 결국 열어냈습니다. 리스펙!"
        };

        private static readonly string[] FailedPool =
        {
            "아쉽지만 시간 종료! 실패 탭에서 언제든 재도전할 수 있어요.",
            "이번엔 놓쳤지만 괜찮아요. 기한만 다시 잡으면 됩니다.",
            "0% 도달... 잠깐 숨 돌리고 재도전해 볼까요?",
            "시간이 다 됐어요. 실패 기록도 다음 성공의 발판입니다.",
            "마감 초과! 너무 무리한 기한은 아니었는지 체크해 보세요.",
            "이번 라운드는 실패! 다음 회차에 메달로 만회합시다."
        };

        public string GetRandomMessage(ToastCategory category, int attemptCount = 1)
        {
            string[] pool = category switch
            {
                ToastCategory.EarlySuccess => EarlySuccessPool,
                ToastCategory.RetrySuccess => RetrySuccessPool,
                ToastCategory.Failed => FailedPool,
                _ => NormalSuccessPool
            };

            string msg = pool[_rng.Next(pool.Length)];
            if (category == ToastCategory.RetrySuccess && attemptCount >= 2)
            {
                return $"[{attemptCount}회차 도전 끝 성공!] {msg}";
            }
            return msg;
        }
    }
}