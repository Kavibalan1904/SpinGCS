using CommunityToolkit.Mvvm.ComponentModel;
using SpinGCS.Application.Parts;

namespace SpinGCS.App.ViewModels.Pages;

public partial class ProbeOverlayViewModel : ObservableObject
{
    public int CharacteristicId { get; }
    public CharacteristicTileViewModel Tile { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHorizontal))]
    [NotifyPropertyChangedFor(nameof(IsVertical))]
    [NotifyPropertyChangedFor(nameof(IsDial))]
    [NotifyPropertyChangedFor(nameof(IsDro))]
    [NotifyPropertyChangedFor(nameof(IsPill))]
    private string _visualFormat = "Horizontal";

    public bool IsHorizontal => VisualFormat == "Horizontal";
    public bool IsVertical => VisualFormat == "Vertical";
    public bool IsDial => VisualFormat == "Dial";
    public bool IsDro => VisualFormat == "Dro";
    public bool IsPill => VisualFormat == "Pill";

    [ObservableProperty]
    private double _xPercent = 0.5;

    [ObservableProperty]
    private double _yPercent = 0.5;

    [ObservableProperty]
    private double _canvasX;

    [ObservableProperty]
    private double _canvasY;

    [ObservableProperty]
    private bool _hasPointer;

    [ObservableProperty]
    private double _targetXPercent = 0.5;

    [ObservableProperty]
    private double _targetYPercent = 0.5;

    [ObservableProperty]
    private double _targetCanvasX;

    [ObservableProperty]
    private double _targetCanvasY;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CardCenterX))]
    [NotifyPropertyChangedFor(nameof(CardCenterY))]
    private double _scale = 1.0;

    partial void OnScaleChanged(double value)
    {
        double clamped = Math.Clamp(value, 0.5, 2.0);
        if (Math.Abs(clamped - value) > 0.001)
        {
            Scale = clamped;
        }
    }

    public double CardCenterX => CanvasX + (125 * Scale);
    public double CardCenterY => CanvasY + (50 * Scale);

    [ObservableProperty]
    private double _dialValue;

    public double DialLsl => (double)Tile.Lsl;
    public double DialUsl => (double)Tile.Usl;
    public double DialWarnLow
    {
        get
        {
            double halfTol = (double)(Tile.Usl - Tile.Lsl) / 2.0;
            return (double)Tile.Nominal - halfTol * (Tile.WarningPercent / 100.0);
        }
    }
    public double DialWarnHigh
    {
        get
        {
            double halfTol = (double)(Tile.Usl - Tile.Lsl) / 2.0;
            return (double)Tile.Nominal + halfTol * (Tile.WarningPercent / 100.0);
        }
    }
    public double DialScaleMin
    {
        get
        {
            double tol = Math.Max(0.001, (double)(Tile.Usl - Tile.Lsl));
            return (double)Tile.Lsl - tol * 0.5;
        }
    }
    public double DialScaleMax
    {
        get
        {
            double tol = Math.Max(0.001, (double)(Tile.Usl - Tile.Lsl));
            return (double)Tile.Usl + tol * 0.5;
        }
    }

    public ProbeOverlayViewModel(ProbeOverlayItem model, CharacteristicTileViewModel tile)
    {
        CharacteristicId = model.CharacteristicId;
        Tile = tile;
        _visualFormat = string.IsNullOrWhiteSpace(model.VisualFormat) ? "Horizontal" : model.VisualFormat;
        _xPercent = Math.Clamp(model.XPercent, 0.0, 0.95);
        _yPercent = Math.Clamp(model.YPercent, 0.0, 0.95);
        _hasPointer = model.HasPointer;
        _targetXPercent = Math.Clamp(model.TargetXPercent > 0 ? model.TargetXPercent : model.XPercent + 0.08, 0.02, 0.98);
        _targetYPercent = Math.Clamp(model.TargetYPercent > 0 ? model.TargetYPercent : model.YPercent + 0.12, 0.02, 0.98);
        _scale = Math.Clamp(model.Scale > 0 ? model.Scale : 1.0, 0.5, 2.0);
        _dialValue = (double)tile.CurrentValue;

        tile.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CharacteristicTileViewModel.CurrentValue))
            {
                DialValue = (double)Tile.CurrentValue;
            }
        };
    }

    public void UpdatePixelPosition(double canvasWidth, double canvasHeight)
    {
        if (canvasWidth <= 0 || canvasHeight <= 0) return;
        CanvasX = Math.Clamp(XPercent * canvasWidth, 0, Math.Max(0, canvasWidth - 60));
        CanvasY = Math.Clamp(YPercent * canvasHeight, 0, Math.Max(0, canvasHeight - 36));
        TargetCanvasX = Math.Clamp(TargetXPercent * canvasWidth, 0, canvasWidth);
        TargetCanvasY = Math.Clamp(TargetYPercent * canvasHeight, 0, canvasHeight);
        OnPropertyChanged(nameof(CardCenterX));
        OnPropertyChanged(nameof(CardCenterY));
    }

    public ProbeOverlayItem ToModel() => new()
    {
        CharacteristicId = CharacteristicId,
        VisualFormat = VisualFormat,
        XPercent = XPercent,
        YPercent = YPercent,
        HasPointer = HasPointer,
        TargetXPercent = TargetXPercent,
        TargetYPercent = TargetYPercent,
        Scale = Scale
    };
}
