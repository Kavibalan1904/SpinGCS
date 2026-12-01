using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media.Animation;

namespace SpinGCS.App.Views;

public partial class SplashScreenWindow : Window
{
    public SplashScreenWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (TryFindResource("RotateLogoStoryboard") is Storyboard rotateSb)
        {
            rotateSb.Begin(this, isControllable: true);
        }

        if (TryFindResource("PulseGlowStoryboard") is Storyboard pulseSb)
        {
            pulseSb.Begin(this, isControllable: true);
        }
    }

    public void UpdateStatus(string message, double percent)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(() => UpdateStatus(message, percent));
            return;
        }

        StatusTextBlock.Text = message;
        double clamped = Math.Clamp(percent, 0, 100);
        PercentageTextBlock.Text = $"{(int)clamped}%";

        // Smoothly animate progress bar to target value
        var anim = new DoubleAnimation
        {
            To = clamped,
            Duration = TimeSpan.FromMilliseconds(280),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        StartupProgressBar.BeginAnimation(RangeBase.ValueProperty, anim);
    }

    public async Task FadeOutAndCloseAsync()
    {
        if (!Dispatcher.CheckAccess())
        {
            await Dispatcher.InvokeAsync(FadeOutAndCloseAsync);
            return;
        }

        var fadeAnim = new DoubleAnimation
        {
            From = 1.0,
            To = 0.0,
            Duration = TimeSpan.FromMilliseconds(220),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        };

        var tcs = new TaskCompletionSource();
        fadeAnim.Completed += (_, _) =>
        {
            Close();
            tcs.TrySetResult();
        };

        BeginAnimation(OpacityProperty, fadeAnim);
        await tcs.Task;
    }
}
