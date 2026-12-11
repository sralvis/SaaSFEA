using SaaSFEA.Core.Model;

namespace SaaSFEA.Core.Elements.Shells;

/// <summary>
/// Implements 4-node flat quadrilateral shell elements combining:
/// <list type="bullet">
/// <item><description>QM6 incompatible-mode bilinear membrane (Taylor-Beresford-Wilson 1976) with static condensation, locking-free and exact on distorted-mesh patch tests.</description></item>
/// <item><description>Either Mindlin-Reissner MITC4 (Bathe &amp; Dvorkin 1984) assumed transverse shear bending or Discrete Kirchhoff Quadrilateral (DKQ, Batoz &amp; Ben Tahar 1982) thin-plate bending.</description></item>
/// <item><description>Hughes-Brezzi / MacNeal-Harder in-plane drilling stiffness stabilization.</description></item>
/// </list>
/// Produces a symmetric <c>24 × 24</c> local stiffness matrix in nodal DOF order <c>[u, v, w, θ_x, θ_y, θ_z]</c>.
/// </summary>
public static class Quad4ShellElement
{
    private const double InvSqrt3 = 0.57735026918962576451;

    private static readonly int[] MembraneDofMap = [0, 1, 6, 7, 12, 13, 18, 19];
    private static readonly int[] BendingDofMap = [2, 3, 4, 8, 9, 10, 14, 15, 16, 20, 21, 22];

    /// <summary>Gets the 4 standard 2×2 Gauss integration points <c>(ξ, η)</c> in CCW order matching corners 0..3.</summary>
    internal static readonly (double Xi, double Eta)[] Gauss2x2 =
    [
        (-InvSqrt3, -InvSqrt3),
        ( InvSqrt3, -InvSqrt3),
        ( InvSqrt3,  InvSqrt3),
        (-InvSqrt3,  InvSqrt3),
    ];

    /// <summary>
    /// Computes the local <c>24 × 24</c> stiffness matrix <paramref name="kLocal24x24"/> (row-major)
    /// for a 4-node Mindlin-Reissner (MITC4) or DKQ flat quadrilateral shell element.
    /// </summary>
    public static void BuildLocalStiffness(
        ShellLocalFrame frame,
        ShellConstitutiveMatrix constitutive,
        ShellElementType elementType,
        ShellBehavior behavior,
        double drillingFactor,
        Span<double> kLocal24x24)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.NodeCount != 4)
        {
            throw new ArgumentException("Quad4ShellElement requires a 4-node ShellLocalFrame.", nameof(frame));
        }

        if (elementType == ShellElementType.DktTriangle3)
        {
            throw new ArgumentException("Quad4ShellElement only supports MindlinQuad4 and DkqQuad4.", nameof(elementType));
        }

        if (kLocal24x24.Length < 576)
        {
            throw new ArgumentException("Target stiffness span must have length at least 576 (24x24).", nameof(kLocal24x24));
        }

        kLocal24x24[..576].Clear();

        // 1. QM6 Incompatible-Mode Membrane (8x8 condensed) + Drilling stabilization
        if (behavior != ShellBehavior.PlateBendingOnly)
        {
            AssembleQm6Membrane(frame, constitutive, kLocal24x24);

            Span<double> dNdx0 = stackalloc double[4];
            Span<double> dNdy0 = stackalloc double[4];
            ComputeQ4Derivatives(frame, 0.0, 0.0, dNdx0, dNdy0, out _, out _, out _, out _, out _);

            DrillingStabilization.AddDrillingStiffness(
                4, dNdx0, dNdy0, frame.AreaSquareMeters, constitutive.ThicknessMeters, constitutive.C22, drillingFactor, kLocal24x24);
        }

        // 2. Plate Bending (12x12)
        if (behavior != ShellBehavior.MembraneOnly)
        {
            if (elementType == ShellElementType.MindlinQuad4)
            {
                AssembleMitc4BendingAndShear(frame, constitutive, kLocal24x24);
            }
            else
            {
                AssembleDkqBending(frame, constitutive, kLocal24x24);
            }
        }
    }

    /// <summary>
    /// Computes the 4 condensed QM6 incompatible internal mode amplitudes <c>a = -K_ii^-1 * K_ic * d_m</c>
    /// for accurate membrane stress recovery at Gauss points and corners.
    /// </summary>
    internal static void ComputeQm6InternalModes(
        ShellLocalFrame frame,
        ShellConstitutiveMatrix constitutive,
        ReadOnlySpan<double> dLocal24,
        Span<double> a4)
    {
        Span<double> kic = stackalloc double[32]; // 4 x 8
        Span<double> kii = stackalloc double[16]; // 4 x 4
        ComputeQm6Blocks(frame, constitutive, default, kic, kii, includeKcc: false);

        Span<double> rhs = stackalloc double[4];
        for (int r = 0; r < 4; r++)
        {
            double sum = 0.0;
            for (int c = 0; c < 8; c++)
            {
                sum += kic[(r * 8) + c] * dLocal24[MembraneDofMap[c]];
            }

            rhs[r] = -sum;
        }

        Solve4x4(kii, rhs, a4);
    }

    /// <summary>
    /// Evaluates QM6 membrane strains <c>[ε_xx, ε_yy, γ_xy]</c> at natural coordinates <c>(ξ, η)</c>.
    /// </summary>
    internal static (double Exx, double Eyy, double Gxy) ComputeMembraneStrain(
        ShellLocalFrame frame,
        double xi,
        double eta,
        ReadOnlySpan<double> dLocal24,
        ReadOnlySpan<double> a4)
    {
        Span<double> dNdx = stackalloc double[4];
        Span<double> dNdy = stackalloc double[4];
        double detJ = ComputeQ4Derivatives(frame, xi, eta, dNdx, dNdy, out _, out _, out _, out _, out _);

        double exx = 0.0, eyy = 0.0, gxy = 0.0;
        for (int i = 0; i < 4; i++)
        {
            double u = dLocal24[(i * 6) + 0];
            double v = dLocal24[(i * 6) + 1];
            exx += dNdx[i] * u;
            eyy += dNdy[i] * v;
            gxy += (dNdy[i] * u) + (dNdx[i] * v);
        }

        if (a4.Length >= 4 && (Math.Abs(xi) > 1e-15 || Math.Abs(eta) > 1e-15))
        {
            ComputeJacobian(frame, 0.0, 0.0, out double j00_0, out double j01_0, out double j10_0, out double j11_0, out double detJ0);
            double scale = 1.0 / detJ; // (detJ0 / detJ) * (1 / detJ0) = 1 / detJ
            // J0^-1 = (1/detJ0) * [ j11_0, -j01_0; -j10_0, j00_0 ]
            double dn5dx = scale * (j11_0 * (-2.0 * xi));
            double dn5dy = scale * (-j10_0 * (-2.0 * xi));
            double dn6dx = scale * (-j01_0 * (-2.0 * eta));
            double dn6dy = scale * (j00_0 * (-2.0 * eta));

            exx += (dn5dx * a4[0]) + (dn6dx * a4[2]);
            eyy += (dn5dy * a4[1]) + (dn6dy * a4[3]);
            gxy += (dn5dy * a4[0]) + (dn5dx * a4[1]) + (dn6dy * a4[2]) + (dn6dx * a4[3]);
        }

        return (exx, eyy, gxy);
    }

    /// <summary>
    /// Evaluates MITC4 curvatures <c>[κ_xx, κ_yy, κ_xy]</c> and assumed transverse shear strains <c>[γ_xz, γ_yz]</c>
    /// at natural coordinates <c>(ξ, η)</c>.
    /// </summary>
    internal static (double Kxx, double Kyy, double Kxy, double Gxz, double Gyz) ComputeMitc4CurvaturesAndShear(
        ShellLocalFrame frame,
        double xi,
        double eta,
        ReadOnlySpan<double> dLocal24)
    {
        Span<double> dNdx = stackalloc double[4];
        Span<double> dNdy = stackalloc double[4];
        ComputeQ4Derivatives(frame, xi, eta, dNdx, dNdy, out double j00, out double j01, out double j10, out double j11, out double detJ);

        double kxx = 0.0, kyy = 0.0, kxy = 0.0;
        for (int i = 0; i < 4; i++)
        {
            double tx = dLocal24[(i * 6) + 3];
            double ty = dLocal24[(i * 6) + 4];
            kxx += dNdx[i] * ty;
            kyy -= dNdy[i] * tx;
            kxy += (dNdy[i] * ty) - (dNdx[i] * tx);
        }

        Span<double> bs = stackalloc double[24]; // 2 x 12
        BuildMitc4ShearB(frame, xi, eta, j00, j01, j10, j11, detJ, bs);

        double gxz = 0.0, gyz = 0.0;
        for (int c = 0; c < 12; c++)
        {
            double d = dLocal24[BendingDofMap[c]];
            gxz += bs[c] * d;
            gyz += bs[12 + c] * d;
        }

        return (kxx, kyy, kxy, gxz, gyz);
    }

    /// <summary>
    /// Evaluates DKQ curvatures <c>[κ_xx, κ_yy, κ_xy]</c> at natural coordinates <c>(ξ, η)</c>.
    /// </summary>
    internal static (double Kxx, double Kyy, double Kxy) ComputeDkqCurvatures(
        ShellLocalFrame frame,
        double xi,
        double eta,
        ReadOnlySpan<double> dLocal24)
    {
        Span<double> hx = stackalloc double[96]; // 8 x 12
        Span<double> hy = stackalloc double[96]; // 8 x 12
        BuildDkqRotationMaps(frame, hx, hy);

        Span<double> bb = stackalloc double[36]; // 3 x 12
        BuildDkqBendingB(frame, xi, eta, hx, hy, bb);

        double kxx = 0.0, kyy = 0.0, kxy = 0.0;
        for (int c = 0; c < 12; c++)
        {
            double d = dLocal24[BendingDofMap[c]];
            kxx += bb[c] * d;
            kyy += bb[12 + c] * d;
            kxy += bb[24 + c] * d;
        }

        return (kxx, kyy, kxy);
    }

    private static void AssembleQm6Membrane(
        ShellLocalFrame frame,
        ShellConstitutiveMatrix constitutive,
        Span<double> kLocal24x24)
    {
        Span<double> kcc = stackalloc double[64]; // 8 x 8
        Span<double> kic = stackalloc double[32]; // 4 x 8
        Span<double> kii = stackalloc double[16]; // 4 x 4

        ComputeQm6Blocks(frame, constitutive, kcc, kic, kii, includeKcc: true);

        // Condense incompatible modes: K_m = K_cc - K_ci * K_ii^-1 * K_ic
        // Solve K_ii * X = K_ic column by column (8 columns)
        Span<double> xCol = stackalloc double[4];
        Span<double> rhsCol = stackalloc double[4];
        Span<double> xMat = stackalloc double[32]; // 4 x 8

        for (int col = 0; col < 8; col++)
        {
            for (int r = 0; r < 4; r++)
            {
                rhsCol[r] = kic[(r * 8) + col];
            }

            Solve4x4(kii, rhsCol, xCol);
            for (int r = 0; r < 4; r++)
            {
                xMat[(r * 8) + col] = xCol[r];
            }
        }

        for (int r = 0; r < 8; r++)
        {
            int gr = MembraneDofMap[r];
            int gRowOffset = gr * 24;
            for (int c = 0; c < 8; c++)
            {
                double val = kcc[(r * 8) + c];
                for (int k = 0; k < 4; k++)
                {
                    val -= kic[(k * 8) + r] * xMat[(k * 8) + c];
                }

                kLocal24x24[gRowOffset + MembraneDofMap[c]] += val;
            }
        }
    }

    private static void ComputeQm6Blocks(
        ShellLocalFrame frame,
        ShellConstitutiveMatrix constitutive,
        Span<double> kcc8x8,
        Span<double> kic4x8,
        Span<double> kii4x4,
        bool includeKcc)
    {
        if (includeKcc)
        {
            kcc8x8.Clear();
        }

        kic4x8.Clear();
        kii4x4.Clear();

        ComputeJacobian(frame, 0.0, 0.0, out double j00_0, out double j01_0, out double j10_0, out double j11_0, out _);

        Span<double> dNdx = stackalloc double[4];
        Span<double> dNdy = stackalloc double[4];
        Span<double> bc = stackalloc double[24];  // 3 x 8
        Span<double> dbc = stackalloc double[24]; // 3 x 8
        Span<double> bi = stackalloc double[12];  // 3 x 4
        Span<double> dbi = stackalloc double[12]; // 3 x 4

        double t = constitutive.ThicknessMeters;

        for (int gp = 0; gp < 4; gp++)
        {
            double xi = Gauss2x2[gp].Xi;
            double eta = Gauss2x2[gp].Eta;
            double detJ = ComputeQ4Derivatives(frame, xi, eta, dNdx, dNdy, out _, out _, out _, out _, out _);

            bc.Clear();
            for (int i = 0; i < 4; i++)
            {
                int c0 = i * 2;
                int c1 = c0 + 1;
                bc[c0] = dNdx[i];
                bc[8 + c1] = dNdy[i];
                bc[16 + c0] = dNdy[i];
                bc[16 + c1] = dNdx[i];
            }

            // Incompatible mode derivatives scaled by (detJ0 / detJ) * J0^-1 = (1/detJ) * adj(J0)
            double invDetJ = 1.0 / detJ;
            double dn5dx = invDetJ * (j11_0 * (-2.0 * xi));
            double dn5dy = invDetJ * (-j10_0 * (-2.0 * xi));
            double dn6dx = invDetJ * (-j01_0 * (-2.0 * eta));
            double dn6dy = invDetJ * (j00_0 * (-2.0 * eta));

            bi.Clear();
            bi[0] = dn5dx; bi[2] = dn6dx;
            bi[4 + 1] = dn5dy; bi[4 + 3] = dn6dy;
            bi[8 + 0] = dn5dy; bi[8 + 1] = dn5dx; bi[8 + 2] = dn6dy; bi[8 + 3] = dn6dx;

            for (int c = 0; c < 8; c++)
            {
                double b0 = bc[c];
                double b1 = bc[8 + c];
                double b2 = bc[16 + c];
                dbc[c] = t * ((constitutive.C00 * b0) + (constitutive.C01 * b1));
                dbc[8 + c] = t * ((constitutive.C01 * b0) + (constitutive.C11 * b1));
                dbc[16 + c] = t * (constitutive.C22 * b2);
            }

            for (int c = 0; c < 4; c++)
            {
                double b0 = bi[c];
                double b1 = bi[4 + c];
                double b2 = bi[8 + c];
                dbi[c] = t * ((constitutive.C00 * b0) + (constitutive.C01 * b1));
                dbi[4 + c] = t * ((constitutive.C01 * b0) + (constitutive.C11 * b1));
                dbi[8 + c] = t * (constitutive.C22 * b2);
            }

            if (includeKcc)
            {
                for (int r = 0; r < 8; r++)
                {
                    for (int c = 0; c < 8; c++)
                    {
                        double sum = (bc[r] * dbc[c]) + (bc[8 + r] * dbc[8 + c]) + (bc[16 + r] * dbc[16 + c]);
                        kcc8x8[(r * 8) + c] += detJ * sum;
                    }
                }
            }

            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 8; c++)
                {
                    double sum = (bi[r] * dbc[c]) + (bi[4 + r] * dbc[8 + c]) + (bi[8 + r] * dbc[16 + c]);
                    kic4x8[(r * 8) + c] += detJ * sum;
                }

                for (int c = 0; c < 4; c++)
                {
                    double sum = (bi[r] * dbi[c]) + (bi[4 + r] * dbi[4 + c]) + (bi[8 + r] * dbi[8 + c]);
                    kii4x4[(r * 4) + c] += detJ * sum;
                }
            }
        }
    }

    private static void AssembleMitc4BendingAndShear(
        ShellLocalFrame frame,
        ShellConstitutiveMatrix constitutive,
        Span<double> kLocal24x24)
    {
        Span<double> dNdx = stackalloc double[4];
        Span<double> dNdy = stackalloc double[4];
        Span<double> bb = stackalloc double[36];  // 3 x 12
        Span<double> dbb = stackalloc double[36]; // 3 x 12
        Span<double> bs = stackalloc double[24];  // 2 x 12

        double bf = constitutive.BendingFactor;
        double sx = constitutive.ShearDx;
        double sy = constitutive.ShearDy;

        for (int gp = 0; gp < 4; gp++)
        {
            double xi = Gauss2x2[gp].Xi;
            double eta = Gauss2x2[gp].Eta;
            double detJ = ComputeQ4Derivatives(
                frame, xi, eta, dNdx, dNdy,
                out double j00, out double j01, out double j10, out double j11, out _);

            // Bending B (3 x 12) for [w, θ_x, θ_y] per node, where β_x = θ_y, β_y = -θ_x
            bb.Clear();
            for (int i = 0; i < 4; i++)
            {
                int c = i * 3;
                bb[c + 2] = dNdx[i];
                bb[12 + c + 1] = -dNdy[i];
                bb[24 + c + 1] = -dNdx[i];
                bb[24 + c + 2] = dNdy[i];
            }

            for (int c = 0; c < 12; c++)
            {
                double b0 = bb[c];
                double b1 = bb[12 + c];
                double b2 = bb[24 + c];
                dbb[c] = bf * ((constitutive.C00 * b0) + (constitutive.C01 * b1));
                dbb[12 + c] = bf * ((constitutive.C01 * b0) + (constitutive.C11 * b1));
                dbb[24 + c] = bf * (constitutive.C22 * b2);
            }

            // Assumed covariant transverse shear B_s (2 x 12)
            BuildMitc4ShearB(frame, xi, eta, j00, j01, j10, j11, detJ, bs);

            for (int r = 0; r < 12; r++)
            {
                int gr = BendingDofMap[r];
                int gRowOffset = gr * 24;
                double bs0r = bs[r];
                double bs1r = bs[12 + r];
                for (int c = 0; c < 12; c++)
                {
                    double bendSum = (bb[r] * dbb[c]) + (bb[12 + r] * dbb[12 + c]) + (bb[24 + r] * dbb[24 + c]);
                    double shearSum = (bs0r * sx * bs[c]) + (bs1r * sy * bs[12 + c]);
                    kLocal24x24[gRowOffset + BendingDofMap[c]] += detJ * (bendSum + shearSum);
                }
            }
        }
    }

    private static void BuildMitc4ShearB(
        ShellLocalFrame frame,
        double xi,
        double eta,
        double j00,
        double j01,
        double j10,
        double j11,
        double detJ,
        Span<double> bs2x12)
    {
        // Covariant shear rows gXi (1x12) and gEta (1x12)
        Span<double> gXi = stackalloc double[12];
        Span<double> gEta = stackalloc double[12];
        gXi.Clear();
        gEta.Clear();

        double[] x = frame.LocalX;
        double[] y = frame.LocalY;

        double mA = 0.5 * (1.0 - eta);
        double mC = 0.5 * (1.0 + eta);
        double mD = 0.5 * (1.0 - xi);
        double mB = 0.5 * (1.0 + xi);

        // Edge A (0 -> 1): γ_ξz^A = (w1 - w0)/2 + (x1-x0)/4*(θy0 + θy1) - (y1-y0)/4*(θx0 + θx1)
        AddTyingEdge(gXi, 0, 1, x, y, mA);
        // Edge C (3 -> 2): γ_ξz^C = (w2 - w3)/2 + (x2-x3)/4*(θy3 + θy2) - (y2-y3)/4*(θx3 + θx2)
        AddTyingEdge(gXi, 3, 2, x, y, mC);
        // Edge D (0 -> 3): γ_ηz^D = (w3 - w0)/2 + (x3-x0)/4*(θy0 + θy3) - (y3-y0)/4*(θx0 + θx3)
        AddTyingEdge(gEta, 0, 3, x, y, mD);
        // Edge B (1 -> 2): γ_ηz^B = (w2 - w1)/2 + (x2-x1)/4*(θy1 + θy2) - (y2-y1)/4*(θx1 + θx2)
        AddTyingEdge(gEta, 1, 2, x, y, mB);

        // Transform covariant (γ_ξz, γ_ηz) to Cartesian (γ_xz, γ_yz) via J^-1
        double invDet = 1.0 / detJ;
        double inv00 = j11 * invDet;
        double inv01 = -j01 * invDet;
        double inv10 = -j10 * invDet;
        double inv11 = j00 * invDet;

        for (int c = 0; c < 12; c++)
        {
            double gx = gXi[c];
            double ge = gEta[c];
            bs2x12[c] = (inv00 * gx) + (inv01 * ge);
            bs2x12[12 + c] = (inv10 * gx) + (inv11 * ge);
        }
    }

    private static void AddTyingEdge(
        Span<double> covRow,
        int i,
        int j,
        double[] x,
        double[] y,
        double weight)
    {
        double dx = x[j] - x[i];
        double dy = y[j] - y[i];
        int ci = i * 3;
        int cj = j * 3;

        covRow[ci + 0] += weight * (-0.5);
        covRow[cj + 0] += weight * (0.5);
        covRow[ci + 1] += weight * (-0.25 * dy);
        covRow[cj + 1] += weight * (-0.25 * dy);
        covRow[ci + 2] += weight * (0.25 * dx);
        covRow[cj + 2] += weight * (0.25 * dx);
    }

    private static void AssembleDkqBending(
        ShellLocalFrame frame,
        ShellConstitutiveMatrix constitutive,
        Span<double> kLocal24x24)
    {
        Span<double> hx = stackalloc double[96]; // 8 x 12
        Span<double> hy = stackalloc double[96]; // 8 x 12
        BuildDkqRotationMaps(frame, hx, hy);

        Span<double> bb = stackalloc double[36];  // 3 x 12
        Span<double> dbb = stackalloc double[36]; // 3 x 12
        double bf = constitutive.BendingFactor;

        for (int gp = 0; gp < 4; gp++)
        {
            double xi = Gauss2x2[gp].Xi;
            double eta = Gauss2x2[gp].Eta;
            double detJ = BuildDkqBendingB(frame, xi, eta, hx, hy, bb);

            for (int c = 0; c < 12; c++)
            {
                double b0 = bb[c];
                double b1 = bb[12 + c];
                double b2 = bb[24 + c];
                dbb[c] = bf * ((constitutive.C00 * b0) + (constitutive.C01 * b1));
                dbb[12 + c] = bf * ((constitutive.C01 * b0) + (constitutive.C11 * b1));
                dbb[24 + c] = bf * (constitutive.C22 * b2);
            }

            for (int r = 0; r < 12; r++)
            {
                int gr = BendingDofMap[r];
                int gRowOffset = gr * 24;
                for (int c = 0; c < 12; c++)
                {
                    double sum = (bb[r] * dbb[c]) + (bb[12 + r] * dbb[12 + c]) + (bb[24 + r] * dbb[24 + c]);
                    kLocal24x24[gRowOffset + BendingDofMap[c]] += detJ * sum;
                }
            }
        }
    }

    private static void BuildDkqRotationMaps(ShellLocalFrame frame, Span<double> hx8x12, Span<double> hy8x12)
    {
        hx8x12.Clear();
        hy8x12.Clear();

        // Corner nodes 0..3: β_x = +θ_y, β_y = -θ_x
        for (int i = 0; i < 4; i++)
        {
            hx8x12[(i * 12) + (i * 3) + 2] = 1.0;
            hy8x12[(i * 12) + (i * 3) + 1] = -1.0;
        }

        // Midside nodes: 4 on (0,1), 5 on (1,2), 6 on (2,3), 7 on (3,0)
        SetDkqMidsideRow(frame, midRow: 4, i: 0, j: 1, hx8x12, hy8x12);
        SetDkqMidsideRow(frame, midRow: 5, i: 1, j: 2, hx8x12, hy8x12);
        SetDkqMidsideRow(frame, midRow: 6, i: 2, j: 3, hx8x12, hy8x12);
        SetDkqMidsideRow(frame, midRow: 7, i: 3, j: 0, hx8x12, hy8x12);
    }

    private static void SetDkqMidsideRow(
        ShellLocalFrame frame,
        int midRow,
        int i,
        int j,
        Span<double> hx,
        Span<double> hy)
    {
        double dx = frame.LocalX[j] - frame.LocalX[i];
        double dy = frame.LocalY[j] - frame.LocalY[i];
        double len = Math.Sqrt((dx * dx) + (dy * dy));
        double c = dx / len;
        double s = dy / len;

        double kwx = 1.5 * c / len;
        double kwy = 1.5 * s / len;
        double a = (-0.25 * c * c) + (0.5 * s * s);
        double b = -0.75 * c * s;
        double d = (-0.25 * s * s) + (0.5 * c * c);

        int rOff = midRow * 12;
        int ci = i * 3;
        int cj = j * 3;

        hx[rOff + ci + 0] = kwx;
        hx[rOff + cj + 0] = -kwx;
        hx[rOff + ci + 1] = -b;
        hx[rOff + cj + 1] = -b;
        hx[rOff + ci + 2] = a;
        hx[rOff + cj + 2] = a;

        hy[rOff + ci + 0] = kwy;
        hy[rOff + cj + 0] = -kwy;
        hy[rOff + ci + 1] = -d;
        hy[rOff + cj + 1] = -d;
        hy[rOff + ci + 2] = b;
        hy[rOff + cj + 2] = b;
    }

    private static double BuildDkqBendingB(
        ShellLocalFrame frame,
        double xi,
        double eta,
        ReadOnlySpan<double> hx8x12,
        ReadOnlySpan<double> hy8x12,
        Span<double> bb3x12)
    {
        ComputeJacobian(frame, xi, eta, out double j00, out double j01, out double j10, out double j11, out double detJ);
        double invDet = 1.0 / detJ;
        double inv00 = j11 * invDet;
        double inv01 = -j01 * invDet;
        double inv10 = -j10 * invDet;
        double inv11 = j00 * invDet;

        // 8-node serendipity Q8 shape function derivatives w.r.t. (ξ, η)
        Span<double> dNdXi = stackalloc double[8];
        Span<double> dNdEta = stackalloc double[8];

        double omXi = 1.0 - xi;
        double opXi = 1.0 + xi;
        double omEta = 1.0 - eta;
        double opEta = 1.0 + eta;

        // Corners 0:(-1,-1), 1:(1,-1), 2:(1,1), 3:(-1,1)
        dNdXi[0] = 0.25 * omEta * ((2.0 * xi) + eta);
        dNdEta[0] = 0.25 * omXi * (xi + (2.0 * eta));

        dNdXi[1] = 0.25 * omEta * ((2.0 * xi) - eta);
        dNdEta[1] = 0.25 * opXi * (-xi + (2.0 * eta));

        dNdXi[2] = 0.25 * opEta * ((2.0 * xi) + eta);
        dNdEta[2] = 0.25 * opXi * (xi + (2.0 * eta));

        dNdXi[3] = 0.25 * opEta * ((2.0 * xi) - eta);
        dNdEta[3] = 0.25 * omXi * (-xi + (2.0 * eta));

        // Midsides: 4:(0,-1), 5:(1,0), 6:(0,1), 7:(-1,0)
        dNdXi[4] = -xi * omEta;
        dNdEta[4] = -0.5 * (1.0 - (xi * xi));

        dNdXi[5] = 0.5 * (1.0 - (eta * eta));
        dNdEta[5] = -eta * opXi;

        dNdXi[6] = -xi * opEta;
        dNdEta[6] = 0.5 * (1.0 - (xi * xi));

        dNdXi[7] = -0.5 * (1.0 - (eta * eta));
        dNdEta[7] = -eta * omXi;

        Span<double> dNdx = stackalloc double[8];
        Span<double> dNdy = stackalloc double[8];
        for (int a = 0; a < 8; a++)
        {
            dNdx[a] = (inv00 * dNdXi[a]) + (inv01 * dNdEta[a]);
            dNdy[a] = (inv10 * dNdXi[a]) + (inv11 * dNdEta[a]);
        }

        for (int c = 0; c < 12; c++)
        {
            double kxx = 0.0;
            double kyy = 0.0;
            double kxy = 0.0;

            for (int a = 0; a < 8; a++)
            {
                double hxa = hx8x12[(a * 12) + c];
                double hya = hy8x12[(a * 12) + c];
                kxx += dNdx[a] * hxa;
                kyy += dNdy[a] * hya;
                kxy += (dNdy[a] * hxa) + (dNdx[a] * hya);
            }

            bb3x12[c] = kxx;
            bb3x12[12 + c] = kyy;
            bb3x12[24 + c] = kxy;
        }

        return detJ;
    }

    internal static void ComputeQ4ShapeFunctions(double xi, double eta, Span<double> n4)
    {
        n4[0] = 0.25 * (1.0 - xi) * (1.0 - eta);
        n4[1] = 0.25 * (1.0 + xi) * (1.0 - eta);
        n4[2] = 0.25 * (1.0 + xi) * (1.0 + eta);
        n4[3] = 0.25 * (1.0 - xi) * (1.0 + eta);
    }

    internal static void ComputeJacobian(
        ShellLocalFrame frame,
        double xi,
        double eta,
        out double j00,
        out double j01,
        out double j10,
        out double j11,
        out double detJ)
    {
        double[] x = frame.LocalX;
        double[] y = frame.LocalY;

        double d0Xi = -0.25 * (1.0 - eta);
        double d1Xi =  0.25 * (1.0 - eta);
        double d2Xi =  0.25 * (1.0 + eta);
        double d3Xi = -0.25 * (1.0 + eta);

        double d0Eta = -0.25 * (1.0 - xi);
        double d1Eta = -0.25 * (1.0 + xi);
        double d2Eta =  0.25 * (1.0 + xi);
        double d3Eta =  0.25 * (1.0 - xi);

        j00 = (d0Xi * x[0]) + (d1Xi * x[1]) + (d2Xi * x[2]) + (d3Xi * x[3]);
        j01 = (d0Xi * y[0]) + (d1Xi * y[1]) + (d2Xi * y[2]) + (d3Xi * y[3]);
        j10 = (d0Eta * x[0]) + (d1Eta * x[1]) + (d2Eta * x[2]) + (d3Eta * x[3]);
        j11 = (d0Eta * y[0]) + (d1Eta * y[1]) + (d2Eta * y[2]) + (d3Eta * y[3]);
        detJ = (j00 * j11) - (j01 * j10);
        if (detJ <= 1e-14)
        {
            throw new InvalidOperationException($"Quad4 element has non-positive Jacobian determinant ({detJ:E3}) at (ξ={xi:G4}, η={eta:G4}).");
        }
    }

    internal static double ComputeQ4Derivatives(
        ShellLocalFrame frame,
        double xi,
        double eta,
        Span<double> dNdx,
        Span<double> dNdy,
        out double j00,
        out double j01,
        out double j10,
        out double j11,
        out double detJ)
    {
        ComputeJacobian(frame, xi, eta, out j00, out j01, out j10, out j11, out detJ);

        double invDet = 1.0 / detJ;
        double inv00 = j11 * invDet;
        double inv01 = -j01 * invDet;
        double inv10 = -j10 * invDet;
        double inv11 = j00 * invDet;

        Span<double> dXi =
        [
            -0.25 * (1.0 - eta),
             0.25 * (1.0 - eta),
             0.25 * (1.0 + eta),
            -0.25 * (1.0 + eta),
        ];

        Span<double> dEta =
        [
            -0.25 * (1.0 - xi),
            -0.25 * (1.0 + xi),
             0.25 * (1.0 + xi),
             0.25 * (1.0 - xi),
        ];

        for (int i = 0; i < 4; i++)
        {
            dNdx[i] = (inv00 * dXi[i]) + (inv01 * dEta[i]);
            dNdy[i] = (inv10 * dXi[i]) + (inv11 * dEta[i]);
        }

        return detJ;
    }

    private static void Solve4x4(ReadOnlySpan<double> a4x4, ReadOnlySpan<double> b4, Span<double> x4)
    {
        Span<double> m = stackalloc double[20]; // 4 x 5 augmented
        for (int r = 0; r < 4; r++)
        {
            for (int c = 0; c < 4; c++)
            {
                m[(r * 5) + c] = a4x4[(r * 4) + c];
            }

            m[(r * 5) + 4] = b4[r];
        }

        for (int col = 0; col < 4; col++)
        {
            int pivot = col;
            double maxVal = Math.Abs(m[(col * 5) + col]);
            for (int row = col + 1; row < 4; row++)
            {
                double val = Math.Abs(m[(row * 5) + col]);
                if (val > maxVal)
                {
                    maxVal = val;
                    pivot = row;
                }
            }

            if (pivot != col)
            {
                for (int k = col; k < 5; k++)
                {
                    (m[(col * 5) + k], m[(pivot * 5) + k]) = (m[(pivot * 5) + k], m[(col * 5) + k]);
                }
            }

            double diag = m[(col * 5) + col];
            for (int row = col + 1; row < 4; row++)
            {
                double factor = m[(row * 5) + col] / diag;
                for (int k = col; k < 5; k++)
                {
                    m[(row * 5) + k] -= factor * m[(col * 5) + k];
                }
            }
        }

        for (int row = 3; row >= 0; row--)
        {
            double sum = m[(row * 5) + 4];
            for (int col = row + 1; col < 4; col++)
            {
                sum -= m[(row * 5) + col] * x4[col];
            }

            x4[row] = sum / m[(row * 5) + row];
        }
    }
}
