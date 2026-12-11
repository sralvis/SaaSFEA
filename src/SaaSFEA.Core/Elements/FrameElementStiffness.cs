using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Elements;

/// <summary>
/// Builds local stiffness matrices and evaluates exact Timoshenko/Euler-Bernoulli shape functions
/// for 2D (<c>6x6</c>) and 3D (<c>12x12</c>) prismatic frame elements in canonical SI units.
/// </summary>
public static class FrameElementStiffness
{
    /// <summary>
    /// Computes the dimensionless Timoshenko transverse shear deformation parameter
    /// <c>Φ = 12 * E * I / (G * A_v * L^2)</c>, returning <c>0.0</c> for Euler-Bernoulli formulation
    /// or when <paramref name="shearAreaM2"/> is zero.
    /// </summary>
    /// <param name="elasticModulusPa">Young's modulus <c>E</c> in Pascals.</param>
    /// <param name="inertiaM4">Bending moment of inertia <c>I</c> in m⁴.</param>
    /// <param name="shearModulusPa">Shear modulus <c>G</c> in Pascals.</param>
    /// <param name="shearAreaM2">Effective shear area <c>A_v</c> in m².</param>
    /// <param name="lengthMeters">Clear span length <c>L</c> in meters.</param>
    /// <param name="includeShearDeformation">Whether Timoshenko shear deformation is active.</param>
    /// <returns>The non-negative dimensionless shear parameter <c>Φ</c>.</returns>
    public static double ComputeShearParameter(
        double elasticModulusPa,
        double inertiaM4,
        double shearModulusPa,
        double shearAreaM2,
        double lengthMeters,
        bool includeShearDeformation)
    {
        if (!includeShearDeformation || shearAreaM2 <= 0.0)
        {
            return 0.0;
        }

        GeometryGuard.EnsurePositive(elasticModulusPa);
        GeometryGuard.EnsurePositive(inertiaM4);
        GeometryGuard.EnsurePositive(shearModulusPa);
        GeometryGuard.EnsurePositive(lengthMeters);

        return 12.0 * elasticModulusPa * inertiaM4 / (shearModulusPa * shearAreaM2 * lengthMeters * lengthMeters);
    }

    /// <summary>
    /// Builds the <c>12x12</c> local stiffness matrix for a 3D Euler-Bernoulli or Timoshenko frame element
    /// in DOF order <c>[u_i, v_i, w_i, θx_i, θy_i, θz_i, u_j, v_j, w_j, θx_j, θy_j, θz_j]</c>.
    /// </summary>
    /// <param name="elasticModulusPa">Young's modulus <c>E</c> in Pascals (&gt; 0).</param>
    /// <param name="shearModulusPa">Shear modulus <c>G</c> in Pascals (&gt; 0).</param>
    /// <param name="areaM2">Cross-sectional area <c>A</c> in m² (&gt; 0).</param>
    /// <param name="inertiaYM4">Second moment of area about local Y (<c>I_y</c>, X-Z bending) in m⁴ (&gt; 0).</param>
    /// <param name="inertiaZM4">Second moment of area about local Z (<c>I_z</c>, X-Y bending) in m⁴ (&gt; 0).</param>
    /// <param name="torsionalConstantM4">Torsional constant <c>J</c> in m⁴ (&gt;= 0).</param>
    /// <param name="shearAreaYM2">Effective shear area along local Y (<c>A_vy</c>, X-Y bending) in m² (&gt;= 0).</param>
    /// <param name="shearAreaZM2">Effective shear area along local Z (<c>A_vz</c>, X-Z bending) in m² (&gt;= 0).</param>
    /// <param name="lengthMeters">Clear span length <c>L</c> in meters (&gt; 0).</param>
    /// <param name="includeShearDeformation">Whether to include Timoshenko transverse shear deformation.</param>
    /// <param name="kLocal12x12">Destination row-major <c>12x12</c> span (length at least 144).</param>
    public static void BuildLocalStiffness3D(
        double elasticModulusPa,
        double shearModulusPa,
        double areaM2,
        double inertiaYM4,
        double inertiaZM4,
        double torsionalConstantM4,
        double shearAreaYM2,
        double shearAreaZM2,
        double lengthMeters,
        bool includeShearDeformation,
        Span<double> kLocal12x12)
    {
        GeometryGuard.EnsurePositive(elasticModulusPa);
        GeometryGuard.EnsurePositive(shearModulusPa);
        GeometryGuard.EnsurePositive(areaM2);
        GeometryGuard.EnsurePositive(inertiaYM4);
        GeometryGuard.EnsurePositive(inertiaZM4);
        GeometryGuard.EnsureNonNegative(torsionalConstantM4);
        GeometryGuard.EnsureNonNegative(shearAreaYM2);
        GeometryGuard.EnsureNonNegative(shearAreaZM2);
        if (!double.IsFinite(lengthMeters) || lengthMeters <= GeometryGuard.DefaultLengthToleranceMeters)
        {
            throw new ArgumentOutOfRangeException(nameof(lengthMeters), lengthMeters, "Element length must be strictly positive.");
        }

        if (kLocal12x12.Length < 144)
        {
            throw new ArgumentException("Destination span must have length at least 144.", nameof(kLocal12x12));
        }

        kLocal12x12[..144].Clear();

        double l = lengthMeters;
        double l2 = l * l;
        double l3 = l2 * l;

        // 1. Axial (DOFs 0, 6)
        double eaL = elasticModulusPa * areaM2 / l;
        kLocal12x12[0] = eaL;
        kLocal12x12[6] = -eaL;
        kLocal12x12[(6 * 12) + 0] = -eaL;
        kLocal12x12[(6 * 12) + 6] = eaL;

        // 2. Torsion (DOFs 3, 9)
        double gjL = shearModulusPa * torsionalConstantM4 / l;
        kLocal12x12[(3 * 12) + 3] = gjL;
        kLocal12x12[(3 * 12) + 9] = -gjL;
        kLocal12x12[(9 * 12) + 3] = -gjL;
        kLocal12x12[(9 * 12) + 9] = gjL;

        // 3. Bending in local X-Y plane (about local Z: DOFs 1=v_i, 5=θz_i, 7=v_j, 11=θz_j; θz = +dv/dx)
        double phiY = ComputeShearParameter(elasticModulusPa, inertiaZM4, shearModulusPa, shearAreaYM2, l, includeShearDeformation);
        double cz = elasticModulusPa * inertiaZM4 / ((1.0 + phiY) * l3);
        double k12z = 12.0 * cz;
        double k6z = 6.0 * l * cz;
        double k4z = (4.0 + phiY) * l2 * cz;
        double k2z = (2.0 - phiY) * l2 * cz;

        kLocal12x12[(1 * 12) + 1] = k12z;
        kLocal12x12[(1 * 12) + 5] = k6z;
        kLocal12x12[(1 * 12) + 7] = -k12z;
        kLocal12x12[(1 * 12) + 11] = k6z;

        kLocal12x12[(5 * 12) + 1] = k6z;
        kLocal12x12[(5 * 12) + 5] = k4z;
        kLocal12x12[(5 * 12) + 7] = -k6z;
        kLocal12x12[(5 * 12) + 11] = k2z;

        kLocal12x12[(7 * 12) + 1] = -k12z;
        kLocal12x12[(7 * 12) + 5] = -k6z;
        kLocal12x12[(7 * 12) + 7] = k12z;
        kLocal12x12[(7 * 12) + 11] = -k6z;

        kLocal12x12[(11 * 12) + 1] = k6z;
        kLocal12x12[(11 * 12) + 5] = k2z;
        kLocal12x12[(11 * 12) + 7] = -k6z;
        kLocal12x12[(11 * 12) + 11] = k4z;

        // 4. Bending in local X-Z plane (about local Y: DOFs 2=w_i, 4=θy_i, 8=w_j, 10=θy_j; θy = -dw/dx)
        double phiZ = ComputeShearParameter(elasticModulusPa, inertiaYM4, shearModulusPa, shearAreaZM2, l, includeShearDeformation);
        double cy = elasticModulusPa * inertiaYM4 / ((1.0 + phiZ) * l3);
        double k12y = 12.0 * cy;
        double k6y = 6.0 * l * cy;
        double k4y = (4.0 + phiZ) * l2 * cy;
        double k2y = (2.0 - phiZ) * l2 * cy;

        kLocal12x12[(2 * 12) + 2] = k12y;
        kLocal12x12[(2 * 12) + 4] = -k6y;
        kLocal12x12[(2 * 12) + 8] = -k12y;
        kLocal12x12[(2 * 12) + 10] = -k6y;

        kLocal12x12[(4 * 12) + 2] = -k6y;
        kLocal12x12[(4 * 12) + 4] = k4y;
        kLocal12x12[(4 * 12) + 8] = k6y;
        kLocal12x12[(4 * 12) + 10] = k2y;

        kLocal12x12[(8 * 12) + 2] = -k12y;
        kLocal12x12[(8 * 12) + 4] = k6y;
        kLocal12x12[(8 * 12) + 8] = k12y;
        kLocal12x12[(8 * 12) + 10] = k6y;

        kLocal12x12[(10 * 12) + 2] = -k6y;
        kLocal12x12[(10 * 12) + 4] = k2y;
        kLocal12x12[(10 * 12) + 8] = k6y;
        kLocal12x12[(10 * 12) + 10] = k4y;
    }

    /// <summary>
    /// Builds the <c>6x6</c> local stiffness matrix for a 2D Euler-Bernoulli or Timoshenko frame element
    /// in the local X-Y plane with DOF ordering <c>[u_i, v_i, θz_i, u_j, v_j, θz_j]</c>.
    /// </summary>
    /// <param name="elasticModulusPa">Young's modulus <c>E</c> in Pascals (&gt; 0).</param>
    /// <param name="shearModulusPa">Shear modulus <c>G</c> in Pascals (&gt; 0).</param>
    /// <param name="areaM2">Cross-sectional area <c>A</c> in m² (&gt; 0).</param>
    /// <param name="inertiaZM4">In-plane bending moment of inertia <c>I_z</c> in m⁴ (&gt; 0).</param>
    /// <param name="shearAreaYM2">Effective shear area <c>A_vy</c> in m² (&gt;= 0).</param>
    /// <param name="lengthMeters">Clear span length <c>L</c> in meters (&gt; 0).</param>
    /// <param name="includeShearDeformation">Whether to include Timoshenko transverse shear deformation.</param>
    /// <param name="kLocal6x6">Destination row-major <c>6x6</c> span (length at least 36).</param>
    public static void BuildLocalStiffness2D(
        double elasticModulusPa,
        double shearModulusPa,
        double areaM2,
        double inertiaZM4,
        double shearAreaYM2,
        double lengthMeters,
        bool includeShearDeformation,
        Span<double> kLocal6x6)
    {
        GeometryGuard.EnsurePositive(elasticModulusPa);
        GeometryGuard.EnsurePositive(shearModulusPa);
        GeometryGuard.EnsurePositive(areaM2);
        GeometryGuard.EnsurePositive(inertiaZM4);
        GeometryGuard.EnsureNonNegative(shearAreaYM2);
        if (!double.IsFinite(lengthMeters) || lengthMeters <= GeometryGuard.DefaultLengthToleranceMeters)
        {
            throw new ArgumentOutOfRangeException(nameof(lengthMeters), lengthMeters, "Element length must be strictly positive.");
        }

        if (kLocal6x6.Length < 36)
        {
            throw new ArgumentException("Destination span must have length at least 36.", nameof(kLocal6x6));
        }

        kLocal6x6[..36].Clear();

        double l = lengthMeters;
        double l2 = l * l;
        double l3 = l2 * l;

        double eaL = elasticModulusPa * areaM2 / l;
        kLocal6x6[0] = eaL;
        kLocal6x6[3] = -eaL;
        kLocal6x6[(3 * 6) + 0] = -eaL;
        kLocal6x6[(3 * 6) + 3] = eaL;

        double phi = ComputeShearParameter(elasticModulusPa, inertiaZM4, shearModulusPa, shearAreaYM2, l, includeShearDeformation);
        double c = elasticModulusPa * inertiaZM4 / ((1.0 + phi) * l3);
        double k12 = 12.0 * c;
        double k6 = 6.0 * l * c;
        double k4 = (4.0 + phi) * l2 * c;
        double k2 = (2.0 - phi) * l2 * c;

        kLocal6x6[(1 * 6) + 1] = k12;  kLocal6x6[(1 * 6) + 2] = k6;   kLocal6x6[(1 * 6) + 4] = -k12; kLocal6x6[(1 * 6) + 5] = k6;
        kLocal6x6[(2 * 6) + 1] = k6;   kLocal6x6[(2 * 6) + 2] = k4;   kLocal6x6[(2 * 6) + 4] = -k6;  kLocal6x6[(2 * 6) + 5] = k2;
        kLocal6x6[(4 * 6) + 1] = -k12; kLocal6x6[(4 * 6) + 2] = -k6;  kLocal6x6[(4 * 6) + 4] = k12;  kLocal6x6[(4 * 6) + 5] = -k6;
        kLocal6x6[(5 * 6) + 1] = k6;   kLocal6x6[(5 * 6) + 2] = k2;   kLocal6x6[(5 * 6) + 4] = -k6;  kLocal6x6[(5 * 6) + 5] = k4;
    }

    /// <summary>
    /// Evaluates the four exact Timoshenko (or Euler-Bernoulli when <paramref name="phi"/> = 0)
    /// transverse displacement shape functions <c>(N1, N2, N3, N4)</c> at normalized coordinate
    /// <paramref name="xi"/> in <c>[0, 1]</c> for bending in the X-Y plane (<c>[v_i, θz_i, v_j, θz_j]</c>).
    /// </summary>
    /// <param name="xi">Normalized position <c>x / L</c> in <c>[0, 1]</c>.</param>
    /// <param name="lengthMeters">Clear span length <c>L</c> in meters.</param>
    /// <param name="phi">Dimensionless Timoshenko shear parameter <c>Φ</c>.</param>
    public static (double N1, double N2, double N3, double N4) EvaluateDisplacementShapeFunctions(
        double xi,
        double lengthMeters,
        double phi)
    {
        double xi2 = xi * xi;
        double xi3 = xi2 * xi;
        double inv = 1.0 / (1.0 + phi);

        double n1 = inv * (1.0 - (3.0 * xi2) + (2.0 * xi3) + (phi * (1.0 - xi)));
        double n2 = inv * lengthMeters * (xi - (2.0 * xi2) + xi3 + (0.5 * phi * (xi - xi2)));
        double n3 = inv * ((3.0 * xi2) - (2.0 * xi3) + (phi * xi));
        double n4 = inv * lengthMeters * (-xi2 + xi3 - (0.5 * phi * (xi - xi2)));
        return (n1, n2, n3, n4);
    }

    /// <summary>
    /// Evaluates the four exact Timoshenko (or Euler-Bernoulli when <paramref name="phi"/> = 0)
    /// cross-sectional rotation shape functions <c>(Θ1, Θ2, Θ3, Θ4)</c> at normalized coordinate
    /// <paramref name="xi"/> in <c>[0, 1]</c> for bending in the X-Y plane (<c>[v_i, θz_i, v_j, θz_j]</c>).
    /// </summary>
    /// <param name="xi">Normalized position <c>x / L</c> in <c>[0, 1]</c>.</param>
    /// <param name="lengthMeters">Clear span length <c>L</c> in meters.</param>
    /// <param name="phi">Dimensionless Timoshenko shear parameter <c>Φ</c>.</param>
    public static (double T1, double T2, double T3, double T4) EvaluateRotationShapeFunctions(
        double xi,
        double lengthMeters,
        double phi)
    {
        double xi2 = xi * xi;
        double inv = 1.0 / (1.0 + phi);

        double t1 = inv * ((-6.0 * xi) + (6.0 * xi2)) / lengthMeters;
        double t2 = inv * (1.0 - (4.0 * xi) + (3.0 * xi2) + (phi * (1.0 - xi)));
        double t3 = inv * ((6.0 * xi) - (6.0 * xi2)) / lengthMeters;
        double t4 = inv * ((-2.0 * xi) + (3.0 * xi2) + (phi * xi));
        return (t1, t2, t3, t4);
    }
}
