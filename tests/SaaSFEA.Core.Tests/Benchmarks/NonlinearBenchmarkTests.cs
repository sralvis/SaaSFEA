using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Solvers.Nonlinear;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Benchmarks;

/// <summary>
/// Automated industry verification benchmarks for <see cref="NonlinearStaticSolver"/> enforcing
/// the mandatory <c>&lt;= 0.1%</c> relative tolerance gate:
/// <list type="bullet">
///   <item>SAP2000 P-Delta Portal Frame Benchmark (rigid-girder &amp; flexible-girder sway frames solved via direct factored LoadCombinations against exact Timoshenko stability-function closed forms).</item>
///   <item>RISA-3D Verification Problem 12: P-Delta Cantilever Beam-Column &amp; Multi-Story Sway Amplification (<c>K_E + K_G</c> consistent &amp; string-stiffness formulations).</item>
///   <item>Tension-Only X-Bracing Benchmarks: 1-story reversing lateral load &amp; 2-story combined P-Delta + tension-only X-braced frame.</item>
/// </list>
/// </summary>
public sealed class NonlinearBenchmarkTests
{
    [Fact]
    public void Sap2000_PDelta_PortalFrame_RigidBeam_LoadCombination_MatchesExactStabilityFunctionWithin01Percent()
    {
        // SAP2000 P-Delta Portal Frame Benchmark (Sway Portal Frame under Gravity + Lateral Load Combination):
        //   Two fixed-base columns of height H = 144 in (12 ft), E = 29,000 ksi, Ic = 100 in^4, Ac = 100 in^2 (axially stiff).
        //   Rigid roof girder spanning L = 240 in (20 ft) with Ib = 1e6 * Ic so column top rotations = 0.
        //   Load Case D (Dead): -150 kip downward at each column top (total 300 kip).
        //   Load Case W (Wind): +10 kip lateral (+X) at roof level.
        //   Load Combination COMBO1 = 1.2*D + 1.0*W -> P = 180 kip per column (total 360 kip), H_lat = 10 kip.
        //   Euler critical load per fixed-fixed column (sway permitted, K = 1.0): P_cr = pi^2 * E * I / H^2 = 1380.33 kip.
        //   P / P_cr = 180 / 1380.33 = 0.1304 -> significant ~15% second-order amplification!
        //
        // Exact analytical Timoshenko stability-function solution for 2 fixed-fixed sway columns:
        //   k = sqrt(P / (E * I))
        //   V = H_lat / 2 (shear per column)
        //   Delta_exact = (V * H / P) * (tan(k*H/2) / (k*H/2) - 1)
        //   M_base_exact = (V / k) * tan(k*H/2) = (V * H + P * Delta_exact) / 2
        double hIn = 144.0;
        double spanIn = 240.0;
        double eKsi = 29_000.0;
        double icIn4 = 100.0;
        double pDeadKip = 150.0;
        double hWindKip = 10.0;
        double comboP = 1.2 * pDeadKip;
        double comboH = 1.0 * hWindKip;

        var mat = new IsotropicMaterial("STEEL", "A992", MaterialCategory.Steel, Stress.FromKsi(eKsi), 0.3, 0.0);
        var colSec = new CrossSection(
            "COL", "Column", CrossSectionShapeType.General,
            Area.FromSquareInches(1000.0),
            Inertia.FromInchesToFourth(icIn4),
            Inertia.FromInchesToFourth(icIn4),
            Inertia.FromInchesToFourth(50.0));
        var beamSec = new CrossSection(
            "BEAM", "RigidGirder", CrossSectionShapeType.General,
            Area.FromSquareInches(1000.0),
            Inertia.FromInchesToFourth(1e8),
            Inertia.FromInchesToFourth(1e8),
            Inertia.FromInchesToFourth(1e6));

        // Discretize each column into 4 elements to capture exact P-delta curvature in addition to P-Delta sway.
        int nSeg = 4;
        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(colSec)
            .WithCrossSection(beamSec);

        for (int i = 0; i <= nSeg; i++)
        {
            double y = hIn * i / nSeg;
            model = model
                .WithNode(new StructuralNode($"L{i}", Length.Zero, Length.FromInches(y), Length.Zero))
                .WithNode(new StructuralNode($"R{i}", Length.FromInches(spanIn), Length.FromInches(y), Length.Zero));
        }

        for (int i = 0; i < nSeg; i++)
        {
            model = model
                .WithMember(new FrameMember($"CL{i}", $"L{i}", $"L{i + 1}", mat.Id, colSec.Id) { ShearDeformationFlag = false })
                .WithMember(new FrameMember($"CR{i}", $"R{i}", $"R{i + 1}", mat.Id, colSec.Id) { ShearDeformationFlag = false });
        }

        model = model
            .WithMember(new FrameMember("BM", $"L{nSeg}", $"R{nSeg}", mat.Id, beamSec.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Fixed("SL0", "L0"))
            .WithSupport(NodalSupport.Fixed("SR0", "R0"))
            .WithLoadCase(new LoadCase("D", "Dead", LoadCaseCategory.Dead))
            .WithLoadCase(new LoadCase("W", "Wind", LoadCaseCategory.Wind))
            .WithNodalLoad(new NodalLoad("DL", "D", $"L{nSeg}", fy: Force.FromKips(-pDeadKip)))
            .WithNodalLoad(new NodalLoad("DR", "D", $"R{nSeg}", fy: Force.FromKips(-pDeadKip)))
            .WithNodalLoad(new NodalLoad("WL", "W", $"L{nSeg}", fx: Force.FromKips(hWindKip)))
            .WithLoadCombination(new LoadCombination("C1", "1.2D + 1.0W", LoadCombinationType.Lrfd,
                [new LoadCaseFactor("D", 1.2), new LoadCaseFactor("W", 1.0)]));

        NonlinearAnalysisResult result = NonlinearStaticSolver.Solve(
            model,
            new NonlinearSolverOptions
            {
                Dimension = AnalysisDimension.PlaneXY2D,
                EnablePDelta = true,
                PDeltaFormulation = PDeltaFormulation.Consistent,
                DisplacementTolerance = 1e-9,
                AxialForceTolerance = 1e-8,
            });

        Assert.True(result.IsSuccess);
        NonlinearLoadCaseResult combo = result.LoadCombinationResults["C1"];
        Assert.True(combo.Converged);
        Assert.True(combo.IterationCount >= 2);

        double ei = eKsi * icIn4;
        double k = Math.Sqrt(comboP / ei);
        double vCol = comboH / 2.0;
        double halfKH = 0.5 * k * hIn;
        double exactDeltaIn = (vCol * hIn / comboP) * ((Math.Tan(halfKH) / halfKH) - 1.0);
        double exactBaseMomentKipIn = (vCol / k) * Math.Tan(halfKH);
        double firstOrderDeltaIn = vCol * Math.Pow(hIn, 3) / (12.0 * ei);

        double actualDeltaIn = combo.Result.Displacements[$"L{nSeg}"].Dx.ToInches();
        double actualBaseMomentL = combo.Result.Reactions["L0"].Mz.ToKipInches();
        double actualBaseMomentR = combo.Result.Reactions["R0"].Mz.ToKipInches();

        // Confirm substantial P-Delta amplification (~15%, > 14.5%) over first-order drift
        Assert.True(actualDeltaIn > firstOrderDeltaIn * 1.145);

        // Verify exact match against Timoshenko closed form within <= 0.1%
        BenchmarkAssert.WithinPercent(exactDeltaIn, actualDeltaIn, label: "SAP2000.Portal.Delta");
        BenchmarkAssert.WithinPercent(exactBaseMomentKipIn, actualBaseMomentL, label: "SAP2000.Portal.MbaseL");
        BenchmarkAssert.WithinPercent(exactBaseMomentKipIn, actualBaseMomentR, label: "SAP2000.Portal.MbaseR");

        // Verify global force equilibrium: sum Fx reactions = -10 kip, sum Fy reactions = +360 kip
        double sumFx = combo.Result.Reactions["L0"].Fx.ToKips() + combo.Result.Reactions["R0"].Fx.ToKips();
        double sumFy = combo.Result.Reactions["L0"].Fy.ToKips() + combo.Result.Reactions["R0"].Fy.ToKips();
        BenchmarkAssert.WithinPercent(-comboH, sumFx, label: "SAP2000.Portal.SumFx");
        BenchmarkAssert.WithinPercent(2.0 * comboP, sumFy, label: "SAP2000.Portal.SumFy");
    }

    [Fact]
    public void Sap2000_PDelta_PortalFrame_StringStiffness_MatchesExactB2AmplificationFactor()
    {
        // Single-element-per-column rigid-beam portal frame using pure P-Delta StringStiffness (N/L):
        // Exact analytical second-order drift is: Delta_2 = Delta_1 / (1 - sum(P) * Delta_1 / (H_lat * H)).
        double hIn = 144.0;
        double spanIn = 240.0;
        double eKsi = 29_000.0;
        double icIn4 = 100.0;
        double pKip = 180.0;
        double hLatKip = 10.0;

        var mat = new IsotropicMaterial("STEEL", "Steel", MaterialCategory.Steel, Stress.FromKsi(eKsi), 0.3, 0.0);
        var colSec = new CrossSection(
            "COL", "Column", CrossSectionShapeType.General,
            Area.FromSquareInches(1000.0),
            Inertia.FromInchesToFourth(icIn4),
            Inertia.FromInchesToFourth(icIn4),
            Inertia.FromInchesToFourth(50.0));
        var beamSec = new CrossSection(
            "BEAM", "RigidGirder", CrossSectionShapeType.General,
            Area.FromSquareInches(1000.0),
            Inertia.FromInchesToFourth(1e8),
            Inertia.FromInchesToFourth(1e8),
            Inertia.FromInchesToFourth(1e6));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(colSec)
            .WithCrossSection(beamSec)
            .WithNode(new StructuralNode("L0", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("L1", Length.Zero, Length.FromInches(hIn), Length.Zero))
            .WithNode(new StructuralNode("R0", Length.FromInches(spanIn), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("R1", Length.FromInches(spanIn), Length.FromInches(hIn), Length.Zero))
            .WithMember(new FrameMember("CL", "L0", "L1", mat.Id, colSec.Id) { ShearDeformationFlag = false })
            .WithMember(new FrameMember("CR", "R0", "R1", mat.Id, colSec.Id) { ShearDeformationFlag = false })
            .WithMember(new FrameMember("BM", "L1", "R1", mat.Id, beamSec.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Fixed("SL0", "L0"))
            .WithSupport(NodalSupport.Fixed("SR0", "R0"))
            .WithLoadCase(new LoadCase("PD", "PDelta", LoadCaseCategory.Live))
            .WithNodalLoad(new NodalLoad("PL", "PD", "L1", fx: Force.FromKips(hLatKip), fy: Force.FromKips(-pKip)))
            .WithNodalLoad(new NodalLoad("PR", "PD", "R1", fy: Force.FromKips(-pKip)));

        NonlinearAnalysisResult result = NonlinearStaticSolver.Solve(
            model,
            new NonlinearSolverOptions
            {
                Dimension = AnalysisDimension.PlaneXY2D,
                EnablePDelta = true,
                PDeltaFormulation = PDeltaFormulation.StringStiffness,
                DisplacementTolerance = 1e-10,
                AxialForceTolerance = 1e-10,
            });

        Assert.True(result.IsSuccess);
        NonlinearLoadCaseResult lc = result.LoadCaseResults["PD"];
        Assert.True(lc.Converged);

        double ei = eKsi * icIn4;
        double delta1 = (hLatKip / 2.0) * Math.Pow(hIn, 3) / (12.0 * ei);
        double b2 = 1.0 / (1.0 - ((2.0 * pKip * delta1) / (hLatKip * hIn)));
        double exactDelta2 = delta1 * b2;

        BenchmarkAssert.WithinPercent(exactDelta2, lc.Result.Displacements["L1"].Dx.ToInches(), label: "SAP2000.B2.Delta");
    }

    [Fact]
    public void Risa3D_Prob12_PDelta_CantileverBeamColumn_MatchesExactTimoshenkoClosedFormWithin01Percent()
    {
        // RISA-3D Verification Problem 12 (P-Delta Analysis — Cantilever Beam-Column):
        //   Fixed-base cantilever column of height L = 120 in (10 ft), E = 29,000 ksi, I = 100 in^4, A = 10 in^2.
        //   Euler buckling load: P_cr = pi^2 * E * I / (4 * L^2) = 496.92 kip.
        //   Applied loads at tip: P = -200 kip (40.2% of P_cr, giving ~67% second-order drift amplification!)
        //                         H = +5 kip lateral (+X).
        //   Exact Timoshenko closed-form solution:
        //     k = sqrt(P / (E * I))
        //     Delta_tip = (H / (P * k)) * (tan(k*L) - k*L)
        //     Theta_tip = (H / P) * (sec(k*L) - 1)   (CW = negative Rz)
        //     M_base    = (H / k) * tan(k*L) = H * L + P * Delta_tip
        double lIn = 120.0;
        double eKsi = 29_000.0;
        double iIn4 = 100.0;
        double pKip = 200.0;
        double hKip = 5.0;

        var mat = new IsotropicMaterial("STEEL", "Steel", MaterialCategory.Steel, Stress.FromKsi(eKsi), 0.3, 0.0);
        var sec = new CrossSection(
            "COL", "CantileverCol", CrossSectionShapeType.General,
            Area.FromSquareInches(10.0),
            Inertia.FromInchesToFourth(iIn4),
            Inertia.FromInchesToFourth(iIn4),
            Inertia.FromInchesToFourth(10.0));

        int nSeg = 4;
        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(sec);

        for (int i = 0; i <= nSeg; i++)
        {
            model = model.WithNode(new StructuralNode($"N{i}", Length.Zero, Length.FromInches(lIn * i / nSeg), Length.Zero));
        }

        for (int i = 0; i < nSeg; i++)
        {
            model = model.WithMember(new FrameMember($"M{i}", $"N{i}", $"N{i + 1}", mat.Id, sec.Id) { ShearDeformationFlag = false });
        }

        model = model
            .WithSupport(NodalSupport.Fixed("S0", "N0"))
            .WithLoadCase(new LoadCase("P12", "RISA3D Prob 12", LoadCaseCategory.Live))
            .WithNodalLoad(new NodalLoad("LTOP", "P12", $"N{nSeg}", fx: Force.FromKips(hKip), fy: Force.FromKips(-pKip)));

        NonlinearAnalysisResult result = NonlinearStaticSolver.Solve(
            model,
            new NonlinearSolverOptions
            {
                Dimension = AnalysisDimension.PlaneXY2D,
                EnablePDelta = true,
                PDeltaFormulation = PDeltaFormulation.Consistent,
                DisplacementTolerance = 1e-10,
                AxialForceTolerance = 1e-9,
            });

        Assert.True(result.IsSuccess);
        NonlinearLoadCaseResult lc = result.LoadCaseResults["P12"];
        Assert.True(lc.Converged);

        double ei = eKsi * iIn4;
        double k = Math.Sqrt(pKip / ei);
        double kL = k * lIn;
        double exactDeltaIn = (hKip / (pKip * k)) * (Math.Tan(kL) - kL);
        double exactThetaRad = -(hKip / pKip) * ((1.0 / Math.Cos(kL)) - 1.0); // CW = negative Rz
        double exactMbaseKipIn = (hKip / k) * Math.Tan(kL);

        double actualDeltaIn = lc.Result.Displacements[$"N{nSeg}"].Dx.ToInches();
        double actualThetaRad = lc.Result.Displacements[$"N{nSeg}"].Rz.Radians;
        double actualMbaseKipIn = lc.Result.Reactions["N0"].Mz.ToKipInches();

        BenchmarkAssert.WithinPercent(exactDeltaIn, actualDeltaIn, label: "RISA3D.Prob12.DeltaTip");
        BenchmarkAssert.WithinPercent(exactThetaRad, actualThetaRad, label: "RISA3D.Prob12.ThetaTip");
        BenchmarkAssert.WithinPercent(exactMbaseKipIn, actualMbaseKipIn, label: "RISA3D.Prob12.Mbase");

        // Verify exact second-order moment at base station and zero moment at free tip station
        double m0Station = Math.Abs(lc.Result.MemberResults["M0"].Stations[0].MomentZ.ToKipInches());
        double mTopStation = Math.Abs(lc.Result.MemberResults[$"M{nSeg - 1}"].Stations[^1].MomentZ.ToKipInches());
        BenchmarkAssert.WithinPercent(exactMbaseKipIn, m0Station, label: "RISA3D.Prob12.StationM0");
        Assert.InRange(mTopStation, 0.0, 1e-4);
    }

    [Fact]
    public void TensionOnly_XBracing_ReversingLateralLoad_MatchesExactStaticsAndDriftWithin01Percent()
    {
        // Classic Tension-Only X-Braced Bay Benchmark (SAP2000 / RISA-3D Tension-Only Bracing Verification):
        //   Bay width W = 4.0 m, height H = 3.0 m -> diagonal length L_d = 5.0 m (cos = 0.8, sin = 0.6).
        //   Pinned bases at N1=(0,0) and N2=(4,0); roof nodes N3=(0,3) and N4=(4,3).
        //   Columns C1(N1-N3), C2(N2-N4) and roof strut B1(N3-N4) are rigid-axial truss members (A_col = 1.0 m^2).
        //   X-braces D1(N1-N4) and D2(N2-N3) are Tension-Only truss rods with E = 200 GPa, A_brace = 0.001 m^2.
        //   Load Case WIND_POS: Fx = +80 kN at N3 -> D1 is in tension (active, N = 80 / 0.8 = +100 kN), D2 goes slack (0 kN).
        //   Load Case WIND_NEG: Fx = -80 kN at N4 -> D2 is in tension (active, N = 80 / 0.8 = +100 kN), D1 goes slack (0 kN).
        //   Exact horizontal drift (neglecting tiny rigid-column/beam axial shortening):
        //     delta_x = H * L_d / (E * A_brace * cos^2(alpha)) = 80e3 * 5 / (200e9 * 0.001 * 0.64) = 3.125 mm.
        double w = 4.0;
        double h = 3.0;
        double ld = 5.0;
        double cosA = w / ld;
        double ePa = 200e9;
        double aBrace = 0.001;
        double hLoadN = 80_000.0;

        var mat = new IsotropicMaterial("STEEL", "Steel", MaterialCategory.Steel, Stress.FromPascals(ePa), 0.3, 0.0);
        var frameSec = new CrossSection(
            "STIFF", "AxiallyStiff", CrossSectionShapeType.General,
            Area.FromSquareMeters(10.0),
            Inertia.FromMetersToFourth(1e-4),
            Inertia.FromMetersToFourth(1e-4),
            Inertia.FromMetersToFourth(1e-4));
        var braceSec = new CrossSection(
            "ROD", "TensionRod", CrossSectionShapeType.General,
            Area.FromSquareMeters(aBrace),
            Inertia.FromMetersToFourth(1e-8),
            Inertia.FromMetersToFourth(1e-8),
            Inertia.FromMetersToFourth(1e-8));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(frameSec)
            .WithCrossSection(braceSec)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(w), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N3", Length.Zero, Length.FromMeters(h), Length.Zero))
            .WithNode(new StructuralNode("N4", Length.FromMeters(w), Length.FromMeters(h), Length.Zero))
            .WithMember(new FrameMember("C1", "N1", "N3", mat.Id, frameSec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("C2", "N2", "N4", mat.Id, frameSec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("B1", "N3", "N4", mat.Id, frameSec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("D1", "N1", "N4", mat.Id, braceSec.Id)
            {
                MemberType = FrameMemberType.Truss,
                TensionCompressionFlag = TensionCompressionFlag.TensionOnly,
            })
            .WithMember(new FrameMember("D2", "N2", "N3", mat.Id, braceSec.Id)
            {
                MemberType = FrameMemberType.Truss,
                TensionCompressionFlag = TensionCompressionFlag.TensionOnly,
            })
            .WithSupport(NodalSupport.Pinned("S1", "N1"))
            .WithSupport(NodalSupport.Pinned("S2", "N2"))
            .WithLoadCase(new LoadCase("WIND_POS", "Wind +X", LoadCaseCategory.Wind))
            .WithLoadCase(new LoadCase("WIND_NEG", "Wind -X", LoadCaseCategory.Wind))
            .WithNodalLoad(new NodalLoad("LP", "WIND_POS", "N3", fx: Force.FromNewtons(+hLoadN)))
            .WithNodalLoad(new NodalLoad("LN", "WIND_NEG", "N4", fx: Force.FromNewtons(-hLoadN)));

        NonlinearAnalysisResult result = NonlinearStaticSolver.Solve(
            model,
            new NonlinearSolverOptions
            {
                Dimension = AnalysisDimension.PlaneXY2D,
                EnablePDelta = false,
                EnableTensionCompressionOnly = true,
            });

        Assert.True(result.IsSuccess);

        double expectedTensionKn = (hLoadN / cosA) / 1000.0; // 100.0 kN
        double expectedDriftMm = (hLoadN * ld / (ePa * aBrace * cosA * cosA)) * 1000.0; // 3.125 mm

        // Case 1: +X wind -> D1 active (+100 kN), D2 inactive (0 kN)
        NonlinearLoadCaseResult pos = result.LoadCaseResults["WIND_POS"];
        Assert.True(pos.Converged);
        Assert.True(pos.MemberActiveStates["D1"]);
        Assert.False(pos.MemberActiveStates["D2"]);
        BenchmarkAssert.WithinPercent(expectedTensionKn, pos.Result.MemberResults["D1"].Stations[0].AxialForce.ToKilonewtons(), label: "XBrace.Pos.D1");
        BenchmarkAssert.WithinPercent(0.0, pos.Result.MemberResults["D2"].Stations[0].AxialForce.ToKilonewtons(), label: "XBrace.Pos.D2");
        BenchmarkAssert.WithinPercent(+expectedDriftMm, pos.Result.Displacements["N4"].Dx.ToMillimeters(), label: "XBrace.Pos.Drift");
        BenchmarkAssert.GlobalForceEquilibriumNodalOnly(model, pos.Result);

        // Case 2: -X wind -> D2 active (+100 kN), D1 inactive (0 kN)
        NonlinearLoadCaseResult neg = result.LoadCaseResults["WIND_NEG"];
        Assert.True(neg.Converged);
        Assert.False(neg.MemberActiveStates["D1"]);
        Assert.True(neg.MemberActiveStates["D2"]);
        BenchmarkAssert.WithinPercent(0.0, neg.Result.MemberResults["D1"].Stations[0].AxialForce.ToKilonewtons(), label: "XBrace.Neg.D1");
        BenchmarkAssert.WithinPercent(expectedTensionKn, neg.Result.MemberResults["D2"].Stations[0].AxialForce.ToKilonewtons(), label: "XBrace.Neg.D2");
        BenchmarkAssert.WithinPercent(-expectedDriftMm, neg.Result.Displacements["N3"].Dx.ToMillimeters(), label: "XBrace.Neg.Drift");
        BenchmarkAssert.GlobalForceEquilibriumNodalOnly(model, neg.Result);
    }

    [Fact]
    public void CombinedPDeltaAndTensionOnlyXBracing_TwoStoryFrame_ConvergesAndAmplifiesTensionBraceForce()
    {
        // 2-story Tension-Only X-Braced Frame with simultaneous gravity (P-Delta) + lateral loads:
        //   Bay width W = 4.0 m, each story height H = 3.0 m (L_d = 5.0 m, cos = 0.8).
        //   Gravity load P = 1000 kN per column at each story (total 4000 kN on story 1 columns, 2000 kN on story 2).
        //   Lateral load Fx = +50 kN at story 1 (N3) and +50 kN at story 2 (N5).
        //   Both compression diagonals must go slack; both tension diagonals carry primary shear PLUS exact P-Delta secondary shear!
        //   Story 1 exact P-Delta horizontal shear: V_1,eff = 100 kN + (4000 kN * Delta_1 / 3 m)
        //   Story 2 exact P-Delta horizontal shear: V_2,eff =  50 kN + (2000 kN * (Delta_2 - Delta_1) / 3 m)
        double w = 4.0;
        double h = 3.0;
        double ld = 5.0;
        double cosA = w / ld;
        double ePa = 200e9;
        double aBrace = 0.0005; // 500 mm^2 tension rods -> noticeable drift and P-Delta amplification

        var mat = new IsotropicMaterial("STEEL", "Steel", MaterialCategory.Steel, Stress.FromPascals(ePa), 0.3, 0.0);
        var frameSec = new CrossSection(
            "COL", "AxiallyStiff", CrossSectionShapeType.General,
            Area.FromSquareMeters(10.0),
            Inertia.FromMetersToFourth(1e-4),
            Inertia.FromMetersToFourth(1e-4),
            Inertia.FromMetersToFourth(1e-4));
        var braceSec = new CrossSection(
            "ROD", "Rod", CrossSectionShapeType.General,
            Area.FromSquareMeters(aBrace),
            Inertia.FromMetersToFourth(1e-8),
            Inertia.FromMetersToFourth(1e-8),
            Inertia.FromMetersToFourth(1e-8));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(mat)
            .WithCrossSection(frameSec)
            .WithCrossSection(braceSec)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(w), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N3", Length.Zero, Length.FromMeters(h), Length.Zero))
            .WithNode(new StructuralNode("N4", Length.FromMeters(w), Length.FromMeters(h), Length.Zero))
            .WithNode(new StructuralNode("N5", Length.Zero, Length.FromMeters(2 * h), Length.Zero))
            .WithNode(new StructuralNode("N6", Length.FromMeters(w), Length.FromMeters(2 * h), Length.Zero))
            // Columns & struts (pin-ended truss)
            .WithMember(new FrameMember("C1L", "N1", "N3", mat.Id, frameSec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("C1R", "N2", "N4", mat.Id, frameSec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("C2L", "N3", "N5", mat.Id, frameSec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("C2R", "N4", "N6", mat.Id, frameSec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("B1", "N3", "N4", mat.Id, frameSec.Id) { MemberType = FrameMemberType.Truss })
            .WithMember(new FrameMember("B2", "N5", "N6", mat.Id, frameSec.Id) { MemberType = FrameMemberType.Truss })
            // Story 1 & 2 Tension-Only X-Braces
            .WithMember(new FrameMember("D1A", "N1", "N4", mat.Id, braceSec.Id) { MemberType = FrameMemberType.Truss, TensionCompressionFlag = TensionCompressionFlag.TensionOnly })
            .WithMember(new FrameMember("D1B", "N2", "N3", mat.Id, braceSec.Id) { MemberType = FrameMemberType.Truss, TensionCompressionFlag = TensionCompressionFlag.TensionOnly })
            .WithMember(new FrameMember("D2A", "N3", "N6", mat.Id, braceSec.Id) { MemberType = FrameMemberType.Truss, TensionCompressionFlag = TensionCompressionFlag.TensionOnly })
            .WithMember(new FrameMember("D2B", "N4", "N5", mat.Id, braceSec.Id) { MemberType = FrameMemberType.Truss, TensionCompressionFlag = TensionCompressionFlag.TensionOnly })
            .WithSupport(NodalSupport.Pinned("S1", "N1"))
            .WithSupport(NodalSupport.Pinned("S2", "N2"))
            .WithLoadCase(new LoadCase("G", "Gravity", LoadCaseCategory.Dead))
            .WithLoadCase(new LoadCase("W", "Wind", LoadCaseCategory.Wind))
            .WithNodalLoad(new NodalLoad("G3", "G", "N3", fy: Force.FromKilonewtons(-1000.0)))
            .WithNodalLoad(new NodalLoad("G4", "G", "N4", fy: Force.FromKilonewtons(-1000.0)))
            .WithNodalLoad(new NodalLoad("G5", "G", "N5", fy: Force.FromKilonewtons(-1000.0)))
            .WithNodalLoad(new NodalLoad("G6", "G", "N6", fy: Force.FromKilonewtons(-1000.0)))
            .WithNodalLoad(new NodalLoad("W3", "W", "N3", fx: Force.FromKilonewtons(50.0)))
            .WithNodalLoad(new NodalLoad("W5", "W", "N5", fx: Force.FromKilonewtons(50.0)))
            .WithLoadCombination(new LoadCombination("GW", "1.0G + 1.0W", LoadCombinationType.Asd,
                [new LoadCaseFactor("G", 1.0), new LoadCaseFactor("W", 1.0)]));

        NonlinearAnalysisResult result = NonlinearStaticSolver.Solve(
            model,
            new NonlinearSolverOptions
            {
                Dimension = AnalysisDimension.PlaneXY2D,
                EnablePDelta = true,
                EnableTensionCompressionOnly = true,
                DisplacementTolerance = 1e-9,
                AxialForceTolerance = 1e-8,
            });

        Assert.True(result.IsSuccess);
        NonlinearLoadCaseResult gw = result.LoadCombinationResults["GW"];
        Assert.True(gw.Converged);

        // Active tension diagonals: D1A, D2A; inactive compression diagonals: D1B, D2B.
        Assert.True(gw.MemberActiveStates["D1A"]);
        Assert.False(gw.MemberActiveStates["D1B"]);
        Assert.True(gw.MemberActiveStates["D2A"]);
        Assert.False(gw.MemberActiveStates["D2B"]);

        double d1 = gw.Result.Displacements["N4"].Dx.Meters;
        double d2 = gw.Result.Displacements["N6"].Dx.Meters;
        double sinA = h / ld;

        // Exact story-level free-body P-Delta equilibrium including overturning compression added to C1R/C2R
        // by the active tension diagonals plus the diagonals' own transverse geometric stiffness:
        double p1TotalKn = -(gw.Result.MemberResults["C1L"].Stations[0].AxialForce.ToKilonewtons() +
                             gw.Result.MemberResults["C1R"].Stations[0].AxialForce.ToKilonewtons());
        double p2TotalKn = -(gw.Result.MemberResults["C2L"].Stations[0].AxialForce.ToKilonewtons() +
                             gw.Result.MemberResults["C2R"].Stations[0].AxialForce.ToKilonewtons());

        double expectedD1AKn = (100.0 + (p1TotalKn * d1 / h)) / (cosA + (d1 * sinA * sinA / ld));
        double expectedD2AKn = (50.0 + (p2TotalKn * (d2 - d1) / h)) / (cosA + ((d2 - d1) * sinA * sinA / ld));

        // Tension braces carry exact P-Delta-amplified story shears!
        BenchmarkAssert.WithinPercent(expectedD1AKn, gw.Result.MemberResults["D1A"].Stations[0].AxialForce.ToKilonewtons(), label: "2Story.D1A");
        BenchmarkAssert.WithinPercent(expectedD2AKn, gw.Result.MemberResults["D2A"].Stations[0].AxialForce.ToKilonewtons(), label: "2Story.D2A");
        Assert.Equal(0.0, gw.Result.MemberResults["D1B"].Stations[0].AxialForce.ToKilonewtons(), precision: 6);
        Assert.Equal(0.0, gw.Result.MemberResults["D2B"].Stations[0].AxialForce.ToKilonewtons(), precision: 6);
    }
}
