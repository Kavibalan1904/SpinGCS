using CommunityToolkit.Mvvm.ComponentModel;

namespace SpinGCS.App.ViewModels;

public abstract class ViewModelBase : ObservableObject
{
    public abstract string Title { get; }
}
