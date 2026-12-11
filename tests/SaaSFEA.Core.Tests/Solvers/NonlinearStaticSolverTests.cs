using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Solvers.Nonlinear;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Solvers;

/// <summary>
/// Unit tests for geometric stiffness (<see cref="GeometricStiffnessMatrix"/>),
/// master-slave rigid diaphragms (<see cref="RigidDiaphragmConstraintMap"/>),
/// tension/compression-only members and soil springs, and <see cref="NonlinearStaticSolver"/>.
/// </summary>
public sealed class NonlinearStaticSolverTests
{
    [Fact]
    public void GeometricStiffnessMatrix_IsSymmetric_AndSatisfiesRigidBodyTranslationAndRotation()
    {
        double n = -250_000.0; // 250 kN compression
        double l = 4.0;        // 4 m
        double[] kg = new double[144];
        GeometricStiffnessMatrix.BuildLocalFrameGeometricStiffness3D(n, l, kg, PDeltaFormulation.Consistent);

        // 1. Exact symmetry
        for (int r = 0; r < 12; r++)
        {
            for (int c = 0; c < 12; c++)
            {
                Assert.Equal(kg[(r * 12) + c], kg[(c * 12) + r], precision: 10);
            }
        }

        // 2. Rigid-body transverse translation in local Y (v_i = v_j = 1) -> zero force
        double[] dTransY = new double[12];
        dTransY[1] = 1.0;
        dTransY[7] = 1.0;
        double[] fTransY = Multiply12(kg, dTransY);
        for (int i = 0; i < 12; i++)
        {
            Assert.InRange(Math.Abs(fTransY[i]), 0.0, 1e-9);
        }

        // 3. Rigid-body rotation in local X-Y plane (v_i = 0, v_j = L, thetaZ_i = thetaZ_j = 1):
        //    K_G * d_rot must give f_yi = -N, f_yj = +N, m_zi = m_zj = 0.
        double[] dRotXY = new double[12];
        dRotXY[5] = 1.0;
        dRotXY[7] = l;
        dRotXY[11] = 1.0;
        double[] fRotXY = Multiply12(kg, dRotXY);
        Assert.Equal(-n, fRotXY[1], precision: 6);
        Assert.Equal(+n, fRotXY[7], precision: 6);
        Assert.InRange(Math.Abs(fRotXY[5]), 0.0, 1e-6);
        Assert.InRange(Math.Abs(fRotXY[11]), 0.0, 1e-6);

        // 4. Rigid-body rotation in local X-Z plane (w_i = 0, w_j = L, thetaY_i = thetaY_j = -1 because thetaY = -dw/dx):
        //    K_G * d_rot must give f_zi = -N, f_zj = +N, m_yi = m_yj = 0.
        double[] dRotXZ = new double[12];
        dRotXZ[4] = -1.0;
        dRotXZ[8] = l;
        dRotXZ[10] = -1.0;
        double[] fRotXZ = Multiply12(kg, dRotXZ);
        Assert.Equal(-n, fRotXZ[2], precision: 6);
        Assert.Equal(+n, fRotXZ[8], precision: 6);
        Assert.InRange(Math.Abs(fRotXZ[4]), 0.0, 1e-6);
        Assert.InRange(Math.Abs(fRotXZ[10]), 0.0, 1e-6);
    }

    [Fact]
    public void RigidDiaphragm_XZPlane_EccentricLateralLoad_MatchesExactTorsionalDistribution()
    {
        // 1-story 3D frame with 4 identical fixed-base columns at corners of a 6m x 4m floor (Y = 3m),
        // plus a standalone master node M at the geometric center (3m, 3m, 2m) with no directly attached members.
        // Eccentric lateral load Fx = 100 kN applied at corner C4 (6, 3, 4) -> eccentricity ez = +2 m from center.
        // Exact rigid diaphragm mechanics (in XZ plane, Y vertical):
        //   Each column has lateral stiffness k = 3*E*I/H^3 (or 12*E*I/H^3 if top rotation restrained).
        //   Let's restrain Rx and Rz at the 4 column tops (pure shear columns, k_x = k_z = 12*E*I/H^3, torsional J = 0).
        //   Then:
        //     Total translational stiffness K_x = 4 * k
        //     Polar rotational stiffness K_theta = sum(k * (dx_i^2 + dz_i^2)) = 4 * k * (3^2 + 2^2) = 52 * k
        //     Applied torque about master M (right-hand +Y): T_y = (z_load - z_M) * F_x = (+2 m) * (100 kN) = +200 kN*m
        //     Master displacement: Dx_M = F_x / (4k), Dz_M = 0, Ry_M = T_y / (52k)
        //     Slave displacements: Dx_i = Dx_M + dz_i * Ry_M, Dz_i = Dz_M - dx_i * Ry_M, Ry_i = Ry_M.
        double h = 3.0;
        double e = 200e9;
        double iz = 1e-4;
        double iy = 1e-4;
        double kCol = 12.0 * e * iz / (h * h * h);

        var mat = new IsotropicMaterial("STEEL", "Steel", MaterialCategory.Steel, Stress.FromPascals(e), 0.3, 7850.0);
        var sec = new CrossSection(
            "COL", "SquareCol", CrossSectionShapeType.General,
            Area.FromSquareMeters(0.01),
            Inertia.FromMetersToFourth(iy),
            Inertia.FromMetersToFourth(iz),
            Inertia.Zero); // J = 0 so torsional resistance comes purely from column lateral stiffnesses

        double fxN = 100_000.0;

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(sec)
            // Base nodes
            .WithNode(new StructuralNode("B1", Length.FromMeters(0), Length.Zero, Length.FromMeters(0)))
            .WithNode(new StructuralNode("B2", Length.FromMeters(6), Length.Zero, Length.FromMeters(0)))
            .WithNode(new StructuralNode("B3", Length.FromMeters(0), Length.Zero, Length.FromMeters(4)))
            .WithNode(new StructuralNode("B4", Length.FromMeters(6), Length.Zero, Length.FromMeters(4)))
            // Roof corner nodes
            .WithNode(new StructuralNode("T1", Length.FromMeters(0), Length.FromMeters(h), Length.FromMeters(0)))
            .WithNode(new StructuralNode("T2", Length.FromMeters(6), Length.FromMeters(h), Length.FromMeters(0)))
            .WithNode(new StructuralNode("T3", Length.FromMeters(0), Length.FromMeters(h), Length.FromMeters(4)))
            .WithNode(new StructuralNode("T4", Length.FromMeters(6), Length.FromMeters(h), Length.FromMeters(4)))
            // Standalone master node at floor centroid (3, 3, 2)
            .WithNode(new StructuralNode("M1", Length.FromMeters(3), Length.FromMeters(h), Length.FromMeters(2)))
            // 4 Columns (Euler-Bernoulli)
            .WithMember(new FrameMember("C1", "B1", "T1", mat.Id, sec.Id) { ShearDeformationFlag = false })
            .WithMember(new FrameMember("C2", "B2", "T2", mat.Id, sec.Id) { ShearDeformationFlag = false })
            .WithMember(new FrameMember("C3", "B3", "T3", mat.Id, sec.Id) { ShearDeformationFlag = false })
            .WithMember(new FrameMember("C4", "B4", "T4", mat.Id, sec.Id) { ShearDeformationFlag = false })
            // Fixed bases
            .WithSupport(NodalSupport.Fixed("SB1", "B1"))
            .WithSupport(NodalSupport.Fixed("SB2", "B2"))
            .WithSupport(NodalSupport.Fixed("SB3", "B3"))
            .WithSupport(NodalSupport.Fixed("SB4", "B4"))
            // Restrain out-of-plane top rotations Rx, Rz on columns (pure shear columns) and Dy, Rx, Rz on standalone master
            .WithSupport(new NodalSupport("ST1", "T1", restrainRx: true, restrainRz: true))
            .WithSupport(new NodalSupport("ST2", "T2", restrainRx: true, restrainRz: true))
            .WithSupport(new NodalSupport("ST3", "T3", restrainRx: true, restrainRz: true))
            .WithSupport(new NodalSupport("ST4", "T4", restrainRx: true, restrainRz: true))
            .WithSupport(new NodalSupport("SM1", "M1", restrainDy: true, restrainRx: true, restrainRz: true))
            // Rigid diaphragm in XZ plane
            .WithRigidDiaphragm(new RigidDiaphragm("D1", "M1", ["T1", "T2", "T3", "T4"], DiaphragmPlane.XZ))
            .WithLoadCase(new LoadCase("W", "EccentricWind", LoadCaseCategory.Wind))
            .WithNodalLoad(new NodalLoad("LW", "W", "T4", fx: Force.FromNewtons(fxN)));

        NonlinearAnalysisResult result = NonlinearStaticSolver.Solve(
            model,
            new NonlinearSolverOptions
            {
                EnablePDelta = false,
                EnableRigidDiaphragms = true,
            });

        Assert.True(result.IsSuccess);
        NonlinearLoadCaseResult lc = result.LoadCaseResults["W"];
        Assert.True(lc.Converged);

        double expectedDxM = fxN / (4.0 * kCol);
        double expectedRyM = (fxN * 2.0) / (52.0 * kCol);

        NodalDisplacement dm = lc.Result.Displacements["M1"];
        Assert.Equal(expectedDxM, dm.Dx.Meters, precision: 9);
        Assert.InRange(Math.Abs(dm.Dz.Meters), 0.0, 1e-12);
        Assert.Equal(expectedRyM, dm.Ry.Radians, precision: 9);

        // Verify exact rigid-body kinematics at all 4 slave nodes
        (string Id, double DxOff, double DzOff)[] slaves =
        [
            ("T1", -3.0, -2.0),
            ("T2", +3.0, -2.0),
            ("T3", -3.0, +2.0),
            ("T4", +3.0, +2.0),
        ];

        foreach ((string id, double dxOff, double dzOff) in slaves)
        {
            NodalDisplacement ds = lc.Result.Displacements[id];
            Assert.Equal(expectedDxM + (dzOff * expectedRyM), ds.Dx.Meters, precision: 9);
            Assert.Equal(-dxOff * expectedRyM, ds.Dz.Meters, precision: 9);
            Assert.Equal(expectedRyM, ds.Ry.Radians, precision: 9);
        }

        // Verify global equilibrium: sum of base Fx reactions = -100 kN, sum of base Fz reactions = 0
        double sumRx = lc.Result.Reactions["B1"].Fx.Newtons + lc.Result.Reactions["B2"].Fx.Newtons +
                       lc.Result.Reactions["B3"].Fx.Newtons + lc.Result.Reactions["B4"].Fx.Newtons;
        double sumRz = lc.Result.Reactions["B1"].Fz.Newtons + lc.Result.Reactions["B2"].Fz.Newtons +
                       lc.Result.Reactions["B3"].Fz.Newtons + lc.Result.Reactions["B4"].Fz.Newtons;
        Assert.Equal(-fxN, sumRx, precision: 4);
        Assert.InRange(Math.Abs(sumRz), 0.0, 1e-4);
    }

    [Fact]
    public void CompressionOnlySoilSprings_OverturningBeam_DeactivatesUpliftedSpringAndMaintainsEquilibrium()
    {
        // Rigid footing beam on 3 vertical compression-only soil springs at x = 0, 2m, 4m (k = 10 MN/m each).
        // Horizontal restraint at center node N2 (Dx = 0).
        // Applied vertical downward load P = -60 kN at N2 (x = 2m) and overturning moment Mz = -180 kN*m (CW, pushing N3 down and lifting N1 up).
        // Check linear solution first:
        //   Vertical stiffness = 3k, Rotational stiffness about N2 = 2 * k * 2^2 = 8k.
        //   Linear dy(N2) = -60 / (3*10000) = -2 mm; theta_z = -180 / (8*10000) = -2.25 mrad.
        //   Linear dy(N1) = -2 - (-2.25)*2 = +2.5 mm (UPLIFT -> tension in spring at N1!).
        // Nonlinear solution (N1 spring deactivates, only N2 and N3 remain active):
        //   With only N2 (x=2) and N3 (x=4) active, exact statics on the rigid beam:
        //   Sum Fy = 0: R2 + R3 = 60 kN
        //   Sum M about N2 = 0: R3 * 2 - 180 = 0 => R3 = 90 kN, R2 = -30 kN -> WAIT! R2 would ALSO uplift!
        //   Let's choose Mz = -100 kN*m so R3 = 50 kN > 0 and R2 = 10 kN > 0 (both bearing!), while linear dy(N1) > 0:
        //   Check linear with Mz = -100 kN*m:
        //     dy(N2) = -60 / 30000 = -2.0 mm
        //     theta_z = -100 / 80000 = -1.25 mrad
        //     dy(N1) = -2.0 - (-1.25)*2.0 = +0.5 mm > 0 (UPLIFT at N1!).
        //   With N1 inactive, exact statics for rigid beam on N2 (x=2) & N3 (x=4):
        //     R3 = 100 / 2 = 50 kN (bearing!)
        //     R2 = 60 - 50 = 10 kN (bearing!)
        //     R1 = 0 kN (uplifted / inactive!)
        double kSoil = 10_000_000.0; // 10 MN/m
        var mat = new IsotropicMaterial("CONC", "RigidFooting", MaterialCategory.Concrete, Stress.FromGigapascals(2000.0), 0.2, 0.0);
        var sec = new CrossSection(
            "FTG", "RigidFooting", CrossSectionShapeType.General,
            Area.FromSquareMeters(1.0),
            Inertia.FromMetersToFourth(1.0),
            Inertia.FromMetersToFourth(1.0),
            Inertia.FromMetersToFourth(1.0));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(sec)
            .WithNode(new StructuralNode("N1", Length.FromMeters(0.0), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(2.0), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N3", Length.FromMeters(4.0), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("B1", "N1", "N2", mat.Id, sec.Id) { ShearDeformationFlag = false })
            .WithMember(new FrameMember("B2", "N2", "N3", mat.Id, sec.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.CompressionOnlySoilSpringY("SP1", "N1", kSoil))
            .WithSupport(new NodalSupport("SP2", "N2", restrainDx: true, springKyNewtonsPerMeter: kSoil)
            {
                SpringKyBehavior = TensionCompressionFlag.CompressionOnly,
            })
            .WithSupport(NodalSupport.CompressionOnlySoilSpringY("SP3", "N3", kSoil))
            .WithLoadCase(new LoadCase("OT", "Overturning", LoadCaseCategory.Wind))
            .WithNodalLoad(new NodalLoad("L2", "OT", "N2", fy: Force.FromKilonewtons(-60.0), mz: Moment.FromKilonewtonMeters(-100.0)));

        NonlinearAnalysisResult result = NonlinearStaticSolver.Solve(
            model,
            new NonlinearSolverOptions
            {
                Dimension = AnalysisDimension.PlaneXY2D,
                EnablePDelta = false,
                EnableTensionCompressionOnly = true,
            });

        Assert.True(result.IsSuccess);
        NonlinearLoadCaseResult lc = result.LoadCaseResults["OT"];
        Assert.True(lc.Converged);

        // N1 soil spring must be inactive (uplifted); N2 and N3 must be active (bearing).
        Assert.False(lc.SupportSpringActiveStates["SP1:Dy"]);
        Assert.True(lc.SupportSpringActiveStates["SP2:Dy"]);
        Assert.True(lc.SupportSpringActiveStates["SP3:Dy"]);

        Assert.Equal(0.0, lc.Result.Reactions["N1"].Fy.ToKilonewtons(), precision: 6);
        Assert.InRange(Math.Abs(lc.Result.Reactions["N2"].Fy.ToKilonewtons() - 10.0), 0.0, 0.05);
        Assert.InRange(Math.Abs(lc.Result.Reactions["N3"].Fy.ToKilonewtons() - 50.0), 0.0, 0.05);
        Assert.True(lc.Result.Displacements["N1"].Dy.Meters > 0.0); // Confirmed upward lift
    }

    [Fact]
    public void PDelta_TensionAxialLoad_StiffensCantileverRelativeToLinearAnalysis()
    {
        // Cantilever column under axial TENSION (+P) and lateral tip load H:
        // Geometric stiffness K_G(N > 0) stiffens the column, so nonlinear tip drift < linear tip drift.
        var mat = new IsotropicMaterial("STEEL", "Steel", MaterialCategory.Steel, Stress.FromKsi(29_000.0), 0.3, 0.0);
        var sec = new CrossSection(
            "COL", "Col", CrossSectionShapeType.General,
            Area.FromSquareInches(10.0),
            Inertia.FromInchesToFourth(100.0),
            Inertia.FromInchesToFourth(100.0),
            Inertia.FromInchesToFourth(10.0));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(sec)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.Zero, Length.FromInches(50.0), Length.Zero))
            .WithNode(new StructuralNode("N3", Length.Zero, Length.FromInches(100.0), Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N2", mat.Id, sec.Id) { ShearDeformationFlag = false })
            .WithMember(new FrameMember("M2", "N2", "N3", mat.Id, sec.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithLoadCase(new LoadCase("TENS", "TensionAndLateral", LoadCaseCategory.Live))
            .WithNodalLoad(new NodalLoad("L3", "TENS", "N3", fx: Force.FromKips(10.0), fy: Force.FromKips(300.0)));

        LinearStaticAnalysisResult lin = LinearStaticSolver.Solve(
            model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        NonlinearAnalysisResult nl = NonlinearStaticSolver.Solve(
            model, new NonlinearSolverOptions { Dimension = AnalysisDimension.PlaneXY2D, EnablePDelta = true });

        Assert.True(lin.IsSuccess);
        Assert.True(nl.IsSuccess);
        Assert.True(nl.LoadCaseResults["TENS"].Converged);

        double linDx = lin.LoadCaseResults["TENS"].Displacements["N3"].Dx.ToInches();
        double nlDx = nl.LoadCaseResults["TENS"].Result.Displacements["N3"].Dx.ToInches();

        // Tension stiffening reduces lateral deflection relative to first-order linear analysis.
        Assert.True(nlDx < linDx, $"Expected tension-stiffened drift ({nlDx:G6} in) < linear drift ({linDx:G6} in).");

        // Exact Timoshenko tension beam-column closed form:
        //   k = sqrt(P / EI), Delta_exact = (H / (P*k)) * (k*L - tanh(k*L))
        double pKip = 300.0;
        double hKip = 10.0;
        double lIn = 100.0;
        double ei = 29_000.0 * 100.0;
        double k = Math.Sqrt(pKip / ei);
        double exactDx = (hKip / (pKip * k)) * ((k * lIn) - Math.Tanh(k * lIn));
        double relErr = Math.Abs(nlDx - exactDx) / exactDx;
        Assert.True(relErr <= 0.001, $"Tension-stiffened drift error {relErr * 100:F4}% > 0.1%.");
    }

    [Fact]
    public void Solve_ProgressCallbackAndCancellation_StreamsReportsAndCancels()
    {
        IsotropicMaterial mat = MaterialPresets.SteelA992();
        CrossSection sec = CrossSection.CreateRectangular("R100", "Rect", Length.FromInches(6.0), Length.FromInches(10.0));
        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(sec)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.Zero, Length.FromInches(100.0), Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N2", mat.Id, sec.Id))
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithLoadCase(new LoadCase("LC1", "Lateral", LoadCaseCategory.Wind))
            .WithNodalLoad(new NodalLoad("L1", "LC1", "N2", fx: Force.FromKips(5.0), fy: Force.FromKips(-100.0)));

        var reports = new List<NonlinearProgressReport>();
        NonlinearAnalysisResult res = NonlinearStaticSolver.Solve(
            model,
            new NonlinearSolverOptions { Dimension = AnalysisDimension.PlaneXY2D, EnablePDelta = true },
            reports.Add,
            CancellationToken.None);

        Assert.True(res.IsSuccess);
        Assert.NotEmpty(reports);
        Assert.Contains(reports, r => r.CaseId == "LC1" && r.Converged);

        using var cts = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() =>
            NonlinearStaticSolver.Solve(
                model,
                new NonlinearSolverOptions { Dimension = AnalysisDimension.PlaneXY2D, EnablePDelta = true },
                _ => cts.Cancel(),
                cts.Token));
    }

    private static double[] Multiply12(double[] m, double[] v)
    {
        var r = new double[12];
        for (int i = 0; i < 12; i++)
        {
            double s = 0.0;
            for (int j = 0; j < 12; j++) s += m[(i * 12) + j] * v[j];
            r[i] = s;
        }

        return r;
    }
}
