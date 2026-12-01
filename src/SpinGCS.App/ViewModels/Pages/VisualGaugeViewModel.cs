namespace SpinGCS.App.ViewModels.Pages;

public partial class VisualGaugeViewModel : ViewModelBase
{
    public MeasureViewModel Measure { get; }

    public override string Title => "Visual Gauge";

    public VisualGaugeViewModel(MeasureViewModel measure)
    {
        Measure = measure;
    }

    public async Task OnNavigatedToAsync()
    {
        await Measure.InitializeAsync();
        Measure.LoadDrawingLayoutForSelectedPart();
    }
}
