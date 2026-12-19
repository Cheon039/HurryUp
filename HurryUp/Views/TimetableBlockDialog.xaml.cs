using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using HurryUp.Services;
using HurryUp.ViewModels;

namespace HurryUp.Views
{
    public partial class TimetableBlockDialog : Window
    {
        private readonly TimetableService _service;
        private readonly LogicalScheduleInfo? _editingBlock;
        private bool _isInitializing = true;

        // 신규 등록용 생성자
        public TimetableBlockDialog(TimetableService service, int initialDay, int initialStartMin, int initialEndMin)
        {
            InitializeComponent();
            _service = service;
            _editingBlock = null;

            InitCommonControls();
            TxtDialogTitle.Text = "일정 추가";
            TxtDayHint.Text = "복수 선택 가능";
            BtnDelete.Visibility = Visibility.Collapsed;

            SetCheckedDays(new[] { Math.Clamp(initialDay, 0, 6) });
            SetStartTime(initialStartMin / 60, initialStartMin % 60);
            SetEndTime(initialEndMin == 1440 ? 24 : initialEndMin / 60, initialEndMin == 1440 ? 0 : initialEndMin % 60);
            SelectColor("auto");
            LoadRecentChips();

            _isInitializing = false;
            UpdateDurationPreview();
            Loaded += (_, _) => TxtTitle.Focus();
        }

        // 기존 일정 수정용 생성자 (자정 분할 쌍도 논리 1건으로 통합 편집)
        public TimetableBlockDialog(TimetableService service, LogicalScheduleInfo editingBlock)
        {
            InitializeComponent();
            _service = service;
            _editingBlock = editingBlock;

            InitCommonControls();
            TxtDialogTitle.Text = "일정 수정";
            TxtDayHint.Text = "단일 요일";
            BtnDelete.Visibility = Visibility.Visible;

            TxtTitle.Text = editingBlock.Title;
            TxtMemo.Text = editingBlock.Memo;
            SetCheckedDays(new[] { editingBlock.StartDayOfWeek });
            SetStartTime(editingBlock.LogicalStartMin / 60, editingBlock.LogicalStartMin % 60);
            SetEndTime(editingBlock.LogicalEndMin == 1440 ? 24 : editingBlock.LogicalEndMin / 60,
                       editingBlock.LogicalEndMin == 1440 ? 0 : editingBlock.LogicalEndMin % 60);
            SelectColor(editingBlock.ColorKey);
            LoadRecentChips();

            _isInitializing = false;
            UpdateDurationPreview();
            Loaded += (_, _) =>
            {
                TxtTitle.Focus();
                TxtTitle.SelectAll();
            };
        }

        private void InitCommonControls()
        {
            for (int h = 0; h <= 23; h++) CmbStartHour.Items.Add(h.ToString("D2"));
            for (int h = 0; h <= 24; h++) CmbEndHour.Items.Add(h.ToString("D2"));
            for (int m = 0; m < 60; m += 5)
            {
                string label = m.ToString("D2");
                CmbStartMin.Items.Add(label);
                CmbEndMin.Items.Add(label);
            }
        }

        private void LoadRecentChips()
        {
            var presets = _service.GetRecentPresets(5);
            if (presets.Count == 0)
            {
                RecentChipsSection.Visibility = Visibility.Collapsed;
                return;
            }

            RecentChipsPanel.Children.Clear();
            foreach (var (title, colorKey) in presets)
            {
                var dot = new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(0, 0, 4, 0),
                    BorderThickness = new Thickness(1),
                    Background = TimetableDrawerViewModel.ResolveColorBrush(colorKey)
                                 ?? (TryFindResource("ThemeBtnBg") as Brush ?? Brushes.Gray),
                    BorderBrush = TryFindResource("ThemeInk") as Brush ?? Brushes.Black
                };

                var sp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                sp.Children.Add(dot);
                sp.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center });

                var chip = new Button
                {
                    Content = sp,
                    Margin = new Thickness(0, 0, 5, 4),
                    Padding = new Thickness(6, 2, 7, 2),
                    FontSize = 10,
                    Style = TryFindResource("MiniActionButtonStyle") as Style
                };
                chip.Click += (_, _) =>
                {
                    TxtTitle.Text = title;
                    SelectColor(colorKey);
                    HideError();
                };

                RecentChipsPanel.Children.Add(chip);
            }

            RecentChipsSection.Visibility = Visibility.Visible;
        }

        private void SetCheckedDays(IEnumerable<int> days)
        {
            var set = new HashSet<int>(days);
            foreach (var btn in DayButtonsGrid.Children.OfType<ToggleButton>())
            {
                if (int.TryParse(btn.Tag?.ToString(), out int d))
                    btn.IsChecked = set.Contains(d);
            }
        }

        private List<int> GetSelectedDays()
        {
            var list = new List<int>();
            foreach (var btn in DayButtonsGrid.Children.OfType<ToggleButton>())
            {
                if (btn.IsChecked == true && int.TryParse(btn.Tag?.ToString(), out int d))
                    list.Add(d);
            }
            return list;
        }

        private void DayToggle_Click(object sender, RoutedEventArgs e)
        {
            HideError();
            if (_editingBlock == null) return; // 신규 모드는 다중 토글 허용

            // 수정 모드는 단일 요일 선택 유지
            if (sender is ToggleButton clicked)
            {
                foreach (var btn in DayButtonsGrid.Children.OfType<ToggleButton>())
                    btn.IsChecked = btn == clicked;
            }
        }

        private void SetStartTime(int hour, int minute)
        {
            CmbStartHour.SelectedItem = Math.Clamp(hour, 0, 23).ToString("D2");
            SelectMinuteItem(CmbStartMin, minute);
        }

        private void SetEndTime(int hour, int minute)
        {
            int clampedH = Math.Clamp(hour, 0, 24);
            CmbEndHour.SelectedItem = clampedH.ToString("D2");
            if (clampedH == 24)
            {
                SelectMinuteItem(CmbEndMin, 0);
                CmbEndMin.IsEnabled = false;
            }
            else
            {
                CmbEndMin.IsEnabled = true;
                SelectMinuteItem(CmbEndMin, minute);
            }
        }

        private static void SelectMinuteItem(ComboBox combo, int minute)
        {
            string target = Math.Clamp(minute, 0, 59).ToString("D2");
            if (!combo.Items.Contains(target))
                combo.Items.Add(target);
            combo.SelectedItem = target;
        }

        private int GetStartMin()
        {
            int h = int.TryParse(CmbStartHour.SelectedItem?.ToString(), out int ph) ? ph : 0;
            int m = int.TryParse(CmbStartMin.SelectedItem?.ToString(), out int pm) ? pm : 0;
            return h * 60 + m;
        }

        private int GetEndMin()
        {
            int h = int.TryParse(CmbEndHour.SelectedItem?.ToString(), out int ph) ? ph : 0;
            int m = int.TryParse(CmbEndMin.SelectedItem?.ToString(), out int pm) ? pm : 0;
            return h == 24 ? 1440 : h * 60 + m;
        }

        private void TimeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;

            if (sender == CmbEndHour && int.TryParse(CmbEndHour.SelectedItem?.ToString(), out int eh))
            {
                if (eh == 24)
                {
                    _isInitializing = true;
                    SelectMinuteItem(CmbEndMin, 0);
                    CmbEndMin.IsEnabled = false;
                    _isInitializing = false;
                }
                else
                {
                    CmbEndMin.IsEnabled = true;
                }
            }

            HideError();
            UpdateDurationPreview();
        }

        private void QuickDelta_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn || !int.TryParse(btn.Tag?.ToString(), out int deltaMin)) return;

            int startMin = GetStartMin();
            int rawEnd = GetEndMin();
            int effectiveEnd = (rawEnd == 0 && startMin > 0) ? 1440 : rawEnd;

            int currentDur = effectiveEnd == startMin
                ? 0
                : (effectiveEnd > startMin ? effectiveEnd - startMin : (1440 - startMin) + effectiveEnd);

            int nextDur = Math.Clamp(currentDur + deltaMin, 15, 1435);
            int nextEndRaw = startMin + nextDur;

            _isInitializing = true;
            if (nextEndRaw == 1440)
            {
                SetEndTime(24, 0);
            }
            else
            {
                int wrapped = nextEndRaw % 1440;
                SetEndTime(wrapped / 60, wrapped % 60);
            }
            _isInitializing = false;

            HideError();
            UpdateDurationPreview();
        }

        private void UpdateDurationPreview()
        {
            int startMin = GetStartMin();
            int rawEnd = GetEndMin();

            if (startMin == rawEnd)
            {
                TxtDurationPreview.Text = "시작·종료 동일";
                return;
            }

            int endMin = rawEnd == 0 ? 1440 : rawEnd;
            bool spansMidnight = endMin < startMin;
            int totalMin = spansMidnight ? (1440 - startMin) + endMin : endMin - startMin;

            string durText = totalMin >= 60
                ? (totalMin % 60 == 0 ? $"{totalMin / 60}시간" : $"{totalMin / 60}시간 {totalMin % 60}분")
                : $"{totalMin}분";

            if (totalMin < 15)
                TxtDurationPreview.Text = $"최소 15분 이상 필요 ({durText})";
            else if (spansMidnight)
                TxtDurationPreview.Text = $"익일 종료 · 총 {durText} (자정 분할)";
            else
                TxtDurationPreview.Text = $"총 {durText}";
        }

        private void SelectColor(string colorKey)
        {
            string key = string.IsNullOrWhiteSpace(colorKey) ? "auto" : colorKey;
            foreach (var rb in ColorSwatchPanel.Children.OfType<RadioButton>())
            {
                if (string.Equals(rb.Tag?.ToString(), key, StringComparison.OrdinalIgnoreCase))
                {
                    rb.IsChecked = true;
                    return;
                }
            }
            ColorSwatchPanel.Children.OfType<RadioButton>().First().IsChecked = true;
        }

        private string GetSelectedColorKey()
        {
            var checkedRb = ColorSwatchPanel.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true);
            return checkedRb?.Tag?.ToString() ?? "auto";
        }

        private void TxtTitle_TextChanged(object sender, TextChangedEventArgs e)
        {
            TxtTitleCount.Text = $"{TxtTitle.Text.Length}/8";
            HideError();
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            int startMin = GetStartMin();
            int endMin = GetEndMin();
            string title = TxtTitle.Text;
            string memo = TxtMemo.Text;
            string colorKey = GetSelectedColorKey();

            TimetableSaveResult result;
            if (_editingBlock == null)
            {
                result = _service.AddBlocks(GetSelectedDays(), startMin, endMin, title, memo, colorKey);
            }
            else
            {
                int selectedDay = GetSelectedDays().FirstOrDefault(_editingBlock.StartDayOfWeek);
                result = _service.UpdateBlock(
                    _editingBlock.PrimaryId, _editingBlock.GroupId,
                    selectedDay, startMin, endMin, title, memo, colorKey);
            }

            if (!result.Success)
            {
                ShowError(result.ErrorMessage);
                return;
            }

            DialogResult = true;
            Close();
        }

        private void BtnDelete_Click(object sender, RoutedEventArgs e)
        {
            if (_editingBlock == null) return;
            _service.Delete(_editingBlock.PrimaryId, _editingBlock.GroupId);
            DialogResult = true;
            Close();
        }

        private void ShowError(string msg)
        {
            TxtError.Text = msg;
            ErrorBanner.Visibility = Visibility.Visible;
        }

        private void HideError() => ErrorBanner.Visibility = Visibility.Collapsed;
        private void BtnCancel_Click(object sender, RoutedEventArgs e) { DialogResult = false; Close(); }
        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); }
        private void Window_PreviewKeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) { DialogResult = false; Close(); } }
    }
}