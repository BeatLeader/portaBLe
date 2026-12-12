namespace portaBLe.Balance.Reweighting;

public static class LinearAlgebra
{
    // target minus its weighted least squares fit on the features (one row per map). Null where target is, or without weight.
    public static double?[] Residuals(double[][] features, double?[] target, double[] weight)
    {
        int mapCount = features.Length;
        var used = Enumerable.Range(0, mapCount).Where(m => target[m] != null && weight[m] > 0).ToList();
        int k = features[0].Length;
        var xtx = new double[k, k];
        var xty = new double[k];
        foreach (var m in used)
        {
            for (int a = 0; a < k; a++)
            {
                xty[a] += weight[m] * features[m][a] * target[m]!.Value;
                for (int b = 0; b < k; b++) xtx[a, b] += weight[m] * features[m][a] * features[m][b];
            }
        }
        for (int a = 0; a < k; a++) xtx[a, a] += 1e-6;   // keeps it solvable (e.g. no OneSaber map, an empty range)
        var beta = Solve(xtx, xty);
        var result = new double?[mapCount];
        foreach (var m in used)
        {
            double predicted = 0;
            for (int a = 0; a < k; a++) predicted += beta[a] * features[m][a];
            result[m] = target[m]!.Value - predicted;
        }
        return result;
    }

    // Gaussian elimination with partial pivoting
    public static double[] Solve(double[,] a, double[] b)
    {
        int n = b.Length;
        var m = (double[,])a.Clone();
        var x = (double[])b.Clone();
        for (int c = 0; c < n; c++)
        {
            int pivot = c;
            for (int r = c + 1; r < n; r++) if (Math.Abs(m[r, c]) > Math.Abs(m[pivot, c])) pivot = r;
            if (pivot != c)
            {
                for (int j = 0; j < n; j++) (m[c, j], m[pivot, j]) = (m[pivot, j], m[c, j]);
                (x[c], x[pivot]) = (x[pivot], x[c]);
            }
            if (Math.Abs(m[c, c]) < 1e-12) continue;
            for (int r = c + 1; r < n; r++)
            {
                double f = m[r, c] / m[c, c];
                for (int j = c; j < n; j++) m[r, j] -= f * m[c, j];
                x[r] -= f * x[c];
            }
        }
        var result = new double[n];
        for (int r = n - 1; r >= 0; r--)
        {
            double sum = x[r];
            for (int j = r + 1; j < n; j++) sum -= m[r, j] * result[j];
            result[r] = Math.Abs(m[r, r]) < 1e-12 ? 0 : sum / m[r, r];
        }
        return result;
    }
}
