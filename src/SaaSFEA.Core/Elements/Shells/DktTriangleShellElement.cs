using SaaSFEA.Core.Model;

namespace SaaSFEA.Core.Elements.Shells;

/// <summary>
/// Implements the 3-node flat triangular shell element combining:
/// <list type="bullet">
/// <item><description>Constant Strain Triangle (CST) membrane stiffness (6 DOFs: <c>u, v</c>).</description></item>
/// <item><description>Discrete Kirchhoff Triangle (DKT, Batoz-Bathe-Ho 1980) thin-plate bending stiffness (9 DOFs: <c>w, θ_x, θ_y</c>).</description></item>
/// <item><description>Hughes-Brezzi / MacNeal-Harder in-plane drilling stiffness stabilization (3 DOFs: <c>θ_z</c>).</description></item>
/// </list>
/// Produces a symmetric <c>18 × 18</c> local stiffness matrix in nodal DOF order <c>[u, v, w, θ_x, θ_y, θ_z]</c>.
/// </summary>
public static class DktTriangleShellElement
{
    private static readonly int[] MembraneDofMap = [0, 1, 6, 7, 12, 13];
    private static readonly int[] BendingDofMap = [2, 3, 4, 8, 9, 10, 14, 15, 16];

    // Exact 3-point Hammer quadrature on reference triangle (degree 2 polynomials integrated exactly).
    private static readonly (double L1, double L2)[] HammerPoints =
    [
        (0.5, 0.0),
        (0.5, 0.5),
        (0.0, 0.5),
    ];

    /// <summary>
    /// Computes the local <c>18 × 18</c> stiffness matrix <paramref name="kLocal18x18"/> (row-major)
    /// for a 3-node DKT flat shell element.
    /// </summary>
    public static void BuildLocalStiffness(
        ShellLocalFrame frame,
        ShellConstitutiveMatrix constitutive,
        ShellBehavior behavior,
        double drillingFactor,
        Span<double> kLocal18x18)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.NodeCount != 3)
        {
            throw new ArgumentException("DktTriangleShellElement requires a 3-node ShellLocalFrame.", nameof(frame));
        }

        if (kLocal18x18.Length < 324)
        {
            throw new ArgumentException("Target stiffness span must have length at least 324 (18x18).", nameof(kLocal18x18));
        }

        kLocal18x18[..324].Clear();

        double area = frame.AreaSquareMeters;
        Span<double> dLdx = stackalloc double[3];
        Span<double> dLdy = stackalloc double[3];
        ComputeLinearShapeDerivatives(frame, dLdx, dLdy);

        // 1. CST Membrane stiffness (6x6)
        if (behavior != ShellBehavior.PlateBendingOnly)
        {
            Span<double> bm = stackalloc double[18]; // 3 x 6
            BuildMembraneB(dLdx, dLdy, bm);

            Span<double> dbm = stackalloc double[18]; // 3 x 6
            double t = constitutive.ThicknessMeters;
            for (int c = 0; c < 6; c++)
            {
                double b0 = bm[c];
                double b1 = bm[6 + c];
                double b2 = bm[12 + c];
                dbm[c] = t * ((constitutive.C00 * b0) + (constitutive.C01 * b1));
                dbm[6 + c] = t * ((constitutive.C01 * b0) + (constitutive.C11 * b1));
                dbm[12 + c] = t * (constitutive.C22 * b2);
            }

            for (int r = 0; r < 6; r++)
            {
                int gr = MembraneDofMap[r];
                int gRowOffset = gr * 18;
                for (int c = 0; c < 6; c++)
                {
                    double sum = (bm[r] * dbm[c]) + (bm[6 + r] * dbm[6 + c]) + (bm[12 + r] * dbm[12 + c]);
                    kLocal18x18[gRowOffset + MembraneDofMap[c]] += area * sum;
                }
            }

            // 2. Drilling stiffness stabilization
            DrillingStabilization.AddDrillingStiffness(
                3, dLdx, dLdy, area, constitutive.ThicknessMeters, constitutive.C22, drillingFactor, kLocal18x18);
        }

        // 3. DKT Plate Bending stiffness (9x9) integrated with exact 3-point Hammer quadrature
        if (behavior != ShellBehavior.MembraneOnly)
        {
            Span<double> hx = stackalloc double[54]; // 6 x 9
            Span<double> hy = stackalloc double[54]; // 6 x 9
            BuildRotationMaps(frame, hx, hy);

            Span<double> bb = stackalloc double[27]; // 3 x 9
            Span<double> dbb = stackalloc double[27]; // 3 x 9
            double bf = constitutive.BendingFactor;
            double weight = area / 3.0;

            for (int gp = 0; gp < 3; gp++)
            {
                double l1 = HammerPoints[gp].L1;
                double l2 = HammerPoints[gp].L2;
                double l0 = 1.0 - l1 - l2;

                BuildBendingB(l0, l1, l2, dLdx, dLdy, hx, hy, bb);

                for (int c = 0; c < 9; c++)
                {
                    double b0 = bb[c];
                    double b1 = bb[9 + c];
                    double b2 = bb[18 + c];
                    dbb[c] = bf * ((constitutive.C00 * b0) + (constitutive.C01 * b1));
                    dbb[9 + c] = bf * ((constitutive.C01 * b0) + (constitutive.C11 * b1));
                    dbb[18 + c] = bf * (constitutive.C22 * b2);
                }

                for (int r = 0; r < 9; r++)
                {
                    int gr = BendingDofMap[r];
                    int gRowOffset = gr * 18;
                    for (int c = 0; c < 9; c++)
                    {
                        double sum = (bb[r] * dbb[c]) + (bb[9 + r] * dbb[9 + c]) + (bb[18 + r] * dbb[18 + c]);
                        kLocal18x18[gRowOffset + BendingDofMap[c]] += weight * sum;
                    }
                }
            }
        }
    }

    /// <summary>
    /// Evaluates the membrane strain <c>[ε_xx, ε_yy, γ_xy]</c> (constant across the CST triangle)
    /// from the 18-component local nodal displacement vector.
    /// </summary>
    public static (double Exx, double Eyy, double Gxy) ComputeMembraneStrain(
        ShellLocalFrame frame,
        ReadOnlySpan<double> dLocal18)
    {
        Span<double> dLdx = stackalloc double[3];
        Span<double> dLdy = stackalloc double[3];
        ComputeLinearShapeDerivatives(frame, dLdx, dLdy);

        double exx = 0.0, eyy = 0.0, gxy = 0.0;
        for (int i = 0; i < 3; i++)
        {
            double u = dLocal18[(i * 6) + 0];
            double v = dLocal18[(i * 6) + 1];
            exx += dLdx[i] * u;
            eyy += dLdy[i] * v;
            gxy += (dLdy[i] * u) + (dLdx[i] * v);
        }

        return (exx, eyy, gxy);
    }

    /// <summary>
    /// Evaluates the DKT plate curvatures <c>[κ_xx, κ_yy, κ_xy]</c> at area coordinates <c>(L0, L1, L2)</c>
    /// from the 18-component local nodal displacement vector.
    /// </summary>
    public static (double Kxx, double Kyy, double Kxy) ComputeCurvatures(
        ShellLocalFrame frame,
        double l0,
        double l1,
        double l2,
        ReadOnlySpan<double> dLocal18)
    {
        Span<double> dLdx = stackalloc double[3];
        Span<double> dLdy = stackalloc double[3];
        ComputeLinearShapeDerivatives(frame, dLdx, dLdy);

        Span<double> hx = stackalloc double[54];
        Span<double> hy = stackalloc double[54];
        BuildRotationMaps(frame, hx, hy);

        Span<double> bb = stackalloc double[27];
        BuildBendingB(l0, l1, l2, dLdx, dLdy, hx, hy, bb);

        double kxx = 0.0, kyy = 0.0, kxy = 0.0;
        for (int c = 0; c < 9; c++)
        {
            double d = dLocal18[BendingDofMap[c]];
            kxx += bb[c] * d;
            kyy += bb[9 + c] * d;
            kxy += bb[18 + c] * d;
        }

        return (kxx, kyy, kxy);
    }

    internal static void ComputeLinearShapeDerivatives(
        ShellLocalFrame frame,
        Span<double> dLdx,
        Span<double> dLdy)
    {
        double inv2A = 1.0 / (2.0 * frame.AreaSquareMeters);
        double[] x = frame.LocalX;
        double[] y = frame.LocalY;

        dLdx[0] = (y[1] - y[2]) * inv2A;
        dLdx[1] = (y[2] - y[0]) * inv2A;
        dLdx[2] = (y[0] - y[1]) * inv2A;

        dLdy[0] = (x[2] - x[1]) * inv2A;
        dLdy[1] = (x[0] - x[2]) * inv2A;
        dLdy[2] = (x[1] - x[0]) * inv2A;
    }

    private static void BuildMembraneB(ReadOnlySpan<double> dLdx, ReadOnlySpan<double> dLdy, Span<double> bm3x6)
    {
        bm3x6.Clear();
        for (int i = 0; i < 3; i++)
        {
            int c0 = i * 2;
            int c1 = c0 + 1;
            bm3x6[c0] = dLdx[i];
            bm3x6[6 + c1] = dLdy[i];
            bm3x6[12 + c0] = dLdy[i];
            bm3x6[12 + c1] = dLdx[i];
        }
    }

    private static void BuildRotationMaps(ShellLocalFrame frame, Span<double> hx6x9, Span<double> hy6x9)
    {
        hx6x9.Clear();
        hy6x9.Clear();

        // Corner nodes 0, 1, 2: β_x = +θ_y, β_y = -θ_x
        for (int i = 0; i < 3; i++)
        {
            hx6x9[(i * 9) + (i * 3) + 2] = 1.0;
            hy6x9[(i * 9) + (i * 3) + 1] = -1.0;
        }

        // Midside nodes: 3 on edge (0,1), 4 on edge (1,2), 5 on edge (2,0)
        SetMidsideEdgeRow(frame, midRow: 3, i: 0, j: 1, hx6x9, hy6x9);
        SetMidsideEdgeRow(frame, midRow: 4, i: 1, j: 2, hx6x9, hy6x9);
        SetMidsideEdgeRow(frame, midRow: 5, i: 2, j: 0, hx6x9, hy6x9);
    }

    private static void SetMidsideEdgeRow(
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

        int rOff = midRow * 9;
        int ci = i * 3;
        int cj = j * 3;

        // β_x,k = kwx*(w_i - w_j) - b*(θx_i + θx_j) + a*(θy_i + θy_j)
        hx[rOff + ci + 0] = kwx;
        hx[rOff + cj + 0] = -kwx;
        hx[rOff + ci + 1] = -b;
        hx[rOff + cj + 1] = -b;
        hx[rOff + ci + 2] = a;
        hx[rOff + cj + 2] = a;

        // β_y,k = kwy*(w_i - w_j) - d*(θx_i + θx_j) + b*(θy_i + θy_j)
        hy[rOff + ci + 0] = kwy;
        hy[rOff + cj + 0] = -kwy;
        hy[rOff + ci + 1] = -d;
        hy[rOff + cj + 1] = -d;
        hy[rOff + ci + 2] = b;
        hy[rOff + cj + 2] = b;
    }

    private static void BuildBendingB(
        double l0,
        double l1,
        double l2,
        ReadOnlySpan<double> dLdx,
        ReadOnlySpan<double> dLdy,
        ReadOnlySpan<double> hx6x9,
        ReadOnlySpan<double> hy6x9,
        Span<double> bb3x9)
    {
        // T6 quadratic shape function spatial derivatives at (l0, l1, l2)
        Span<double> dNdx = stackalloc double[6];
        Span<double> dNdy = stackalloc double[6];

        dNdx[0] = ((4.0 * l0) - 1.0) * dLdx[0];
        dNdx[1] = ((4.0 * l1) - 1.0) * dLdx[1];
        dNdx[2] = ((4.0 * l2) - 1.0) * dLdx[2];
        dNdx[3] = 4.0 * ((l1 * dLdx[0]) + (l0 * dLdx[1]));
        dNdx[4] = 4.0 * ((l2 * dLdx[1]) + (l1 * dLdx[2]));
        dNdx[5] = 4.0 * ((l0 * dLdx[2]) + (l2 * dLdx[0]));

        dNdy[0] = ((4.0 * l0) - 1.0) * dLdy[0];
        dNdy[1] = ((4.0 * l1) - 1.0) * dLdy[1];
        dNdy[2] = ((4.0 * l2) - 1.0) * dLdy[2];
        dNdy[3] = 4.0 * ((l1 * dLdy[0]) + (l0 * dLdy[1]));
        dNdy[4] = 4.0 * ((l2 * dLdy[1]) + (l1 * dLdy[2]));
        dNdy[5] = 4.0 * ((l0 * dLdy[2]) + (l2 * dLdy[0]));

        for (int c = 0; c < 9; c++)
        {
            double kxx = 0.0;
            double kyy = 0.0;
            double kxy = 0.0;

            for (int a = 0; a < 6; a++)
            {
                double hxa = hx6x9[(a * 9) + c];
                double hya = hy6x9[(a * 9) + c];
                kxx += dNdx[a] * hxa;
                kyy += dNdy[a] * hya;
                kxy += (dNdy[a] * hxa) + (dNdx[a] * hya);
            }

            bb3x9[c] = kxx;
            bb3x9[9 + c] = kyy;
            bb3x9[18 + c] = kxy;
        }
    }
}
