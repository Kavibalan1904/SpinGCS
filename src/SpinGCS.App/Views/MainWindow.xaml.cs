using System.Windows;
using System.Windows.Input;
using SpinGCS.App.ViewModels;
using SpinGCS.App.ViewModels.Pages;

namespace SpinGCS.App.Views;

public partial class MainWindow : Window
{
    public MainWindow(ShellViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        WindowState = WindowState.Maximized;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.F11)
        {
            if (WindowStyle == WindowStyle.None)
            {
                WindowStyle = WindowStyle.SingleBorderWindow;
                WindowState = WindowState.Maximized;
            }
            else
            {
                WindowStyle = WindowStyle.None;
                WindowState = WindowState.Maximized;
            }
            e.Handled = true;
            return;
        }

        if (DataContext is ShellViewModel shell
            && shell.CurrentPage is VisualGaugeViewModel vg
            && Keyboard.FocusedElement is not System.Windows.Controls.TextBox)
        {
            if (e.Key is Key.OemPeriod or Key.Decimal)
            {
                vg.Measure.IsVisualGaugeCompactMode = true;
                e.Handled = true;
            }
            else if (e.Key == Key.OemComma)
            {
                vg.Measure.IsVisualGaugeCompactMode = false;
                e.Handled = true;
            }
            else if (e.Key == Key.OemCloseBrackets)
            {
                vg.Measure.AdjustAllProbeOverlayScales(0.25);
                e.Handled = true;
            }
            else if (e.Key == Key.OemOpenBrackets)
            {
                vg.Measure.AdjustAllProbeOverlayScales(-0.25);
                e.Handled = true;
            }
        }
    }
}
