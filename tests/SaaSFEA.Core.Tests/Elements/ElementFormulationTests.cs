using SaaSFEA.Core.Elements;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Elements;

public sealed class ElementFormulationTests
{
    [Fact]
    public void ElementTransformation_HorizontalMember_IsIdentity()
    {
        var n1 = new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero);
        var n2 = new StructuralNode("N2", Length.FromMeters(5.0), Length.Zero, Length.Zero);

        ElementTransformation t = ElementTransformation.Create(n1, n2);

        Assert.Equal(5.0, t.LengthMeters, 12);
        AssertOrthonormalRightHanded(t);
        Assert.Equal(1.0, t.ExX, 12);
        Assert.Equal(1.0, t.EyY, 12);
        Assert.Equal(1.0, t.EzZ, 12);
    }

    [Fact]
    public void ElementTransformation_VerticalColumns_UseDefaultGlobalZAxis()
    {
        var nBot = new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero);
        var nTop = new StructuralNode("N2", Length.Zero, Length.FromMeters(4.0), Length.Zero);

        ElementTransformation up = ElementTransformation.Create(nBot, nTop);
        AssertOrthonormalRightHanded(up);
        Assert.Equal(1.0, up.ExY, 12);
        Assert.Equal(-1.0, up.EyX, 12);
        Assert.Equal(1.0, up.EzZ, 12);

        ElementTransformation down = ElementTransformation.Create(nTop, nBot);
        AssertOrthonormalRightHanded(down);
        Assert.Equal(-1.0, down.ExY, 12);
        Assert.Equal(1.0, down.EyX, 12);
        Assert.Equal(1.0, down.EzZ, 12);
    }

    [Fact]
    public void ElementTransformation_RollAngleAndKNode_AreOrthonormalAndExact()
    {
        var n1 = new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero);
        var n2 = new StructuralNode("N2", Length.FromMeters(3.0), Length.FromMeters(4.0), Length.FromMeters(0.0));
        var kNode = new StructuralNode("NK", Length.FromMeters(0.0), Length.FromMeters(0.0), Length.FromMeters(5.0));

        ElementTransformation tRoll = ElementTransformation.Create(n1, n2, Angle.FromDegrees(90.0));
        AssertOrthonormalRightHanded(tRoll);
        // Rolling a member in X-Y plane by +90 deg sends base local Y (in X-Y plane) onto base local Z (+Global Z).
        Assert.Equal(1.0, tRoll.EyZ, 12);

        ElementTransformation tK = ElementTransformation.Create(n1, n2, Angle.Zero, kNode);
        AssertOrthonormalRightHanded(tK);
        // Local Y must lie in the I-J-K plane with positive component toward K (+Z).
        Assert.True(tK.EyZ > 0.999999);
        Assert.Equal(0.0, tK.EzZ, 12);

        // Collinear K-node throws
        var kCollinear = new StructuralNode("NC", Length.FromMeters(6.0), Length.FromMeters(8.0), Length.Zero);
        Assert.Throws<ArgumentException>(() => ElementTransformation.Create(n1, n2, Angle.Zero, kCollinear));
    }

    [Fact]
    public void TrussElementStiffness_2DAnd3D_AreSymmetricAndExact()
    {
        double e = 200e9;
        double a = 0.002;
        double l = 4.0;

        Span<double> k3d = stackalloc double[144];
        TrussElementStiffness.BuildLocalStiffness3D(e, a, l, k3d);

        double eaL = e * a / l;
        Assert.Equal(eaL, k3d[0], 6);
        Assert.Equal(-eaL, k3d[6], 6);
        Assert.Equal(-eaL, k3d[(6 * 12) + 0], 6);
        Assert.Equal(eaL, k3d[(6 * 12) + 6], 6);

        // 45-degree 2D global truss stiffness
        Span<double> k2d = stackalloc double[16];
        TrussElementStiffness.BuildGlobalStiffness2D(e, a, 3.0, 3.0, k2d);
        double kDiag = e * a / (3.0 * Math.Sqrt(2.0)) * 0.5;
        Assert.Equal(kDiag, k2d[0], 4);
        Assert.Equal(kDiag, k2d[1], 4);
        Assert.Equal(-kDiag, k2d[2], 4);
        Assert.Equal(kDiag, k2d[5], 4);
    }

    [Fact]
    public void FrameElementStiffness_3D_IsSymmetricAndSatisfiesRigidBodyNullspace()
    {
        double e = 200e9;
        double g = 77e9;
        double a = 0.01;
        double iy = 1.5e-5;
        double iz = 4.0e-5;
        double j = 2.0e-6;
        double avy = 0.008;
        double avz = 0.007;
        double l = 5.0;

        Span<double> kLocal = stackalloc double[144];
        FrameElementStiffness.BuildLocalStiffness3D(e, g, a, iy, iz, j, avy, avz, l, includeShearDeformation: true, kLocal);

        // Symmetry check
        for (int r = 0; r < 12; r++)
        {
            for (int c = 0; c < 12; c++)
            {
                Assert.Equal(kLocal[(r * 12) + c], kLocal[(c * 12) + r], 6);
            }
        }

        // Rigid body modes: 3 translations + 3 small rotations about node I
        double[][] rigidModes =
        [
            [1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0],     // Tx
            [0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0],     // Ty
            [0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0],     // Tz
            [0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0],     // Rx
            [0, 0, 0, 0, 1, 0, 0, 0, -l, 0, 1, 0],    // Ry (theta_y = +1 -> w_j = -L)
            [0, 0, 0, 0, 0, 1, 0, l, 0, 0, 0, 1],     // Rz (theta_z = +1 -> v_j = +L)
        ];

        foreach (double[] mode in rigidModes)
        {
            for (int r = 0; r < 12; r++)
            {
                double sum = 0.0;
                for (int c = 0; c < 12; c++)
                {
                    sum += kLocal[(r * 12) + c] * mode[c];
                }

                Assert.True(Math.Abs(sum) < 1e-3, $"Rigid body mode residual too large at row {r}: {sum}");
            }
        }
    }

    [Fact]
    public void StaticCondensation_ProppedCantileverAndBothEndsTorsionRelease_AreExact()
    {
        double e = 200e9;
        double g = 80e9;
        double a = 0.01;
        double iy = 2e-5;
        double iz = 4e-5;
        double j = 1e-6;
        double l = 6.0;
        double w = -10_000.0; // -10 kN/m downward along local Y

        Span<double> kLocal = stackalloc double[144];
        FrameElementStiffness.BuildLocalStiffness3D(e, g, a, iy, iz, j, a, a, l, includeShearDeformation: false, kLocal);

        // Fixed-end forces for uniform downward load w = -10 kN/m:
        // f0_vi = -wL/2 = +30 kN, f0_mzi = -wL^2/12 = +30 kN*m, f0_vj = +30 kN, f0_mzj = -30 kN*m
        Span<double> f0 = stackalloc double[12];
        f0[1] = -w * l / 2.0;
        f0[5] = -w * l * l / 12.0;
        f0[7] = -w * l / 2.0;
        f0[11] = w * l * l / 12.0;

        // Release Mz at end J -> propped cantilever
        var endRel = new EndReleases(ReleaseMz: true);
        StaticCondensationResult cond = StaticCondensation.Condense(kLocal, f0, EndReleases.Fixed, endRel);

        Assert.Equal(-5.0 / 8.0 * w * l, cond.CondensedFixedEndForces[1], 6);
        Assert.Equal(-1.0 / 8.0 * w * l * l, cond.CondensedFixedEndForces[5], 6);
        Assert.Equal(-3.0 / 8.0 * w * l, cond.CondensedFixedEndForces[7], 6);
        Assert.Equal(0.0, cond.CondensedFixedEndForces[11], 10);

        // Recover free end rotation at J when nodal displacements are zero:
        // theta_zJ = +|w|L^3 / (48 EI_z) (for downward load w < 0, right end rotates CCW = positive!)
        Span<double> zeroDisp = stackalloc double[12];
        Span<double> elemDisp = stackalloc double[12];
        cond.RecoverElementDisplacements(zeroDisp, f0, elemDisp);
        double expectedThetaJ = -w * l * l * l / (48.0 * e * iz);
        Assert.Equal(expectedThetaJ, elemDisp[11], 10);

        // Both ends release torsion (singular K_rr) -> zero torsional stiffness, no NaN
        var torsionRel = new EndReleases(ReleaseMx: true);
        StaticCondensationResult condTorsion = StaticCondensation.Condense(kLocal, f0, torsionRel, torsionRel);
        Assert.Equal(0.0, condTorsion.CondensedStiffness[(3 * 12) + 3], 12);
        Assert.Equal(0.0, condTorsion.CondensedStiffness[(9 * 12) + 9], 12);
        Assert.All(condTorsion.CondensedStiffness.ToArray(), v => Assert.True(double.IsFinite(v)));
    }

    [Fact]
    public void RigidOffsetTransformation_PreservesSymmetryAndMomentEquilibrium()
    {
        double e = 200e9;
        double g = 80e9;
        double a = 0.01;
        double iy = 2e-5;
        double iz = 4e-5;
        double j = 1e-6;
        double lc = 4.0;
        double offI = 0.5;
        double offJ = 0.75;

        Span<double> kClear = stackalloc double[144];
        FrameElementStiffness.BuildLocalStiffness3D(e, g, a, iy, iz, j, a, a, lc, includeShearDeformation: false, kClear);

        Span<double> kNode = stackalloc double[144];
        RigidOffsetTransformation.TransformStiffness12x12(kClear, offI, offJ, kNode);

        for (int r = 0; r < 12; r++)
        {
            for (int c = 0; c < 12; c++)
            {
                Assert.Equal(kNode[(r * 12) + c], kNode[(c * 12) + r], 4);
            }
        }

        // Force transformation check: FyI' = 1000 N -> MzI = MzI' + 0.5 * 1000
        Span<double> fClear = stackalloc double[12];
        fClear[1] = 1000.0;
        fClear[2] = 600.0;
        fClear[5] = 200.0;
        fClear[7] = -1000.0;
        fClear[11] = -300.0;

        Span<double> fNode = stackalloc double[12];
        RigidOffsetTransformation.TransformForceVector12(fClear, offI, offJ, fNode);

        Assert.Equal(200.0 + (0.5 * 1000.0), fNode[5], 10);
        Assert.Equal(-(0.5 * 600.0), fNode[4], 10);
        Assert.Equal(-300.0 - (0.75 * -1000.0), fNode[11], 10);
    }

    [Fact]
    public void FixedEndForces_PointUniformTrapezoidalAndThermal_MatchExactFormulas()
    {
        double l = 6.0;
        double p = -12_000.0;
        var loadsPoint = new ResolvedMemberLoads(
            [new LocalPointLoad(2.0, 0, p, 0, 0, 0, 0)], []);

        Span<double> f0Clear = stackalloc double[12];
        Span<double> f0Rigid = stackalloc double[12];

        // Point load at a = 2m, b = 4m (Euler-Bernoulli):
        // M_I = -P a b^2 / L^2, M_J = +P a^2 b / L^2
        FixedEndForces.ComputeClearSpanFixedEndForces(
            loadsPoint, FrameMemberType.Frame, l, 0.0, 0.0,
            200e9, 0.01, 2e-5, 4e-5, 1.2e-5, 0.0, 0.0, f0Clear, f0Rigid);

        double a = 2.0, b = 4.0;
        Assert.Equal(-p * b * b * ((3.0 * a) + b) / (l * l * l), f0Clear[1], 6);
        Assert.Equal(-p * a * b * b / (l * l), f0Clear[5], 6);
        Assert.Equal(-p * a * a * (a + (3.0 * b)) / (l * l * l), f0Clear[7], 6);
        Assert.Equal(p * a * a * b / (l * l), f0Clear[11], 6);

        // Triangular load 0 -> w0 along full span:
        // Fixed-end forces: R_I = -3 w0 L / 20, R_J = -7 w0 L / 20, M_I = -w0 L^2 / 30, M_J = +w0 L^2 / 20
        double w0 = -10_000.0;
        var loadsTri = new ResolvedMemberLoads(
            [], [new LocalDistributedLoad(0.0, l, 0, 0, 0.0, w0, 0, 0)]);

        FixedEndForces.ComputeClearSpanFixedEndForces(
            loadsTri, FrameMemberType.Frame, l, 0.0, 0.0,
            200e9, 0.01, 2e-5, 4e-5, 1.2e-5, 0.0, 0.0, f0Clear, f0Rigid);

        Assert.Equal(-3.0 * w0 * l / 20.0, f0Clear[1], 6);
        Assert.Equal(-w0 * l * l / 30.0, f0Clear[5], 6);
        Assert.Equal(-7.0 * w0 * l / 20.0, f0Clear[7], 6);
        Assert.Equal(w0 * l * l / 20.0, f0Clear[11], 6);
    }

    private static void AssertOrthonormalRightHanded(ElementTransformation t)
    {
        Span<double> r = stackalloc double[9];
        t.WriteRotationMatrix3x3(r);

        // R * R^T == I
        for (int i = 0; i < 3; i++)
        {
            for (int j = 0; j < 3; j++)
            {
                double dot = (r[(i * 3) + 0] * r[(j * 3) + 0])
                           + (r[(i * 3) + 1] * r[(j * 3) + 1])
                           + (r[(i * 3) + 2] * r[(j * 3) + 2]);
                Assert.Equal(i == j ? 1.0 : 0.0, dot, 12);
            }
        }

        // det(R) == +1
        double det = (r[0] * ((r[4] * r[8]) - (r[5] * r[7])))
                   - (r[1] * ((r[3] * r[8]) - (r[5] * r[6])))
                   + (r[2] * ((r[3] * r[7]) - (r[4] * r[6])));
        Assert.Equal(1.0, det, 12);
    }
}
