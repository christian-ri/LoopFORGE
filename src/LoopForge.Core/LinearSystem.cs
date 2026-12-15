namespace LoopForge.Core;

internal static class LinearSystem
{
    // Sparse upper triangle of C diag(slope) C^T. For monotone edges the matrix is
    // positive definite unless a cycle has zero incremental resistance.
    internal static double[] Sparse(List<int[]> cycles, double[] slope, double[] rhs)
    {
        int n = cycles.Count;
        var rows = Enumerable.Range(0, n).Select(_ => new SortedDictionary<int, double>()).ToArray();
        for (int e = 0; e < slope.Length; e++)
        {
            var active = Enumerable.Range(0, n).Where(k => cycles[k][e] != 0).ToArray();
            foreach (int i in active)
                foreach (int j in active.Where(j => j >= i))
                    rows[i][j] = rows[i].GetValueOrDefault(j) + cycles[i][e] * cycles[j][e] * slope[e];
        }
        double scale = rows.Max(row => row.Values.Max(Math.Abs));
        for (int i = 0; i < n; i++)
        {
            var pivot = rows[i][i];
            if (!double.IsFinite(scale) || pivot <= scale * 1e-14)
                throw new EngineeringException(Status.NON_CONVERGED, "solver.singular", "Zero or ill-conditioned sparse pivot.");
            foreach (var (j, coefficient) in rows[i])
            {
                if (j == i || coefficient == 0) continue;
                double ratio = coefficient / pivot;
                foreach (var (k, value) in rows[i])
                    if (k >= j) rows[j][k] = rows[j].GetValueOrDefault(k) - ratio * value;
                rhs[j] -= ratio * rhs[i];
            }
        }
        for (int i = n - 1; i >= 0; i--)
        {
            foreach (var (j, value) in rows[i]) if (j > i) rhs[i] -= value * rhs[j];
            rhs[i] /= rows[i][i];
        }
        return rhs;
    }

    // Gaussian elimination with partial pivoting for small dense systems.
    internal static double[] Solve(double[,] matrix, double[] right)
    {
        int count = right.Length;
        double scale = matrix.Cast<double>().Max(Math.Abs);
        for (int i = 0; i < count; i++)
        {
            int pivot = i;
            for (int j = i + 1; j < count; j++)
                if (Math.Abs(matrix[j, i]) > Math.Abs(matrix[pivot, i])) pivot = j;
            if (!double.IsFinite(scale) || Math.Abs(matrix[pivot, i]) <= 1e-14 * scale)
                throw new EngineeringException(Status.NON_CONVERGED, "solver.singular",
                    "Equations are singular or ill-conditioned. Check independent boundaries and resistance data.");
            for (int k = i; k < count; k++)
                (matrix[i, k], matrix[pivot, k]) = (matrix[pivot, k], matrix[i, k]);
            (right[i], right[pivot]) = (right[pivot], right[i]);
            for (int j = i + 1; j < count; j++)
            {
                double factor = matrix[j, i] / matrix[i, i];
                for (int k = i; k < count; k++) matrix[j, k] -= factor * matrix[i, k];
                right[j] -= factor * right[i];
            }
        }
        for (int i = count - 1; i >= 0; i--)
        {
            for (int j = i + 1; j < count; j++) right[i] -= matrix[i, j] * right[j];
            right[i] /= matrix[i, i];
        }
        return right;
    }
}
