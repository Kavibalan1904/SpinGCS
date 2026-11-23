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

public class CalibrationViewModel : ViewModelBase
{
    public override string Title => "Sensor & Channel Calibration";
}

public class DevicesViewModel : ViewModelBase
{
    public override string Title => "Hardware Devices & Probes";
}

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
