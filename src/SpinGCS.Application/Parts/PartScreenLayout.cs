using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;

namespace SpinGCS.Application.Parts;

public class ProbeOverlayItem
{
    public int CharacteristicId { get; set; }
    public string VisualFormat { get; set; } = "Horizontal";
    public double XPercent { get; set; } = 0.5;
    public double YPercent { get; set; } = 0.5;
    public double Width { get; set; } = 190.0;
    public double Height { get; set; } = 74.0;
    public bool HasPointer { get; set; }
    public double TargetXPercent { get; set; } = 0.5;
    public double TargetYPercent { get; set; } = 0.5;
    public double Scale { get; set; } = 1.0;

    public ProbeOverlayItem Clone() => new()
    {
        CharacteristicId = CharacteristicId,
        VisualFormat = VisualFormat,
        XPercent = XPercent,
        YPercent = YPercent,
        Width = Width,
        Height = Height,
        HasPointer = HasPointer,
        TargetXPercent = TargetXPercent,
        TargetYPercent = TargetYPercent,
        Scale = Scale
    };
}

public class PartScreenLayout
{
    public int VerticalBarsCount { get; set; } = 8;
    public int HorizontalBarsCount { get; set; } = 8;
    public int NumericReadoutCount { get; set; } = 8;
    public string? BackgroundImagePath { get; set; }
    public List<ProbeOverlayItem> ProbeOverlays { get; set; } = [];

    public PartScreenLayout Clone() => new()
    {
        VerticalBarsCount = VerticalBarsCount,
        HorizontalBarsCount = HorizontalBarsCount,
        NumericReadoutCount = NumericReadoutCount,
        BackgroundImagePath = BackgroundImagePath,
        ProbeOverlays = ProbeOverlays.Select(p => p.Clone()).ToList()
    };
}

public interface IPartScreenLayoutService
{
    PartScreenLayout GetLayout(int partId);
    void SaveLayout(int partId, PartScreenLayout layout);
    event Action<int, PartScreenLayout>? LayoutChanged;
}

public class PartScreenLayoutService : IPartScreenLayoutService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _storagePath;
    private readonly ConcurrentDictionary<int, PartScreenLayout> _cache = new();

    public event Action<int, PartScreenLayout>? LayoutChanged;

    public PartScreenLayoutService()
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpinGCS");
        try
        {
            Directory.CreateDirectory(dir);
            _storagePath = Path.Combine(dir, "screen_layouts.json");
            LoadFromDisk();
        }
        catch
        {
            _storagePath = "screen_layouts.json";
        }
    }

    public PartScreenLayout GetLayout(int partId)
    {
        if (_cache.TryGetValue(partId, out var layout))
        {
            return layout.Clone();
        }

        // Return default layout with 8 channels (or fallback 6)
        return new PartScreenLayout { VerticalBarsCount = 8, HorizontalBarsCount = 8, NumericReadoutCount = 8 };
    }

    public void SaveLayout(int partId, PartScreenLayout layout)
    {
        var copy = layout.Clone();
        _cache[partId] = copy;
        PersistToDisk();
        LayoutChanged?.Invoke(partId, copy);
    }

    private void LoadFromDisk()
    {
        try
        {
            if (File.Exists(_storagePath))
            {
                string json = File.ReadAllText(_storagePath);
                var loaded = JsonSerializer.Deserialize<Dictionary<int, PartScreenLayout>>(json);
                if (loaded != null)
                {
                    foreach (var (k, v) in loaded)
                    {
                        _cache[k] = v;
                    }
                }
            }
        }
        catch
        {
            // Fallback to in-memory defaults on IO/JSON exceptions
        }
    }

    private void PersistToDisk()
    {
        try
        {
            string json = JsonSerializer.Serialize(_cache, JsonOptions);
            File.WriteAllText(_storagePath, json);
        }
        catch
        {
            // Non-critical persistence failure
        }
    }
}
