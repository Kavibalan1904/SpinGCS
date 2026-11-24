namespace SpinGCS.App.ViewModels.Pages;

// Note: CalibrationViewModel, DevicesViewModel, PartsViewModel, MeasureViewModel, and ChartsViewModel
// have been moved to their own dedicated files.

public class ReportsViewModel : ViewModelBase
{
    public override string Title => "Inspection Reports & CSV Export";
}

public class AuditViewModel : ViewModelBase
{
    public override string Title => "System & Security Audit Log";
}

public class SettingsViewModel : ViewModelBase
{
    public override string Title => "Application Settings";
}
