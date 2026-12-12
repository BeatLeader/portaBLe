namespace portaBLe.Balance;

public static class Statistics
{
    // 0 when empty
    public static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        if (sorted.Length == 0) return 0;
        int middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    // Slope of the least squares line of y on x, 0 with under 3 points
    public static double RegressionSlope(List<double> x, List<double> y)
    {
        if (x.Count < 3) return 0;
        double meanX = x.Average(), meanY = y.Average();
        double covariance = 0, variance = 0;
        for (int i = 0; i < x.Count; i++)
        {
            covariance += (x[i] - meanX) * (y[i] - meanY);
            variance += (x[i] - meanX) * (x[i] - meanX);
        }
        return variance > 0 ? covariance / variance : 0;
    }
}
