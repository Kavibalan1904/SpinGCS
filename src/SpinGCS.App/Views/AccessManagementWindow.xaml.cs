using System.Windows;
using SpinGCS.App.ViewModels.Pages;

namespace SpinGCS.App.Views;

public partial class AccessManagementWindow : Window
{
    public AccessManagementWindow(SettingsViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
