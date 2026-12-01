namespace SpinGCS.Spc;

public static class SpcCalculations
{
    public static double CalculateMean(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return 0.0;
        double sum = 0.0;
        for (int i = 0; i < values.Count; i++)
        {
            sum += values[i];
        }
        return sum / values.Count;
    }

    public static double CalculateRange(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return 0.0;
        double min = values[0];
        double max = values[0];
        for (int i = 1; i < values.Count; i++)
        {
            if (values[i] < min) min = values[i];
            if (values[i] > max) max = values[i];
        }
        return max - min;
    }

    public static (double Min, double Max) CalculateMinMax(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return (0.0, 0.0);
        double min = values[0];
        double max = values[0];
        for (int i = 1; i < values.Count; i++)
        {
            double v = values[i];
            if (v < min) min = v;
            if (v > max) max = v;
        }
        return (min, max);
    }

    public static double CalculateSampleStdDev(IReadOnlyList<double> values)
    {
        if (values.Count < 2) return 0.0;
        double mean = CalculateMean(values);
        double sumOfSquares = 0.0;
        for (int i = 0; i < values.Count; i++)
        {
            double diff = values[i] - mean;
            sumOfSquares += diff * diff;
        }
        return Math.Sqrt(sumOfSquares / (values.Count - 1));
    }
}
