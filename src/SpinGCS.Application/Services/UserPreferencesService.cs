using System.IO;
using System.Text.Json;

namespace SpinGCS.Application.Services;

/// <summary>
/// Persisted user interface and measurement preferences stored in LocalApplicationData.
/// </summary>
public class UserPreferences
{
    public int DecimalPlaces { get; set; } = 3;
    public int? SelectedPartId { get; set; }
    public string SelectedShift { get; set; } = "Shift 1";
    public string SelectedScannerId { get; set; } = string.Empty;
    public string MeasureDisplayMode { get; set; } = "Column";
    public bool IsDarkTheme { get; set; }
    public string DefaultUnits { get; set; } = "mm";
    public int CalibrationExpiryDays { get; set; } = 180;
    public bool AutoBackupOnExit { get; set; }
    public bool RejectAlertEnabled { get; set; } = true;
    public int DialsPerPage { get; set; } = 4;
}

public interface IUserPreferencesService
{
    UserPreferences Current { get; }
    event EventHandler<UserPreferences>? PreferencesChanged;
    void Update(Action<UserPreferences> updateAction);
}

public class UserPreferencesService : IUserPreferencesService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _storagePath;
    private readonly object _sync = new();
    private UserPreferences _current = new();

    public event EventHandler<UserPreferences>? PreferencesChanged;

    public UserPreferences Current
    {
        get
        {
            lock (_sync)
            {
                return new UserPreferences
                {
                    DecimalPlaces = _current.DecimalPlaces,
                    SelectedPartId = _current.SelectedPartId,
                    SelectedShift = _current.SelectedShift,
                    SelectedScannerId = _current.SelectedScannerId,
                    MeasureDisplayMode = _current.MeasureDisplayMode,
                    IsDarkTheme = _current.IsDarkTheme,
                    DefaultUnits = _current.DefaultUnits,
                    CalibrationExpiryDays = _current.CalibrationExpiryDays,
                    AutoBackupOnExit = _current.AutoBackupOnExit,
                    RejectAlertEnabled = _current.RejectAlertEnabled,
                    DialsPerPage = _current.DialsPerPage
                };
            }
        }
    }

    public UserPreferencesService()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpinGCS");
        try
        {
            Directory.CreateDirectory(dir);
            _storagePath = Path.Combine(dir, "user_settings.json");
            LoadFromDisk();
        }
        catch
        {
            _storagePath = "user_settings.json";
        }
    }

    public void Update(Action<UserPreferences> updateAction)
    {
        UserPreferences snapshot;
        lock (_sync)
        {
            updateAction(_current);
            PersistToDisk();
            snapshot = Current;
        }
        PreferencesChanged?.Invoke(this, snapshot);
    }

    private void LoadFromDisk()
    {
        try
        {
            if (File.Exists(_storagePath))
            {
                string json = File.ReadAllText(_storagePath);
                var loaded = JsonSerializer.Deserialize<UserPreferences>(json);
                if (loaded != null)
                {
                    loaded.DecimalPlaces = Math.Clamp(loaded.DecimalPlaces, 0, 6);
                    _current = loaded;
                }
            }
        }
        catch
        {
            // Fallback to defaults on IO/JSON errors
        }
    }

    private void PersistToDisk()
    {
        try
        {
            string json = JsonSerializer.Serialize(_current, JsonOptions);
            File.WriteAllText(_storagePath, json);
        }
        catch
        {
            // Ignore write errors so UI never crashes
        }
    }
}
