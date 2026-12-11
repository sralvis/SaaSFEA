using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Elements;

/// <summary>
/// Builds local and global stiffness matrices for 2D (<c>4x4</c>) and 3D (<c>6x6</c> and <c>12x12</c>)
/// pin-ended axial truss elements in canonical SI units.
/// </summary>
public static class TrussElementStiffness
{
    /// <summary>
    /// Builds the <c>12x12</c> local stiffness matrix for a 3D truss element embedded in the standard
    /// 6-DOF-per-node frame DOF ordering <c>[u_i, v_i, w_i, θx_i, θy_i, θz_i, u_j, v_j, w_j, θx_j, θy_j, θz_j]</c>.
    /// Only axial DOFs (<c>0</c> and <c>6</c>) carry non-zero stiffness <c>EA/L</c>.
    /// </summary>
    /// <param name="elasticModulusPa">Young's modulus <c>E</c> in Pascals (&gt; 0).</param>
    /// <param name="areaM2">Cross-sectional area <c>A</c> in m² (&gt; 0).</param>
    /// <param name="lengthMeters">Element length <c>L</c> in meters (&gt; 0).</param>
    /// <param name="kLocal12x12">Destination row-major <c>12x12</c> span (length at least 144).</param>
    public static void BuildLocalStiffness3D(
        double elasticModulusPa,
        double areaM2,
        double lengthMeters,
        Span<double> kLocal12x12)
    {
        ValidateInputs(elasticModulusPa, areaM2, lengthMeters);
        if (kLocal12x12.Length < 144)
        {
            throw new ArgumentException("Destination span must have length at least 144.", nameof(kLocal12x12));
        }

        kLocal12x12[..144].Clear();
        double eaOverL = elasticModulusPa * areaM2 / lengthMeters;

        kLocal12x12[0] = eaOverL;
        kLocal12x12[6] = -eaOverL;
        kLocal12x12[6 * 12] = -eaOverL;
        kLocal12x12[(6 * 12) + 6] = eaOverL;
    }

    /// <summary>
    /// Builds the <c>4x4</c> local stiffness matrix for a 2D truss element in local DOF ordering
    /// <c>[u_i, v_i, u_j, v_j]</c>.
    /// </summary>
    /// <param name="elasticModulusPa">Young's modulus <c>E</c> in Pascals (&gt; 0).</param>
    /// <param name="areaM2">Cross-sectional area <c>A</c> in m² (&gt; 0).</param>
    /// <param name="lengthMeters">Element length <c>L</c> in meters (&gt; 0).</param>
    /// <param name="kLocal4x4">Destination row-major <c>4x4</c> span (length at least 16).</param>
    public static void BuildLocalStiffness2D(
        double elasticModulusPa,
        double areaM2,
        double lengthMeters,
        Span<double> kLocal4x4)
    {
        ValidateInputs(elasticModulusPa, areaM2, lengthMeters);
        if (kLocal4x4.Length < 16)
        {
            throw new ArgumentException("Destination span must have length at least 16.", nameof(kLocal4x4));
        }

        kLocal4x4[..16].Clear();
        double eaOverL = elasticModulusPa * areaM2 / lengthMeters;

        kLocal4x4[0] = eaOverL;
        kLocal4x4[2] = -eaOverL;
        kLocal4x4[8] = -eaOverL;
        kLocal4x4[10] = eaOverL;
    }

    /// <summary>
    /// Builds the <c>4x4</c> global stiffness matrix for a 2D truss element in the X-Y plane
    /// (<c>[Dx_i, Dy_i, Dx_j, Dy_j]</c>).
    /// </summary>
    /// <param name="elasticModulusPa">Young's modulus <c>E</c> in Pascals (&gt; 0).</param>
    /// <param name="areaM2">Cross-sectional area <c>A</c> in m² (&gt; 0).</param>
    /// <param name="dx">Global X projection <c>X_j - X_i</c> in meters.</param>
    /// <param name="dy">Global Y projection <c>Y_j - Y_i</c> in meters.</param>
    /// <param name="kGlobal4x4">Destination row-major <c>4x4</c> span (length at least 16).</param>
    public static void BuildGlobalStiffness2D(
        double elasticModulusPa,
        double areaM2,
        double dx,
        double dy,
        Span<double> kGlobal4x4)
    {
        double length = Math.Sqrt((dx * dx) + (dy * dy));
        ValidateInputs(elasticModulusPa, areaM2, length);
        if (kGlobal4x4.Length < 16)
        {
            throw new ArgumentException("Destination span must have length at least 16.", nameof(kGlobal4x4));
        }

        double c = dx / length;
        double s = dy / length;
        double k = elasticModulusPa * areaM2 / length;
        double cc = k * c * c;
        double ss = k * s * s;
        double cs = k * c * s;

        kGlobal4x4[0] = cc;  kGlobal4x4[1] = cs;  kGlobal4x4[2] = -cc; kGlobal4x4[3] = -cs;
        kGlobal4x4[4] = cs;  kGlobal4x4[5] = ss;  kGlobal4x4[6] = -cs; kGlobal4x4[7] = -ss;
        kGlobal4x4[8] = -cc; kGlobal4x4[9] = -cs; kGlobal4x4[10] = cc; kGlobal4x4[11] = cs;
        kGlobal4x4[12] = -cs; kGlobal4x4[13] = -ss; kGlobal4x4[14] = cs; kGlobal4x4[15] = ss;
    }

    private static void ValidateInputs(double elasticModulusPa, double areaM2, double lengthMeters)
    {
        GeometryGuard.EnsurePositive(elasticModulusPa);
        GeometryGuard.EnsurePositive(areaM2);
        if (!double.IsFinite(lengthMeters) || lengthMeters <= GeometryGuard.DefaultLengthToleranceMeters)
        {
            throw new ArgumentOutOfRangeException(nameof(lengthMeters), lengthMeters, "Element length must be strictly positive.");
        }
    }
}
