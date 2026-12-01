namespace SpinGCS.Spc;

public record XBarRChartData(
    IReadOnlyList<double> SubgroupMeans,
    IReadOnlyList<double> SubgroupRanges,
    double XDoubleBar,
    double RBar,
    double XBarUcl,
    double XBarLcl,
    double RUcl,
    double RLcl,
    IReadOnlyList<RunRuleViolation> Violations);

public record IMrChartData(
    IReadOnlyList<double> Individuals,
    IReadOnlyList<double> MovingRanges,
    double Mean,
    double MrBar,
    double IndividualUcl,
    double IndividualLcl,
    double MrUcl,
    double MrLcl,
    IReadOnlyList<RunRuleViolation> Violations);

public record HistogramBin(double LowerBound, double UpperBound, double Midpoint, int Count, double RelativeFrequency);

public record CapabilityMetrics(
    double Mean,
    double StdDevWithin, // Estimated from RBar / d2 or MRBar / d2
    double StdDevOverall, // Sample standard deviation s
    double Cp,
    double Cpk,
    double Cpu,
    double Cpl,
    double Pp,
    double Ppk,
    double Ppu,
    double Ppl,
    double Target,
    double Usl,
    double Lsl,
    IReadOnlyList<HistogramBin> Bins,
    IReadOnlyList<double> FittedNormalX,
    IReadOnlyList<double> FittedNormalY);

public enum RunRuleType
{
    Rule1_PointBeyond3Sigma,
    Rule2_NinePointsOnOneSideOfCenter,
    Rule3_SixPointsConsecutivelyIncreasingOrDecreasing,
    Rule4_FourteenPointsAlternatingUpAndDown,
    Rule5_TwoOutOfThreeInZoneAOrBeyond,
    Rule6_FourOutOfFiveInZoneBOrBeyond,
    Rule7_FifteenConsecutivePointsInZoneC,
    Rule8_EightConsecutivePointsOutsideZoneC
}

public record RunRuleViolation(
    RunRuleType Rule,
    int PointIndex,
    double Value,
    string Description);

public static class SpcEngine
{
    /// <summary>
    /// Computes X-bar and R chart parameters from subgrouped data.
    /// Each inner list represents one rational subgroup of size n (2 <= n <= 10).
    /// </summary>
    public static XBarRChartData ComputeXBarRChart(IReadOnlyList<IReadOnlyList<double>> subgroups)
    {
        if (subgroups == null || subgroups.Count == 0)
        {
            return new XBarRChartData([], [], 0, 0, 0, 0, 0, 0, []);
        }

        int n = subgroups[0].Count;
        var factors = SpcConstants.GetFactors(n);

        var means = new List<double>(subgroups.Count);
        var ranges = new List<double>(subgroups.Count);

        for (int i = 0; i < subgroups.Count; i++)
        {
            means.Add(SpcCalculations.CalculateMean(subgroups[i]));
            ranges.Add(SpcCalculations.CalculateRange(subgroups[i]));
        }

        double xDoubleBar = SpcCalculations.CalculateMean(means);
        double rBar = SpcCalculations.CalculateMean(ranges);

        // Control Limits for X-bar: XDoubleBar ± A2 * RBar
        double xBarUcl = xDoubleBar + factors.A2 * rBar;
        double xBarLcl = xDoubleBar - factors.A2 * rBar;

        // Control Limits for R: UCL = D4 * RBar, LCL = D3 * RBar
        double rUcl = factors.D4 * rBar;
        double rLcl = factors.D3 * rBar;

        // Estimate sigma for run rules: sigma = (A2 * RBar) / 3
        double sigmaX = (factors.A2 * rBar) / 3.0;
        var violations = EvaluateRunRules(means, xDoubleBar, sigmaX);

        return new XBarRChartData(means, ranges, xDoubleBar, rBar, xBarUcl, xBarLcl, rUcl, rLcl, violations);
    }

    /// <summary>
    /// Computes Individuals & Moving Range (I-MR) chart parameters (n = 1).
    /// Moving range uses span of 2 (d2 = 1.128, D4 = 3.267, D3 = 0).
    /// </summary>
    public static IMrChartData ComputeIMrChart(IReadOnlyList<double> values)
    {
        if (values == null || values.Count == 0)
        {
            return new IMrChartData([], [], 0, 0, 0, 0, 0, 0, []);
        }

        double mean = SpcCalculations.CalculateMean(values);

        var mr = new List<double>(Math.Max(0, values.Count - 1));
        for (int i = 1; i < values.Count; i++)
        {
            mr.Add(Math.Abs(values[i] - values[i - 1]));
        }

        double mrBar = mr.Count > 0 ? SpcCalculations.CalculateMean(mr) : 0.0;
        double d2 = 1.128; // for moving range span of 2
        double sigma = mrBar / d2;

        // Individual limits: Mean ± 3 * (MRBar / 1.128) = Mean ± 2.66 * MRBar
        double indUcl = mean + 3.0 * sigma;
        double indLcl = mean - 3.0 * sigma;

        // Moving range limits: UCL = 3.267 * MRBar, LCL = 0
        double mrUcl = 3.267 * mrBar;
        double mrLcl = 0.0;

        var violations = EvaluateRunRules(values, mean, sigma);

        return new IMrChartData(values, mr, mean, mrBar, indUcl, indLcl, mrUcl, mrLcl, violations);
    }

    /// <summary>
    /// Computes full capability and performance metrics (Cp, Cpk, Pp, Ppk) and histogram bins.
    /// </summary>
    public static CapabilityMetrics ComputeCapability(
        IReadOnlyList<double> values,
        double usl,
        double lsl,
        double? target = null,
        int subgroupSize = 1,
        int binCount = 10)
    {
        if (values == null || values.Count < 2)
        {
            return new CapabilityMetrics(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, target ?? 0, usl, lsl, [], [], []);
        }

        double mean = SpcCalculations.CalculateMean(values);
        double stdDevOverall = SpcCalculations.CalculateSampleStdDev(values);

        // Within-subgroup standard deviation estimation
        double stdDevWithin;
        if (subgroupSize > 1)
        {
            // Subgrouped: R-bar / d2
            int completeSubgroups = values.Count / subgroupSize;
            if (completeSubgroups > 0)
            {
                double sumRanges = 0.0;
                for (int s = 0; s < completeSubgroups; s++)
                {
                    int offset = s * subgroupSize;
                    double gMin = values[offset];
                    double gMax = values[offset];
                    for (int j = 1; j < subgroupSize; j++)
                    {
                        double gVal = values[offset + j];
                        if (gVal < gMin) gMin = gVal;
                        if (gVal > gMax) gMax = gVal;
                    }
                    sumRanges += (gMax - gMin);
                }
                double rBar = sumRanges / completeSubgroups;
                double d2 = SpcConstants.GetFactors(subgroupSize).D2;
                stdDevWithin = rBar / d2;
            }
            else
            {
                stdDevWithin = stdDevOverall;
            }
        }
        else
        {
            // Single readings: MR-bar / d2 (d2 = 1.128)
            double sumMr = 0.0;
            int mrCount = values.Count - 1;
            for (int i = 1; i < values.Count; i++)
            {
                sumMr += Math.Abs(values[i] - values[i - 1]);
            }
            double mrBar = mrCount > 0 ? (sumMr / mrCount) : 0.0;
            stdDevWithin = mrBar / 1.128;
        }

        if (stdDevWithin <= 1e-12) stdDevWithin = stdDevOverall;

        // Process Capability (Within): Cp, Cpk
        double tolerance = usl - lsl;
        double cp = tolerance / (6.0 * stdDevWithin);
        double cpu = (usl - mean) / (3.0 * stdDevWithin);
        double cpl = (mean - lsl) / (3.0 * stdDevWithin);
        double cpk = Math.Min(cpu, cpl);

        // Process Performance (Overall): Pp, Ppk
        double pp = tolerance / (6.0 * stdDevOverall);
        double ppu = (usl - mean) / (3.0 * stdDevOverall);
        double ppl = (mean - lsl) / (3.0 * stdDevOverall);
        double ppk = Math.Min(ppu, ppl);

        // Histogram calculation in single pass
        (double minSample, double maxSample) = SpcCalculations.CalculateMinMax(values);
        double minVal = Math.Min(lsl, minSample);
        double maxVal = Math.Max(usl, maxSample);
        double span = (maxVal - minVal) * 1.05;
        if (span < 1e-12) span = 1.0;
        double start = minVal - (span * 0.025);
        double binWidth = span / binCount;
        double invBinWidth = 1.0 / binWidth;

        int[] binCounts = new int[binCount];
        for (int i = 0; i < values.Count; i++)
        {
            double v = values[i];
            int b = (int)((v - start) * invBinWidth);
            if (b < 0) b = 0;
            else if (b >= binCount) b = binCount - 1;
            binCounts[b]++;
        }

        var bins = new List<HistogramBin>(binCount);
        double invTotal = 1.0 / values.Count;
        for (int b = 0; b < binCount; b++)
        {
            double bLow = start + b * binWidth;
            double bHigh = bLow + binWidth;
            double mid = (bLow + bHigh) * 0.5;
            int count = binCounts[b];
            double relFreq = count * invTotal;
            bins.Add(new HistogramBin(bLow, bHigh, mid, count, relFreq));
        }

        // Fitted Normal Curve points (100 points)
        var normalX = new List<double>(100);
        var normalY = new List<double>(100);
        double step = (maxVal - minVal) / 99.0;
        double normFactor = 1.0 / (stdDevOverall * Math.Sqrt(2.0 * Math.PI));

        for (int i = 0; i < 100; i++)
        {
            double x = minVal + i * step;
            double z = (x - mean) / stdDevOverall;
            double y = normFactor * Math.Exp(-0.5 * z * z);
            normalX.Add(x);
            normalY.Add(y);
        }

        return new CapabilityMetrics(
            mean, stdDevWithin, stdDevOverall, cp, cpk, cpu, cpl, pp, ppk, ppu, ppl,
            target ?? ((usl + lsl) / 2.0), usl, lsl, bins, normalX, normalY);
    }

    /// <summary>
    /// Evaluates Western Electric and Nelson run rules on a sequence of values:
    /// Rule 1: 1 point beyond 3 sigma.
    /// Rule 2: 9 points in a row on the same side of the center line.
    /// Rule 3: 6 points in a row continually increasing or decreasing.
    /// Rule 4: 14 points in a row alternating up and down.
    /// Rule 5: 2 out of 3 points in Zone A (> 2 sigma) on one side of center.
    /// Rule 6: 4 out of 5 points in Zone B (> 1 sigma) on one side of center.
    /// Rule 7: 15 consecutive points in Zone C (< 1 sigma).
    /// Rule 8: 8 consecutive points outside Zone C (> 1 sigma) on either side.
    /// </summary>
    public static IReadOnlyList<RunRuleViolation> EvaluateRunRules(IReadOnlyList<double> points, double center, double sigma)
    {
        var violations = new List<RunRuleViolation>();
        if (points == null || points.Count == 0 || sigma <= 1e-12) return violations;

        // Pre-calculate zone boundaries
        double threeSigma = 3.0 * sigma;
        double twoSigma = 2.0 * sigma;
        double oneSigma = 1.0 * sigma;
        double zoneAPos = center + twoSigma;
        double zoneANeg = center - twoSigma;
        double zoneBPos = center + oneSigma;
        double zoneBNeg = center - oneSigma;

        for (int i = 0; i < points.Count; i++)
        {
            double val = points[i];
            double dev = Math.Abs(val - center);

            // Rule 1: 1 point beyond 3 sigma
            if (dev > threeSigma)
            {
                violations.Add(new RunRuleViolation(
                    RunRuleType.Rule1_PointBeyond3Sigma, i, val,
                    $"Rule 1: Point at index {i} ({val:F4}) is beyond 3 sigma limit."));
            }

            // Rule 2: 9 points in a row on the same side of the center line
            if (i >= 8)
            {
                bool allAbove = true;
                bool allBelow = true;
                for (int k = i - 8; k <= i; k++)
                {
                    double pk = points[k];
                    if (pk <= center) allAbove = false;
                    if (pk >= center) allBelow = false;
                    if (!allAbove && !allBelow) break;
                }
                if (allAbove || allBelow)
                {
                    violations.Add(new RunRuleViolation(
                        RunRuleType.Rule2_NinePointsOnOneSideOfCenter, i, val,
                        $"Rule 2: 9 consecutive points ending at index {i} are on the same side of center line."));
                }
            }

            // Rule 3: 6 points in a row continually increasing or decreasing
            if (i >= 5)
            {
                bool increasing = true;
                bool decreasing = true;
                for (int k = i - 5; k < i; k++)
                {
                    double pCurr = points[k + 1];
                    double pPrev = points[k];
                    if (pCurr <= pPrev) increasing = false;
                    if (pCurr >= pPrev) decreasing = false;
                    if (!increasing && !decreasing) break;
                }
                if (increasing || decreasing)
                {
                    violations.Add(new RunRuleViolation(
                        RunRuleType.Rule3_SixPointsConsecutivelyIncreasingOrDecreasing, i, val,
                        $"Rule 3: 6 consecutive points ending at index {i} are strictly {(increasing ? "increasing" : "decreasing")}."));
                }
            }

            // Rule 4: 14 points alternating up and down
            if (i >= 13)
            {
                bool alternating = true;
                for (int k = i - 13; k < i - 1; k++)
                {
                    double d1 = points[k + 1] - points[k];
                    double d2 = points[k + 2] - points[k + 1];
                    if (d1 * d2 >= 0) { alternating = false; break; }
                }
                if (alternating)
                {
                    violations.Add(new RunRuleViolation(
                        RunRuleType.Rule4_FourteenPointsAlternatingUpAndDown, i, val,
                        $"Rule 4: 14 consecutive points ending at index {i} are alternating up and down."));
                }
            }

            // Rule 5: 2 out of 3 points in Zone A (> 2 sigma) on same side
            if (i >= 2)
            {
                int aboveCount = 0;
                int belowCount = 0;
                for (int k = i - 2; k <= i; k++)
                {
                    double pk = points[k];
                    if (pk > zoneAPos) aboveCount++;
                    if (pk < zoneANeg) belowCount++;
                }
                if (aboveCount >= 2 || belowCount >= 2)
                {
                    violations.Add(new RunRuleViolation(
                        RunRuleType.Rule5_TwoOutOfThreeInZoneAOrBeyond, i, val,
                        $"Rule 5: 2 of 3 points ending at index {i} are in Zone A (> 2 sigma)."));
                }
            }

            // Rule 6: 4 out of 5 points in Zone B (> 1 sigma) on same side
            if (i >= 4)
            {
                int aboveCount = 0;
                int belowCount = 0;
                for (int k = i - 4; k <= i; k++)
                {
                    double pk = points[k];
                    if (pk > zoneBPos) aboveCount++;
                    if (pk < zoneBNeg) belowCount++;
                }
                if (aboveCount >= 4 || belowCount >= 4)
                {
                    violations.Add(new RunRuleViolation(
                        RunRuleType.Rule6_FourOutOfFiveInZoneBOrBeyond, i, val,
                        $"Rule 6: 4 of 5 points ending at index {i} are in Zone B (> 1 sigma)."));
                }
            }

            // Rule 7: 15 consecutive points in Zone C (< 1 sigma)
            if (i >= 14)
            {
                bool allInZoneC = true;
                for (int k = i - 14; k <= i; k++)
                {
                    if (Math.Abs(points[k] - center) >= oneSigma) { allInZoneC = false; break; }
                }
                if (allInZoneC)
                {
                    violations.Add(new RunRuleViolation(
                        RunRuleType.Rule7_FifteenConsecutivePointsInZoneC, i, val,
                        $"Rule 7: 15 consecutive points ending at index {i} are tightly within Zone C (< 1 sigma)."));
                }
            }

            // Rule 8: 8 consecutive points outside Zone C (> 1 sigma on either side)
            if (i >= 7)
            {
                bool allOutsideC = true;
                for (int k = i - 7; k <= i; k++)
                {
                    if (Math.Abs(points[k] - center) <= oneSigma) { allOutsideC = false; break; }
                }
                if (allOutsideC)
                {
                    violations.Add(new RunRuleViolation(
                        RunRuleType.Rule8_EightConsecutivePointsOutsideZoneC, i, val,
                        $"Rule 8: 8 consecutive points ending at index {i} are outside Zone C."));
                }
            }
        }

        return violations;
    }
}
