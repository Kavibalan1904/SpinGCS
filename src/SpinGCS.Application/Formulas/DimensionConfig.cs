namespace SpinGCS.Application.Formulas;

public class DimensionConfig
{
    public int Index { get; set; } = 1;
    public string Name { get; set; } = "Dimension 1";
    public string DimensionType { get; set; } = "Readout"; // "Readout" or "Logic"
    public string DisplayMode { get; set; } = "Track";     // "Track", "Peak+", "Peak-", "Diff"
    public bool Enabled { get; set; } = true;
    public bool Visible { get; set; } = true;
    public bool IsStandardScale { get; set; } = true;      // true = Standard, false = Sliding Scale
    public double ScaleMax { get; set; } = 5.0;
    public double ScaleMin { get; set; } = -5.0;
    public int Resolution { get; set; } = 3;
    public double Preset { get; set; }
    public string Colour { get; set; } = "#2E7D32";        // Green

    public string FormulaName { get; set; } = "None";
    public string FormulaExpression { get; set; } = "A";
    public Dictionary<string, int> ParameterMappings { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool WarningLimitEnabled { get; set; } = true;
    public double WarningMax { get; set; } = 0.5;
    public double WarningMin { get; set; } = -0.5;
    public string WarningColour { get; set; } = "#F57C00"; // Amber

    public bool FailLimitEnabled { get; set; } = true;
    public double FailMax { get; set; } = 1.0;
    public double FailMin { get; set; } = -1.0;
    public string FailColour { get; set; } = "#D32F2F";    // Red

    public bool PeakTrackingEnabled { get; set; } = true;
    public string PeakPlusColour { get; set; } = "#000000";
    public string PeakMinusColour { get; set; } = "#000000";

    public string Units { get; set; } = "mm";
}
