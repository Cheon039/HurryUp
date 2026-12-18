using System;
using System.IO;
using System.Text.Json;
using HurryUp.Data;
using HurryUp.Models;

namespace HurryUp.Services
{
    public static class SettingsService
    {
        private static readonly string SettingsPath =
            Path.Combine(DatabaseInitializer.DbDirectory, "settings.json");

        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    string json = File.ReadAllText(SettingsPath);
                    return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
                }
            }
            catch
            {
                // 설정 파일 손상 시 기본값으로 안전 복구
            }
            return new AppSettings();
        }

        public static void Save(AppSettings settings)
        {
            try
            {
                Directory.CreateDirectory(DatabaseInitializer.DbDirectory);
                string tmpPath = SettingsPath + ".tmp";
                File.WriteAllText(tmpPath, JsonSerializer.Serialize(settings, JsonOptions));
                File.Move(tmpPath, SettingsPath, overwrite: true);
            }
            catch
            {
                // 디스크 일시 잠금 무시
            }
        }
    }
}