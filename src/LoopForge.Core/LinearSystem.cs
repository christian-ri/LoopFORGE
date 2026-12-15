namespace LoopForge.Core;

internal static class LinearSystem
{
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
