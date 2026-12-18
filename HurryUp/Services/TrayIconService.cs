using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;
using WpfApp = System.Windows.Application;

namespace HurryUp.Services
{
    public sealed class TrayIconService : IDisposable
    {
        private readonly Forms.NotifyIcon _notifyIcon;
        private readonly Forms.ToolStripMenuItem _lockItem;
        private readonly Forms.ToolStripMenuItem _ghostItem;
        private readonly Forms.ToolStripMenuItem _autoStartItem;
        private readonly Icon _trayIcon;

        public event Action? ShowRequested;
        public event Action<bool>? LockToggled;
        public event Action<bool>? GhostToggled;
        public event Action? ResetPositionRequested;
        public event Action? ExitRequested;

        public TrayIconService()
        {
            _trayIcon = LoadEmbeddedIcon() ?? CreateFallbackPixelIcon();

            var menu = new Forms.ContextMenuStrip();

            var showItem = new Forms.ToolStripMenuItem("플래너 보이기");
            showItem.Click += (_, _) => ShowRequested?.Invoke();

            _lockItem = new Forms.ToolStripMenuItem("위치 잠금") { CheckOnClick = true };
            _lockItem.Click += (_, _) => LockToggled?.Invoke(_lockItem.Checked);

            _ghostItem = new Forms.ToolStripMenuItem("클릭 통과 모드") { CheckOnClick = true };
            _ghostItem.Click += (_, _) => GhostToggled?.Invoke(_ghostItem.Checked);

            _autoStartItem = new Forms.ToolStripMenuItem("윈도우 부팅 시 자동 실행")
            {
                CheckOnClick = true,
                Checked = AutoStartService.IsEnabled()
            };
            _autoStartItem.Click += (_, _) => AutoStartService.SetEnabled(_autoStartItem.Checked);

            var resetPosItem = new Forms.ToolStripMenuItem("화면 중앙으로 위치 초기화");
            resetPosItem.Click += (_, _) => ResetPositionRequested?.Invoke();

            var exitItem = new Forms.ToolStripMenuItem("완전 종료");
            exitItem.Click += (_, _) => ExitRequested?.Invoke();

            menu.Items.Add(showItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(_lockItem);
            menu.Items.Add(_ghostItem);
            menu.Items.Add(_autoStartItem);
            menu.Items.Add(resetPosItem);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(exitItem);

            _notifyIcon = new Forms.NotifyIcon
            {
                Icon = _trayIcon,
                Text = "HURRY UP!",
                ContextMenuStrip = menu,
                Visible = true
            };

            _notifyIcon.DoubleClick += (_, _) => ShowRequested?.Invoke();
        }

        public void SyncState(bool isLocked, bool isGhost, bool isTopmost)
        {
            _lockItem.Checked = isLocked;
            _ghostItem.Checked = isGhost;
            _ghostItem.Enabled = isTopmost;
            _notifyIcon.Text = isGhost
                ? "HURRY UP! (더블클릭: 클릭 통과 해제)"
                : "HURRY UP!";
        }

        private static Icon? LoadEmbeddedIcon()
        {
            try
            {
                var uri = new Uri("pack://application:,,,/Assets/Icons/hurryup.ico");
                var resourceInfo = WpfApp.GetResourceStream(uri);
                if (resourceInfo?.Stream == null) return null;

                using Stream stream = resourceInfo.Stream;
                return new Icon(stream, Forms.SystemInformation.SmallIconSize);
            }
            catch
            {
                return null;
            }
        }

        private static Icon CreateFallbackPixelIcon()
        {
            using var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(0x9E, 0x8A, 0xD1));
                using var borderPen = new Pen(Color.FromArgb(0x4D, 0x3F, 0x6B), 2);
                g.DrawRectangle(borderPen, 1, 1, 13, 13);
                using var whiteBrush = new SolidBrush(Color.White);
                g.FillRectangle(whiteBrush, 4, 5, 8, 7);
            }

            IntPtr hIcon = bmp.GetHicon();
            try
            {
                return (Icon)Icon.FromHandle(hIcon).Clone();
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }

        public void Dispose()
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _trayIcon.Dispose();
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);
    }
}