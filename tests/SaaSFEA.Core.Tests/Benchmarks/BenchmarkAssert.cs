using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;

namespace SaaSFEA.Core.Tests.Benchmarks;

/// <summary>
/// Shared assertion helpers for industry verification benchmarks enforcing the
/// mandatory <c>&lt;= 0.1%</c> relative tolerance gate and global static equilibrium checks.
/// </summary>
internal static class BenchmarkAssert
{
    /// <summary>
    /// Default relative tolerance (<c>0.1% = 0.001</c>) required across all analytical and industry benchmarks.
    /// </summary>
    public const double DefaultRelativeTolerance = 0.001;

    /// <summary>
    /// Asserts that <paramref name="actual"/> matches <paramref name="expected"/> within
    /// <paramref name="relativeTolerance"/> (default <c>0.1%</c>), falling back to
    /// <paramref name="zeroAbsoluteTolerance"/> when <paramref name="expected"/> is zero.
    /// </summary>
    public static void WithinPercent(
        double expected,
        double actual,
        double relativeTolerance = DefaultRelativeTolerance,
        double zeroAbsoluteTolerance = 1e-6,
        string? label = null)
    {
        double absDiff = Math.Abs(actual - expected);
        string prefix = string.IsNullOrWhiteSpace(label) ? string.Empty : $"[{label}] ";

        if (Math.Abs(expected) <= zeroAbsoluteTolerance)
        {
            Assert.True(
                absDiff <= zeroAbsoluteTolerance,
                $"{prefix}Expected ~0 (±{zeroAbsoluteTolerance:E3}), but got {actual:E6} (diff={absDiff:E3}).");
            return;
        }

        double relErr = absDiff / Math.Abs(expected);
        Assert.True(
            relErr <= relativeTolerance,
            $"{prefix}Expected {expected:G10}, actual {actual:G10}; relative error {relErr * 100.0:F4}% exceeds {relativeTolerance * 100.0:F4}%.");
    }

    /// <summary>
    /// Verifies that the sum of global support reactions equals the negative sum of all applied
    /// nodal loads (force equilibrium in X, Y, Z) for a load case with no member loads.
    /// </summary>
    public static void GlobalForceEquilibriumNodalOnly(
        StructuralModel model,
        LoadCaseResult result,
        double forceToleranceNewtons = 1e-3)
    {
        double appliedFx = 0.0, appliedFy = 0.0, appliedFz = 0.0;
        foreach (NodalLoad nl in model.NodalLoads.Values)
        {
            if (nl.LoadCaseId == result.LoadCaseId)
            {
                appliedFx += nl.Fx.Newtons;
                appliedFy += nl.Fy.Newtons;
                appliedFz += nl.Fz.Newtons;
            }
        }

        double reactFx = 0.0, reactFy = 0.0, reactFz = 0.0;
        foreach (SupportReaction r in result.Reactions.Values)
        {
            reactFx += r.Fx.Newtons;
            reactFy += r.Fy.Newtons;
            reactFz += r.Fz.Newtons;
        }

        Assert.True(
            Math.Abs(appliedFx + reactFx) <= forceToleranceNewtons,
            $"Global Fx equilibrium violated: applied={appliedFx:G8} N, reactions={reactFx:G8} N.");
        Assert.True(
            Math.Abs(appliedFy + reactFy) <= forceToleranceNewtons,
            $"Global Fy equilibrium violated: applied={appliedFy:G8} N, reactions={reactFy:G8} N.");
        Assert.True(
            Math.Abs(appliedFz + reactFz) <= forceToleranceNewtons,
            $"Global Fz equilibrium violated: applied={appliedFz:G8} N, reactions={reactFz:G8} N.");
    }

    /// <summary>
    /// Solves a small dense 3x3 linear system <c>A * x = b</c> using Gaussian elimination with partial pivoting
    /// for independent closed-form slope-deflection verification.
    /// </summary>
    public static (double X0, double X1, double X2) Solve3x3(
        double a00, double a01, double a02,
        double a10, double a11, double a12,
        double a20, double a21, double a22,
        double b0, double b1, double b2)
    {
        double[,] m =
        {
            { a00, a01, a02, b0 },
            { a10, a11, a12, b1 },
            { a20, a21, a22, b2 },
        };

        for (int col = 0; col < 3; col++)
        {
            int pivot = col;
            for (int row = col + 1; row < 3; row++)
            {
                if (Math.Abs(m[row, col]) > Math.Abs(m[pivot, col]))
                {
                    pivot = row;
                }
            }

            if (pivot != col)
            {
                for (int k = col; k < 4; k++)
                {
                    (m[col, k], m[pivot, k]) = (m[pivot, k], m[col, k]);
                }
            }

            double diag = m[col, col];
            for (int row = col + 1; row < 3; row++)
            {
                double factor = m[row, col] / diag;
                for (int k = col; k < 4; k++)
                {
                    m[row, k] -= factor * m[col, k];
                }
            }
        }

        double x2 = m[2, 3] / m[2, 2];
        double x1 = (m[1, 3] - (m[1, 2] * x2)) / m[1, 1];
        double x0 = (m[0, 3] - (m[0, 1] * x1) - (m[0, 2] * x2)) / m[0, 0];
        return (x0, x1, x2);
    }
}
