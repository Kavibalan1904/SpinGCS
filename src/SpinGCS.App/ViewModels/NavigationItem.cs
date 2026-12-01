using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SpinGCS.App.ViewModels;

public class NavigationItem : ObservableObject
{
    private bool _isSelected;
    private bool _isEnabled = true;

    public string Title { get; }
    public string IconKey { get; }
    public string ShortcutText { get; }
    public ViewModelBase ViewModel { get; }
    public ICommand SelectCommand { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetProperty(ref _isEnabled, value);
    }

    public NavigationItem(
        string title,
        string iconKey,
        string shortcutText,
        ViewModelBase viewModel,
        ICommand selectCommand)
    {
        Title = title;
        IconKey = iconKey;
        ShortcutText = shortcutText;
        ViewModel = viewModel;
        SelectCommand = selectCommand;
    }
}
