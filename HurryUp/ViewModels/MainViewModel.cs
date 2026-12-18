using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HurryUp.Data;
using HurryUp.Models;
using HurryUp.Services;

namespace HurryUp.ViewModels
{
    public sealed partial class MainViewModel : ObservableObject, IDisposable
    {
        private const int PageSize = 5;
        private const int MaxTitleLength = 15;

        private readonly TaskRepository _repo = new();
        private readonly TimeEngineService _timeEngine = new();
        private readonly MessagePoolService _messages = new();
        private bool _isHandlingExpiration;
        private bool _isRefreshingFilters;

        public event Action<string>? ToastRequested;
        public event Func<List<long>, Task>? TasksExpiringAsync;
        public event Action? PostItLayoutUpdated;

        public ObservableCollection<TaskItemViewModel> PagedTasks { get; } = new();
        public ObservableCollection<TaskItemViewModel> PostItTasks { get; } = new();
        public ObservableCollection<string> YearOptions { get; } = new();
        public ObservableCollection<string> MonthOptions { get; } = new();

        [ObservableProperty] private PlanTaskStatus _currentTab = PlanTaskStatus.Active;
        [ObservableProperty] private TaskSortOrder _sortOrder = TaskSortOrder.UrgentFirst;
        [ObservableProperty] private int _currentPage = 1;
        [ObservableProperty] private int _totalPages = 1;

        [ObservableProperty] private int _goldCount;
        [ObservableProperty] private int _silverCount;
        [ObservableProperty] private int _bronzeCount;

        [ObservableProperty] private bool _hasUnreadFail;
        [ObservableProperty] private string _offlineFailBanner = string.Empty;
        [ObservableProperty] private bool _hasOfflineFailBanner;

        [ObservableProperty] private string _selectedYear = "전체 연도";
        [ObservableProperty] private string _selectedMonth = "전체 월";

        // 빠른 입력 바
        [ObservableProperty] private string _newTitle = string.Empty;
        [ObservableProperty] private int _newDays = 1;
        [ObservableProperty] private int _newHours = 0;
        [ObservableProperty] private int _newMinutes = 0;

        // 전용 메모 시트
        [ObservableProperty] private bool _isMemoSheetOpen;
        [ObservableProperty] private long _editingMemoTaskId;
        [ObservableProperty] private string _editingMemoTitle = string.Empty;
        [ObservableProperty] private string _editingMemoText = string.Empty;

        public bool IsListVisible => !IsMemoSheetOpen;
        public bool IsActiveTab => CurrentTab == PlanTaskStatus.Active;
        public bool IsCompletedTab => CurrentTab == PlanTaskStatus.Completed;
        public bool IsFailedTab => CurrentTab == PlanTaskStatus.Failed;
        public bool ShowDateFilter => CurrentTab != PlanTaskStatus.Active;
        public string SortButtonText => SortOrder == TaskSortOrder.UrgentFirst ? "정렬: 급한 순" : "정렬: 여유 순";
        public string PageIndicatorText => $"{CurrentPage} / {TotalPages}";

        public MainViewModel()
        {
            InitMonthOptions();

            // 부재 중 마감 초과된 항목 일괄 감지
            var offlineExpired = FindExpiredActiveTasks(TimeEngineService.NowMs());
            foreach (var task in offlineExpired)
                _repo.MarkFailed(task.Id, task.DeadlineAt, isUnread: true);

            if (offlineExpired.Count > 0)
            {
                OfflineFailBanner = $"부재 중 {offlineExpired.Count}개의 계획이 마감되어 실패 탭으로 이동했습니다.";
                HasOfflineFailBanner = true;
            }

            ReloadAll();
            _timeEngine.Start(OnTimerTick);
        }

        partial void OnIsMemoSheetOpenChanged(bool value) => OnPropertyChanged(nameof(IsListVisible));

        private void InitMonthOptions()
        {
            MonthOptions.Clear();
            MonthOptions.Add("전체 월");
            for (int m = 1; m <= 12; m++)
                MonthOptions.Add($"{m}월");
        }

        private List<PlanTask> FindExpiredActiveTasks(long now)
        {
            return _repo.GetByStatus(PlanTaskStatus.Active)
                .Where(t => t.DeadlineAt <= now)
                .ToList();
        }

        private async void OnTimerTick()
        {
            if (_isHandlingExpiration) return;

            long now = TimeEngineService.NowMs();
            var expired = FindExpiredActiveTasks(now);

            if (expired.Count > 0)
            {
                _isHandlingExpiration = true;
                try
                {
                    // 화면의 해당 카드/포스트잇 붉은 경고 + 탈착 애니메이션 먼저 재생
                    var expiredIds = expired.Select(t => t.Id).ToList();
                    if (TasksExpiringAsync != null)
                        await TasksExpiringAsync.Invoke(expiredIds);

                    foreach (var task in expired)
                        _repo.MarkFailed(task.Id, task.DeadlineAt, isUnread: true);

                    ReloadAll();
                    PostItLayoutUpdated?.Invoke();
                    ShowToast(_messages.GetRandomMessage(ToastCategory.Failed));
                }
                finally
                {
                    _isHandlingExpiration = false;
                }
                return;
            }

            foreach (var item in PagedTasks)
                item.RefreshTime(now);
            foreach (var post in PostItTasks)
                post.RefreshTime(now);

            UpdateAdaptiveTickInterval(now);
        }

        private void UpdateAdaptiveTickInterval(long now)
        {
            var actives = _repo.GetByStatus(PlanTaskStatus.Active);
            bool anyImminent = actives.Any(t => (t.DeadlineAt - now) <= TimeSpan.FromMinutes(2).TotalMilliseconds);
            _timeEngine.SetFastTick(anyImminent);
        }

        public void ReloadAll()
        {
            long now = TimeEngineService.NowMs();

            var medals = _repo.GetMedalCounts();
            GoldCount = medals.Gold;
            SilverCount = medals.Silver;
            BronzeCount = medals.Bronze;

            HasUnreadFail = _repo.GetUnreadFailCount() > 0;

            var allActives = _repo.GetByStatus(PlanTaskStatus.Active);
            var top3 = allActives
                .OrderBy(t => t.DeadlineAt)
                .ThenBy(t => t.CreatedAt)
                .Take(3)
                .Select((t, idx) => new TaskItemViewModel(t, now, postItRank: idx))
                .ToList();

            PostItTasks.Clear();
            foreach (var item in top3)
                PostItTasks.Add(item);

            List<PlanTask> tabTasks = CurrentTab == PlanTaskStatus.Active
                ? allActives
                : _repo.GetByStatus(CurrentTab);

            if (CurrentTab != PlanTaskStatus.Active)
            {
                RefreshYearOptions(tabTasks);
                tabTasks = ApplyDateFilter(tabTasks);
            }

            tabTasks = ApplySort(tabTasks);

            TotalPages = Math.Max(1, (int)Math.Ceiling(tabTasks.Count / (double)PageSize));
            if (CurrentPage > TotalPages) CurrentPage = TotalPages;
            if (CurrentPage < 1) CurrentPage = 1;

            var pageSlice = tabTasks
                .Skip((CurrentPage - 1) * PageSize)
                .Take(PageSize)
                .Select(t => new TaskItemViewModel(t, now));

            PagedTasks.Clear();
            foreach (var item in pageSlice)
                PagedTasks.Add(item);

            OnPropertyChanged(nameof(IsActiveTab));
            OnPropertyChanged(nameof(IsCompletedTab));
            OnPropertyChanged(nameof(IsFailedTab));
            OnPropertyChanged(nameof(ShowDateFilter));
            OnPropertyChanged(nameof(SortButtonText));
            OnPropertyChanged(nameof(PageIndicatorText));

            UpdateAdaptiveTickInterval(now);
        }

        private void RefreshYearOptions(List<PlanTask> tasks)
        {
            var newYears = new List<string> { "전체 연도" };
            newYears.AddRange(tasks
                .Select(GetRecordTimestamp)
                .Select(ts => DateTimeOffset.FromUnixTimeMilliseconds(ts).ToLocalTime().Year)
                .Distinct()
                .OrderByDescending(y => y)
                .Select(y => $"{y}년"));

            // 연도 목록에 변화가 없으면 ComboBox를 건드리지 않음 (페이지 리셋 원천 차단)
            if (YearOptions.SequenceEqual(newYears))
                return;

            _isRefreshingFilters = true;
            try
            {
                string prev = SelectedYear;
                YearOptions.Clear();
                foreach (var y in newYears)
                    YearOptions.Add(y);

                SelectedYear = YearOptions.Contains(prev) ? prev : "전체 연도";
            }
            finally
            {
                _isRefreshingFilters = false;
            }
        }

        private List<PlanTask> ApplyDateFilter(List<PlanTask> tasks)
        {
            IEnumerable<PlanTask> query = tasks;
            if (SelectedYear != "전체 연도" && int.TryParse(SelectedYear.Replace("년", ""), out int year))
            {
                query = query.Where(t =>
                    DateTimeOffset.FromUnixTimeMilliseconds(GetRecordTimestamp(t)).ToLocalTime().Year == year);
            }
            if (SelectedMonth != "전체 월" && int.TryParse(SelectedMonth.Replace("월", ""), out int month))
            {
                query = query.Where(t =>
                    DateTimeOffset.FromUnixTimeMilliseconds(GetRecordTimestamp(t)).ToLocalTime().Month == month);
            }
            return query.ToList();
        }

        private List<PlanTask> ApplySort(List<PlanTask> tasks)
        {
            if (CurrentTab == PlanTaskStatus.Active)
            {
                return SortOrder == TaskSortOrder.UrgentFirst
                    ? tasks.OrderBy(t => t.DeadlineAt).ThenBy(t => t.CreatedAt).ToList()
                    : tasks.OrderByDescending(t => t.DeadlineAt).ThenBy(t => t.CreatedAt).ToList();
            }
            return tasks.OrderByDescending(GetRecordTimestamp).ToList();
        }

        private static long GetRecordTimestamp(PlanTask t) => t.Status switch
        {
            PlanTaskStatus.Completed => t.CompletedAt ?? t.CreatedAt,
            PlanTaskStatus.Failed => t.FailedAt ?? t.DeadlineAt,
            _ => t.DeadlineAt
        };

        partial void OnSelectedYearChanged(string value)
        {
            if (_isRefreshingFilters || string.IsNullOrEmpty(value)) return;
            CurrentPage = 1;
            ReloadAll();
        }

        partial void OnSelectedMonthChanged(string value)
        {
            if (_isRefreshingFilters || string.IsNullOrEmpty(value)) return;
            CurrentPage = 1;
            ReloadAll();
        }

        [RelayCommand]
        private void SwitchTab(string tabName)
        {
            if (!Enum.TryParse<PlanTaskStatus>(tabName, out var nextTab)) return;

            IsMemoSheetOpen = false;
            CurrentTab = nextTab;
            CurrentPage = 1;
            SelectedYear = "전체 연도";
            SelectedMonth = "전체 월";

            if (nextTab == PlanTaskStatus.Failed)
            {
                _repo.MarkAllFailuresRead();
                HasOfflineFailBanner = false;
            }

            ReloadAll();
        }

        [RelayCommand]
        private void ToggleSort()
        {
            SortOrder = SortOrder == TaskSortOrder.UrgentFirst
                ? TaskSortOrder.RelaxedFirst
                : TaskSortOrder.UrgentFirst;
            CurrentPage = 1;
            ReloadAll();
        }

        [RelayCommand]
        private void PrevPage()
        {
            if (CurrentPage > 1) { CurrentPage--; ReloadAll(); }
        }

        [RelayCommand]
        private void NextPage()
        {
            if (CurrentPage < TotalPages) { CurrentPage++; ReloadAll(); }
        }

        [RelayCommand]
        private void AddTask()
        {
            string title = (NewTitle ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(title))
            {
                ShowToast("계획 제목을 입력해 주세요.");
                return;
            }
            if (title.Length > MaxTitleLength) title = title[..MaxTitleLength];

            var duration = new TimeSpan(Math.Max(0, NewDays), Math.Max(0, NewHours), Math.Max(0, NewMinutes), 0);
            if (duration.TotalMinutes < 1)
            {
                ShowToast("최소 1분 이상의 시간을 설정해 주세요.");
                return;
            }

            long now = TimeEngineService.NowMs();
            _repo.Insert(new PlanTask
            {
                Title = title,
                Memo = string.Empty,
                CreatedAt = now,
                DeadlineAt = now + (long)duration.TotalMilliseconds,
                Status = PlanTaskStatus.Active,
                AttemptCount = 1
            });

            NewTitle = string.Empty;
            IsMemoSheetOpen = false;
            CurrentTab = PlanTaskStatus.Active;
            ReloadAll();
            PostItLayoutUpdated?.Invoke();
            ShowToast($"'{title}' 계획이 등록되었습니다.");
        }

        [RelayCommand]
        private void OpenMemoSheet(TaskItemViewModel? item)
        {
            if (item == null) return;
            EditingMemoTaskId = item.Id;
            EditingMemoTitle = item.Title;
            EditingMemoText = item.Memo;
            IsMemoSheetOpen = true;
        }

        [RelayCommand]
        private void SaveMemoSheet()
        {
            _repo.UpdateMemo(EditingMemoTaskId, EditingMemoText ?? string.Empty);
            IsMemoSheetOpen = false;
            ReloadAll();
            ShowToast("메모를 저장했습니다.");
        }

        [RelayCommand]
        private void CloseMemoSheet() => IsMemoSheetOpen = false;

        public void ApplyEditedTask(long id, string title, string memo, TimeSpan newRemaining)
        {
            long now = TimeEngineService.NowMs();
            _repo.UpdateDetails(id, title, memo, now + (long)newRemaining.TotalMilliseconds);
            ReloadAll();
            PostItLayoutUpdated?.Invoke();
            ShowToast($"'{title}' 계획을 수정했습니다. (등록 시각 유지)");
        }

        public void CreateRetryTask(TaskItemViewModel failedItem, string title, string memo, TimeSpan duration)
        {
            long now = TimeEngineService.NowMs();
            var retryTask = new PlanTask
            {
                OriginTaskId = failedItem.Model.OriginTaskId ?? failedItem.Model.Id,
                Title = title,
                Memo = memo,
                CreatedAt = now,
                DeadlineAt = now + (long)duration.TotalMilliseconds,
                Status = PlanTaskStatus.Active,
                AttemptCount = failedItem.AttemptCount + 1
            };

            _repo.Insert(retryTask);
            CurrentTab = PlanTaskStatus.Active;
            ReloadAll();
            PostItLayoutUpdated?.Invoke();
            ShowToast($"'{title}' {retryTask.AttemptCount}회차 재도전을 시작합니다!");
        }

        // 애니메이션 완료 후 실제 DB 커밋용 메서드
        public void CommitCompleteTask(TaskItemViewModel item)
        {
            if (item.Status != PlanTaskStatus.Active) return;

            long now = TimeEngineService.NowMs();
            long earlyMs = Math.Max(0, item.Model.DeadlineAt - now);
            double pct = TimeEngineService.CalculateProgressPercent(item.Model.CreatedAt, item.Model.DeadlineAt, now);

            _repo.MarkCompleted(item.Id, now, earlyMs, pct);
            ReloadAll();

            ToastCategory category = item.AttemptCount >= 2
                ? ToastCategory.RetrySuccess
                : pct >= 50.0 ? ToastCategory.EarlySuccess : ToastCategory.NormalSuccess;

            ShowToast(_messages.GetRandomMessage(category, item.AttemptCount));
        }

        public bool CommitRestoreTask(TaskItemViewModel item)
        {
            if (item.Status != PlanTaskStatus.Completed) return false;

            long now = TimeEngineService.NowMs();
            if (now >= item.Model.DeadlineAt)
            {
                ShowToast("마감 기한이 지나 복구할 수 없습니다.");
                return false;
            }

            _repo.RestoreToActive(item.Id);
            ReloadAll();
            ShowToast($"'{item.Title}' 계획을 할 일로 복구했습니다.");
            return true;
        }

        public void CommitDeleteTask(TaskItemViewModel item)
        {
            _repo.Delete(item.Id);
            ReloadAll();
            ShowToast($"'{item.Title}' 기록을 영구 삭제했습니다.");
        }


        [RelayCommand]
        private void DismissOfflineBanner() => HasOfflineFailBanner = false;

        public void ShowToast(string message) => ToastRequested?.Invoke(message);

        public void Dispose() => _timeEngine.Dispose();
    }
}