using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Solvers.Nonlinear;

/// <summary>
/// Specifies the geometric stiffness (<c>K_G</c>) formulation used for second-order P-Delta analysis.
/// </summary>
public enum PDeltaFormulation
{
    /// <summary>
    /// Full consistent cubic-Hermite geometric stiffness matrix capturing both member-chord
    /// <c>P-Δ</c> sway and member-curvature <c>P-δ</c> effects for 3D frame elements
    /// (and string stiffness for truss elements).
    /// </summary>
    Consistent = 0,

    /// <summary>
    /// Chord-rotation string stiffness (<c>N / L</c>) capturing large-displacement <c>P-Δ</c> sway only.
    /// </summary>
    StringStiffness = 1,
}

/// <summary>
/// Builds local geometric stiffness matrices (<c>K_G</c>) for 3D frame and truss elements
/// in canonical SI units (<c>N</c>, <c>m</c>, <c>rad</c>).
/// </summary>
/// <remarks>
/// <para>
/// DOF ordering matches <see cref="Elements.FrameElementStiffness"/>:
/// <c>[u_i, v_i, w_i, θx_i, θy_i, θz_i, u_j, v_j, w_j, θx_j, θy_j, θz_j]</c>.
/// </para>
/// <para>
/// Sign convention for <c>axialForceNewtons</c> (<c>N</c>): positive (<c>N &gt; 0</c>) denotes
/// axial tension (geometric stiffening), and negative (<c>N &lt; 0</c>) denotes axial compression
/// (geometric softening / P-Delta amplification).
/// </para>
/// </remarks>
public static class GeometricStiffnessMatrix
{
    /// <summary>
    /// Builds the consistent <c>12x12</c> local geometric stiffness matrix <c>K_G</c> for a 3D frame element
    /// under axial force <paramref name="axialForceNewtons"/> (+ tension, - compression).
    /// </summary>
    /// <param name="axialForceNewtons">Internal axial force <c>N</c> in Newtons (+ tension, - compression).</param>
    /// <param name="lengthMeters">Clear span length <c>L</c> in meters (&gt; 0).</param>
    /// <param name="kGeomLocal12x12">Destination row-major <c>12x12</c> span (length at least 144).</param>
    /// <param name="formulation">Geometric stiffness formulation (consistent cubic-Hermite or string stiffness).</param>
    public static void BuildLocalFrameGeometricStiffness3D(
        double axialForceNewtons,
        double lengthMeters,
        Span<double> kGeomLocal12x12,
        PDeltaFormulation formulation = PDeltaFormulation.Consistent)
    {
        if (!double.IsFinite(axialForceNewtons))
        {
            throw new ArgumentOutOfRangeException(
                nameof(axialForceNewtons), axialForceNewtons, "Axial force must be finite.");
        }

        if (!double.IsFinite(lengthMeters) || lengthMeters <= GeometryGuard.DefaultLengthToleranceMeters)
        {
            throw new ArgumentOutOfRangeException(
                nameof(lengthMeters), lengthMeters, "Element length must be strictly positive.");
        }

        if (kGeomLocal12x12.Length < 144)
        {
            throw new ArgumentException("Destination span must have length at least 144.", nameof(kGeomLocal12x12));
        }

        kGeomLocal12x12[..144].Clear();

        if (axialForceNewtons == 0.0)
        {
            return;
        }

        if (formulation == PDeltaFormulation.StringStiffness)
        {
            BuildLocalStringStiffness3D(axialForceNewtons, lengthMeters, kGeomLocal12x12);
            return;
        }

        double l = lengthMeters;
        double nOverL = axialForceNewtons / l;
        double c65 = 1.2 * nOverL;              // 6N / (5L)
        double c10 = 0.1 * axialForceNewtons;   // N / 10
        double c215 = (2.0 / 15.0) * axialForceNewtons * l; // 2NL / 15
        double c130 = (1.0 / 30.0) * axialForceNewtons * l; // NL / 30

        // 1. Local X-Y bending plane: DOFs [1=v_i, 5=θz_i, 7=v_j, 11=θz_j], θz = +dv/dx
        kGeomLocal12x12[(1 * 12) + 1] = c65;
        kGeomLocal12x12[(1 * 12) + 5] = c10;
        kGeomLocal12x12[(1 * 12) + 7] = -c65;
        kGeomLocal12x12[(1 * 12) + 11] = c10;

        kGeomLocal12x12[(5 * 12) + 1] = c10;
        kGeomLocal12x12[(5 * 12) + 5] = c215;
        kGeomLocal12x12[(5 * 12) + 7] = -c10;
        kGeomLocal12x12[(5 * 12) + 11] = -c130;

        kGeomLocal12x12[(7 * 12) + 1] = -c65;
        kGeomLocal12x12[(7 * 12) + 5] = -c10;
        kGeomLocal12x12[(7 * 12) + 7] = c65;
        kGeomLocal12x12[(7 * 12) + 11] = -c10;

        kGeomLocal12x12[(11 * 12) + 1] = c10;
        kGeomLocal12x12[(11 * 12) + 5] = -c130;
        kGeomLocal12x12[(11 * 12) + 7] = -c10;
        kGeomLocal12x12[(11 * 12) + 11] = c215;

        // 2. Local X-Z bending plane: DOFs [2=w_i, 4=θy_i, 8=w_j, 10=θy_j], θy = -dw/dx
        //    Coupling signs flip relative to X-Y plane because θy = -dw/dx.
        kGeomLocal12x12[(2 * 12) + 2] = c65;
        kGeomLocal12x12[(2 * 12) + 4] = -c10;
        kGeomLocal12x12[(2 * 12) + 8] = -c65;
        kGeomLocal12x12[(2 * 12) + 10] = -c10;

        kGeomLocal12x12[(4 * 12) + 2] = -c10;
        kGeomLocal12x12[(4 * 12) + 4] = c215;
        kGeomLocal12x12[(4 * 12) + 8] = c10;
        kGeomLocal12x12[(4 * 12) + 10] = -c130;

        kGeomLocal12x12[(8 * 12) + 2] = -c65;
        kGeomLocal12x12[(8 * 12) + 4] = c10;
        kGeomLocal12x12[(8 * 12) + 8] = c65;
        kGeomLocal12x12[(8 * 12) + 10] = c10;

        kGeomLocal12x12[(10 * 12) + 2] = -c10;
        kGeomLocal12x12[(10 * 12) + 4] = -c130;
        kGeomLocal12x12[(10 * 12) + 8] = c10;
        kGeomLocal12x12[(10 * 12) + 10] = c215;
    }

    /// <summary>
    /// Builds the <c>12x12</c> local geometric string-stiffness matrix (<c>N / L</c> on transverse
    /// translations <c>v</c> and <c>w</c>) for a 3D pin-ended truss or chord-only P-Delta element.
    /// </summary>
    /// <param name="axialForceNewtons">Internal axial force <c>N</c> in Newtons (+ tension, - compression).</param>
    /// <param name="lengthMeters">Clear span length <c>L</c> in meters (&gt; 0).</param>
    /// <param name="kGeomLocal12x12">Destination row-major <c>12x12</c> span (length at least 144).</param>
    public static void BuildLocalStringStiffness3D(
        double axialForceNewtons,
        double lengthMeters,
        Span<double> kGeomLocal12x12)
    {
        if (!double.IsFinite(axialForceNewtons))
        {
            throw new ArgumentOutOfRangeException(
                nameof(axialForceNewtons), axialForceNewtons, "Axial force must be finite.");
        }

        if (!double.IsFinite(lengthMeters) || lengthMeters <= GeometryGuard.DefaultLengthToleranceMeters)
        {
            throw new ArgumentOutOfRangeException(
                nameof(lengthMeters), lengthMeters, "Element length must be strictly positive.");
        }

        if (kGeomLocal12x12.Length < 144)
        {
            throw new ArgumentException("Destination span must have length at least 144.", nameof(kGeomLocal12x12));
        }

        kGeomLocal12x12[..144].Clear();

        if (axialForceNewtons == 0.0)
        {
            return;
        }

        double nOverL = axialForceNewtons / lengthMeters;

        // Local Y transverse string stiffness (DOFs 1, 7)
        kGeomLocal12x12[(1 * 12) + 1] = nOverL;
        kGeomLocal12x12[(1 * 12) + 7] = -nOverL;
        kGeomLocal12x12[(7 * 12) + 1] = -nOverL;
        kGeomLocal12x12[(7 * 12) + 7] = nOverL;

        // Local Z transverse string stiffness (DOFs 2, 8)
        kGeomLocal12x12[(2 * 12) + 2] = nOverL;
        kGeomLocal12x12[(2 * 12) + 8] = -nOverL;
        kGeomLocal12x12[(8 * 12) + 2] = -nOverL;
        kGeomLocal12x12[(8 * 12) + 8] = nOverL;
    }

    /// <summary>
    /// Adds the <c>12x12</c> local geometric stiffness matrix directly onto <paramref name="kTotalLocal12x12"/>.
    /// </summary>
    public static void AddLocalFrameGeometricStiffness3D(
        double axialForceNewtons,
        double lengthMeters,
        Span<double> kTotalLocal12x12,
        PDeltaFormulation formulation = PDeltaFormulation.Consistent)
    {
        if (axialForceNewtons == 0.0)
        {
            return;
        }

        Span<double> kGeom = stackalloc double[144];
        BuildLocalFrameGeometricStiffness3D(axialForceNewtons, lengthMeters, kGeom, formulation);
        for (int i = 0; i < 144; i++)
        {
            kTotalLocal12x12[i] += kGeom[i];
        }
    }
}
