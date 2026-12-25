using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CairoDesktop.ClipboardHistory
{
    /// <summary>The dropdown's and icon's small animations. All end at rest and none run when animations are off in Windows.</summary>
    internal static class Motion
    {
        public static bool Enabled => SystemParameters.ClientAreaAnimation;

        private static KeyTime At(double ms) => KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms));

        /// <summary>Goes through (ms, value) points, then lets go of the property.</summary>
        private static DoubleAnimationUsingKeyFrames Through(IEasingFunction ease, params (double Ms, double Value)[] points)
        {
            var animation = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
            foreach ((double ms, double value) in points) animation.KeyFrames.Add(new EasingDoubleKeyFrame(value, At(ms), ease));
            return animation;
        }

        /// <summary>Fades in while drifting up into place, after a delay.</summary>
        public static void DriftIn(FrameworkElement element, double delay)
        {
            if (!Enabled) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var shift = new TranslateTransform();
            element.RenderTransform = shift;
            element.BeginAnimation(UIElement.OpacityProperty, Through(ease, (0, 0), (delay, 0), (delay + 220, 1)));
            shift.BeginAnimation(TranslateTransform.YProperty, Through(ease, (0, 10), (delay, 10), (delay + 260, 0)));
        }

        /// <summary>A little hop in size.</summary>
        public static void Pop(FrameworkElement element, double peak)
        {
            if (!Enabled) return;
            var scale = new ScaleTransform(1, 1);
            element.RenderTransformOrigin = new Point(0.5, 0.5);
            element.RenderTransform = scale;
            var animation = Through(new SineEase { EasingMode = EasingMode.EaseInOut }, (0, 1), (110, peak), (240, 0.94), (360, 1));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
        }

        /// <summary>Shows something normally invisible for a moment.</summary>
        public static void Flash(FrameworkElement element, double hold)
        {
            if (!Enabled) return;
            element.BeginAnimation(UIElement.OpacityProperty, Through(null, (0, 0), (120, 1), (120 + hold, 1), (400 + hold, 0)));
        }
    }
}
