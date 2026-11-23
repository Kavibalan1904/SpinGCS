using SpinGCS.Domain.Enums;

namespace SpinGCS.Application.Processing;

public interface IFilter
{
    FilterType Type { get; }
    int WindowSize { get; }
    double Process(double input);
    void Reset();
}

public class PassThroughFilter : IFilter
{
    public FilterType Type => FilterType.None;
    public int WindowSize => 1;

    public double Process(double input) => input;
    public void Reset() { }
}

public class MovingAverageFilter : IFilter
{
    private readonly double[] _buffer;
    private int _count;
    private int _index;
    private double _sum;

    public FilterType Type => FilterType.MovingAverage;
    public int WindowSize { get; }

    public MovingAverageFilter(int windowSize)
    {
        WindowSize = Math.Max(1, windowSize);
        _buffer = new double[WindowSize];
    }

    public double Process(double input)
    {
        if (_count < WindowSize)
        {
            _buffer[_index] = input;
            _sum += input;
            _count++;
            _index = (_index + 1) % WindowSize;
            return _sum / _count;
        }

        _sum -= _buffer[_index];
        _buffer[_index] = input;
        _sum += input;
        _index = (_index + 1) % WindowSize;
        return _sum / WindowSize;
    }

    public void Reset()
    {
        _count = 0;
        _index = 0;
        _sum = 0.0;
        Array.Clear(_buffer, 0, _buffer.Length);
    }
}

public class MedianFilter : IFilter
{
    private readonly double[] _buffer;
    private readonly double[] _sorted;
    private int _count;
    private int _index;

    public FilterType Type => FilterType.Median;
    public int WindowSize { get; }

    public MedianFilter(int windowSize)
    {
        WindowSize = Math.Max(1, windowSize);
        _buffer = new double[WindowSize];
        _sorted = new double[WindowSize];
    }

    public double Process(double input)
    {
        _buffer[_index] = input;
        _index = (_index + 1) % WindowSize;
        if (_count < WindowSize)
        {
            _count++;
        }

        Array.Copy(_buffer, _sorted, _count);
        Array.Sort(_sorted, 0, _count);

        if (_count % 2 == 1)
        {
            return _sorted[_count / 2];
        }

        int mid = _count / 2;
        return (_sorted[mid - 1] + _sorted[mid]) / 2.0;
    }

    public void Reset()
    {
        _count = 0;
        _index = 0;
        Array.Clear(_buffer, 0, _buffer.Length);
    }
}

public static class FilterFactory
{
    public static IFilter Create(FilterType type, int windowSize) => type switch
    {
        FilterType.MovingAverage => new MovingAverageFilter(windowSize),
        FilterType.Median => new MedianFilter(windowSize),
        _ => new PassThroughFilter()
    };
}
