namespace HurryUp.Models
{
    public enum AppThemeColor
    {
        Purple,
        Green,
        Blue,
        Red,
        Orange,
        Pink,
        Yellow
    }

    public sealed class AppSettings
    {
        public AppThemeColor Theme { get; set; } = AppThemeColor.Purple;
        public double Opacity { get; set; } = 1.0;
        public bool Topmost { get; set; } = true;
        public bool IsLocked { get; set; } = false;
        public double? WindowLeft { get; set; }
        public double? WindowTop { get; set; }
        public bool IsTimetableDrawerOpen { get; set; } = false;
    }
}