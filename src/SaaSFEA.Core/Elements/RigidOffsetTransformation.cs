using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Elements;

/// <summary>
/// Applies rigid end-zone offset kinematic and equilibrium transformations (<c>H</c> and <c>H^T</c>)
/// between nodal local coordinates (at nodes I and J) and clear-span local coordinates (at offset faces I' and J').
/// </summary>
/// <remarks>
/// <para>
/// For a start offset <c>a &gt;= 0</c> along <c>+x</c> and end offset <c>b &gt;= 0</c> along <c>-x</c>,
/// rigid-body kinematics gives <c>d_clear = H * d_node</c>:
/// <list type="bullet">
/// <item><description><c>v_I' = v_I + a * θz_I</c>, <c>w_I' = w_I - a * θy_I</c></description></item>
/// <item><description><c>v_J' = v_J - b * θz_J</c>, <c>w_J' = w_J + b * θy_J</c></description></item>
/// </list>
/// All other DOFs map identically. Equilibrium yields <c>f_node = H^T * f_clear</c> and
/// <c>K_node = H^T * K_clear * H</c>.
/// </para>
/// </remarks>
public static class RigidOffsetTransformation
{
    /// <summary>
    /// Transforms a <c>12x12</c> clear-span local stiffness matrix into nodal local coordinates via
    /// <c>K_node = H^T * K_clear * H</c>.
    /// </summary>
    /// <param name="kClear12x12">Row-major <c>12x12</c> stiffness matrix on the clear span.</param>
    /// <param name="startOffsetMeters">Rigid offset length <c>a</c> at node I in meters (&gt;= 0).</param>
    /// <param name="endOffsetMeters">Rigid offset length <c>b</c> at node J in meters (&gt;= 0).</param>
    /// <param name="kNode12x12">Destination row-major <c>12x12</c> stiffness matrix at nodes I and J.</param>
    public static void TransformStiffness12x12(
        ReadOnlySpan<double> kClear12x12,
        double startOffsetMeters,
        double endOffsetMeters,
        Span<double> kNode12x12)
    {
        GeometryGuard.EnsureNonNegative(startOffsetMeters);
        GeometryGuard.EnsureNonNegative(endOffsetMeters);
        if (kClear12x12.Length < 144 || kNode12x12.Length < 144)
        {
            throw new ArgumentException("Stiffness matrix spans must have length at least 144.");
        }

        if (startOffsetMeters == 0.0 && endOffsetMeters == 0.0)
        {
            kClear12x12[..144].CopyTo(kNode12x12);
            return;
        }

        // First compute M = K_clear * H (right-multiplying by H modifies columns 4, 5, 10, 11).
        Span<double> m = stackalloc double[144];
        kClear12x12[..144].CopyTo(m);

        double a = startOffsetMeters;
        double b = endOffsetMeters;

        if (a != 0.0)
        {
            for (int r = 0; r < 12; r++)
            {
                int row = r * 12;
                m[row + 5] += a * m[row + 1];
                m[row + 4] -= a * m[row + 2];
            }
        }

        if (b != 0.0)
        {
            for (int r = 0; r < 12; r++)
            {
                int row = r * 12;
                m[row + 11] -= b * m[row + 7];
                m[row + 10] += b * m[row + 8];
            }
        }

        // Next compute K_node = H^T * M (left-multiplying by H^T modifies rows 4, 5, 10, 11).
        m.CopyTo(kNode12x12);

        if (a != 0.0)
        {
            for (int c = 0; c < 12; c++)
            {
                kNode12x12[(5 * 12) + c] += a * m[(1 * 12) + c];
                kNode12x12[(4 * 12) + c] -= a * m[(2 * 12) + c];
            }
        }

        if (b != 0.0)
        {
            for (int c = 0; c < 12; c++)
            {
                kNode12x12[(11 * 12) + c] -= b * m[(7 * 12) + c];
                kNode12x12[(10 * 12) + c] += b * m[(8 * 12) + c];
            }
        }
    }

    /// <summary>
    /// Transforms a 12-component clear-span local force vector to nodal local coordinates via
    /// <c>f_node = H^T * f_clear</c>.
    /// </summary>
    public static void TransformForceVector12(
        ReadOnlySpan<double> fClear12,
        double startOffsetMeters,
        double endOffsetMeters,
        Span<double> fNode12)
    {
        GeometryGuard.EnsureNonNegative(startOffsetMeters);
        GeometryGuard.EnsureNonNegative(endOffsetMeters);
        if (fClear12.Length < 12 || fNode12.Length < 12)
        {
            throw new ArgumentException("Force vector spans must have length at least 12.");
        }

        fClear12[..12].CopyTo(fNode12);

        if (startOffsetMeters != 0.0)
        {
            fNode12[5] += startOffsetMeters * fClear12[1];
            fNode12[4] -= startOffsetMeters * fClear12[2];
        }

        if (endOffsetMeters != 0.0)
        {
            fNode12[11] -= endOffsetMeters * fClear12[7];
            fNode12[10] += endOffsetMeters * fClear12[8];
        }
    }

    /// <summary>
    /// Transforms a 12-component nodal local displacement vector to clear-span local coordinates via
    /// <c>d_clear = H * d_node</c>.
    /// </summary>
    public static void TransformDisplacementVector12(
        ReadOnlySpan<double> dNode12,
        double startOffsetMeters,
        double endOffsetMeters,
        Span<double> dClear12)
    {
        GeometryGuard.EnsureNonNegative(startOffsetMeters);
        GeometryGuard.EnsureNonNegative(endOffsetMeters);
        if (dNode12.Length < 12 || dClear12.Length < 12)
        {
            throw new ArgumentException("Displacement vector spans must have length at least 12.");
        }

        dNode12[..12].CopyTo(dClear12);

        if (startOffsetMeters != 0.0)
        {
            dClear12[1] += startOffsetMeters * dNode12[5];
            dClear12[2] -= startOffsetMeters * dNode12[4];
        }

        if (endOffsetMeters != 0.0)
        {
            dClear12[7] -= endOffsetMeters * dNode12[11];
            dClear12[8] += endOffsetMeters * dNode12[10];
        }
    }
}
