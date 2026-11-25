using System.Windows;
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
            rotateSb.Begin();
        }

        if (TryFindResource("PulseGlowStoryboard") is Storyboard pulseSb)
        {
            pulseSb.Begin();
        }
    }

    public void UpdateStatus(string message, double percent)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.Invoke(() => UpdateStatus(message, percent));
            return;
        }

        StatusTextBlock.Text = message;
        StartupProgressBar.Value = Math.Clamp(percent, 0, 100);
        PercentageTextBlock.Text = $"{(int)Math.Clamp(percent, 0, 100)}%";
    }
}
