using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace HurryUp.Controls
{
    public partial class PixelWaveProgressBar : UserControl
    {
        private bool _isRefilling;
        private bool _hasPendingRefill;
        private int _animVersion;

        public static readonly DependencyProperty RatioProperty =
            DependencyProperty.Register(nameof(Ratio), typeof(double), typeof(PixelWaveProgressBar),
                new PropertyMetadata(0.0, OnRatioChanged));

        public static readonly DependencyProperty CustomBarBrushProperty =
            DependencyProperty.Register(nameof(CustomBarBrush), typeof(Brush), typeof(PixelWaveProgressBar),
                new PropertyMetadata(null));

        public static readonly DependencyProperty OverlayTextProperty =
            DependencyProperty.Register(nameof(OverlayText), typeof(string), typeof(PixelWaveProgressBar),
                new PropertyMetadata(string.Empty));

        public double Ratio
        {
            get => (double)GetValue(RatioProperty);
            set => SetValue(RatioProperty, value);
        }

        public Brush? CustomBarBrush
        {
            get => (Brush?)GetValue(CustomBarBrushProperty);
            set => SetValue(CustomBarBrushProperty, value);
        }

        public string OverlayText
        {
            get => (string)GetValue(OverlayTextProperty);
            set => SetValue(OverlayTextProperty, value);
        }

        public PixelWaveProgressBar()
        {
            InitializeComponent();
        }

        private static void OnRatioChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is PixelWaveProgressBar bar && !bar._isRefilling)
            {
                bar.UpdateDrainWidth();
            }
        }

        private void TrackGrid_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_hasPendingRefill && TrackGrid.ActualWidth > 0 && TrackGrid.ActualHeight > 0)
            {
                _hasPendingRefill = false;
                PlayWaveRefill(Ratio);
                return;
            }

            if (!_isRefilling)
            {
                UpdateDrainWidth();
            }
        }

        private void UpdateDrainWidth()
        {
            double trackWidth = TrackGrid.ActualWidth;
            if (trackWidth <= 0) return;

            double clamped = Math.Clamp(Ratio, 0.0, 1.0);
            DrainRect.Width = trackWidth * clamped;
        }

        // 0% -> targetRatio 까지 계단식 픽셀 파도가 좌->우로 밀려나가며 채워지는 애니메이션
        public void PlayWaveRefill(double targetRatio)
        {
            double clamped = Math.Clamp(targetRatio, 0.0, 1.0);
            if (clamped <= 0.0)
            {
                DrainRect.Width = 0;
                return;
            }

            double w = TrackGrid.ActualWidth;
            double h = TrackGrid.ActualHeight;
            if (w <= 0 || h <= 0)
            {
                // 드로어가 접혀 있어 아직 크기가 0이면, 펼쳐지는 순간 최신 비율로 재생
                _hasPendingRefill = true;
                return;
            }

            _isRefilling = true;
            int version = ++_animVersion;

            double targetX = w * clamped;
            double bodyHeight = h + 4; // 수직 출렁임(±1.5px) 때 상하 틈 방지
            const double frontCrestW = 14;
            const double backCrestW = 18;

            // 바디는 왼쪽 바깥(-w)에 붙이고, 파도 머리(Crest)는 x=-1(1px 겹침)에 부착
            SetupWavePiece(FrontWaveBody, FrontWaveCrest, w, bodyHeight, frontCrestW);
            SetupWavePiece(BackWaveBody, BackWaveCrest, w, bodyHeight, backCrestW);

            DrainRect.Visibility = Visibility.Collapsed;
            WaveCanvas.Visibility = Visibility.Visible;

            var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };

            // 1) 뒤쪽 연한 파도가 살짝 먼저 밀려나감 (0.64초)
            var backMoveX = new DoubleAnimation(-backCrestW, targetX, TimeSpan.FromMilliseconds(640))
            {
                EasingFunction = easeOut
            };
            var backCrestFlatten = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(160))
            {
                BeginTime = TimeSpan.FromMilliseconds(480)
            };
            var backBobY = CreateVerticalRipple(-1.5, 1.2, 640);

            // 2) 앞쪽 진한 파도가 뒤따라 밀려나와 최종 선에 안착 (0.78초)
            var frontMoveX = new DoubleAnimation(-frontCrestW, targetX, TimeSpan.FromMilliseconds(780))
            {
                EasingFunction = easeOut
            };
            var frontCrestFlatten = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(170))
            {
                BeginTime = TimeSpan.FromMilliseconds(610)
            };
            var frontBobY = CreateVerticalRipple(1.5, -1.2, 780);

            frontMoveX.Completed += (_, _) =>
            {
                if (_animVersion != version) return;

                _isRefilling = false;
                WaveCanvas.Visibility = Visibility.Collapsed;
                DrainRect.Visibility = Visibility.Visible;
                UpdateDrainWidth();
            };

            BackWaveShift.BeginAnimation(TranslateTransform.XProperty, backMoveX);
            BackWaveShift.BeginAnimation(TranslateTransform.YProperty, backBobY);
            BackCrestScale.BeginAnimation(ScaleTransform.ScaleXProperty, backCrestFlatten);

            FrontWaveShift.BeginAnimation(TranslateTransform.XProperty, frontMoveX);
            FrontWaveShift.BeginAnimation(TranslateTransform.YProperty, frontBobY);
            FrontCrestScale.BeginAnimation(ScaleTransform.ScaleXProperty, frontCrestFlatten);
        }

        private static void SetupWavePiece(FrameworkElement body, FrameworkElement crest, double w, double h, double crestW)
        {
            body.Width = w;
            body.Height = h;
            Canvas.SetLeft(body, -w);
            Canvas.SetTop(body, -2);

            crest.Width = crestW;
            crest.Height = h;
            Canvas.SetLeft(crest, -1); // 1px 겹침으로 미세한 흰 틈 차단
            Canvas.SetTop(crest, -2);
        }

        private static DoubleAnimationUsingKeyFrames CreateVerticalRipple(double peak1, double peak2, double totalMs)
        {
            var anim = new DoubleAnimationUsingKeyFrames();
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(peak1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(totalMs * 0.30))));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(peak2, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(totalMs * 0.65))));
            anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(totalMs))));
            return anim;
        }
    }
}