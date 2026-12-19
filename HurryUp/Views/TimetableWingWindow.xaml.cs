using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using HurryUp.Models;
using HurryUp.Services;
using HurryUp.ViewModels;

namespace HurryUp.Views
{
    public partial class TimetableWingWindow : Window
    {
        public const double WingPanelWidth = 556.0;
        private const double HourHeight = 44.0;              // 1시간 = 44px (24시간 = 1056px)
        private const double PixelsPerMinute = HourHeight / 60.0;

        private static readonly string[] DayLabels = { "월", "화", "수", "목", "금", "토", "일" };

        private readonly TimetableService _service;
        private readonly Border[] _dayHeaderBorders = new Border[7];
        private readonly TextBlock[] _dayHeaderTexts = new TextBlock[7];
        private readonly Grid[] _dayBlockLayers = new Grid[7];
        private readonly Border[] _dayColumnBg = new Border[7];
        private readonly Border[] _hourCellBorders = new Border[24];
        private readonly TextBlock[] _hourCellTexts = new TextBlock[24];
        private readonly DispatcherTimer _nowLineTimer;

        private List<TimetableBlock> _allBlocks = new();
        private Grid? _currentTimeIndicator;

        public event Action? TimetableChanged;

        public TimetableWingWindow(TimetableService service)
        {
            InitializeComponent();
            _service = service;

            BuildStaticGridSkeleton();
            RefreshGrid();

            Loaded += (_, _) => ScrollToInitialHour();

            // 현재 시각선 30초마다 갱신
            _nowLineTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            _nowLineTimer.Tick += (_, _) => UpdateTodayAndNowLine();
            _nowLineTimer.Start();
            Closed += (_, _) => _nowLineTimer.Stop();
        }

        public void SetWingOpacity(double opacity)
        {
            WingRoot.Opacity = Math.Clamp(opacity, 0.2, 1.0);
        }

        private void BuildStaticGridSkeleton()
        {
            var gridLineBrush = new SolidColorBrush(Color.FromRgb(0xEA, 0xE6, 0xF0));
            gridLineBrush.Freeze();

            var hoverBgBrush = new SolidColorBrush(Color.FromArgb(0x22, 0x7A, 0x6A, 0x99));
            hoverBgBrush.Freeze();

            // 1) 요일 헤더 7개 생성
            for (int d = 0; d < 7; d++)
            {
                var txt = new TextBlock
                {
                    Text = DayLabels[d],
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontFamily = TryFindResource("PixelFontSmall") as FontFamily,
                    FontSize = 11,
                    FontWeight = FontWeights.Bold
                };

                var hdr = new Border
                {
                    Margin = new Thickness(1, 0, 1, 0),
                    CornerRadius = new CornerRadius(4),
                    BorderThickness = new Thickness(1.5),
                    Child = txt
                };
                hdr.SetResourceReference(Border.BorderBrushProperty, "ThemeInk");

                Grid.SetColumn(hdr, d + 1);
                DayHeaderGrid.Children.Add(hdr);

                _dayHeaderBorders[d] = hdr;
                _dayHeaderTexts[d] = txt;
            }

            // 2) 좌측 00~23 시간 눈금
            var hourStack = new StackPanel();
            for (int h = 0; h < 24; h++)
            {
                var hourTxt = new TextBlock
                {
                    Text = $"{h:D2}",
                    FontFamily = TryFindResource("PixelFontSmall") as FontFamily,
                    FontSize = 10,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                hourTxt.SetResourceReference(TextBlock.ForegroundProperty, "ThemeTextMuted");

                var cell = new Border
                {
                    Height = HourHeight,
                    Background = Brushes.Transparent,
                    BorderBrush = gridLineBrush,
                    BorderThickness = new Thickness(0, 0, 1, 1),
                    Child = hourTxt
                };

                _hourCellBorders[h] = cell;
                _hourCellTexts[h] = hourTxt;
                hourStack.Children.Add(cell);
            }
            Grid.SetColumn(hourStack, 0);
            TimelineGrid.Children.Add(hourStack);

            // 3) 7일 × 24시간 클릭 가능 셀 + 블록 오버레이 레이어
            for (int d = 0; d < 7; d++)
            {
                int dayIndex = d;

                // 오늘 요일 강조용 컬럼 배경
                var colBg = new Border { Background = Brushes.Transparent, IsHitTestVisible = false };
                Grid.SetColumn(colBg, d + 1);
                TimelineGrid.Children.Add(colBg);
                _dayColumnBg[d] = colBg;

                // 클릭 가능한 24개 빈 시간 셀
                var cellStack = new StackPanel();
                for (int h = 0; h < 24; h++)
                {
                    int hourIndex = h;
                    var slot = new Border
                    {
                        Height = HourHeight,
                        Background = Brushes.Transparent,
                        BorderBrush = gridLineBrush,
                        BorderThickness = new Thickness(0, 0, 1, 1),
                        Cursor = Cursors.Hand
                    };

                    slot.MouseEnter += (_, _) => slot.Background = hoverBgBrush;
                    slot.MouseLeave += (_, _) => slot.Background = Brushes.Transparent;
                    slot.MouseLeftButtonUp += (_, _) => OpenAddDialog(dayIndex, hourIndex * 60, Math.Min(1440, (hourIndex + 1) * 60));

                    cellStack.Children.Add(slot);
                }
                Grid.SetColumn(cellStack, d + 1);
                TimelineGrid.Children.Add(cellStack);

                // 실제 일정 블록이 얹히는 레이어
                var overlay = new Grid();
                Grid.SetColumn(overlay, d + 1);
                TimelineGrid.Children.Add(overlay);
                _dayBlockLayers[d] = overlay;
            }
        }

        public void RefreshGrid()
        {
            _allBlocks = _service.GetAllBlocks();

            for (int d = 0; d < 7; d++)
                _dayBlockLayers[d].Children.Clear();

            var darkTextBrush = new SolidColorBrush(Color.FromRgb(0x2B, 0x22, 0x33));
            darkTextBrush.Freeze();

            foreach (var block in _allBlocks)
            {
                if (block.DayOfWeek is < 0 or > 6) continue;

                double topPx = block.StartMin * PixelsPerMinute;
                double heightPx = Math.Max(14.0, block.DurationMin * PixelsPerMinute - 2.0);
                bool isAuto = string.IsNullOrWhiteSpace(block.ColorKey) ||
                              block.ColorKey.Equals("auto", StringComparison.OrdinalIgnoreCase);

                var logical = _service.ResolveLogicalBlock(block, _allBlocks);
                string tooltipTime = logical.SpansMidnight
                    ? $"{DayLabels[logical.StartDayOfWeek]} {TimetableService.FormatTime(logical.LogicalStartMin)}~익일 {TimetableService.FormatTime(logical.LogicalEndMin)}"
                    : $"{DayLabels[logical.StartDayOfWeek]} {TimetableService.FormatTime(logical.LogicalStartMin)}~{TimetableService.FormatTime(logical.LogicalEndMin)}";
                string tooltipText = string.IsNullOrWhiteSpace(logical.Memo)
                    ? $"{logical.Title}\n{tooltipTime}"
                    : $"{logical.Title}\n{tooltipTime}\n{logical.Memo}";

                var card = new Border
                {
                    VerticalAlignment = VerticalAlignment.Top,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Margin = new Thickness(2, topPx + 1, 2, 0),
                    Height = heightPx,
                    CornerRadius = new CornerRadius(4),
                    BorderThickness = new Thickness(1.5),
                    Cursor = Cursors.Hand,
                    ClipToBounds = true,
                    ToolTip = tooltipText
                };
                card.SetResourceReference(Border.BorderBrushProperty, "ThemeInk");

                if (isAuto)
                {
                    card.SetResourceReference(Border.BackgroundProperty, "ThemeCardBg");
                }
                else
                {
                    card.Background = TimetableDrawerViewModel.ResolveColorBrush(block.ColorKey) ?? Brushes.LightGray;
                }

                var innerGrid = new Grid();
                if (isAuto)
                {
                    // Auto 블록은 좌측 3px 테마 포인트 띠로 존재감 확보
                    var accent = new Rectangle
                    {
                        Width = 3,
                        HorizontalAlignment = HorizontalAlignment.Left
                    };
                    accent.SetResourceReference(Shape.FillProperty, "ThemeBtnBg");
                    innerGrid.Children.Add(accent);
                }

                var contentPanel = new StackPanel
                {
                    Margin = new Thickness(isAuto ? 5 : 3, 2, 2, 1),
                    VerticalAlignment = heightPx < 28 ? VerticalAlignment.Center : VerticalAlignment.Top
                };

                bool allowWrap = heightPx >= 38; // 1시간 이상 블록은 제목 2줄 줄바꿈 허용
                var titleBlock = new TextBlock
                {
                    Text = block.Title,
                    FontFamily = TryFindResource("PixelFontMain") as FontFamily,
                    FontSize = heightPx < 24 ? 9 : 9.5,
                    FontWeight = FontWeights.Bold,
                    TextWrapping = allowWrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
                    LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                    LineHeight = 11.5,
                    MaxHeight = heightPx >= 58 ? 35 : (allowWrap ? 23 : 13),
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                if (isAuto) titleBlock.SetResourceReference(TextBlock.ForegroundProperty, "ThemeTextPrimary");
                else titleBlock.Foreground = darkTextBrush;
                contentPanel.Children.Add(titleBlock);

                if (heightPx >= 28) // 45분 이상 블록은 시작~종료 시간 전체 표시
                {
                    var timeBlock = new TextBlock
                    {
                        Text = $"{TimetableService.FormatTime(block.StartMin)}~{TimetableService.FormatTime(block.EndMin)}",
                        FontFamily = TryFindResource("PixelFontSmall") as FontFamily,
                        FontSize = 8,
                        Opacity = 0.8,
                        Margin = new Thickness(0, 1, 0, 0),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    };
                    if (isAuto) timeBlock.SetResourceReference(TextBlock.ForegroundProperty, "ThemeTextMuted");
                    else timeBlock.Foreground = darkTextBrush;
                    contentPanel.Children.Add(timeBlock);
                }

                innerGrid.Children.Add(contentPanel);
                card.Child = innerGrid;

                card.MouseEnter += (_, _) => card.Opacity = 0.86;
                card.MouseLeave += (_, _) => card.Opacity = 1.0;
                card.MouseLeftButtonUp += (_, e) =>
                {
                    e.Handled = true;
                    OpenEditDialog(logical);
                };

                _dayBlockLayers[block.DayOfWeek].Children.Add(card);
            }

            UpdateTodayAndNowLine();
        }

        private void UpdateTodayAndNowLine()
        {
            DateTime now = DateTime.Now;
            int today = TimetableBlock.ToTimetableDay(now.DayOfWeek);

            var todayTint = new SolidColorBrush(Color.FromArgb(0x16, 0xB8, 0x86, 0x9C));
            todayTint.Freeze();

            for (int d = 0; d < 7; d++)
            {
                bool isToday = d == today;
                if (isToday)
                {
                    _dayHeaderBorders[d].SetResourceReference(Border.BackgroundProperty, "ThemeBtnBg");
                    _dayHeaderTexts[d].SetResourceReference(TextBlock.ForegroundProperty, "ThemeTitleFg");
                    _dayColumnBg[d].Background = todayTint;
                }
                else
                {
                    _dayHeaderBorders[d].Background = Brushes.White;
                    _dayHeaderTexts[d].SetResourceReference(TextBlock.ForegroundProperty, "ThemeTextPrimary");
                    _dayColumnBg[d].Background = Brushes.Transparent;
                }
            }

            // 좌측 시간 눈금 중 현재 시각(Hour) 칸을 메인 테마색으로 강조
            int currentHour = now.Hour;
            for (int h = 0; h < 24; h++)
            {
                if (h == currentHour)
                {
                    _hourCellBorders[h].SetResourceReference(Border.BackgroundProperty, "ThemeBtnBg");
                    _hourCellTexts[h].SetResourceReference(TextBlock.ForegroundProperty, "ThemeTitleFg");
                    _hourCellTexts[h].FontWeight = FontWeights.Bold;
                }
                else
                {
                    _hourCellBorders[h].Background = Brushes.Transparent;
                    _hourCellTexts[h].SetResourceReference(TextBlock.ForegroundProperty, "ThemeTextMuted");
                    _hourCellTexts[h].FontWeight = FontWeights.Normal;
                }
            }

            // 기존 현재 시각선 제거 후 오늘 열에 재생성
            if (_currentTimeIndicator?.Parent is Grid oldParent)
                oldParent.Children.Remove(_currentTimeIndicator);

            double y = now.TimeOfDay.TotalMinutes * PixelsPerMinute;
            var lineColor = new SolidColorBrush(Color.FromRgb(0xE0, 0x43, 0x56));
            lineColor.Freeze();

            _currentTimeIndicator = new Grid
            {
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, Math.Max(0, y - 3), 0, 0),
                IsHitTestVisible = false
            };
            Panel.SetZIndex(_currentTimeIndicator, 99);

            _currentTimeIndicator.Children.Add(new Rectangle
            {
                Height = 2,
                Fill = lineColor,
                VerticalAlignment = VerticalAlignment.Center
            });
            _currentTimeIndicator.Children.Add(new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = lineColor,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center
            });

            _dayBlockLayers[today].Children.Add(_currentTimeIndicator);
        }

        private void ScrollToInitialHour()
        {
            int targetHour = Math.Clamp(DateTime.Now.Hour - 2, 0, 14);
            GridScrollViewer.ScrollToVerticalOffset(targetHour * HourHeight);
        }

        private void OpenAddDialog(int dayOfWeek, int startMin, int endMin)
        {
            var dlg = new TimetableBlockDialog(_service, dayOfWeek, startMin, endMin) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                RefreshGrid();
                TimetableChanged?.Invoke();
            }
        }

        private void OpenEditDialog(LogicalScheduleInfo logical)
        {
            var dlg = new TimetableBlockDialog(_service, logical) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                RefreshGrid();
                TimetableChanged?.Invoke();
            }
        }

        private void BtnQuickAdd_Click(object sender, RoutedEventArgs e)
        {
            DateTime now = DateTime.Now;
            int today = TimetableBlock.ToTimetableDay(now.DayOfWeek);
            int startHour = now.Hour;
            OpenAddDialog(today, startHour * 60, Math.Min(1440, (startHour + 1) * 60));
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }
}