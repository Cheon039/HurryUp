using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using HurryUp.Models;
using HurryUp.Services;
using HurryUp.ViewModels;
using HurryUp.Views;
using HurryUp.Data;

namespace HurryUp
{
    public partial class MainWindow : Window
    {
        private const double WingWidth = 170.0;
        private const double BodyWidth = 420.0;

        public static readonly DependencyProperty PostItCornerRadiusProperty =
            DependencyProperty.Register(nameof(PostItCornerRadius), typeof(CornerRadius), typeof(MainWindow),
                new PropertyMetadata(new CornerRadius(0, 6, 6, 0)));

        public CornerRadius PostItCornerRadius
        {
            get => (CornerRadius)GetValue(PostItCornerRadiusProperty);
            set => SetValue(PostItCornerRadiusProperty, value);
        }

        private readonly Win32WindowService _win32 = new();
        private readonly TrayIconService _tray = new();
        private readonly MainViewModel _vm = new();
        private readonly AppSettings _settings;
        private readonly HashSet<long> _animatingIds = new();

        private bool _isLocked;
        private bool _isGhostMode;
        private bool _isPostItLeft;
        private bool _isFlippingPostIt;
        private bool _allowRealClose;

        private Dictionary<long, double> _lastPostItY = new();
        private Storyboard? _toastStoryboard;

        public MainWindow()
        {
            InitializeComponent();
            InitializeTimetableDrawer();
            DataContext = _vm;

            _settings = SettingsService.Load();
            ApplyLoadedSettings();

            _vm.ToastRequested += msg => Dispatcher.Invoke(() => PlayToastAnimation(msg));
            _vm.TasksExpiringAsync += HandleTasksExpiringAsync;
            _vm.PostItLayoutUpdated += () => Dispatcher.InvokeAsync(AnimatePostItReorder, DispatcherPriority.Loaded);

            SourceInitialized += OnWindowSourceInitialized;
            Loaded += (_, _) => _lastPostItY = CapturePostItPositions();

            LocationChanged += (_, _) => SyncTimetableWingLayout();

            SetupTrayEvents();
        }

        private void ApplyLoadedSettings()
        {
            OpacitySlider.Value = Math.Clamp(_settings.Opacity, 0.2, 1.0);
            RootCanvas.Opacity = OpacitySlider.Value;
            Topmost = _settings.Topmost;
            _isLocked = _settings.IsLocked;
            SyncToggleButtonVisuals();

            if (_timetableDrawerVm != null)
            {
                _timetableDrawerVm.IsDrawerOpen = _settings.IsTimetableDrawerOpen;
                Height = _settings.IsTimetableDrawerOpen
                    ? CollapsedWindowHeight + TimetableDrawerDeltaHeight
                    : CollapsedWindowHeight;
            }

            if (_settings.WindowLeft.HasValue && _settings.WindowTop.HasValue)
            {
                Left = _settings.WindowLeft.Value;
                Top = _settings.WindowTop.Value;
            }
            else
            {
                CenterOnPrimaryScreen();
            }
        }

        private void SaveCurrentSettings()
        {
            _settings.Opacity = OpacitySlider.Value;
            _settings.Topmost = Topmost;
            _settings.IsLocked = _isLocked;
            _settings.WindowLeft = Left;
            _settings.WindowTop = Top;
            if (_timetableDrawerVm != null)
                _settings.IsTimetableDrawerOpen = _timetableDrawerVm.IsDrawerOpen;
            SettingsService.Save(_settings);
        }

        private void OnWindowSourceInitialized(object? sender, EventArgs e)
        {
            _win32.Attach(this);
            UpdatePostItDirection(animate: false);
        }

        private void SetupTrayEvents()
        {
            _tray.ShowRequested += () => Dispatcher.Invoke(() =>
            {
                if (_isGhostMode)
                {
                    SetGhostMode(false);
                    _vm.ShowToast("클릭 통과 모드를 해제했습니다.");
                }
                Show();
                Activate();
            });
            _tray.LockToggled += locked => Dispatcher.Invoke(() => SetLockState(locked));
            _tray.GhostToggled += ghost => Dispatcher.Invoke(() => SetGhostMode(ghost));
            _tray.ResetPositionRequested += () => Dispatcher.Invoke(() =>
            {
                CenterOnPrimaryScreen();
                SaveCurrentSettings();
            });
            _tray.ExitRequested += () => Dispatcher.Invoke(() => { _allowRealClose = true; Close(); });
        }

        private void CenterOnPrimaryScreen()
        {
            Rect workArea = SystemParameters.WorkArea;
            Left = workArea.Left + (workArea.Width - Width) / 2.0;
            Top = workArea.Top + (workArea.Height - Height) / 2.0;
            UpdatePostItDirection(animate: false);
        }

        #region 1. 4초 유지 + 페이드 토스트 애니메이션

        private void PlayToastAnimation(string message)
        {
            TxtToast.Text = message;
            _toastStoryboard?.Stop(ToastBorder);

            var opacityAnim = new DoubleAnimationUsingKeyFrames();
            opacityAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            opacityAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200)), new CubicEase { EasingMode = EasingMode.EaseOut }));
            opacityAnim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(4200))));
            opacityAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(4600)), new CubicEase { EasingMode = EasingMode.EaseIn }));

            var slideAnim = new DoubleAnimationUsingKeyFrames();
            slideAnim.KeyFrames.Add(new EasingDoubleKeyFrame(12.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            slideAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200)), new CubicEase { EasingMode = EasingMode.EaseOut }));
            slideAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(4200))));
            slideAnim.KeyFrames.Add(new EasingDoubleKeyFrame(8.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(4600))));

            Storyboard.SetTarget(opacityAnim, ToastBorder);
            Storyboard.SetTargetProperty(opacityAnim, new PropertyPath(OpacityProperty));

            Storyboard.SetTarget(slideAnim, ToastBorder);
            Storyboard.SetTargetProperty(slideAnim, new PropertyPath("(UIElement.RenderTransform).(TranslateTransform.Y)"));

            _toastStoryboard = new Storyboard();
            _toastStoryboard.Children.Add(opacityAnim);
            _toastStoryboard.Children.Add(slideAnim);
            _toastStoryboard.Begin(ToastBorder, isControllable: true);
        }

        #endregion

        #region 2. 포스트잇 2단계 숨김-반전 (드래그 종료 시점 120fps)

        private void UpdatePostItDirection(bool animate = true)
        {
            if (_isFlippingPostIt) return;

            Rect workArea = _win32.GetCurrentMonitorWorkAreaInDips(this);
            double bodyLeft = Left + WingWidth;
            double bodyRight = bodyLeft + BodyWidth;

            double rightSpace = workArea.Right - bodyRight;
            double leftSpace = bodyLeft - workArea.Left;

            if (!_isPostItLeft && rightSpace < WingWidth && leftSpace >= WingWidth)
            {
                if (animate) _ = FlipPostItWithAnimationAsync(toLeft: true);
                else ApplyPostItSideImmediate(left: true);
            }
            else if (_isPostItLeft && leftSpace < WingWidth && rightSpace >= WingWidth)
            {
                if (animate) _ = FlipPostItWithAnimationAsync(toLeft: false);
                else ApplyPostItSideImmediate(left: false);
            }
        }

        private void ApplyPostItSideImmediate(bool left)
        {
            _isPostItLeft = left;
            Grid.SetColumn(PostItWing, left ? 0 : 2);
            PostItWing.Margin = left ? new Thickness(8, 56, 0, 0) : new Thickness(0, 56, 8, 0);
            PostItCornerRadius = left ? new CornerRadius(6, 0, 0, 6) : new CornerRadius(0, 6, 6, 0);
            PostItWingTransform.BeginAnimation(TranslateTransform.XProperty, null);
            PostItWingTransform.X = 0;
        }

        private async Task FlipPostItWithAnimationAsync(bool toLeft)
        {
            _isFlippingPostIt = true;
            try
            {
                double tuckX = toLeft ? -WingWidth : WingWidth;
                var tuckAnim = new DoubleAnimation(0, tuckX, TimeSpan.FromMilliseconds(150))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
                };
                Timeline.SetDesiredFrameRate(tuckAnim, 120);
                await RunAnimationAsync(PostItWingTransform, TranslateTransform.XProperty, tuckAnim);

                _isPostItLeft = toLeft;
                Grid.SetColumn(PostItWing, toLeft ? 0 : 2);
                PostItWing.Margin = toLeft ? new Thickness(8, 56, 0, 0) : new Thickness(0, 56, 8, 0);
                PostItCornerRadius = toLeft ? new CornerRadius(6, 0, 0, 6) : new CornerRadius(0, 6, 6, 0);

                double startX = toLeft ? WingWidth : -WingWidth;
                var popAnim = new DoubleAnimation(startX, 0, TimeSpan.FromMilliseconds(260))
                {
                    EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.25 }
                };
                Timeline.SetDesiredFrameRate(popAnim, 120);
                await RunAnimationAsync(PostItWingTransform, TranslateTransform.XProperty, popAnim);
            }
            finally
            {
                _isFlippingPostIt = false;
            }
        }

        private static Task RunAnimationAsync(Animatable target, DependencyProperty property, AnimationTimeline anim)
        {
            var tcs = new TaskCompletionSource<bool>();
            anim.Completed += (_, _) => tcs.TrySetResult(true);
            target.BeginAnimation(property, anim);
            return tcs.Task;
        }

        #endregion

        #region 3. 카드(완료/복구/실패) & 포스트잇 탈착·FLIP 재배치 애니메이션

        private async void BtnComplete_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.DataContext is not TaskItemViewModel item) return;
            if (!_animatingIds.Add(item.Id)) return;

            try
            {
                _lastPostItY = CapturePostItPositions();
                item.IsCompleting = true;

                var cardBorder = FindVisualParent<Border>(btn, "TaskCardBorder");
                var postItBorder = FindPostItBorderById(item.Id);

                await Task.Delay(140);

                var tasks = new List<Task>();
                if (cardBorder != null)
                    tasks.Add(AnimateCardSlideAsync(cardBorder, toX: 52, durationMs: 380));
                if (postItBorder != null)
                    tasks.Add(AnimatePostItPeelOffAsync(postItBorder, isFailure: false));

                if (tasks.Count > 0) await Task.WhenAll(tasks);

                _vm.CommitCompleteTask(item);
                await Dispatcher.InvokeAsync(AnimatePostItReorder, DispatcherPriority.Loaded);
            }
            finally
            {
                _animatingIds.Remove(item.Id);
            }
        }

        private async void BtnRestore_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.DataContext is not TaskItemViewModel item) return;
            if (!_animatingIds.Add(item.Id)) return;

            try
            {
                _lastPostItY = CapturePostItPositions();
                var cardBorder = FindVisualParent<Border>(btn, "TaskCardBorder");

                if (cardBorder != null)
                    await AnimateCardSlideAsync(cardBorder, toX: -52, durationMs: 340);

                if (_vm.CommitRestoreTask(item))
                    await Dispatcher.InvokeAsync(AnimatePostItReorder, DispatcherPriority.Loaded);
            }
            finally
            {
                _animatingIds.Remove(item.Id);
            }
        }

        private async void BtnDelete_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.DataContext is not TaskItemViewModel item) return;
            await AnimateAndDeleteTaskAsync(item, FindVisualParent<Border>(btn, "TaskCardBorder"));
        }

        private async Task AnimateAndDeleteTaskAsync(TaskItemViewModel item, Border? cardBorder)
        {
            if (!_animatingIds.Add(item.Id)) return;
            try
            {
                _lastPostItY = CapturePostItPositions();
                var postItBorder = FindPostItBorderById(item.Id);

                var tasks = new List<Task>();
                if (cardBorder != null)
                    tasks.Add(AnimateCardFadeAsync(cardBorder, durationMs: 240));
                if (postItBorder != null)
                    tasks.Add(AnimatePostItPeelOffAsync(postItBorder, isFailure: false));

                if (tasks.Count > 0) await Task.WhenAll(tasks);

                _vm.CommitDeleteTask(item);
                await Dispatcher.InvokeAsync(AnimatePostItReorder, DispatcherPriority.Loaded);
            }
            finally
            {
                _animatingIds.Remove(item.Id);
            }
        }

        private async Task HandleTasksExpiringAsync(List<long> expiredIds)
        {
            _lastPostItY = CapturePostItPositions();
            var animTasks = new List<Task>();

            foreach (long id in expiredIds)
            {
                var cardVm = _vm.PagedTasks.FirstOrDefault(t => t.Id == id);
                if (cardVm != null)
                {
                    cardVm.IsFailing = true;
                    var cardBorder = FindTaskCardBorderById(id);
                    if (cardBorder != null)
                        animTasks.Add(AnimateCardFailShakeAsync(cardBorder));
                }

                var postBorder = FindPostItBorderById(id);
                if (postBorder != null)
                    animTasks.Add(AnimatePostItPeelOffAsync(postBorder, isFailure: true));
            }

            if (animTasks.Count > 0)
                await Task.WhenAll(animTasks);
        }

        private static async Task AnimateCardSlideAsync(Border border, double toX, int durationMs)
        {
            var tt = new TranslateTransform(0, 0);
            border.RenderTransform = tt;

            var slide = new DoubleAnimation(0, toX, TimeSpan.FromMilliseconds(durationMs))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            var fade = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(durationMs));

            tt.BeginAnimation(TranslateTransform.XProperty, slide);
            border.BeginAnimation(OpacityProperty, fade);
            await Task.Delay(durationMs + 20);
        }

        private static async Task AnimateCardFadeAsync(Border border, int durationMs)
        {
            var fade = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(durationMs));
            border.BeginAnimation(OpacityProperty, fade);
            await Task.Delay(durationMs + 15);
        }

        private static async Task AnimateCardFailShakeAsync(Border border)
        {
            var tt = new TranslateTransform(0, 0);
            border.RenderTransform = tt;

            var shake = new DoubleAnimationUsingKeyFrames();
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(0))));
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(-6, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(70))));
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(6, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(140))));
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(-5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(210))));
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(280))));
            shake.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(350))));

            tt.BeginAnimation(TranslateTransform.XProperty, shake);
            await Task.Delay(450);

            var fade = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(320));
            border.BeginAnimation(OpacityProperty, fade);
            await Task.Delay(330);
        }

        private async Task AnimatePostItPeelOffAsync(Border postIt, bool isFailure)
        {
            if (isFailure)
            {
                postIt.Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xD4, 0xDB));
                postIt.BorderBrush = new SolidColorBrush(Color.FromRgb(0xD9, 0x42, 0x56));
                await Task.Delay(250);
            }

            var rot = new RotateTransform(0);
            var tr = new TranslateTransform(0, 0);
            var group = new TransformGroup();
            group.Children.Add(rot);
            group.Children.Add(tr);
            postIt.RenderTransform = group;
            postIt.RenderTransformOrigin = new Point(0.5, 0.5);

            var dur = TimeSpan.FromMilliseconds(340);
            double angle = _isPostItLeft ? -14.0 : 14.0;
            double shiftX = _isPostItLeft ? -18.0 : 18.0;

            rot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, angle, dur));
            tr.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, shiftX, dur));
            tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 38.0, dur)
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
            });
            postIt.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, 0.0, dur));

            await Task.Delay(350);
        }

        private Dictionary<long, double> CapturePostItPositions()
        {
            var map = new Dictionary<long, double>();
            foreach (var item in _vm.PostItTasks)
            {
                if (PostItWing.ItemContainerGenerator.ContainerFromItem(item) is FrameworkElement container)
                {
                    try
                    {
                        double y = container.TranslatePoint(new Point(0, 0), PostItWing).Y;
                        map[item.Id] = y;
                    }
                    catch { }
                }
            }
            return map;
        }

        private void AnimatePostItReorder()
        {
            PostItWing.UpdateLayout();
            var newMap = new Dictionary<long, double>();

            foreach (var item in _vm.PostItTasks)
            {
                if (PostItWing.ItemContainerGenerator.ContainerFromItem(item) is not FrameworkElement container)
                    continue;
                if (VisualTreeHelper.GetChildrenCount(container) == 0 ||
                    VisualTreeHelper.GetChild(container, 0) is not Border postIt)
                    continue;

                double newY = container.TranslatePoint(new Point(0, 0), PostItWing).Y;
                newMap[item.Id] = newY;

                var tr = new TranslateTransform(0, 0);
                postIt.RenderTransform = tr;

                if (_lastPostItY.TryGetValue(item.Id, out double oldY))
                {
                    double deltaY = oldY - newY;
                    if (Math.Abs(deltaY) > 1.0)
                    {
                        var slideY = new DoubleAnimation(deltaY, 0, TimeSpan.FromMilliseconds(260))
                        {
                            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                        };
                        tr.BeginAnimation(TranslateTransform.YProperty, slideY);
                    }
                }
                else
                {
                    double fromX = _isPostItLeft ? 130.0 : -130.0;
                    var slideIn = new DoubleAnimation(fromX, 0, TimeSpan.FromMilliseconds(280))
                    {
                        EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.25 }
                    };
                    var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(200));
                    tr.BeginAnimation(TranslateTransform.XProperty, slideIn);
                    postIt.BeginAnimation(OpacityProperty, fadeIn);
                }
            }

            _lastPostItY = newMap;
        }

        private Border? FindPostItBorderById(long id)
        {
            var vm = _vm.PostItTasks.FirstOrDefault(t => t.Id == id);
            if (vm == null) return null;
            if (PostItWing.ItemContainerGenerator.ContainerFromItem(vm) is FrameworkElement container &&
                VisualTreeHelper.GetChildrenCount(container) > 0)
            {
                return VisualTreeHelper.GetChild(container, 0) as Border;
            }
            return null;
        }

        private Border? FindTaskCardBorderById(long id)
        {
            var vm = _vm.PagedTasks.FirstOrDefault(t => t.Id == id);
            if (vm == null) return null;
            if (TaskListControl.ItemContainerGenerator.ContainerFromItem(vm) is FrameworkElement container &&
                VisualTreeHelper.GetChildrenCount(container) > 0)
            {
                return VisualTreeHelper.GetChild(container, 0) as Border;
            }
            return null;
        }

        private static T? FindVisualParent<T>(DependencyObject child, string name) where T : FrameworkElement
        {
            DependencyObject? current = VisualTreeHelper.GetParent(child);
            while (current != null)
            {
                if (current is T typed && typed.Name == name)
                    return typed;
                current = VisualTreeHelper.GetParent(current);
            }
            return null;
        }

        #endregion

        #region 4. 창 조작 · 테마 · 다이얼로그 핸들러

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!_isLocked && e.ButtonState == MouseButtonState.Pressed)
            {
                double prevLeft = Left;
                double prevTop = Top;

                DragMove();
                SaveCurrentSettings();

                if (Math.Abs(Left - prevLeft) > 0.5 || Math.Abs(Top - prevTop) > 0.5)
                {
                    if (_timetableWing != null)
                        _savedLeftBeforeNudge = null; // 사용자가 직접 옮겼으면 닫을 때 원위치 복귀 해제
                    else
                        UpdatePostItDirection(animate: true);
                }
            }
        }

        private void BtnTheme_Click(object sender, RoutedEventArgs e) => ThemePopup.IsOpen = !ThemePopup.IsOpen;

        private void SelectTheme_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string name && Enum.TryParse<AppThemeColor>(name, out var color))
            {
                ThemeService.ApplyTheme(color);
                _settings.Theme = color;
                SaveCurrentSettings();
                _timetableWing?.RefreshGrid();
                ThemePopup.IsOpen = false;
            }
        }

        private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (RootCanvas == null) return;
            RootCanvas.Opacity = e.NewValue;
            _timetableWing?.SetWingOpacity(e.NewValue);
            if (sender is Slider s)
                s.ToolTip = $"투명도 {(int)Math.Round(e.NewValue * 100)}%";
            if (IsLoaded) SaveCurrentSettings();

        }

        private void BtnPin_Click(object sender, RoutedEventArgs e)
        {
            Topmost = !Topmost;
            if (!Topmost && _isGhostMode)
            {
                _isGhostMode = false;
                _win32.SetClickThrough(false);
            }
            if (_timetableWing != null) _timetableWing.Topmost = Topmost;
            SyncToggleButtonVisuals();
            SaveCurrentSettings();
        }

        private void BtnLock_Click(object sender, RoutedEventArgs e) => SetLockState(!_isLocked);
        private void BtnGhost_Click(object sender, RoutedEventArgs e) => SetGhostMode(!_isGhostMode);
        private void BtnHide_Click(object sender, RoutedEventArgs e) { CloseTimetableWing(); Hide(); }

        private void SetLockState(bool locked, bool save = true)
        {
            _isLocked = locked;
            SyncToggleButtonVisuals();
            if (save) SaveCurrentSettings();
        }

        private void SetGhostMode(bool enable)
        {
            if (enable && !Topmost)
            {
                _vm.ShowToast("항상 위 고정이 켜져 있을 때만 클릭 통과를 사용할 수 있습니다.");
                SyncToggleButtonVisuals();
                return;
            }

            bool changed = _isGhostMode != enable;
            _isGhostMode = enable;
            _win32.SetClickThrough(enable);
            if (enable) CloseTimetableWing();
            SyncToggleButtonVisuals();

            if (changed && enable)
            {
                _vm.ShowToast("클릭 통과 ON · 해제하려면 트레이 아이콘을 더블클릭하세요.");
            }
        }

        private void SyncToggleButtonVisuals()
        {
            TxtAppTitle.Text = _isGhostMode ? "트레이 더블클릭 해제" : "HURRY UP!";
            TxtAppTitle.FontSize = _isGhostMode ? 12 : 14;

            BtnPin.Content = Topmost ? "📌" : "📍";
            BtnPin.Tag = Topmost ? "True" : "False";
            BtnPin.ToolTip = Topmost
                ? "항상 위 고정: 켜짐 (다른 창 위에 계속 표시)"
                : "항상 위 고정: 꺼짐 (일반 창처럼 뒤로 숨김)";

            BtnLock.Content = _isLocked ? "🔒" : "🔓";
            BtnLock.Tag = _isLocked ? "True" : "False";
            BtnLock.ToolTip = _isLocked
                ? "위치 잠금: 켜짐 (드래그 이동 차단)"
                : "위치 잠금: 해제";

            BtnGhost.IsEnabled = Topmost;
            BtnGhost.Tag = _isGhostMode ? "True" : "False";
            BtnGhost.ToolTip = !Topmost
                ? "클릭 통과: 항상 위 고정을 켜야 사용할 수 있습니다"
                : _isGhostMode
                    ? "클릭 통과: 켜짐 (트레이 아이콘 더블클릭으로 해제)"
                    : "클릭 통과: 꺼짐 (트레이 더블클릭으로 해제)";

            _tray.SyncState(_isLocked, _isGhostMode, Topmost);
        }

        private static TaskItemViewModel? GetTaskFromMenuItem(object sender)
        {
            if (sender is MenuItem mi && mi.Parent is ContextMenu cm && cm.PlacementTarget is FrameworkElement fe)
                return fe.DataContext as TaskItemViewModel;
            return null;
        }

        private void MenuEditTask_Click(object sender, RoutedEventArgs e)
        {
            var task = GetTaskFromMenuItem(sender);
            if (task == null || task.Status != PlanTaskStatus.Active)
            {
                _vm.ShowToast("진행 중인 계획만 수정할 수 있습니다.");
                return;
            }

            long remainMs = Math.Max(60_000, task.Model.DeadlineAt - TimeEngineService.NowMs());
            var dialog = new TaskEditDialog(
                "계획 수정", "저장",
                task.Title, task.Memo,
                TimeSpan.FromMilliseconds(remainMs),
                isEditMode: true)
            { Owner = this };

            if (dialog.ShowDialog() == true)
            {
                _lastPostItY = CapturePostItPositions();
                _vm.ApplyEditedTask(task.Id, dialog.ResultTitle, dialog.ResultMemo, dialog.ResultDuration);
            }
        }

        private void MenuOpenMemo_Click(object sender, RoutedEventArgs e)
        {
            var task = GetTaskFromMenuItem(sender);
            if (task != null) _vm.OpenMemoSheetCommand.Execute(task);
        }

        private async void MenuDeleteTask_Click(object sender, RoutedEventArgs e)
        {
            var task = GetTaskFromMenuItem(sender);
            if (task != null)
                await AnimateAndDeleteTaskAsync(task, FindTaskCardBorderById(task.Id));
        }

        private void BtnRetry_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || btn.DataContext is not TaskItemViewModel failedTask) return;

            var dialog = new TaskEditDialog(
                $"{failedTask.AttemptCount + 1}회차 재도전", "재도전",
                failedTask.Title, failedTask.Memo,
                TimeSpan.FromDays(1),
                isEditMode: false)
            { Owner = this };

            if (dialog.ShowDialog() == true)
            {
                _lastPostItY = CapturePostItPositions();
                _vm.CreateRetryTask(failedTask, dialog.ResultTitle, dialog.ResultMemo, dialog.ResultDuration);
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_allowRealClose)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            SaveCurrentSettings();
            base.OnClosing(e);
        }

        protected override void OnClosed(EventArgs e)
        {
            _vm.Dispose();
            _tray.Dispose();
            base.OnClosed(e);
        }

        #endregion

        #region 3~4단계: 하단 실시간 시간표 드로어 & 7일 시간표 윙

        private const double CollapsedWindowHeight = 664;
        private const double TimetableDrawerDeltaHeight = 144; // 138(높이) + 6(상단 여백)

        private TimetableService? _timetableService;
        private ViewModels.TimetableDrawerViewModel? _timetableDrawerVm;
        private System.Windows.Threading.DispatcherTimer? _timetableTimer;

        private TimetableWingWindow? _timetableWing;
        private bool _isTimetableWingOnLeft;
        private double? _savedLeftBeforeNudge;

        private void InitializeTimetableDrawer()
        {
            var repo = new TimetableRepository();
            _timetableService = new TimetableService(repo);
            _timetableDrawerVm = new ViewModels.TimetableDrawerViewModel(_timetableService);

            _timetableDrawerVm.WaveRefillRequested += ratio =>
            {
                Dispatcher.BeginInvoke(() => TimetableWaveBar.PlayWaveRefill(ratio));
            };

            TimetableSection.DataContext = _timetableDrawerVm;
            _timetableDrawerVm.ReloadFromDb();

            _timetableTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _timetableTimer.Tick += (_, _) => _timetableDrawerVm.Refresh(DateTime.Now);
            _timetableTimer.Start();

            Microsoft.Win32.SystemEvents.PowerModeChanged += OnSystemPowerModeChanged;
            Microsoft.Win32.SystemEvents.TimeChanged += OnSystemTimeChanged;
            Closed += OnMainWindowClosedForTimetable;
        }

        private void OnSystemPowerModeChanged(object? sender, Microsoft.Win32.PowerModeChangedEventArgs e)
        {
            if (e.Mode == Microsoft.Win32.PowerModes.Resume)
            {
                Dispatcher.BeginInvoke(() => _timetableDrawerVm?.Refresh(DateTime.Now));
            }
        }

        private void OnSystemTimeChanged(object? sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(() => _timetableDrawerVm?.Refresh(DateTime.Now));
        }

        private void OnMainWindowClosedForTimetable(object? sender, EventArgs e)
        {
            CloseTimetableWing();
            _timetableTimer?.Stop();
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged;
            Microsoft.Win32.SystemEvents.TimeChanged -= OnSystemTimeChanged;
        }

        private void BtnToggleTimetableDrawer_Click(object sender, RoutedEventArgs e)
        {
            if (_timetableDrawerVm == null) return;

            bool open = !_timetableDrawerVm.IsDrawerOpen;
            _timetableDrawerVm.IsDrawerOpen = open;
            Height = open ? CollapsedWindowHeight + TimetableDrawerDeltaHeight : CollapsedWindowHeight;
            SyncTimetableWingLayout();
            SaveCurrentSettings();
        }

        private void BtnOpenTimetableWing_Click(object sender, RoutedEventArgs e)
        {
            if (_timetableService == null) return;

            // 이미 열려 있으면 토글로 닫기
            if (_timetableWing != null)
            {
                CloseTimetableWing();
                return;
            }

            // 1) 모니터 여유 공간 계산 + Auto-Nudge
            Rect workArea = _win32.GetCurrentMonitorWorkAreaInDips(this);
            double wingW = TimetableWingWindow.WingPanelWidth;
            double bodyLeft = Left + WingWidth;
            double bodyRight = bodyLeft + BodyWidth;
            double rightSpace = workArea.Right - bodyRight;
            double leftSpace = bodyLeft - workArea.Left;

            _savedLeftBeforeNudge = null;

            if (rightSpace >= wingW - 2)
            {
                _isTimetableWingOnLeft = false;
            }
            else if (leftSpace >= wingW - 2)
            {
                _isTimetableWingOnLeft = true;
            }
            else
            {
                // 양쪽 다 좁으면 더 넓은 쪽으로 펼치되, 본체를 화면 안쪽으로 살짝 밀어(Auto-Nudge) 짤림 방지
                _savedLeftBeforeNudge = Left;
                _isTimetableWingOnLeft = leftSpace > rightSpace;

                if (!_isTimetableWingOnLeft)
                {
                    double overflow = (bodyRight + wingW - 2) - workArea.Right;
                    double minAllowedLeft = workArea.Left - WingWidth;
                    Left = Math.Max(minAllowedLeft, Left - overflow);
                }
                else
                {
                    double overflow = workArea.Left - (bodyLeft - wingW + 2);
                    double maxAllowedLeft = workArea.Right - WingWidth - BodyWidth;
                    Left = Math.Min(maxAllowedLeft, Left + overflow);
                }
            }

            // 2) 포스트잇 스왑 (충돌 방지를 위해 윙이 열린 동안 포스트잇 숨김)
            PostItWing.Visibility = Visibility.Collapsed;

            // 3) 7일 시간표 윙 생성 및 부착
            _timetableWing = new TimetableWingWindow(_timetableService)
            {
                Owner = this,
                Topmost = Topmost
            };
            _timetableWing.SetWingOpacity(RootCanvas.Opacity);
            _timetableWing.TimetableChanged += () => _timetableDrawerVm?.ReloadFromDb();
            _timetableWing.Closed += OnTimetableWingClosed;

            SyncTimetableWingLayout();
            _timetableWing.Show();
        }

        private void SyncTimetableWingLayout()
        {
            if (_timetableWing == null) return;

            double bodyLeft = Left + WingWidth;
            double bodyRight = bodyLeft + BodyWidth;

            _timetableWing.Left = _isTimetableWingOnLeft
                ? bodyLeft - TimetableWingWindow.WingPanelWidth + 2
                : bodyRight - 2;
            _timetableWing.Top = Top + 10;
            _timetableWing.Height = Math.Max(400, Height - 20);
        }

        private void CloseTimetableWing()
        {
            if (_timetableWing == null) return;
            var wing = _timetableWing;
            _timetableWing = null;
            wing.Close();
        }

        private void OnTimetableWingClosed(object? sender, EventArgs e)
        {
            _timetableWing = null;

            // Auto-Nudge로 밀렸던 위치가 있고 사용자가 직접 안 옮겼다면 원래 자리로 복귀
            if (_savedLeftBeforeNudge.HasValue)
            {
                Left = _savedLeftBeforeNudge.Value;
                _savedLeftBeforeNudge = null;
            }

            PostItWing.Visibility = Visibility.Visible;
            UpdatePostItDirection(animate: false);
        }

        #endregion
    }
}