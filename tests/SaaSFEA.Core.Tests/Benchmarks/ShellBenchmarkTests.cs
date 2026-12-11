using SaaSFEA.Core.Elements.Shells;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Benchmarks;

/// <summary>
/// Industry-standard plate and shell verification benchmarks:
/// <list type="bullet">
/// <item><description>MacNeal &amp; Harder (1985) distorted-mesh membrane and plate bending patch tests (DKT, MITC4, DKQ).</description></item>
/// <item><description>NAFEMS LE1 Elliptic Membrane (<c>σ_yy = 92.7 MPa</c> at Point D).</description></item>
/// <item><description>MacNeal &amp; Harder (1985) Rectangular Plate benchmarks (square &amp; aspect-ratio 5, simply supported &amp; clamped, uniform &amp; point loads).</description></item>
/// <item><description>SAP2000 Verification Example 14 (Thin Kirchhoff vs Thick Mindlin-Reissner plate bending).</description></item>
/// <item><description>SAP2000 Verification Example 16 (Scordelis-Lo cylindrical shell roof, <c>w = -0.3024</c>).</description></item>
/// <item><description>RISA-3D Verification Problem 8 (Uniformly loaded square plate &amp; hydrostatically loaded cantilever retaining wall).</description></item>
/// </list>
/// </summary>
public sealed class ShellBenchmarkTests
{
    // =========================================================================
    // 1. MacNeal-Harder (1985) Distorted-Mesh Membrane & Bending Patch Tests
    // =========================================================================

    [Theory]
    [InlineData(ShellElementType.DktTriangle3)]
    [InlineData(ShellElementType.MindlinQuad4)]
    [InlineData(ShellElementType.DkqQuad4)]
    public void MacNealHarder_DistortedMesh_MembranePatchTest_ExactConstantStress(ShellElementType elementType)
    {
        // Classic MacNeal & Harder (1985) 5-element distorted patch on [0, 0.24] x [0, 0.12]
        const double lx = 0.24;
        const double ly = 0.12;
        const double t = 0.001;
        const double sigmaX = 1000.0;
        const double sigmaY = 500.0;
        const double tauXY = 250.0;

        var mat = new IsotropicMaterial("M_PATCH", "Patch Material", MaterialCategory.Other, Stress.FromPascals(1e6), 0.25, 0.0);
        StructuralModel model = BuildMacNealHarderPatchModel(mat, t, elementType, ShellBehavior.Shell);
        model = model.WithLoadCase(new LoadCase("LC1", "Constant Membrane Stress", LoadCaseCategory.Live));

        // Statically determinate in-plane supports + out-of-plane restraint
        foreach (string nid in model.Nodes.Keys)
        {
            bool rx = nid == "N1" || nid == "N4";
            bool ry = nid == "N1";
            model = model.WithSupport(new NodalSupport($"SUP_{nid}", nid,
                restrainDx: rx, restrainDy: ry, restrainDz: true, restrainRx: true, restrainRy: true));
        }

        // Apply exact consistent boundary tractions for constant (sigmaX, sigmaY, tauXY):
        // Right edge (N2-N3, length ly, outward normal +x): tx = +sigmaX, ty = +tauXY
        // Left edge  (N4-N1, length ly, outward normal -x): tx = -sigmaX, ty = -tauXY
        // Top edge   (N3-N4, length lx, outward normal +y): tx = +tauXY,  ty = +sigmaY
        // Bottom edge(N1-N2, length lx, outward normal -y): tx = -tauXY,  ty = -sigmaY
        double fxRight = 0.5 * sigmaX * t * ly;
        double fyRight = 0.5 * tauXY * t * ly;
        double fxTop = 0.5 * tauXY * t * lx;
        double fyTop = 0.5 * sigmaY * t * lx;

        model = model
            .WithNodalLoad(new NodalLoad("L1", "LC1", "N1", Force.FromNewtons(-fxRight - fxTop), Force.FromNewtons(-fyRight - fyTop)))
            .WithNodalLoad(new NodalLoad("L2", "LC1", "N2", Force.FromNewtons(fxRight - fxTop), Force.FromNewtons(fyRight - fyTop)))
            .WithNodalLoad(new NodalLoad("L3", "LC1", "N3", Force.FromNewtons(fxRight + fxTop), Force.FromNewtons(fyRight + fyTop)))
            .WithNodalLoad(new NodalLoad("L4", "LC1", "N4", Force.FromNewtons(-fxRight + fxTop), Force.FromNewtons(-fyRight + fyTop)));

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model);
        Assert.True(analysis.IsSuccess);

        LoadCaseResult res = analysis.LoadCaseResults["LC1"];
        double expectedVm = ShellStressPoint.ComputeVonMises(sigmaX, sigmaY, tauXY);
        (double expectedP1, double expectedP2) = ShellStressPoint.ComputePrincipals(sigmaX, sigmaY, tauXY);

        foreach ((string sid, ShellElementResult sr) in res.ShellResults)
        {
            // Rotate global constant stress tensor into this distorted element's local frame
            ShellElement sh = model.Shells[sid];
            ShellLocalFrame frame = ShellLocalFrame.Create([.. sh.NodeIds.Select(id => model.Nodes[id])]);
            double c = frame.AxisX.X;
            double s = frame.AxisX.Y;
            double expLocXx = (sigmaX * c * c) + (sigmaY * s * s) + (2.0 * tauXY * c * s);
            double expLocYy = (sigmaX * s * s) + (sigmaY * c * c) - (2.0 * tauXY * c * s);
            double expLocXy = ((sigmaY - sigmaX) * c * s) + (tauXY * ((c * c) - (s * s)));

            BenchmarkAssert.WithinPercent(expLocXx, sr.Centroid.SigmaXxMid.Pascals, 1e-4, label: $"{elementType}/{sid}/SigmaXx");
            BenchmarkAssert.WithinPercent(expLocYy, sr.Centroid.SigmaYyMid.Pascals, 1e-4, label: $"{elementType}/{sid}/SigmaYy");
            BenchmarkAssert.WithinPercent(expLocXy, sr.Centroid.TauXyMid.Pascals, 1e-4, label: $"{elementType}/{sid}/TauXy");
            BenchmarkAssert.WithinPercent(expectedVm, sr.Centroid.VonMisesMid.Pascals, 1e-4, label: $"{elementType}/{sid}/VonMises");
            BenchmarkAssert.WithinPercent(expectedP1, sr.Centroid.PrincipalStress1Mid.Pascals, 1e-4, label: $"{elementType}/{sid}/P1");
            BenchmarkAssert.WithinPercent(expectedP2, sr.Centroid.PrincipalStress2Mid.Pascals, 1e-4, label: $"{elementType}/{sid}/P2");
        }
    }

    [Theory]
    [InlineData(ShellElementType.DktTriangle3)]
    [InlineData(ShellElementType.MindlinQuad4)]
    [InlineData(ShellElementType.DkqQuad4)]
    public void MacNealHarder_DistortedMesh_PlateBendingPatchTest_ExactConstantMoment(ShellElementType elementType)
    {
        // Classic MacNeal & Harder (1985) 5-element distorted patch under pure constant bending M_x = M0, M_y = 0.5*M0
        const double lx = 0.24;
        const double ly = 0.12;
        const double t = 0.001;
        const double mxTarget = 100.0;
        const double myTarget = 50.0;

        var mat = new IsotropicMaterial("M_PATCH", "Patch Material", MaterialCategory.Other, Stress.FromPascals(1e6), 0.25, 0.0);
        StructuralModel model = BuildMacNealHarderPatchModel(mat, t, elementType, ShellBehavior.Shell);
        model = model.WithLoadCase(new LoadCase("LC1", "Constant Bending", LoadCaseCategory.Live));

        // 3 corner Dz supports (statically determinate for out-of-plane) + in-plane membrane restraint
        foreach (string nid in model.Nodes.Keys)
        {
            bool restrainW = nid is "N1" or "N2" or "N4";
            model = model.WithSupport(new NodalSupport($"SUP_{nid}", nid,
                restrainDx: true, restrainDy: true, restrainDz: restrainW, restrainRz: true));
        }

        // Consistent nodal edge moments for constant Mx, My (right-hand rule: βx = θy, βy = -θx):
        // Work = ∫(Mx * ∂θy/∂x - My * ∂θx/∂y) dA = ∮(Mx*nx*θy - My*ny*θx) ds
        // So nodal My_load = +Mx * nx * (L_edge/2), nodal Mx_load = -My * ny * (L_edge/2).
        double myEdge = 0.5 * mxTarget * ly;
        double mxEdge = 0.5 * myTarget * lx;

        model = model
            .WithNodalLoad(new NodalLoad("M1", "LC1", "N1", mx: Moment.FromNewtonMeters(+mxEdge), my: Moment.FromNewtonMeters(-myEdge)))
            .WithNodalLoad(new NodalLoad("M2", "LC1", "N2", mx: Moment.FromNewtonMeters(+mxEdge), my: Moment.FromNewtonMeters(+myEdge)))
            .WithNodalLoad(new NodalLoad("M3", "LC1", "N3", mx: Moment.FromNewtonMeters(-mxEdge), my: Moment.FromNewtonMeters(+myEdge)))
            .WithNodalLoad(new NodalLoad("M4", "LC1", "N4", mx: Moment.FromNewtonMeters(-mxEdge), my: Moment.FromNewtonMeters(-myEdge)));

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model);
        Assert.True(analysis.IsSuccess);

        LoadCaseResult res = analysis.LoadCaseResults["LC1"];
        foreach ((string sid, ShellElementResult sr) in res.ShellResults)
        {
            // Rotate global constant moment tensor into this distorted element's local frame
            ShellElement sh = model.Shells[sid];
            ShellLocalFrame frame = ShellLocalFrame.Create([.. sh.NodeIds.Select(id => model.Nodes[id])]);
            double c = frame.AxisX.X;
            double s = frame.AxisX.Y;
            double expLocMx = (mxTarget * c * c) + (myTarget * s * s);
            double expLocMy = (mxTarget * s * s) + (myTarget * c * c);
            double expLocMxy = (myTarget - mxTarget) * c * s;

            BenchmarkAssert.WithinPercent(expLocMx, sr.Centroid.MomentMx, 1e-4, label: $"{elementType}/{sid}/Mx");
            BenchmarkAssert.WithinPercent(expLocMy, sr.Centroid.MomentMy, 1e-4, label: $"{elementType}/{sid}/My");
            BenchmarkAssert.WithinPercent(expLocMxy, sr.Centroid.MomentMxy, 1e-4, zeroAbsoluteTolerance: 1e-4, label: $"{elementType}/{sid}/Mxy");
            BenchmarkAssert.WithinPercent(mxTarget, sr.Centroid.PrincipalMoment1, 1e-4, label: $"{elementType}/{sid}/M1");
            BenchmarkAssert.WithinPercent(myTarget, sr.Centroid.PrincipalMoment2, 1e-4, label: $"{elementType}/{sid}/M2");
        }
    }

    // =========================================================================
    // 2. NAFEMS LE1 Elliptic Membrane Benchmark (sigma_yy = 92.7 MPa at Point D)
    // =========================================================================

    [Fact]
    public void NafemsLe1_EllipticMembrane_SigmaYyAtPointD_Matches92_7MPa()
    {
        // NAFEMS Standard Benchmark LE1 (quarter symmetry model):
        // Inner ellipse: a1 = 2.0 m, b1 = 1.0 m
        // Outer ellipse: a2 = 3.25 m, b2 = 2.75 m
        // Thickness t = 0.1 m, E = 210 GPa, nu = 0.3
        // Uniform outward normal traction p = 10 MPa on outer ellipse.
        // Target: sigma_yy at Point D (x = 2.0, y = 0.0) = 92.7 MPa.
        const double a1 = 2.0, b1 = 1.0;
        const double a2 = 3.25, b2 = 2.75;
        const double thickness = 0.1;
        const double pressurePa = 10.0e6;
        const int nRad = 12;
        const int nTheta = 16;

        var mat = new IsotropicMaterial("MAT_LE1", "NAFEMS Steel", MaterialCategory.Steel, Stress.FromGigapascals(210.0), 0.3, 0.0);
        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithLoadCase(new LoadCase("LC1", "Outer Pressure", LoadCaseCategory.Live));

        var nodeGrid = new string[nRad + 1, nTheta + 1];
        for (int ir = 0; ir <= nRad; ir++)
        {
            double s = (double)ir / nRad;
            // Mild radial grading toward the inner ellipse where stress peaks
            double sr = Math.Pow(s, 1.2);
            double a = a1 + (sr * (a2 - a1));
            double b = b1 + (sr * (b2 - b1));

            for (int it = 0; it <= nTheta; it++)
            {
                double theta = (0.5 * Math.PI) * ((double)it / nTheta);
                double x = a * Math.Cos(theta);
                double y = b * Math.Sin(theta);
                string nid = $"N_{ir}_{it}";
                nodeGrid[ir, it] = nid;
                model = model.WithNode(new StructuralNode(nid, Length.FromMeters(x), Length.FromMeters(y), Length.Zero));
            }
        }

        for (int ir = 0; ir < nRad; ir++)
        {
            for (int it = 0; it < nTheta; it++)
            {
                string n0 = nodeGrid[ir, it];
                string n1 = nodeGrid[ir + 1, it];
                string n2 = nodeGrid[ir + 1, it + 1];
                string n3 = nodeGrid[ir, it + 1];
                model = model.WithShell(ShellElement.CreateQuad4(
                    $"Q_{ir}_{it}", n0, n1, n2, n3, mat.Id, Length.FromMeters(thickness),
                    ShellElementType.MindlinQuad4, ShellBehavior.MembraneOnly));
            }
        }

        // Quarter symmetry boundary conditions in PlaneXY2D:
        // Edge AB (y = 0, it = 0): restrain Dy
        // Edge CD (x = 0, it = nTheta): restrain Dx
        for (int ir = 0; ir <= nRad; ir++)
        {
            string abNode = nodeGrid[ir, 0];
            model = model.WithSupport(new NodalSupport($"SUP_AB_{ir}", abNode, restrainDy: true));

            string cdNode = nodeGrid[ir, nTheta];
            model = model.WithSupport(new NodalSupport($"SUP_CD_{ir}", cdNode, restrainDx: true));
        }

        // Consistent outward normal pressure p = 10 MPa along outer ellipse (ir = nRad)
        var nodalFx = new Dictionary<string, double>(StringComparer.Ordinal);
        var nodalFy = new Dictionary<string, double>(StringComparer.Ordinal);

        for (int it = 0; it < nTheta; it++)
        {
            string id1 = nodeGrid[nRad, it];
            string id2 = nodeGrid[nRad, it + 1];
            StructuralNode p1 = model.Nodes[id1];
            StructuralNode p2 = model.Nodes[id2];

            double dx = p2.X.Meters - p1.X.Meters;
            double dy = p2.Y.Meters - p1.Y.Meters;
            // Tangent goes CCW (increasing theta), so outward normal * ds = (+dy, -dx)
            double fxHalf = 0.5 * pressurePa * thickness * dy;
            double fyHalf = 0.5 * pressurePa * thickness * (-dx);

            nodalFx[id1] = nodalFx.GetValueOrDefault(id1) + fxHalf;
            nodalFy[id1] = nodalFy.GetValueOrDefault(id1) + fyHalf;
            nodalFx[id2] = nodalFx.GetValueOrDefault(id2) + fxHalf;
            nodalFy[id2] = nodalFy.GetValueOrDefault(id2) + fyHalf;
        }

        int loadIdx = 1;
        foreach (string nid in nodalFx.Keys)
        {
            model = model.WithNodalLoad(new NodalLoad(
                $"PL_{loadIdx++}", "LC1", nid,
                fx: Force.FromNewtons(nodalFx[nid]),
                fy: Force.FromNewtons(nodalFy[nid])));
        }

        var options = new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D };
        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model, options);
        Assert.True(analysis.IsSuccess);

        // Point D is node N_0_0 at (2.0, 0.0), corner of element Q_0_0 (local x ~ global +x, local y ~ global +y).
        ShellElementResult elemAtD = analysis.LoadCaseResults["LC1"].ShellResults["Q_0_0"];
        ShellStressPoint pointD = elemAtD.NodalPoints["N_0_0"];
        double sigmaYyMPa = pointD.SigmaYyMid.ToMegapascals();

        // NAFEMS LE1 published target = 92.7 MPa (within 2.0% on 12x16 Q4/QM6 mesh)
        BenchmarkAssert.WithinPercent(92.7, sigmaYyMPa, relativeTolerance: 0.02, label: "NAFEMS_LE1_PointD_SigmaYy_MPa");
    }

    // =========================================================================
    // 3. MacNeal-Harder (1985) Rectangular Plate Benchmarks
    // =========================================================================

    [Theory]
    [InlineData(ShellElementType.MindlinQuad4)]
    [InlineData(ShellElementType.DkqQuad4)]
    [InlineData(ShellElementType.DktTriangle3)]
    public void MacNealHarder_SquarePlate_SimplySupported_UniformLoad_NoShearLocking(ShellElementType elementType)
    {
        // MacNeal & Harder (1985) ultra-thin square plate: a = b = 2.0, t = 0.0001 (L/t = 20,000!),
        // E = 1.7472e7, nu = 0.3 -> D = 1.6e-6, q = 1e-4 -> exact w_center = 0.00406235 * q * a^4 / D = 4.06235.
        const double a = 2.0;
        const double t = 0.0001;
        const double q = 1.0e-4;
        const int n = 8; // 8x8 mesh on full plate

        var mat = new IsotropicMaterial("M_MH", "MH Plate", MaterialCategory.Other, Stress.FromPascals(1.7472e7), 0.3, 0.0);
        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithLoadCase(new LoadCase("LC1", "Uniform", LoadCaseCategory.Live));

        RectangularMeshResult mesh = RectangularShellMesher.MeshHorizontalSlabXY(
            model, Length.Zero, Length.Zero, Length.Zero,
            Length.FromMeters(a), Length.FromMeters(a),
            divisionsX: n, divisionsY: n,
            materialId: mat.Id,
            thickness: Length.FromMeters(t),
            elementType: elementType,
            trianglePattern: TriangleSplitPattern.Alternating);

        model = mesh.Model;
        foreach (string nid in mesh.PerimeterNodeIds)
        {
            model = model.WithSupport(new NodalSupport($"SUP_{nid}", nid, restrainDx: true, restrainDy: true, restrainDz: true));
        }

        foreach (string sid in mesh.ShellIds)
        {
            model = model.WithAreaPressureLoad(AreaPressureLoad.Uniform(
                $"P_{sid}", "LC1", sid, AreaLoadDirection.LocalNormal, Stress.FromPascals(q)));
        }

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model);
        Assert.True(analysis.IsSuccess);

        string centerNode = mesh.NodeGrid[n / 2, n / 2];
        double wc = analysis.LoadCaseResults["LC1"].Displacements[centerNode].Dz.Meters;

        // Published MacNeal-Harder theoretical center deflection: 4.06235 (within 1.5% on 8x8 mesh at L/t = 20,000)
        BenchmarkAssert.WithinPercent(4.06235, wc, relativeTolerance: 0.015, label: $"MH_SquareSS_Uniform_{elementType}");

        // Verify total vertical reaction equals q * a * a exactly
        double totalRz = analysis.LoadCaseResults["LC1"].Reactions.Values.Sum(r => r.Fz.Newtons);
        BenchmarkAssert.WithinPercent(-(q * a * a), totalRz, relativeTolerance: 1e-6, label: $"MH_SquareSS_Equilibrium_{elementType}");
    }

    [Theory]
    [InlineData(ShellElementType.MindlinQuad4)]
    [InlineData(ShellElementType.DkqQuad4)]
    [InlineData(ShellElementType.DktTriangle3)]
    public void MacNealHarder_SquarePlate_Clamped_CentralPointLoad_MatchesTheory(ShellElementType elementType)
    {
        // MacNeal & Harder (1985) clamped square plate under central point load P = 4e-4 (t = 0.0001, D = 1.6e-6):
        // Theoretical center deflection = 0.005612 * P * a^2 / D = 5.612.
        const double a = 2.0;
        const double t = 0.0001;
        const double pLoad = 4.0e-4;
        const int n = 12;

        var mat = new IsotropicMaterial("M_MH", "MH Plate", MaterialCategory.Other, Stress.FromPascals(1.7472e7), 0.3, 0.0);
        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithLoadCase(new LoadCase("LC1", "Point", LoadCaseCategory.Live));

        RectangularMeshResult mesh = RectangularShellMesher.MeshHorizontalSlabXY(
            model, Length.Zero, Length.Zero, Length.Zero,
            Length.FromMeters(a), Length.FromMeters(a),
            divisionsX: n, divisionsY: n,
            materialId: mat.Id,
            thickness: Length.FromMeters(t),
            elementType: elementType,
            trianglePattern: TriangleSplitPattern.Alternating);

        model = mesh.Model;
        foreach (string nid in mesh.PerimeterNodeIds)
        {
            model = model.WithSupport(NodalSupport.Fixed($"SUP_{nid}", nid));
        }

        string centerNode = mesh.NodeGrid[n / 2, n / 2];
        model = model.WithNodalLoad(new NodalLoad("P_CENTER", "LC1", centerNode, fz: Force.FromNewtons(pLoad)));

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model);
        Assert.True(analysis.IsSuccess);

        double wc = analysis.LoadCaseResults["LC1"].Displacements[centerNode].Dz.Meters;
        BenchmarkAssert.WithinPercent(5.612, wc, relativeTolerance: 0.03, label: $"MH_SquareClamped_Point_{elementType}");
    }

    [Fact]
    public void MacNealHarder_RectangularPlateAspectRatio5_SimplySupported_UniformLoad_MatchesTheory()
    {
        // MacNeal & Harder (1985) rectangular plate: a = 2.0, b = 10.0 (b/a = 5), t = 0.0001,
        // E = 1.7472e7, nu = 0.3, D = 1.6e-6, q = 1e-4 -> exact w_center = 0.01297 * q * a^4 / D = 12.97.
        const double a = 2.0;
        const double b = 10.0;
        const double t = 0.0001;
        const double q = 1.0e-4;

        var mat = new IsotropicMaterial("M_MH5", "MH Plate", MaterialCategory.Other, Stress.FromPascals(1.7472e7), 0.3, 0.0);
        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithLoadCase(new LoadCase("LC1", "Uniform", LoadCaseCategory.Live));

        RectangularMeshResult mesh = RectangularShellMesher.MeshHorizontalSlabXY(
            model, Length.Zero, Length.Zero, Length.Zero,
            Length.FromMeters(a), Length.FromMeters(b),
            divisionsX: 8, divisionsY: 20,
            materialId: mat.Id,
            thickness: Length.FromMeters(t),
            elementType: ShellElementType.MindlinQuad4);

        model = mesh.Model;
        foreach (string nid in mesh.PerimeterNodeIds)
        {
            model = model.WithSupport(new NodalSupport($"SUP_{nid}", nid, restrainDx: true, restrainDy: true, restrainDz: true));
        }

        foreach (string sid in mesh.ShellIds)
        {
            model = model.WithAreaPressureLoad(AreaPressureLoad.Uniform(
                $"P_{sid}", "LC1", sid, AreaLoadDirection.LocalNormal, Stress.FromPascals(q)));
        }

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model);
        Assert.True(analysis.IsSuccess);

        string centerNode = mesh.NodeGrid[4, 10];
        double wc = analysis.LoadCaseResults["LC1"].Displacements[centerNode].Dz.Meters;
        BenchmarkAssert.WithinPercent(12.97, wc, relativeTolerance: 0.03, label: "MH_RectAR5_SS_Uniform");
    }

    // =========================================================================
    // 4. SAP2000 Verification Example 14 (Thin vs Thick Plate Bending)
    // =========================================================================

    [Fact]
    public void Sap2000_Ex14_ThickVsThinSquarePlate_MatchesExactMindlinAndKirchhoffNavierSolutions()
    {
        // SAP2000 Ex. 14: Simply supported square plate a = b = 10 m, E = 30 GPa, nu = 0.3, q = 10 kPa.
        // Thick plate: t = 1.0 m (L/t = 10) -> Mindlin-Reissner MITC4 captures transverse shear deformation (+5.2% over Kirchhoff).
        // Thin plate (DKQ): captures pure Kirchhoff theory without transverse shear.
        const double a = 10.0;
        const double t = 1.0;
        const double e = 30.0e9;
        const double nu = 0.3;
        const double q = 10.0e3;
        const double kappa = 5.0 / 6.0;
        const int n = 8;

        double g = e / (2.0 * (1.0 + nu));
        double dPlate = (e * t * t * t) / (12.0 * (1.0 - (nu * nu)));

        // Exact double-Fourier Navier series for Kirchhoff and Mindlin-Reissner plates
        double wKirchhoff = 0.0;
        double wMindlin = 0.0;
        for (int m = 1; m <= 51; m += 2)
        {
            for (int k = 1; k <= 51; k += 2)
            {
                double sign = (((m + k) / 2) % 2 == 1) ? 1.0 : -1.0;
                double qmk = (16.0 * q) / (Math.PI * Math.PI * m * k);
                double lam = Math.PI * Math.PI * (((m * m) / (a * a)) + ((k * k) / (a * a)));
                double wBend = qmk / (dPlate * lam * lam);
                double wShear = qmk / (kappa * g * t * lam);
                wKirchhoff += sign * wBend;
                wMindlin += sign * (wBend + wShear);
            }
        }

        // Verify transverse shear increases deflection meaningfully (~5%)
        Assert.True(wMindlin > wKirchhoff * 1.04);

        var mat = new IsotropicMaterial("MAT_EX14", "Plate", MaterialCategory.Concrete, Stress.FromPascals(e), nu, 0.0);

        double SolveCenterDeflection(ShellElementType type)
        {
            StructuralModel model = StructuralModel.Empty
                .WithMaterial(mat)
                .WithLoadCase(new LoadCase("LC1", "Uniform", LoadCaseCategory.Live));

            RectangularMeshResult mesh = RectangularShellMesher.MeshHorizontalSlabXY(
                model, Length.Zero, Length.Zero, Length.Zero,
                Length.FromMeters(a), Length.FromMeters(a),
                divisionsX: n, divisionsY: n,
                materialId: mat.Id,
                thickness: Length.FromMeters(t),
                elementType: type);

            model = mesh.Model;
            // Hard simply supported edges (SS2: w = 0 and tangential rotation = 0, matching Navier series)
            var leftRight = new HashSet<string>(mesh.LeftEdgeNodeIds.Concat(mesh.RightEdgeNodeIds), StringComparer.Ordinal);
            var topBottom = new HashSet<string>(mesh.BottomEdgeNodeIds.Concat(mesh.TopEdgeNodeIds), StringComparer.Ordinal);
            foreach (string nid in mesh.PerimeterNodeIds)
            {
                // Edges x=0,a (along Y): tangential rotation β_y = -θ_x = 0 -> restrainRx
                // Edges y=0,a (along X): tangential rotation β_x = +θ_y = 0 -> restrainRy
                model = model.WithSupport(new NodalSupport(
                    $"SUP_{nid}", nid,
                    restrainDx: true,
                    restrainDy: true,
                    restrainDz: true,
                    restrainRx: leftRight.Contains(nid),
                    restrainRy: topBottom.Contains(nid)));
            }

            foreach (string sid in mesh.ShellIds)
            {
                model = model.WithAreaPressureLoad(AreaPressureLoad.Uniform(
                    $"P_{sid}", "LC1", sid, AreaLoadDirection.LocalNormal, Stress.FromPascals(q)));
            }

            LinearStaticAnalysisResult res = LinearStaticSolver.Solve(model);
            Assert.True(res.IsSuccess);
            return res.LoadCaseResults["LC1"].Displacements[mesh.NodeGrid[n / 2, n / 2]].Dz.Meters;
        }

        double wMitc4 = SolveCenterDeflection(ShellElementType.MindlinQuad4);
        double wDkq = SolveCenterDeflection(ShellElementType.DkqQuad4);

        BenchmarkAssert.WithinPercent(wMindlin, wMitc4, relativeTolerance: 0.02, label: "SAP2000_Ex14_ThickPlate_MITC4");
        BenchmarkAssert.WithinPercent(wKirchhoff, wDkq, relativeTolerance: 0.02, label: "SAP2000_Ex14_ThinPlate_DKQ");
    }

    // =========================================================================
    // 5. SAP2000 Verification Example 16 (Scordelis-Lo Cylindrical Shell Roof)
    // =========================================================================

    [Fact]
    public void Sap2000_Ex16_ScordelisLoRoof_FreeEdgeMidspanDeflection_Matches0_3024()
    {
        // Scordelis-Lo Cylindrical Shell Roof (MacNeal & Harder 1985 / SAP2000 Ex. 16):
        // Radius R = 25, Length L = 50, Half-angle = 40 deg, Thickness t = 0.25,
        // E = 4.32e8, nu = 0.0, gravity area load q = 90 downward (-GlobalY).
        // Quarter-symmetry mesh: z in [0, 25], theta in [0, 40 deg].
        // Published converged vertical deflection at free-edge midspan (z = 25, theta = 40 deg) = -0.3024.
        const double radius = 25.0;
        const double halfLength = 25.0;
        const double halfAngleRad = 40.0 * Math.PI / 180.0;
        const double thickness = 0.25;
        const double gravityLoad = -90.0;
        const int nTheta = 10;
        const int nZ = 10;

        var mat = new IsotropicMaterial("MAT_SL", "Roof Concrete", MaterialCategory.Concrete, Stress.FromPascals(4.32e8), 0.0, 0.0);
        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithLoadCase(new LoadCase("GRAV", "Gravity", LoadCaseCategory.Dead));

        var grid = new string[nTheta + 1, nZ + 1];
        for (int iz = 0; iz <= nZ; iz++)
        {
            double z = halfLength * ((double)iz / nZ);
            for (int it = 0; it <= nTheta; it++)
            {
                double theta = halfAngleRad * ((double)it / nTheta);
                double x = radius * Math.Sin(theta);
                double y = radius * Math.Cos(theta);
                string nid = $"N_{it}_{iz}";
                grid[it, iz] = nid;
                model = model.WithNode(new StructuralNode(nid, Length.FromMeters(x), Length.FromMeters(y), Length.FromMeters(z)));
            }
        }

        for (int iz = 0; iz < nZ; iz++)
        {
            for (int it = 0; it < nTheta; it++)
            {
                string sid = $"SH_{it}_{iz}";
                model = model.WithShell(ShellElement.CreateQuad4(
                    sid,
                    grid[it, iz],
                    grid[it + 1, iz],
                    grid[it + 1, iz + 1],
                    grid[it, iz + 1],
                    mat.Id,
                    Length.FromMeters(thickness),
                    ShellElementType.MindlinQuad4));

                model = model.WithAreaPressureLoad(AreaPressureLoad.Uniform(
                    $"P_{sid}", "GRAV", sid, AreaLoadDirection.GlobalY, Stress.FromPascals(gravityLoad)));
            }
        }

        // Boundary conditions on quarter cylinder:
        // 1. Curved diaphragm end (iz = 0): Dx = 0, Dy = 0, Rz = 0
        for (int it = 0; it <= nTheta; it++)
        {
            model = model.WithSupport(new NodalSupport($"SUP_DIAPH_{it}", grid[it, 0],
                restrainDx: true, restrainDy: true, restrainRz: true));
        }

        // 2. Midspan symmetry plane (iz = nZ): Dz = 0, Rx = 0, Ry = 0
        for (int it = 0; it <= nTheta; it++)
        {
            model = model.WithSupport(new NodalSupport($"SUP_MID_{it}", grid[it, nZ],
                restrainDz: true, restrainRx: true, restrainRy: true));
        }

        // 3. Crown symmetry plane (it = 0, x = 0): Dx = 0, Ry = 0, Rz = 0
        for (int iz = 0; iz <= nZ; iz++)
        {
            model = model.WithSupport(new NodalSupport($"SUP_CROWN_{iz}", grid[0, iz],
                restrainDx: true, restrainRy: true, restrainRz: true));
        }

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model);
        Assert.True(analysis.IsSuccess);

        string freeEdgeMidspan = grid[nTheta, nZ];
        double dyFreeEdge = analysis.LoadCaseResults["GRAV"].Displacements[freeEdgeMidspan].Dy.Meters;

        // Published converged value = -0.3024 (within 2.0% on 10x10 faceted quad mesh)
        BenchmarkAssert.WithinPercent(-0.3024, dyFreeEdge, relativeTolerance: 0.02, label: "SAP2000_Ex16_ScordelisLo_Dy");
    }

    // =========================================================================
    // 6. RISA-3D Verification Problem 8 (Plate Bending & Hydrostatic Retaining Wall)
    // =========================================================================

    [Fact]
    public void Risa3D_Prob8_HydrostaticCantileverWall_MatchesExactTipDeflectionBaseMomentAndShear()
    {
        // Cantilever vertical wall (width W = 2 m, height H = 4 m, thickness t = 0.25 m)
        // under triangular hydrostatic water pressure p(y) = gamma * (H - y), gamma = 9810 N/m^3.
        // With nu = 0, exact 1D plate strip solution:
        //   D = E * t^3 / 12
        //   w_top = gamma * H^5 / (30 * D)
        //   M_base = gamma * H^3 / 6  (per unit width)
        //   V_base_total = 0.5 * gamma * H^2 * W
        const double width = 2.0;
        const double height = 4.0;
        const double t = 0.25;
        const double e = 25.0e9;
        const double gamma = 9810.0;

        double dPlate = (e * t * t * t) / 12.0;
        double expectedTipDeflection = (gamma * Math.Pow(height, 5)) / (30.0 * dPlate);
        double expectedBaseMomentPerMeter = (gamma * Math.Pow(height, 3)) / 6.0;
        double expectedTotalBaseShear = 0.5 * gamma * height * height * width;

        var mat = new IsotropicMaterial("MAT_WALL", "Concrete Wall", MaterialCategory.Concrete, Stress.FromPascals(e), 0.0, 0.0);
        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithLoadCase(new LoadCase("HYDRO", "Hydrostatic", LoadCaseCategory.Live));

        RectangularMeshResult wall = RectangularShellMesher.MeshVerticalWallXY(
            model,
            originX: Length.Zero,
            baseElevationY: Length.Zero,
            planeZ: Length.Zero,
            widthX: Length.FromMeters(width),
            heightY: Length.FromMeters(height),
            divisionsX: 2,
            divisionsY: 16,
            materialId: mat.Id,
            thickness: Length.FromMeters(t),
            elementType: ShellElementType.DkqQuad4,
            idPrefix: "WALL");

        model = wall.Model;

        // Fixed base (y = 0 -> BottomEdgeNodeIds)
        foreach (string nid in wall.BottomEdgeNodeIds)
        {
            model = model.WithSupport(NodalSupport.Fixed($"SUP_{nid}", nid));
        }

        // Apply hydrostatic pressure along +local normal (+GlobalZ) with water surface at y = H
        foreach (string sid in wall.ShellIds)
        {
            model = model.WithAreaPressureLoad(AreaPressureLoad.Hydrostatic(
                $"HYD_{sid}",
                "HYDRO",
                sid,
                AreaLoadDirection.LocalNormal,
                referenceElevation: Length.FromMeters(height),
                fluidUnitWeightNewtonsPerCubicMeter: gamma,
                elevationAxis: HydrostaticAxis.GlobalY));
        }

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model);
        Assert.True(analysis.IsSuccess);

        LoadCaseResult res = analysis.LoadCaseResults["HYDRO"];

        // 1. Tip deflection at center-top node
        string topCenter = wall.NodeGrid[1, 16];
        double actualTipDz = res.Displacements[topCenter].Dz.Meters;
        BenchmarkAssert.WithinPercent(expectedTipDeflection, actualTipDz, relativeTolerance: 0.01, label: "RISA3D_Prob8_Hydrostatic_TipDz");

        // 2. Total horizontal base shear reaction (must equal -0.5 * gamma * H^2 * W exactly)
        double totalBaseRz = res.Reactions.Values.Sum(r => r.Fz.Newtons);
        BenchmarkAssert.WithinPercent(-expectedTotalBaseShear, totalBaseRz, relativeTolerance: 1e-6, label: "RISA3D_Prob8_Hydrostatic_BaseShear");

        // 3. Base bending moment per unit width recovered at bottom corner node of bottom-row element
        ShellElementResult bottomElem = res.ShellResults[wall.ShellIds[0]];
        string baseNode = wall.NodeGrid[0, 0];
        double recoveredBaseMy = Math.Abs(bottomElem.NodalPoints[baseNode].MomentMy);
        BenchmarkAssert.WithinPercent(expectedBaseMomentPerMeter, recoveredBaseMy, relativeTolerance: 0.02, label: "RISA3D_Prob8_Hydrostatic_BaseMy");
    }

    [Fact]
    public void Risa3D_Prob8_SimplySupportedSquarePlate_CenterMomentAndDeflection_MatchesTimoshenko()
    {
        // RISA-3D Prob. 8 plate bending verification: simply supported square plate
        // a = b = 10 ft (3.048 m), t = 6 in (0.1524 m), E = 3600 ksi, nu = 0.2, q = 100 psf.
        // Timoshenko Navier exact coefficients for nu = 0.2:
        //   w_c = 0.00406235 * q * a^4 / D
        //   M_x = M_y = 0.04437 * q * a^2  (exact Navier series at nu = 0.2)
        double a = Length.FromFeet(10.0).Meters;
        double t = Length.FromInches(6.0).Meters;
        double e = Stress.FromKsi(3600.0).Pascals;
        double nu = 0.2;
        double q = Stress.FromPsf(100.0).Pascals;
        double dPlate = (e * t * t * t) / (12.0 * (1.0 - (nu * nu)));

        // Exact Navier center deflection and bending moment for nu = 0.2
        double wExact = 0.0;
        double mExact = 0.0;
        for (int m = 1; m <= 51; m += 2)
        {
            for (int k = 1; k <= 51; k += 2)
            {
                double sign = (((m + k) / 2) % 2 == 1) ? 1.0 : -1.0;
                double qmk = (16.0 * q) / (Math.PI * Math.PI * m * k);
                double lam = Math.PI * Math.PI * (((m * m) + (k * k)) / (a * a));
                double wmk = qmk / (dPlate * lam * lam);
                wExact += sign * wmk;
                double kxx = ((m * Math.PI) / a) * ((m * Math.PI) / a);
                double kyy = ((k * Math.PI) / a) * ((k * Math.PI) / a);
                mExact += sign * dPlate * wmk * (kxx + (nu * kyy));
            }
        }

        var mat = new IsotropicMaterial("MAT_RISA8", "Concrete", MaterialCategory.Concrete, Stress.FromPascals(e), nu, 0.0);
        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithLoadCase(new LoadCase("LC1", "Uniform", LoadCaseCategory.Live));

        const int n = 8;
        RectangularMeshResult mesh = RectangularShellMesher.MeshHorizontalSlabXY(
            model, Length.Zero, Length.Zero, Length.Zero,
            Length.FromMeters(a), Length.FromMeters(a),
            divisionsX: n, divisionsY: n,
            materialId: mat.Id,
            thickness: Length.FromMeters(t),
            elementType: ShellElementType.DkqQuad4);

        model = mesh.Model;
        foreach (string nid in mesh.PerimeterNodeIds)
        {
            model = model.WithSupport(new NodalSupport($"SUP_{nid}", nid, restrainDx: true, restrainDy: true, restrainDz: true));
        }

        foreach (string sid in mesh.ShellIds)
        {
            model = model.WithAreaPressureLoad(AreaPressureLoad.Uniform(
                $"P_{sid}", "LC1", sid, AreaLoadDirection.LocalNormal, Stress.FromPascals(q)));
        }

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model);
        Assert.True(analysis.IsSuccess);

        LoadCaseResult res = analysis.LoadCaseResults["LC1"];
        string centerNode = mesh.NodeGrid[n / 2, n / 2];

        double wc = res.Displacements[centerNode].Dz.Meters;
        BenchmarkAssert.WithinPercent(wExact, wc, relativeTolerance: 0.015, label: "RISA3D_Prob8_Plate_CenterDeflection");

        // Average Mx and My at center node across the 4 elements meeting at centerNode
        var centerMomentsX = new List<double>();
        var centerMomentsY = new List<double>();
        foreach (ShellElementResult sr in res.ShellResults.Values)
        {
            if (sr.NodalPoints.TryGetValue(centerNode, out ShellStressPoint? pt))
            {
                centerMomentsX.Add(Math.Abs(pt.MomentMx));
                centerMomentsY.Add(Math.Abs(pt.MomentMy));
            }
        }

        Assert.Equal(4, centerMomentsX.Count);
        BenchmarkAssert.WithinPercent(mExact, centerMomentsX.Average(), relativeTolerance: 0.02, label: "RISA3D_Prob8_Plate_CenterMx");
        BenchmarkAssert.WithinPercent(mExact, centerMomentsY.Average(), relativeTolerance: 0.02, label: "RISA3D_Prob8_Plate_CenterMy");
    }

    // =========================================================================
    // Helper: MacNeal-Harder 5-Element Distorted Patch Mesh
    // =========================================================================

    private static StructuralModel BuildMacNealHarderPatchModel(
        Material mat,
        double thickness,
        ShellElementType elementType,
        ShellBehavior behavior)
    {
        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            // Outer rectangle [0, 0.24] x [0, 0.12]
            .WithNode(new StructuralNode("N1", Length.FromMeters(0.00), Length.FromMeters(0.00), Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(0.24), Length.FromMeters(0.00), Length.Zero))
            .WithNode(new StructuralNode("N3", Length.FromMeters(0.24), Length.FromMeters(0.12), Length.Zero))
            .WithNode(new StructuralNode("N4", Length.FromMeters(0.00), Length.FromMeters(0.12), Length.Zero))
            // 4 distorted interior nodes (MacNeal & Harder 1985 Table 1)
            .WithNode(new StructuralNode("N5", Length.FromMeters(0.04), Length.FromMeters(0.02), Length.Zero))
            .WithNode(new StructuralNode("N6", Length.FromMeters(0.18), Length.FromMeters(0.03), Length.Zero))
            .WithNode(new StructuralNode("N7", Length.FromMeters(0.16), Length.FromMeters(0.08), Length.Zero))
            .WithNode(new StructuralNode("N8", Length.FromMeters(0.08), Length.FromMeters(0.08), Length.Zero));

        (string A, string B, string C, string D)[] quads =
        [
            ("N1", "N2", "N6", "N5"),
            ("N2", "N3", "N7", "N6"),
            ("N3", "N4", "N8", "N7"),
            ("N4", "N1", "N5", "N8"),
            ("N5", "N6", "N7", "N8"),
        ];

        Length t = Length.FromMeters(thickness);
        if (elementType == ShellElementType.DktTriangle3)
        {
            for (int i = 0; i < quads.Length; i++)
            {
                var q = quads[i];
                model = model
                    .WithShell(ShellElement.CreateTriangle3($"T{i + 1}A", q.A, q.B, q.C, mat.Id, t, behavior))
                    .WithShell(ShellElement.CreateTriangle3($"T{i + 1}B", q.A, q.C, q.D, mat.Id, t, behavior));
            }
        }
        else
        {
            for (int i = 0; i < quads.Length; i++)
            {
                var q = quads[i];
                model = model.WithShell(ShellElement.CreateQuad4($"Q{i + 1}", q.A, q.B, q.C, q.D, mat.Id, t, elementType, behavior));
            }
        }

        return model;
    }
}
