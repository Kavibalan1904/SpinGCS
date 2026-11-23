using System.Windows;
using SpinGCS.App.ViewModels;

namespace SpinGCS.App.Views;

public partial class MainWindow : Window
{
    public MainWindow(ShellViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
