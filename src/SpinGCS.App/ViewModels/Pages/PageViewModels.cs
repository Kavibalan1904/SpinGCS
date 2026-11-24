namespace SpinGCS.App.ViewModels.Pages;

public class MeasureViewModel : ViewModelBase
{
    public override string Title => "Live Measurement";
}

public class ChartsViewModel : ViewModelBase
{
    public override string Title => "Statistical Process Control (SPC) Charts";
}

public class PartsViewModel : ViewModelBase
{
    public override string Title => "Part Programs & Characteristics";
}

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
