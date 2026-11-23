namespace SpinGCS.Spc;

public readonly record struct SpcFactors(double A2, double D3, double D4, double D2);

public static class SpcConstants
{
    private static readonly Dictionary<int, SpcFactors> Factors = new()
    {
        [2] = new SpcFactors(1.880, 0.000, 3.267, 1.128),
        [3] = new SpcFactors(1.023, 0.000, 2.574, 1.693),
        [4] = new SpcFactors(0.729, 0.000, 2.282, 2.059),
        [5] = new SpcFactors(0.577, 0.000, 2.114, 2.326),
        [6] = new SpcFactors(0.483, 0.000, 2.004, 2.534),
        [7] = new SpcFactors(0.419, 0.076, 1.924, 2.704),
        [8] = new SpcFactors(0.373, 0.136, 1.864, 2.847),
        [9] = new SpcFactors(0.337, 0.184, 1.816, 2.970),
        [10] = new SpcFactors(0.308, 0.223, 1.777, 3.078)
    };

    public static SpcFactors GetFactors(int subgroupSize)
    {
        if (subgroupSize < 2 || subgroupSize > 10)
        {
            throw new ArgumentOutOfRangeException(
                nameof(subgroupSize),
                $"Subgroup size must be between 2 and 10, received {subgroupSize}");
        }

        return Factors[subgroupSize];
    }
}
