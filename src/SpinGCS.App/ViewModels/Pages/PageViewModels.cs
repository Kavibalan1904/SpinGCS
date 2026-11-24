namespace SpinGCS.App.ViewModels.Pages;

public class ChartsViewModel : ViewModelBase
{
    public override string Title => "Statistical Process Control (SPC) Charts";
}

// Note: CalibrationViewModel, DevicesViewModel, PartsViewModel, and MeasureViewModel
// have been moved to their own dedicated files.

// Note: CalibrationViewModel and DevicesViewModel have been moved to their own dedicated files.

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
