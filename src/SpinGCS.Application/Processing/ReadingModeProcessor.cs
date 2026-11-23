using SpinGCS.Domain.Enums;

namespace SpinGCS.Application.Processing;

public readonly record struct LinearityPoint(double Raw, double True);

public class LinearityInterpolator
{
    private readonly LinearityPoint[] _points;

    public LinearityInterpolator(IEnumerable<LinearityPoint> points)
    {
        _points = points.OrderBy(p => p.Raw).ToArray();
    }

    public double Interpolate(double raw)
    {
        if (_points.Length == 0) return raw;
        if (_points.Length == 1) return _points[0].True;

        // Clamping or extrapolation outside defined points
        if (raw <= _points[0].Raw)
        {
            double slope = (_points[1].True - _points[0].True) / (_points[1].Raw - _points[0].Raw);
            return _points[0].True + slope * (raw - _points[0].Raw);
        }

        if (raw >= _points[^1].Raw)
        {
            double slope = (_points[^1].True - _points[^2].True) / (_points[^1].Raw - _points[^2].Raw);
            return _points[^1].True + slope * (raw - _points[^1].Raw);
        }

        // Piecewise linear interpolation
        for (int i = 0; i < _points.Length - 1; i++)
        {
            if (raw >= _points[i].Raw && raw <= _points[i + 1].Raw)
            {
                double fraction = (raw - _points[i].Raw) / (_points[i + 1].Raw - _points[i].Raw);
                return _points[i].True + fraction * (_points[i + 1].True - _points[i].True);
            }
        }

        return raw;
    }
}

public class StabilityGate
{
    private readonly double _stabilityBand;
    private readonly TimeSpan _requiredDuration;
    private DateTime? _stableSince;
    private double? _baselineValue;

    public StabilityGate(double stabilityBand, TimeSpan requiredDuration)
    {
        _stabilityBand = stabilityBand;
        _requiredDuration = requiredDuration;
    }

    public bool CheckStability(double value, DateTime timestampUtc)
    {
        if (!_baselineValue.HasValue || !_stableSince.HasValue)
        {
            _baselineValue = value;
            _stableSince = timestampUtc;
            return false;
        }

        if (Math.Abs(value - _baselineValue.Value) <= _stabilityBand)
        {
            return (timestampUtc - _stableSince.Value) >= _requiredDuration;
        }

        // Deviated outside band; reset stability window
        _baselineValue = value;
        _stableSince = timestampUtc;
        return false;
    }

    public void Reset()
    {
        _baselineValue = null;
        _stableSince = null;
    }
}

public class ReadingModeProcessor
{
    private readonly ReadingMode _mode;
    private readonly StabilityGate? _stabilityGate;
    private double _min = double.PositiveInfinity;
    private double _max = double.NegativeInfinity;
    private double _lastHoldValue;
    private bool _holdLatched;
    private bool _isCapturing;

    public ReadingMode Mode => _mode;
    public bool IsHoldLatched => _holdLatched;

    public ReadingModeProcessor(ReadingMode mode, StabilityGate? stabilityGate = null)
    {
        _mode = mode;
        _stabilityGate = stabilityGate;
    }

    public void StartCycle()
    {
        _min = double.PositiveInfinity;
        _max = double.NegativeInfinity;
        _holdLatched = false;
        _isCapturing = true;
        _stabilityGate?.Reset();
    }

    public void StopCycle()
    {
        _isCapturing = false;
    }

    public double Process(double value, DateTime timestampUtc)
    {
        switch (_mode)
        {
            case ReadingMode.Instant:
                return value;

            case ReadingMode.Min:
                if (_isCapturing && value < _min) _min = value;
                return double.IsPositiveInfinity(_min) ? value : _min;

            case ReadingMode.Max:
                if (_isCapturing && value > _max) _max = value;
                return double.IsNegativeInfinity(_max) ? value : _max;

            case ReadingMode.Tir:
                if (_isCapturing)
                {
                    if (value < _min) _min = value;
                    if (value > _max) _max = value;
                }
                return (double.IsPositiveInfinity(_min) || double.IsNegativeInfinity(_max)) ? 0.0 : (_max - _min);

            case ReadingMode.Hold:
                if (_holdLatched)
                {
                    return _lastHoldValue;
                }
                if (_stabilityGate != null)
                {
                    if (_stabilityGate.CheckStability(value, timestampUtc))
                    {
                        _lastHoldValue = value;
                        _holdLatched = true;
                    }
                }
                else
                {
                    _lastHoldValue = value;
                    _holdLatched = true;
                }
                return _lastHoldValue;

            default:
                return value;
        }
    }

    public void Reset()
    {
        _min = double.PositiveInfinity;
        _max = double.NegativeInfinity;
        _holdLatched = false;
        _isCapturing = false;
        _stabilityGate?.Reset();
    }
}
