using System.Collections.Immutable;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Benchmarks;

/// <summary>
/// Automated verification tests matching published RISA-3D Verification Manual benchmarks
/// within <c>&lt;= 0.1%</c> tolerance:
/// <list type="bullet">
///   <item>RISA-3D Problem 1: Ketter, Lee &amp; Prawel (Ex. 3.7) Truss Axial Forces (<c>a = 2 m, Q = 10 kN</c>).</item>
///   <item>RISA-3D Problem 2: 2,499-Element Cantilever Deflection Numerical Precision Benchmark.</item>
///   <item>RISA-3D Problem 3: 3D Space Frame with Member Loads (Biaxial Bending, Torsion, Distributed &amp; Point Loads).</item>
///   <item>RISA-3D Problem 4: Thermal Axial &amp; Bending Gradient Loads (Free, Fixed, and Indeterminate Propped Cantilever).</item>
/// </list>
/// </summary>
public sealed class Risa3DBenchmarkTests
{
    [Fact]
    public void Risa3D_Prob1_KetterLeePrawelTruss_AxialForcesAndReactions_MatchExactStaticsWithin01Percent()
    {
        // RISA-3D Verification Problem 1 (Ketter, Lee & Prawel, Structural Analysis and Design, Ex. 3.7):
        // Determinate 4-panel pitched truss with panel width a = 2.0 m, load parameter Q = 10.0 kN,
        // roof slope 3:4 (height = 1.5 m at x = 2 m and 6 m, apex = 3.0 m at x = 4 m).
        // Asymmetric gravity + lateral loading:
        //   N6: Fx = +Q (+10 kN), Fy = -Q (-10 kN)
        //   N7: Fy = -2Q (-20 kN)
        //   N8: Fy = -Q (-10 kN)
        double a = 2.0; // m
        double q = 10.0; // kN
        var mat = new IsotropicMaterial("STEEL", "Steel", MaterialCategory.Steel, Stress.FromGigapascals(200.0), 0.3, 7850.0);
        var sec = new CrossSection("BAR", "TrussBar", CrossSectionShapeType.General,
            Area.FromSquareMeters(0.002),
            Inertia.FromMetersToFourth(1e-6), Inertia.FromMetersToFourth(1e-6), Inertia.FromMetersToFourth(1e-6));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(sec)
            .WithNode(new StructuralNode("N1", Length.FromMeters(0.0 * a), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(1.0 * a), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N3", Length.FromMeters(2.0 * a), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N4", Length.FromMeters(3.0 * a), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N5", Length.FromMeters(4.0 * a), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N6", Length.FromMeters(1.0 * a), Length.FromMeters(0.75 * a), Length.Zero))
            .WithNode(new StructuralNode("N7", Length.FromMeters(2.0 * a), Length.FromMeters(1.50 * a), Length.Zero))
            .WithNode(new StructuralNode("N8", Length.FromMeters(3.0 * a), Length.FromMeters(0.75 * a), Length.Zero))
            // Bottom chord
            .WithMember(new FrameMember("B12", "N1", "N2", mat.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("B23", "N2", "N3", mat.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("B34", "N3", "N4", mat.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("B45", "N4", "N5", mat.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            // Top chord
            .WithMember(new FrameMember("T16", "N1", "N6", mat.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("T67", "N6", "N7", mat.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("T78", "N7", "N8", mat.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("T85", "N8", "N5", mat.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            // Verticals
            .WithMember(new FrameMember("V26", "N2", "N6", mat.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("V37", "N3", "N7", mat.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("V48", "N4", "N8", mat.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            // Diagonals
            .WithMember(new FrameMember("D63", "N6", "N3", mat.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("D38", "N3", "N8", mat.Id, sec.Id) { MemberType = FrameMemberType.Truss })
            .WithSupport(NodalSupport.Pinned("S1", "N1"))
            .WithSupport(NodalSupport.RollerY("S5", "N5"))
            .WithLoadCase(new LoadCase("LC1", "KetterLoad", LoadCaseCategory.Live))
            .WithNodalLoad(new NodalLoad("L6", "LC1", "N6", fx: Force.FromKilonewtons(q), fy: Force.FromKilonewtons(-q)))
            .WithNodalLoad(new NodalLoad("L7", "LC1", "N7", fy: Force.FromKilonewtons(-2.0 * q)))
            .WithNodalLoad(new NodalLoad("L8", "LC1", "N8", fy: Force.FromKilonewtons(-q)));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(
            model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(result.IsSuccess);
        LoadCaseResult lc = result.LoadCaseResults["LC1"];

        // Exact Method-of-Joints reactions:
        BenchmarkAssert.WithinPercent(-10.0, lc.Reactions["N1"].Fx.ToKilonewtons(), label: "Prob1.R1x");
        BenchmarkAssert.WithinPercent(18.125, lc.Reactions["N1"].Fy.ToKilonewtons(), label: "Prob1.R1y");
        BenchmarkAssert.WithinPercent(21.875, lc.Reactions["N5"].Fy.ToKilonewtons(), label: "Prob1.R5y");

        // Exact Method-of-Joints member axial forces (kN, +tension, -compression):
        var expectedAxialKn = new Dictionary<string, double>
        {
            ["T16"] = -90.625 / 3.0,
            ["B12"] = +102.5 / 3.0,
            ["B23"] = +102.5 / 3.0,
            ["V26"] = 0.0,
            ["T85"] = -109.375 / 3.0,
            ["B45"] = +87.5 / 3.0,
            ["B34"] = +87.5 / 3.0,
            ["V48"] = 0.0,
            ["T67"] = -28.125,
            ["D63"] = -43.75 / 3.0,
            ["T78"] = -28.125,
            ["D38"] = -25.0 / 3.0,
            ["V37"] = +13.75,
        };

        foreach ((string memberId, double expKn) in expectedAxialKn)
        {
            BenchmarkAssert.WithinPercent(
                expKn,
                lc.MemberResults[memberId].Stations[0].AxialForce.ToKilonewtons(),
                zeroAbsoluteTolerance: 1e-4,
                label: $"Prob1.{memberId}");
        }

        BenchmarkAssert.GlobalForceEquilibriumNodalOnly(model, lc);
    }

    [Fact]
    public void Risa3D_Prob2_Cantilever2499Elements_MatchesClosedFormTipDeflectionWithin01Percent()
    {
        // RISA-3D Verification Problem 2 ("Cantilever Deflection"):
        // Numerical precision & sparse solver conditioning benchmark:
        //   2,499 straight frame elements in series, each 1.0 ft long (total L = 2,499 ft = 29,988 in)
        //   E = 100,000 ksi, A = 10 in^2, Iz = 10,000 in^4, J = 1 in^4, ShearDeformationFlag = false
        //   Tip vertical load P = -1.0 kip at N2500.
        //   Closed-form tip deflection: delta_y = P * L^3 / (3 * E * Iz) = -8.989204319424 in.
        const int numElements = 2499;
        double lIn = numElements * 12.0; // 29,988 in
        double eKsi = 100_000.0;
        double izIn4 = 10_000.0;
        double pKip = -1.0;

        var mat = new IsotropicMaterial("M1", "RISA Prob2 Mat", MaterialCategory.Steel, Stress.FromKsi(eKsi), 0.3, 0.0);
        var sec = new CrossSection(
            "S1", "RISA Prob2 Sec", CrossSectionShapeType.General,
            Area.FromSquareInches(10.0),
            Inertia.FromInchesToFourth(izIn4),
            Inertia.FromInchesToFourth(izIn4),
            Inertia.FromInchesToFourth(1.0));

        ImmutableDictionary<string, StructuralNode>.Builder nodes =
            ImmutableDictionary.CreateBuilder<string, StructuralNode>(StringComparer.Ordinal);
        ImmutableDictionary<string, FrameMember>.Builder members =
            ImmutableDictionary.CreateBuilder<string, FrameMember>(StringComparer.Ordinal);

        for (int i = 0; i <= numElements; i++)
        {
            string id = $"N{i + 1:D4}";
            nodes[id] = new StructuralNode(id, Length.FromFeet(i), Length.Zero, Length.Zero);
        }

        for (int i = 0; i < numElements; i++)
        {
            string mId = $"M{i + 1:D4}";
            string nI = $"N{i + 1:D4}";
            string nJ = $"N{i + 2:D4}";
            members[mId] = new FrameMember(mId, nI, nJ, mat.Id, sec.Id) { ShearDeformationFlag = false };
        }

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(sec)
            .WithSupport(NodalSupport.Fixed("SUP1", "N0001"))
            .WithLoadCase(new LoadCase("LC1", "TipLoad", LoadCaseCategory.Live))
            .WithNodalLoad(new NodalLoad("NL1", "LC1", $"N{numElements + 1:D4}", fy: Force.FromKips(pKip)))
            with
            {
                Nodes = nodes.ToImmutable(),
                Members = members.ToImmutable(),
            };

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(
            model,
            new LinearStaticOptions
            {
                Dimension = AnalysisDimension.PlaneXY2D,
                MemberStations = 2, // 2 stations per element for fast 2,499-element chain recovery
            });

        Assert.True(result.IsSuccess);
        LoadCaseResult lc = result.LoadCaseResults["LC1"];
        Assert.True(lc.IsSuccess);

        double expectedTipDyIn = pKip * Math.Pow(lIn, 3) / (3.0 * eKsi * izIn4);
        double expectedTipRz = pKip * lIn * lIn / (2.0 * eKsi * izIn4);

        NodalDisplacement tip = lc.Displacements[$"N{numElements + 1:D4}"];
        BenchmarkAssert.WithinPercent(expectedTipDyIn, tip.Dy.ToInches(), label: "Prob2.Tip.Dy");
        BenchmarkAssert.WithinPercent(expectedTipRz, tip.Rz.Radians, label: "Prob2.Tip.Rz");

        // Also check mid-length node (x = 1250 ft = 15,000 in)
        double xMidIn = 1250.0 * 12.0;
        double expectedMidDyIn = pKip * xMidIn * xMidIn * ((3.0 * lIn) - xMidIn) / (6.0 * eKsi * izIn4);
        BenchmarkAssert.WithinPercent(expectedMidDyIn, lc.Displacements["N1251"].Dy.ToInches(), label: "Prob2.Mid.Dy");

        // Check fixed-base reactions
        BenchmarkAssert.WithinPercent(1.0, lc.Reactions["N0001"].Fy.ToKips(), label: "Prob2.Base.Fy");
        BenchmarkAssert.WithinPercent(numElements, lc.Reactions["N0001"].Mz.ToKipFeet(), label: "Prob2.Base.Mz");
    }

    [Fact]
    public void Risa3D_Prob3_SpaceFrame3D_MemberLoadsAndBiaxialTorsion_MatchClosedFormWithin01Percent()
    {
        // RISA-3D Verification Problem 3 ("Small 3D Space Frame / Member Loads"):
        // 3D L-shaped cantilevered space frame in the horizontal X-Z plane:
        //   Member M1 (N1->N2): along +X, length L1 = 4.0 m, fixed at N1=(0,0,0)
        //   Member M2 (N2->N3): along +Z, length L2 = 3.0 m, free at N3=(4,0,3)
        // Member loads applied in Global Y (downward):
        //   M1: uniform distributed load w1 = -10 kN/m over full span [0, L1]
        //   M2: uniform distributed load w2 = -12 kN/m over full span [0, L2]
        //   M2: concentrated point load P = -20 kN at tip (N3)
        // Because the L-frame is statically determinate in 3D, exact virtual work yields closed-form
        // tip deflection Dy(N3) combining bending in M1, torsion in M1, and bending in M2!
        double l1 = 4.0;
        double l2 = 3.0;
        double w1 = 10_000.0; // N/m downward
        double w2 = 12_000.0; // N/m downward
        double p = 20_000.0;  // N downward at N3

        double e = 200e9;
        double nu = 0.25;
        double g = e / (2.0 * (1.0 + nu)); // 80 GPa
        var mat = new IsotropicMaterial("STEEL", "3D Steel", MaterialCategory.Steel, Stress.FromPascals(e), nu, 7850.0);

        // Circular hollow/solid section or general 3D section with explicit Iy, Iz, J:
        double iz = 8.0e-5; // m^4 (bending in local X-Y plane, i.e., vertical bending for horizontal members)
        double iy = 4.0e-5; // m^4 (lateral bending)
        double j = 6.0e-5;  // m^4 (torsional constant)
        var sec = new CrossSection(
            "S3D", "3D Frame Sec", CrossSectionShapeType.General,
            Area.FromSquareMeters(0.01),
            Inertia.FromMetersToFourth(iy),
            Inertia.FromMetersToFourth(iz),
            Inertia.FromMetersToFourth(j));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(sec)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(l1), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N3", Length.FromMeters(l1), Length.Zero, Length.FromMeters(l2)))
            .WithMember(new FrameMember("M1", "N1", "N2", mat.Id, sec.Id) { ShearDeformationFlag = false })
            .WithMember(new FrameMember("M2", "N2", "N3", mat.Id, sec.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithLoadCase(new LoadCase("LC1", "3DMemberLoads", LoadCaseCategory.Live))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                "DL1", "LC1", "M1", LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(-w1)))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                "DL2", "LC1", "M2", LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(-w2)))
            .WithNodalLoad(new NodalLoad("NL3", "LC1", "N3", fy: Force.FromNewtons(-p)));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(
            model, new LinearStaticOptions { Dimension = AnalysisDimension.Space3D });
        Assert.True(result.IsSuccess);
        LoadCaseResult lc = result.LoadCaseResults["LC1"];

        // 1. Exact 6-DOF Fixed Support Reactions at N1=(0,0,0):
        // Total vertical load = w1*L1 + w2*L2 + P = 40 + 36 + 20 = 96 kN downward => Fy = +96 kN
        // Moment about Global X (torsion on M1):
        //   r = (x, 0, z), F = (0, -Fy_mag, 0) => r x F = (+z*Fy_mag, 0, -x*Fy_mag).
        //   Wait: M_applied_x = +z * Fy_mag (since k x (-j) = +i), so reaction Mx = -(w2*L2*(L2/2) + P*L2).
        double totalVert = (w1 * l1) + (w2 * l2) + p;
        double appliedMx = (w2 * l2 * (l2 / 2.0)) + (p * l2); // +114 kN*m about +X
        double appliedMz = -((w1 * l1 * (l1 / 2.0)) + ((w2 * l2 + p) * l1)); // -304 kN*m about +Z

        SupportReaction r1 = lc.Reactions["N1"];
        BenchmarkAssert.WithinPercent(totalVert, r1.Fy.Newtons, label: "Prob3.N1.Fy");
        BenchmarkAssert.WithinPercent(-appliedMx, r1.Mx.NewtonMeters, label: "Prob3.N1.Mx");
        BenchmarkAssert.WithinPercent(-appliedMz, r1.Mz.NewtonMeters, label: "Prob3.N1.Mz");
        BenchmarkAssert.WithinPercent(0.0, r1.Fx.Newtons, zeroAbsoluteTolerance: 1e-3, label: "Prob3.N1.Fx");
        BenchmarkAssert.WithinPercent(0.0, r1.Fz.Newtons, zeroAbsoluteTolerance: 1e-3, label: "Prob3.N1.Fz");
        BenchmarkAssert.WithinPercent(0.0, r1.My.NewtonMeters, zeroAbsoluteTolerance: 1e-3, label: "Prob3.N1.My");

        // 2. Exact closed-form displacements at knee N2 and free tip N3:
        // On M1 (cantilever of length L1 along +X):
        //   Tip shear from M2 = V2 = w2*L2 + P = 56 kN downward
        //   Tip torque from M2 = T1 = appliedMx = 114 kN*m about +X
        //   Dy(N2) = -(w1*L1^4 / (8*E*Iz)) - (V2*L1^3 / (3*E*Iz))
        //   Rx(N2) = +T1 * L1 / (G * J)  (twist about +X; positive Rx rotates +Z downward into -Y!)
        double v2 = (w2 * l2) + p;
        double expectedDyN2 = -((w1 * Math.Pow(l1, 4) / (8.0 * e * iz)) + (v2 * Math.Pow(l1, 3) / (3.0 * e * iz)));
        double expectedRxN2 = appliedMx * l1 / (g * j);

        // On M2 (cantilever of length L2 along +Z, starting from N2 with Dy(N2) and slope -Rx(N2)):
        //   Rigid-body tip drop due to twist Rx(N2) = -Rx(N2) * L2
        //   Elastic cantilever deflection of M2 = -(w2*L2^4 / (8*E*Iz)) - (P*L2^3 / (3*E*Iz))
        double expectedDyN3 = expectedDyN2
                            - (expectedRxN2 * l2)
                            - (w2 * Math.Pow(l2, 4) / (8.0 * e * iz))
                            - (p * Math.Pow(l2, 3) / (3.0 * e * iz));

        BenchmarkAssert.WithinPercent(expectedDyN2, lc.Displacements["N2"].Dy.Meters, label: "Prob3.N2.Dy");
        BenchmarkAssert.WithinPercent(expectedRxN2, lc.Displacements["N2"].Rx.Radians, label: "Prob3.N2.Rx");
        BenchmarkAssert.WithinPercent(expectedDyN3, lc.Displacements["N3"].Dy.Meters, label: "Prob3.N3.Dy");

        // Verify internal torsion along M1 equals T1 = +114 kN*m
        BenchmarkAssert.WithinPercent(appliedMx, lc.MemberResults["M1"].Stations[0].Torsion.NewtonMeters, label: "Prob3.M1.Torsion");
    }

    [Fact]
    public void Risa3D_Prob4_ThermalLoads_AxialAndBendingGradient_MatchClosedFormWithin01Percent()
    {
        // RISA-3D Verification Problem 4 ("Cantilever with Thermal Loads" + Indeterminate Thermal Bending):
        // Steel beam: L = 10 ft (120 in), E = 29,000 ksi, alpha = 6.5e-6 /degF = 1.17e-5 /K.
        // Tested under:
        //   (A) Free cantilever: DeltaT = +100 degF (+55.5556 K) & dT/dy = +40 K/m
        //   (B) Fixed-fixed beam: DeltaT = +100 degF & dT/dy = +40 K/m (restrained thermal force & moment)
        //   (C) Propped cantilever: dT/dy = +40 K/m (indeterminate thermal bending reaction & midspan camber)
        double lIn = 120.0;
        double eKsi = 29_000.0;
        double alphaPerF = 6.5e-6;
        double alphaPerK = alphaPerF * 1.8; // 1.17e-5 /K
        double deltaTF = 100.0;
        double deltaTK = deltaTF * (5.0 / 9.0);
        double gradYKPerM = 40.0;

        var mat = new IsotropicMaterial(
            "STEEL", "A992 Steel", MaterialCategory.Steel,
            Stress.FromKsi(eKsi), 0.3, 7850.0, thermalExpansionCoefficient: alphaPerK);
        var sec = new CrossSection(
            "W14", "Beam", CrossSectionShapeType.General,
            Area.FromSquareInches(12.0),
            Inertia.FromInchesToFourth(100.0),
            Inertia.FromInchesToFourth(400.0),
            Inertia.FromInchesToFourth(1.5));

        double ePa = mat.ElasticModulus.Pascals;
        double aM2 = sec.Area.SquareMeters;
        double izM4 = sec.InertiaZ.MetersToFourth;
        double lM = Length.FromInches(lIn).Meters;

        // (A) Free cantilever under uniform DeltaT + bending gradient dT/dy
        StructuralModel freeCantilever = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(sec)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromInches(lIn), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N2", mat.Id, sec.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithLoadCase(new LoadCase("T1", "Thermal", LoadCaseCategory.Thermal))
            .WithMemberThermalLoad(new MemberThermalLoad("TH1", "T1", "M1", deltaTK, gradientYKelvinPerMeter: gradYKPerM));

        LinearStaticAnalysisResult freeRes = LinearStaticSolver.Solve(
            freeCantilever, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(freeRes.IsSuccess);
        LoadCaseResult flc = freeRes.LoadCaseResults["T1"];

        // Exact DeltaL = alpha * L * DeltaT = 6.5e-6 * 120 * 100 = 0.078 in
        BenchmarkAssert.WithinPercent(alphaPerF * lIn * deltaTF, flc.Displacements["N2"].Dx.ToInches(), label: "Prob4A.Dx");
        BenchmarkAssert.WithinPercent(-0.5 * alphaPerK * gradYKPerM * lM * lM, flc.Displacements["N2"].Dy.Meters, label: "Prob4A.Dy");
        BenchmarkAssert.WithinPercent(-alphaPerK * gradYKPerM * lM, flc.Displacements["N2"].Rz.Radians, label: "Prob4A.Rz");
        BenchmarkAssert.WithinPercent(0.0, flc.Reactions["N1"].Fx.ToKips(), zeroAbsoluteTolerance: 1e-4, label: "Prob4A.Rx");
        BenchmarkAssert.WithinPercent(0.0, flc.Reactions["N1"].Mz.ToKipInches(), zeroAbsoluteTolerance: 1e-4, label: "Prob4A.Mz");

        // (B) Fully fixed beam under uniform DeltaT + bending gradient dT/dy
        StructuralModel fixedBeam = freeCantilever.WithSupport(NodalSupport.Fixed("S2", "N2"));
        LinearStaticAnalysisResult fixedRes = LinearStaticSolver.Solve(
            fixedBeam, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(fixedRes.IsSuccess);
        LoadCaseResult xlc = fixedRes.LoadCaseResults["T1"];

        double expectedAxialN = -ePa * aM2 * alphaPerK * deltaTK; // Compression
        double expectedThermalMz = ePa * izM4 * alphaPerK * gradYKPerM;
        BenchmarkAssert.WithinPercent(expectedAxialN, xlc.MemberResults["M1"].Stations[5].AxialForce.Newtons, label: "Prob4B.AxialN");
        BenchmarkAssert.WithinPercent(expectedThermalMz, xlc.MemberResults["M1"].Stations[5].MomentZ.NewtonMeters, label: "Prob4B.MomentZ");

        // (C) Propped cantilever (RollerY at N2) under pure thermal gradient dT/dy (DeltaT = 0)
        StructuralModel proppedBeam = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(sec)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromInches(lIn), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("M1", "N1", "N2", mat.Id, sec.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithSupport(NodalSupport.RollerY("S2", "N2"))
            .WithLoadCase(new LoadCase("TG", "ThermalGradient", LoadCaseCategory.Thermal))
            .WithMemberThermalLoad(new MemberThermalLoad("THG", "TG", "M1", 0.0, gradientYKelvinPerMeter: gradYKPerM));

        LinearStaticAnalysisResult propRes = LinearStaticSolver.Solve(
            proppedBeam, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(propRes.IsSuccess);
        LoadCaseResult plc = propRes.LoadCaseResults["TG"];

        // Exact propped cantilever thermal gradient closed-form solution:
        //   R_prop(N2) = +3 * E * Iz * alpha * gradY / (2 * L)
        //   R_fixed(N1).Fy = -R_prop
        //   M_fixed(N1).Mz = -3/2 * E * Iz * alpha * gradY
        //   Midspan camber v(L/2) = +alpha * gradY * L^2 / 32
        double expectedPropRy = 1.5 * ePa * izM4 * alphaPerK * gradYKPerM / lM;
        double expectedBaseMz = -1.5 * ePa * izM4 * alphaPerK * gradYKPerM;
        double expectedMidCamber = alphaPerK * gradYKPerM * lM * lM / 32.0;

        BenchmarkAssert.WithinPercent(expectedPropRy, plc.Reactions["N2"].Fy.Newtons, label: "Prob4C.Prop.Fy");
        BenchmarkAssert.WithinPercent(-expectedPropRy, plc.Reactions["N1"].Fy.Newtons, label: "Prob4C.Base.Fy");
        BenchmarkAssert.WithinPercent(expectedBaseMz, plc.Reactions["N1"].Mz.NewtonMeters, label: "Prob4C.Base.Mz");
        BenchmarkAssert.WithinPercent(expectedMidCamber, plc.MemberResults["M1"].Stations[5].LocalV.Meters, label: "Prob4C.Mid.LocalV");
    }
}
