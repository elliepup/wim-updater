using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace wim_updater.Themes;

/// <summary>
/// The app's few animations, as attached properties. All of them respect the Windows
/// "Animation effects" setting, and nothing animates in response to the keyboard.
/// </summary>
public static class Motion
{
    private static readonly IEasingFunction EaseOut = Freeze(new QuinticEase { EasingMode = EasingMode.EaseOut });

    private static bool ReducedMotion => !SystemParameters.ClientAreaAnimation;

    // Press: shrink slightly under the mouse button.

    public static readonly DependencyProperty PressProperty = DependencyProperty.RegisterAttached(
        "Press", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnPressChanged));

    public static bool GetPress(DependencyObject o) => (bool)o.GetValue(PressProperty);
    public static void SetPress(DependencyObject o, bool value) => o.SetValue(PressProperty, value);

    private static void OnPressChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not FrameworkElement element || e.NewValue is not true)
        {
            return;
        }

        var scale = new ScaleTransform(1, 1);
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        element.RenderTransform = scale;
        element.PreviewMouseLeftButtonDown += (_, _) => ScaleTo(0.97, 120);
        element.PreviewMouseLeftButtonUp += (_, _) => ScaleTo(1, 160);
        element.MouseLeave += (_, _) => ScaleTo(1, 160);

        void ScaleTo(double value, int milliseconds)
        {
            if (ReducedMotion)
            {
                return;
            }

            // No From value, so a quick second click continues from wherever the scale is now.
            var animation = new DoubleAnimation(value, Milliseconds(milliseconds)) { EasingFunction = EaseOut };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
        }
    }

    // Enter: fade in from a small vertical offset whenever the element becomes visible.

    public static readonly DependencyProperty EnterFromProperty = DependencyProperty.RegisterAttached(
        "EnterFrom", typeof(double), typeof(Motion), new PropertyMetadata(0d, OnEnterFromChanged));

    public static double GetEnterFrom(DependencyObject o) => (double)o.GetValue(EnterFromProperty);
    public static void SetEnterFrom(DependencyObject o, double value) => o.SetValue(EnterFromProperty, value);

    private static void OnEnterFromChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not FrameworkElement element)
        {
            return;
        }

        var offset = new TranslateTransform();
        element.RenderTransform = offset;
        element.IsVisibleChanged += (_, args) =>
        {
            if (args.NewValue is not true || InputManager.Current.MostRecentInputDevice is KeyboardDevice)
            {
                return;
            }

            element.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, Milliseconds(180)) { EasingFunction = EaseOut });
            if (!ReducedMotion)
            {
                offset.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(GetEnterFrom(element), 0, Milliseconds(180)) { EasingFunction = EaseOut });
            }
        };
    }

    // Fraction: horizontal scale of a progress bar's fill, smoothed between updates.

    public static readonly DependencyProperty FractionProperty = DependencyProperty.RegisterAttached(
        "Fraction", typeof(double), typeof(Motion), new PropertyMetadata(-1d, OnFractionChanged));

    public static double GetFraction(DependencyObject o) => (double)o.GetValue(FractionProperty);
    public static void SetFraction(DependencyObject o, double value) => o.SetValue(FractionProperty, value);

    private static void OnFractionChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not FrameworkElement element)
        {
            return;
        }

        if (element.RenderTransform is not ScaleTransform { IsFrozen: false } scale)
        {
            element.RenderTransform = scale = new ScaleTransform(0, 1);
        }

        var value = Math.Clamp((double)e.NewValue, 0, 1);
        // A new step starts from empty; sliding backwards would look like lost progress.
        var instant = ReducedMotion || value < (double)e.OldValue;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty,
            new DoubleAnimation(value, Milliseconds(instant ? 0 : 200)));
    }

    // Spin: constant rotation while visible.

    public static readonly DependencyProperty SpinProperty = DependencyProperty.RegisterAttached(
        "Spin", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnSpinChanged));

    public static bool GetSpin(DependencyObject o) => (bool)o.GetValue(SpinProperty);
    public static void SetSpin(DependencyObject o, bool value) => o.SetValue(SpinProperty, value);

    private static void OnSpinChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
    {
        if (o is not FrameworkElement element || e.NewValue is not true)
        {
            return;
        }

        var rotation = new RotateTransform();
        element.RenderTransformOrigin = new Point(0.5, 0.5);
        element.RenderTransform = rotation;
        element.IsVisibleChanged += (_, args) => rotation.BeginAnimation(RotateTransform.AngleProperty,
            args.NewValue is true && !ReducedMotion
                ? new DoubleAnimation(0, 360, Milliseconds(700)) { RepeatBehavior = RepeatBehavior.Forever }
                : null);
    }

    private static Duration Milliseconds(int value) => new(TimeSpan.FromMilliseconds(value));

    private static T Freeze<T>(T value) where T : Freezable
    {
        value.Freeze();
        return value;
    }
}
