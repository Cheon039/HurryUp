using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using HurryUp.Models;

namespace HurryUp.Services
{
    public static class ThemeService
    {
        private sealed record Palette(
            string TitleBg, string TitleFg,
            string FrameBg, string FramePattern,
            string Ink, string TextPrimary, string TextMuted,
            string BtnBg, string BtnHighlight, string BtnShadow, string BtnFg,
            string CardBg, string TabIdleBg, string AccentSoft);

        private static readonly Dictionary<AppThemeColor, Palette> Palettes = new()
        {
            [AppThemeColor.Purple] = new(
                "#9E8AD1", "#FFFFFF", "#E5EAFA", "#D5DEF7",
                "#4D3F6B", "#241E33", "#6D6485",
                "#9D88D0", "#B9A8E6", "#7F69B5", "#FFFFFF",
                "#FAF9FE", "#ECE7F9", "#DFD6F7"),

            [AppThemeColor.Green] = new(
                "#6BB38E", "#FFFFFF", "#E3F5EC", "#CFECE0",
                "#28523E", "#193326", "#4F7A65",
                "#6BB38E", "#8ED0AD", "#4F9471", "#FFFFFF",
                "#F7FCF9", "#E0F2E9", "#C8EAD9"),

            [AppThemeColor.Blue] = new(
                "#6FA4DC", "#FFFFFF", "#E4F0FC", "#D0E4F9",
                "#2B4B6E", "#1A2F47", "#557496",
                "#6FA4DC", "#95C1ED", "#5185BD", "#FFFFFF",
                "#F7FBFF", "#E1EEFB", "#CBE2F9"),

            [AppThemeColor.Red] = new(
                "#D9737D", "#FFFFFF", "#FCE8EA", "#F7D5D9",
                "#6E2C34", "#42191E", "#94545C",
                "#D9737D", "#ED99A1", "#B8545E", "#FFFFFF",
                "#FFF9FA", "#FBE4E7", "#F7CDD2"),

            [AppThemeColor.Orange] = new(
                "#E5985A", "#FFFFFF", "#FDF0E2", "#F8E0C8",
                "#6E401B", "#42250E", "#966843",
                "#E5985A", "#F5B784", "#C4793D", "#FFFFFF",
                "#FFFAF5", "#FCEBDD", "#F8DAC0"),

            [AppThemeColor.Pink] = new(
                "#DF89B0", "#FFFFFF", "#FCE9F2", "#F6D4E5",
                "#6B314C", "#401B2D", "#945874",
                "#DF89B0", "#F0ADC9", "#BD6A90", "#FFFFFF",
                "#FFF9FC", "#FBE4EF", "#F6CEE1"),

            [AppThemeColor.Yellow] = new(
                "#EAC454", "#4A350E", "#FCF6DE", "#F6EAC0",
                "#5E4614", "#3B2B0B", "#856B34",
                "#EAC454", "#F7DC86", "#C9A234", "#4A350E",
                "#FFFCF2", "#FAF1CF", "#F6E5A8")
        };

        public static void ApplyTheme(AppThemeColor color)
        {
            if (!Palettes.TryGetValue(color, out Palette? p))
                p = Palettes[AppThemeColor.Purple];

            ResourceDictionary res = Application.Current.Resources;
            res["ThemeTitleBg"] = BrushFromHex(p.TitleBg);
            res["ThemeTitleFg"] = BrushFromHex(p.TitleFg);
            res["ThemeFrameBg"] = BrushFromHex(p.FrameBg);
            res["ThemeInk"] = BrushFromHex(p.Ink);
            res["ThemeTextPrimary"] = BrushFromHex(p.TextPrimary);
            res["ThemeTextMuted"] = BrushFromHex(p.TextMuted);
            res["ThemeBtnBg"] = BrushFromHex(p.BtnBg);
            res["ThemeBtnHighlight"] = BrushFromHex(p.BtnHighlight);
            res["ThemeBtnShadow"] = BrushFromHex(p.BtnShadow);
            res["ThemeBtnFg"] = BrushFromHex(p.BtnFg);
            res["ThemeCardBg"] = BrushFromHex(p.CardBg);
            res["ThemeTabIdleBg"] = BrushFromHex(p.TabIdleBg);
            res["ThemeAccentSoft"] = BrushFromHex(p.AccentSoft);

            // DO AWESOME 스타일 외곽 프레임 픽셀 지그재그/사선 타일 브러시 생성
            res["ThemeFramePatternBrush"] = CreateFramePatternBrush(p.FrameBg, p.FramePattern);
        }

        private static SolidColorBrush BrushFromHex(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        private static DrawingBrush CreateFramePatternBrush(string bgHex, string patternHex)
        {
            var group = new DrawingGroup();

            // 베이스 배경 타일 (20x20)
            group.Children.Add(new GeometryDrawing(
                BrushFromHex(bgHex), null, new RectangleGeometry(new Rect(0, 0, 20, 20))));

            // 은은한 레트로 쉐브론/다이아몬드 도트 패턴
            var geo = Geometry.Parse("M 0,10 L 10,0 L 20,10 L 16,10 L 10,4 L 4,10 Z");
            group.Children.Add(new GeometryDrawing(BrushFromHex(patternHex), null, geo));

            var drawingBrush = new DrawingBrush(group)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, 20, 20),
                ViewportUnits = BrushMappingMode.Absolute
            };
            drawingBrush.Freeze();
            return drawingBrush;
        }
    }
}