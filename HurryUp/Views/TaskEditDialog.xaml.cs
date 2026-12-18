using System;
using System.Windows;
using System.Windows.Input;

namespace HurryUp.Views
{
    public partial class TaskEditDialog : Window
    {
        public string ResultTitle { get; private set; } = string.Empty;
        public string ResultMemo { get; private set; } = string.Empty;
        public TimeSpan ResultDuration { get; private set; }

        public TaskEditDialog(string dialogTitle, string confirmText, string initialTitle, string initialMemo, TimeSpan initialDuration, bool isEditMode)
        {
            InitializeComponent();
            TxtDialogTitle.Text = dialogTitle;
            BtnConfirm.Content = confirmText;
            TxtDurationLabel.Text = isEditMode
                ? "현재 시점 기준 남은 시간 재설정 (등록 시각 유지)"
                : "새로 부여할 시간 (d / h / m)";

            InputTitle.Text = initialTitle;
            InputMemo.Text = initialMemo;
            InputDays.Text = Math.Max(0, initialDuration.Days).ToString();
            InputHours.Text = Math.Max(0, initialDuration.Hours).ToString();
            InputMinutes.Text = Math.Max(0, initialDuration.Minutes).ToString();

            Loaded += (_, _) =>
            {
                InputTitle.Focus();
                InputTitle.CaretIndex = InputTitle.Text.Length;
            };
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            string title = (InputTitle.Text ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(title))
            {
                ShowError("계획 제목을 입력해 주세요.");
                return;
            }
            if (title.Length > 15) title = title[..15];

            if (!int.TryParse(InputDays.Text, out int d) || d < 0 ||
                !int.TryParse(InputHours.Text, out int h) || h < 0 ||
                !int.TryParse(InputMinutes.Text, out int m) || m < 0)
            {
                ShowError("시간은 0 이상의 숫자만 입력할 수 있습니다.");
                return;
            }

            var duration = new TimeSpan(d, h, m, 0);
            if (duration.TotalMinutes < 1)
            {
                ShowError("최소 1분 이상의 시간을 설정해 주세요.");
                return;
            }

            ResultTitle = title;
            ResultMemo = InputMemo.Text ?? string.Empty;
            ResultDuration = duration;
            DialogResult = true;
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

        private void ShowError(string message)
        {
            TxtError.Text = message;
            TxtError.Visibility = Visibility.Visible;
        }
    }
}