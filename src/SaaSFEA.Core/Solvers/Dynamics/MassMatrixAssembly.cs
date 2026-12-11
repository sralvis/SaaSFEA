using SaaSFEA.Core.Elements.Shells;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Solvers.Dynamics;

/// <summary>
/// Specifies the element mass matrix discretization formulation used in dynamic and modal analysis.
/// </summary>
public enum MassFormulation
{
    /// <summary>
    /// Consistent mass matrix integrated from the element shape functions (coupled translational and rotational inertia).
    /// </summary>
    Consistent = 0,

    /// <summary>
    /// Diagonal (lumped) mass matrix concentrating element mass equally (or area-weighted) at the corner nodes.
    /// </summary>
    Lumped = 1,
}

/// <summary>
/// Represents an additional concentrated translational and/or rotational lumped mass assigned to a structural node
/// in canonical SI units (<c>kg</c> and <c>kg·m²</c>).
/// </summary>
public sealed record NodalMass
{
    /// <summary>Gets the identifier of the target structural node.</summary>
    public string NodeId { get; }

    /// <summary>Gets the translational mass along global X in kilograms (<c>&gt;= 0</c>).</summary>
    public double MassXKg { get; }

    /// <summary>Gets the translational mass along global Y in kilograms (<c>&gt;= 0</c>).</summary>
    public double MassYKg { get; }

    /// <summary>Gets the translational mass along global Z in kilograms (<c>&gt;= 0</c>).</summary>
    public double MassZKg { get; }

    /// <summary>Gets the rotational mass moment of inertia about global X in <c>kg·m²</c> (<c>&gt;= 0</c>).</summary>
    public double InertiaXKgM2 { get; }

    /// <summary>Gets the rotational mass moment of inertia about global Y in <c>kg·m²</c> (<c>&gt;= 0</c>).</summary>
    public double InertiaYKgM2 { get; }

    /// <summary>Gets the rotational mass moment of inertia about global Z in <c>kg·m²</c> (<c>&gt;= 0</c>).</summary>
    public double InertiaZKgM2 { get; }

    /// <summary>
    /// Initializes a new <see cref="NodalMass"/> with validated non-negative mass and inertia components.
    /// </summary>
    /// <param name="nodeId">Target node identifier.</param>
    /// <param name="massXKg">Translational mass along global X (kg).</param>
    /// <param name="massYKg">Translational mass along global Y (kg).</param>
    /// <param name="massZKg">Translational mass along global Z (kg).</param>
    /// <param name="inertiaXKgM2">Rotational inertia about global X (kg·m²).</param>
    /// <param name="inertiaYKgM2">Rotational inertia about global Y (kg·m²).</param>
    /// <param name="inertiaZKgM2">Rotational inertia about global Z (kg·m²).</param>
    public NodalMass(
        string nodeId,
        double massXKg = 0.0,
        double massYKg = 0.0,
        double massZKg = 0.0,
        double inertiaXKgM2 = 0.0,
        double inertiaYKgM2 = 0.0,
        double inertiaZKgM2 = 0.0)
    {
        if (string.IsNullOrWhiteSpace(nodeId))
        {
            throw new ArgumentException("NodeId cannot be null or whitespace.", nameof(nodeId));
        }

        GeometryGuard.EnsureNonNegative(massXKg);
        GeometryGuard.EnsureNonNegative(massYKg);
        GeometryGuard.EnsureNonNegative(massZKg);
        GeometryGuard.EnsureNonNegative(inertiaXKgM2);
        GeometryGuard.EnsureNonNegative(inertiaYKgM2);
        GeometryGuard.EnsureNonNegative(inertiaZKgM2);

        NodeId = nodeId;
        MassXKg = massXKg;
        MassYKg = massYKg;
        MassZKg = massZKg;
        InertiaXKgM2 = inertiaXKgM2;
        InertiaYKgM2 = inertiaYKgM2;
        InertiaZKgM2 = inertiaZKgM2;
    }

    /// <summary>
    /// Creates an isotropic translational lumped mass (<c>Mx = My = Mz = massKg</c>) at <paramref name="nodeId"/>.
    /// </summary>
    /// <param name="nodeId">Target node identifier.</param>
    /// <param name="massKg">Translational mass in kilograms (<c>&gt;= 0</c>).</param>
    /// <returns>A new <see cref="NodalMass"/> instance.</returns>
    public static NodalMass IsotropicTranslational(string nodeId, double massKg) =>
        new(nodeId, massKg, massKg, massKg);

    /// <summary>
    /// Creates an isotropic translational lumped mass from a gravity weight <paramref name="weight"/>
    /// divided by gravitational acceleration <paramref name="gravityMetersPerSecondSquared"/>.
    /// </summary>
    /// <param name="nodeId">Target node identifier.</param>
    /// <param name="weight">Gravity weight force (non-negative).</param>
    /// <param name="gravityMetersPerSecondSquared">Gravitational acceleration in m/s² (defaults to <c>9.80665</c>).</param>
    /// <returns>A new <see cref="NodalMass"/> instance.</returns>
    public static NodalMass FromWeight(string nodeId, Force weight, double gravityMetersPerSecondSquared = 9.80665)
    {
        GeometryGuard.EnsureNonNegative(weight.Newtons);
        GeometryGuard.EnsurePositive(gravityMetersPerSecondSquared);
        return IsotropicTranslational(nodeId, weight.Newtons / gravityMetersPerSecondSquared);
    }

    /// <summary>
    /// Gets the diagonal mass/inertia entry for local/global DOF index <c>0..5</c>.
    /// </summary>
    internal double GetComponent(int dofIndex) => dofIndex switch
    {
        0 => MassXKg,
        1 => MassYKg,
        2 => MassZKg,
        3 => InertiaXKgM2,
        4 => InertiaYKgM2,
        5 => InertiaZKgM2,
        _ => throw new ArgumentOutOfRangeException(nameof(dofIndex)),
    };
}

/// <summary>
/// Builds local consistent and lumped element mass matrices for 3D truss, 3D frame,
/// 3-node triangular shell (DKT), and 4-node quadrilateral shell (Mindlin/DKQ) elements
/// in canonical SI units (<c>kg</c>, <c>m</c>, <c>rad</c>).
/// </summary>
public static class MassMatrixAssembly
{
    private const double InvSqrt3 = 0.57735026918962576451;

    private static readonly (double Xi, double Eta)[] QuadGauss2x2 =
    [
        (-InvSqrt3, -InvSqrt3),
        ( InvSqrt3, -InvSqrt3),
        ( InvSqrt3,  InvSqrt3),
        (-InvSqrt3,  InvSqrt3),
    ];

    /// <summary>
    /// Builds the local <c>12 × 12</c> mass matrix for a 3D truss element in DOF order
    /// <c>[u_i, v_i, w_i, θx_i, θy_i, θz_i, u_j, v_j, w_j, θx_j, θy_j, θz_j]</c>.
    /// </summary>
    /// <param name="densityKgPerM3">Material mass density <c>ρ</c> in kg/m³ (<c>&gt;= 0</c>).</param>
    /// <param name="areaM2">Cross-sectional area <c>A</c> in m² (<c>&gt; 0</c>).</param>
    /// <param name="lengthMeters">Element length <c>L</c> in meters (<c>&gt; 0</c>).</param>
    /// <param name="formulation">Consistent or lumped mass formulation.</param>
    /// <param name="mLocal12x12">Destination row-major <c>12 × 12</c> span (length at least 144).</param>
    public static void BuildLocalTrussMass3D(
        double densityKgPerM3,
        double areaM2,
        double lengthMeters,
        MassFormulation formulation,
        Span<double> mLocal12x12)
    {
        GeometryGuard.EnsureNonNegative(densityKgPerM3);
        GeometryGuard.EnsurePositive(areaM2);
        if (!double.IsFinite(lengthMeters) || lengthMeters <= GeometryGuard.DefaultLengthToleranceMeters)
        {
            throw new ArgumentOutOfRangeException(nameof(lengthMeters), lengthMeters, "Element length must be strictly positive.");
        }

        if (mLocal12x12.Length < 144)
        {
            throw new ArgumentException("Destination span must have length at least 144.", nameof(mLocal12x12));
        }

        mLocal12x12[..144].Clear();

        double totalMass = densityKgPerM3 * areaM2 * lengthMeters;
        if (totalMass <= 0.0)
        {
            return;
        }

        if (formulation == MassFormulation.Lumped)
        {
            double halfMass = 0.5 * totalMass;
            mLocal12x12[(0 * 12) + 0] = halfMass;
            mLocal12x12[(1 * 12) + 1] = halfMass;
            mLocal12x12[(2 * 12) + 2] = halfMass;
            mLocal12x12[(6 * 12) + 6] = halfMass;
            mLocal12x12[(7 * 12) + 7] = halfMass;
            mLocal12x12[(8 * 12) + 8] = halfMass;
            return;
        }

        // Consistent linear shape function mass matrix: diag = m/3, off-diag = m/6 on u, v, w.
        double diag = totalMass / 3.0;
        double off = totalMass / 6.0;
        for (int d = 0; d < 3; d++)
        {
            int j = d + 6;
            mLocal12x12[(d * 12) + d] = diag;
            mLocal12x12[(d * 12) + j] = off;
            mLocal12x12[(j * 12) + d] = off;
            mLocal12x12[(j * 12) + j] = diag;
        }
    }

    /// <summary>
    /// Builds the local <c>12 × 12</c> mass matrix for a 3D prismatic Euler-Bernoulli frame element
    /// in DOF order <c>[u_i, v_i, w_i, θx_i, θy_i, θz_i, u_j, v_j, w_j, θx_j, θy_j, θz_j]</c>.
    /// </summary>
    /// <param name="densityKgPerM3">Material mass density <c>ρ</c> in kg/m³ (<c>&gt;= 0</c>).</param>
    /// <param name="areaM2">Cross-sectional area <c>A</c> in m² (<c>&gt; 0</c>).</param>
    /// <param name="inertiaYM4">Second moment of area about local Y (<c>I_y</c>) in m⁴ (<c>&gt; 0</c>).</param>
    /// <param name="inertiaZM4">Second moment of area about local Z (<c>I_z</c>) in m⁴ (<c>&gt; 0</c>).</param>
    /// <param name="lengthMeters">Clear span length <c>L</c> in meters (<c>&gt; 0</c>).</param>
    /// <param name="formulation">Consistent or lumped mass formulation.</param>
    /// <param name="mLocal12x12">Destination row-major <c>12 × 12</c> span (length at least 144).</param>
    /// <param name="includeLumpedRotaryInertia">
    /// When <see cref="MassFormulation.Lumped"/> is selected, specifies whether to include diagonal
    /// HRZ lumped rotational inertia (<c>m * L² / 78</c> for bending and <c>ρ * I_p * L / 2</c> for torsion).
    /// Defaults to <see langword="false"/> (pure translational lumped mass, matching standard structural FEA defaults).
    /// </param>
    public static void BuildLocalFrameMass3D(
        double densityKgPerM3,
        double areaM2,
        double inertiaYM4,
        double inertiaZM4,
        double lengthMeters,
        MassFormulation formulation,
        Span<double> mLocal12x12,
        bool includeLumpedRotaryInertia = false)
    {
        GeometryGuard.EnsureNonNegative(densityKgPerM3);
        GeometryGuard.EnsurePositive(areaM2);
        GeometryGuard.EnsurePositive(inertiaYM4);
        GeometryGuard.EnsurePositive(inertiaZM4);
        if (!double.IsFinite(lengthMeters) || lengthMeters <= GeometryGuard.DefaultLengthToleranceMeters)
        {
            throw new ArgumentOutOfRangeException(nameof(lengthMeters), lengthMeters, "Element length must be strictly positive.");
        }

        if (mLocal12x12.Length < 144)
        {
            throw new ArgumentException("Destination span must have length at least 144.", nameof(mLocal12x12));
        }

        mLocal12x12[..144].Clear();

        double l = lengthMeters;
        double totalMass = densityKgPerM3 * areaM2 * l;
        if (totalMass <= 0.0)
        {
            return;
        }

        double ip = inertiaYM4 + inertiaZM4; // Polar moment of inertia I_p = I_y + I_z

        if (formulation == MassFormulation.Lumped)
        {
            double halfMass = 0.5 * totalMass;
            mLocal12x12[(0 * 12) + 0] = halfMass;
            mLocal12x12[(1 * 12) + 1] = halfMass;
            mLocal12x12[(2 * 12) + 2] = halfMass;
            mLocal12x12[(6 * 12) + 6] = halfMass;
            mLocal12x12[(7 * 12) + 7] = halfMass;
            mLocal12x12[(8 * 12) + 8] = halfMass;

            if (includeLumpedRotaryInertia)
            {
                double torsHalf = 0.5 * densityKgPerM3 * ip * l;
                double bendRot = totalMass * l * l / 78.0; // HRZ scaling of consistent 4/420 diagonal
                mLocal12x12[(3 * 12) + 3] = torsHalf;
                mLocal12x12[(9 * 12) + 9] = torsHalf;
                mLocal12x12[(4 * 12) + 4] = bendRot;
                mLocal12x12[(5 * 12) + 5] = bendRot;
                mLocal12x12[(10 * 12) + 10] = bendRot;
                mLocal12x12[(11 * 12) + 11] = bendRot;
            }

            return;
        }

        // Consistent 3D Euler-Bernoulli frame mass matrix (Przemieniecki / Bathe):
        // 1. Axial (DOFs 0, 6)
        double mAxialDiag = totalMass / 3.0;
        double mAxialOff = totalMass / 6.0;
        mLocal12x12[(0 * 12) + 0] = mAxialDiag;
        mLocal12x12[(0 * 12) + 6] = mAxialOff;
        mLocal12x12[(6 * 12) + 0] = mAxialOff;
        mLocal12x12[(6 * 12) + 6] = mAxialDiag;

        // 2. Torsion (DOFs 3, 9): rho * I_p * L / 6 * [2, 1; 1, 2]
        double mTorsBase = densityKgPerM3 * ip * l / 6.0;
        mLocal12x12[(3 * 12) + 3] = 2.0 * mTorsBase;
        mLocal12x12[(3 * 12) + 9] = mTorsBase;
        mLocal12x12[(9 * 12) + 3] = mTorsBase;
        mLocal12x12[(9 * 12) + 9] = 2.0 * mTorsBase;

        // 3. Bending coefficients
        double c = totalMass / 420.0;
        double c156 = 156.0 * c;
        double c54 = 54.0 * c;
        double c22L = 22.0 * l * c;
        double c13L = 13.0 * l * c;
        double c4L2 = 4.0 * l * l * c;
        double c3L2 = 3.0 * l * l * c;

        // 3a. Local X-Y plane bending: DOFs [1=v_i, 5=θz_i, 7=v_j, 11=θz_j], θz = +dv/dx
        mLocal12x12[(1 * 12) + 1] = c156;
        mLocal12x12[(1 * 12) + 5] = c22L;
        mLocal12x12[(1 * 12) + 7] = c54;
        mLocal12x12[(1 * 12) + 11] = -c13L;

        mLocal12x12[(5 * 12) + 1] = c22L;
        mLocal12x12[(5 * 12) + 5] = c4L2;
        mLocal12x12[(5 * 12) + 7] = c13L;
        mLocal12x12[(5 * 12) + 11] = -c3L2;

        mLocal12x12[(7 * 12) + 1] = c54;
        mLocal12x12[(7 * 12) + 5] = c13L;
        mLocal12x12[(7 * 12) + 7] = c156;
        mLocal12x12[(7 * 12) + 11] = -c22L;

        mLocal12x12[(11 * 12) + 1] = -c13L;
        mLocal12x12[(11 * 12) + 5] = -c3L2;
        mLocal12x12[(11 * 12) + 7] = -c22L;
        mLocal12x12[(11 * 12) + 11] = c4L2;

        // 3b. Local X-Z plane bending: DOFs [2=w_i, 4=θy_i, 8=w_j, 10=θy_j], θy = -dw/dx
        //     Coupling signs between w and θy flip relative to X-Y plane.
        mLocal12x12[(2 * 12) + 2] = c156;
        mLocal12x12[(2 * 12) + 4] = -c22L;
        mLocal12x12[(2 * 12) + 8] = c54;
        mLocal12x12[(2 * 12) + 10] = c13L;

        mLocal12x12[(4 * 12) + 2] = -c22L;
        mLocal12x12[(4 * 12) + 4] = c4L2;
        mLocal12x12[(4 * 12) + 8] = -c13L;
        mLocal12x12[(4 * 12) + 10] = -c3L2;

        mLocal12x12[(8 * 12) + 2] = c54;
        mLocal12x12[(8 * 12) + 4] = -c13L;
        mLocal12x12[(8 * 12) + 8] = c156;
        mLocal12x12[(8 * 12) + 10] = c22L;

        mLocal12x12[(10 * 12) + 2] = c13L;
        mLocal12x12[(10 * 12) + 4] = -c3L2;
        mLocal12x12[(10 * 12) + 8] = c22L;
        mLocal12x12[(10 * 12) + 10] = c4L2;
    }

    /// <summary>
    /// Builds the local <c>18 × 18</c> (3-node triangle) or <c>24 × 24</c> (4-node quad) mass matrix
    /// for a flat shell element in nodal DOF order <c>[u, v, w, θ_x, θ_y, θ_z]</c>.
    /// </summary>
    /// <param name="frame">Element local coordinate frame and projected 2D geometry.</param>
    /// <param name="densityKgPerM3">Material mass density <c>ρ</c> in kg/m³ (<c>&gt;= 0</c>).</param>
    /// <param name="thicknessMeters">Shell thickness <c>t</c> in meters (<c>&gt; 0</c>).</param>
    /// <param name="formulation">Consistent or lumped mass formulation.</param>
    /// <param name="mLocal">Destination row-major span (length at least <c>(6 * NodeCount)^2</c>).</param>
    /// <param name="includeLumpedRotaryInertia">
    /// Whether to include plate rotary inertia (<c>ρ * t³ / 12</c>) on bending rotations <c>θ_x, θ_y</c>
    /// when <see cref="MassFormulation.Lumped"/> is selected. Consistent shell mass always includes
    /// physical plate rotary inertia <c>ρ * t³ / 12</c> on <c>θ_x, θ_y</c>.
    /// </param>
    public static void BuildLocalShellMass(
        ShellLocalFrame frame,
        double densityKgPerM3,
        double thicknessMeters,
        MassFormulation formulation,
        Span<double> mLocal,
        bool includeLumpedRotaryInertia = false)
    {
        ArgumentNullException.ThrowIfNull(frame);
        GeometryGuard.EnsureNonNegative(densityKgPerM3);
        GeometryGuard.EnsurePositive(thicknessMeters);

        int nNodes = frame.NodeCount;
        int nDofs = nNodes * 6;
        int matSize = nDofs * nDofs;
        if (mLocal.Length < matSize)
        {
            throw new ArgumentException($"Destination span must have length at least {matSize}.", nameof(mLocal));
        }

        mLocal[..matSize].Clear();

        if (densityKgPerM3 <= 0.0)
        {
            return;
        }

        double massPerArea = densityKgPerM3 * thicknessMeters;
        double rotInertiaPerArea = densityKgPerM3 * thicknessMeters * thicknessMeters * thicknessMeters / 12.0;

        if (nNodes == 3)
        {
            BuildTriangleShellMass(frame.AreaSquareMeters, massPerArea, rotInertiaPerArea, formulation, includeLumpedRotaryInertia, mLocal);
        }
        else
        {
            BuildQuadShellMass(frame, massPerArea, rotInertiaPerArea, formulation, includeLumpedRotaryInertia, mLocal);
        }
    }

    private static void BuildTriangleShellMass(
        double area,
        double massPerArea,
        double rotInertiaPerArea,
        MassFormulation formulation,
        bool includeLumpedRotaryInertia,
        Span<double> mLocal18)
    {
        double totalMass = massPerArea * area;
        if (formulation == MassFormulation.Lumped)
        {
            double nodeMass = totalMass / 3.0;
            double nodeRot = includeLumpedRotaryInertia ? (rotInertiaPerArea * area / 3.0) : 0.0;
            for (int i = 0; i < 3; i++)
            {
                int b = i * 6;
                mLocal18[((b + 0) * 18) + (b + 0)] = nodeMass;
                mLocal18[((b + 1) * 18) + (b + 1)] = nodeMass;
                mLocal18[((b + 2) * 18) + (b + 2)] = nodeMass;
                if (nodeRot > 0.0)
                {
                    mLocal18[((b + 3) * 18) + (b + 3)] = nodeRot;
                    mLocal18[((b + 4) * 18) + (b + 4)] = nodeRot;
                }
            }

            return;
        }

        // Exact consistent integration of linear area coordinates L_i over triangle:
        // integral(L_i * L_j dA) = (A / 12) * (1 + delta_ij)
        double mCoeff = massPerArea * area / 12.0;
        double rCoeff = rotInertiaPerArea * area / 12.0;

        for (int i = 0; i < 3; i++)
        {
            int bi = i * 6;
            for (int j = 0; j < 3; j++)
            {
                int bj = j * 6;
                double factor = i == j ? 2.0 : 1.0;
                double mVal = factor * mCoeff;
                double rVal = factor * rCoeff;

                mLocal18[((bi + 0) * 18) + (bj + 0)] = mVal;
                mLocal18[((bi + 1) * 18) + (bj + 1)] = mVal;
                mLocal18[((bi + 2) * 18) + (bj + 2)] = mVal;
                mLocal18[((bi + 3) * 18) + (bj + 3)] = rVal;
                mLocal18[((bi + 4) * 18) + (bj + 4)] = rVal;
            }
        }
    }

    private static void BuildQuadShellMass(
        ShellLocalFrame frame,
        double massPerArea,
        double rotInertiaPerArea,
        MassFormulation formulation,
        bool includeLumpedRotaryInertia,
        Span<double> mLocal24)
    {
        ReadOnlySpan<double> x = frame.LocalX;
        ReadOnlySpan<double> y = frame.LocalY;

        Span<double> nShape = stackalloc double[4];
        Span<double> dNdXi = stackalloc double[4];
        Span<double> dNdEta = stackalloc double[4];

        if (formulation == MassFormulation.Lumped)
        {
            // Area-weighted lumped mass via exact 2x2 Gauss integration of N_i * |J|
            Span<double> nodalArea = stackalloc double[4];
            for (int gp = 0; gp < 4; gp++)
            {
                double xi = QuadGauss2x2[gp].Xi;
                double eta = QuadGauss2x2[gp].Eta;
                double detJ = EvaluateQ4ShapeAndDetJ(x, y, xi, eta, nShape, dNdXi, dNdEta);
                for (int i = 0; i < 4; i++)
                {
                    nodalArea[i] += nShape[i] * detJ;
                }
            }

            for (int i = 0; i < 4; i++)
            {
                int b = i * 6;
                double nodeMass = massPerArea * nodalArea[i];
                mLocal24[((b + 0) * 24) + (b + 0)] = nodeMass;
                mLocal24[((b + 1) * 24) + (b + 1)] = nodeMass;
                mLocal24[((b + 2) * 24) + (b + 2)] = nodeMass;

                if (includeLumpedRotaryInertia)
                {
                    double nodeRot = rotInertiaPerArea * nodalArea[i];
                    mLocal24[((b + 3) * 24) + (b + 3)] = nodeRot;
                    mLocal24[((b + 4) * 24) + (b + 4)] = nodeRot;
                }
            }

            return;
        }

        // Consistent 2x2 Gauss integration of bilinear shape functions N_i * N_j * |J|
        for (int gp = 0; gp < 4; gp++)
        {
            double xi = QuadGauss2x2[gp].Xi;
            double eta = QuadGauss2x2[gp].Eta;
            double detJ = EvaluateQ4ShapeAndDetJ(x, y, xi, eta, nShape, dNdXi, dNdEta);
            double wM = massPerArea * detJ;
            double wR = rotInertiaPerArea * detJ;

            for (int i = 0; i < 4; i++)
            {
                int bi = i * 6;
                double ni = nShape[i];
                for (int j = 0; j < 4; j++)
                {
                    int bj = j * 6;
                    double ninj = ni * nShape[j];
                    double mVal = wM * ninj;
                    double rVal = wR * ninj;

                    mLocal24[((bi + 0) * 24) + (bj + 0)] += mVal;
                    mLocal24[((bi + 1) * 24) + (bj + 1)] += mVal;
                    mLocal24[((bi + 2) * 24) + (bj + 2)] += mVal;
                    mLocal24[((bi + 3) * 24) + (bj + 3)] += rVal;
                    mLocal24[((bi + 4) * 24) + (bj + 4)] += rVal;
                }
            }
        }
    }

    private static double EvaluateQ4ShapeAndDetJ(
        ReadOnlySpan<double> x,
        ReadOnlySpan<double> y,
        double xi,
        double eta,
        Span<double> n,
        Span<double> dNdXi,
        Span<double> dNdEta)
    {
        double omXi = 1.0 - xi;
        double opXi = 1.0 + xi;
        double omEta = 1.0 - eta;
        double opEta = 1.0 + eta;

        n[0] = 0.25 * omXi * omEta;
        n[1] = 0.25 * opXi * omEta;
        n[2] = 0.25 * opXi * opEta;
        n[3] = 0.25 * omXi * opEta;

        dNdXi[0] = -0.25 * omEta;
        dNdXi[1] =  0.25 * omEta;
        dNdXi[2] =  0.25 * opEta;
        dNdXi[3] = -0.25 * opEta;

        dNdEta[0] = -0.25 * omXi;
        dNdEta[1] = -0.25 * opXi;
        dNdEta[2] =  0.25 * opXi;
        dNdEta[3] =  0.25 * omXi;

        double j00 = 0.0, j01 = 0.0, j10 = 0.0, j11 = 0.0;
        for (int i = 0; i < 4; i++)
        {
            j00 += dNdXi[i] * x[i];
            j01 += dNdXi[i] * y[i];
            j10 += dNdEta[i] * x[i];
            j11 += dNdEta[i] * y[i];
        }

        return Math.Abs((j00 * j11) - (j01 * j10));
    }
}
