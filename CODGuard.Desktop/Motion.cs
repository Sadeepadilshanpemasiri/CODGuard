using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace CODGuard.Desktop;

public static class Motion
{
    public static readonly DependencyProperty RevealDelayProperty = DependencyProperty.RegisterAttached(
        "RevealDelay", typeof(int), typeof(Motion), new PropertyMetadata(-1, RevealChanged));

    public static int GetRevealDelay(DependencyObject element) => (int)element.GetValue(RevealDelayProperty);
    public static void SetRevealDelay(DependencyObject element, int value) => element.SetValue(RevealDelayProperty, value);

    private static void RevealChanged(DependencyObject element, DependencyPropertyChangedEventArgs args)
    {
        if (element is not FrameworkElement view) return;
        if ((int)args.OldValue >= 0) view.IsVisibleChanged -= OnVisibilityChanged;
        if ((int)args.NewValue >= 0) view.IsVisibleChanged += OnVisibilityChanged;
    }

    private static void OnVisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        var view = (FrameworkElement)sender;
        if (!view.IsVisible || !SystemParameters.ClientAreaAnimation || SystemParameters.HighContrast) return;

        var delay = TimeSpan.FromMilliseconds(GetRevealDelay(view));
        var motion = new TranslateTransform();
        view.RenderTransform = motion;
        view.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240))
        {
            BeginTime = delay,
            FillBehavior = FillBehavior.Stop
        });
        motion.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(320))
        {
            BeginTime = delay,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        });
    }
}
