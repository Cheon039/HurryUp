using System.Threading;
using System.Windows;
using HurryUp.Data;
using HurryUp.Services;

namespace HurryUp
{
    public partial class App : Application
    {
        private static Mutex? _singleInstanceMutex;

        protected override void OnStartup(StartupEventArgs e)
        {
            _singleInstanceMutex = new Mutex(true, "HurryUp_SingleInstance_Mutex", out bool isNewInstance);
            if (!isNewInstance)
            {
                MessageBox.Show("HURRY UP!이 이미 실행 중입니다.\n우측 하단 시스템 트레이를 확인해 주세요.", "HURRY UP!");
                Shutdown();
                return;
            }

            DatabaseInitializer.Initialize();

            // 창이 뜨기 전에 저장된 7색 테마를 먼저 로드
            var settings = SettingsService.Load();
            ThemeService.ApplyTheme(settings.Theme);

            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _singleInstanceMutex?.ReleaseMutex();
            _singleInstanceMutex?.Dispose();
            base.OnExit(e);
        }
    }
}