using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Benchmarks;

/// <summary>
/// Automated verification tests matching published Bentley STAAD.Pro Verification Manual
/// end-release and multi-span continuous-beam benchmarks within <c>&lt;= 0.1%</c> tolerance:
/// <list type="bullet">
///   <item>STAAD.Pro End Release 1: Pinned-End Beam Framing into Rigid Portal Columns (<c>START MZ</c>, <c>END MZ</c>).</item>
///   <item>STAAD.Pro End Release 2: Two-Span Gerber Beam with Internal Hinge (<c>END MZ</c> Release).</item>
///   <item>STAAD.Pro Continuous Beam 1: Two-Span Equal Continuous Beam (Clapeyron Three-Moment Theorem).</item>
///   <item>STAAD.Pro Continuous Beam 2: Three-Span Unequal Continuous Beam with Mixed UDL &amp; Point Loads.</item>
/// </list>
/// </summary>
public sealed class StaadProBenchmarkTests
{
    private static readonly IsotropicMaterial Steel = new(
        "STEEL", "Structural Steel", MaterialCategory.Steel,
        Stress.FromGigapascals(200.0), 0.3, 7850.0);

    private static readonly CrossSection BeamSection = CrossSection.CreateRectangular(
        "BM", "300x500", Length.FromMeters(0.30), Length.FromMeters(0.50));

    private static readonly CrossSection ColumnSection = CrossSection.CreateRectangular(
        "COL", "300x300", Length.FromMeters(0.30), Length.FromMeters(0.30));

    [Fact]
    public void StaadPro_EndRelease_PinnedBeamInRigidPortal_TransfersZeroEndMomentWithin01Percent()
    {
        // STAAD.Pro Member Release Benchmark:
        //   MEMBER RELEASE: BEAM START MZ, BEAM END MZ
        // Portal frame (L = 8 m, H = 4 m) with fixed column bases and a gravity UDL w = -24 kN/m on the beam.
        // Because both beam ends are moment-released, the beam behaves as simply supported:
        //   - Mz at both beam ends = 0
        //   - Midspan moment = |w| * L^2 / 8 = 192 kN*m
        //   - Columns carry pure axial compression (zero moment, zero shear)
        //   - Midspan vertical deflection = (5 * w * L^4 / (384 * E * I_beam)) + (w * L * H / (2 * E * A_col))
        double l = 8.0;
        double h = 4.0;
        double w = -24_000.0; // N/m downward

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(BeamSection)
            .WithCrossSection(ColumnSection)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.Zero, Length.FromMeters(h), Length.Zero))
            .WithNode(new StructuralNode("N3", Length.FromMeters(l), Length.FromMeters(h), Length.Zero))
            .WithNode(new StructuralNode("N4", Length.FromMeters(l), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("COL_L", "N1", "N2", Steel.Id, ColumnSection.Id) { ShearDeformationFlag = false })
            .WithMember(new FrameMember("BEAM", "N2", "N3", Steel.Id, BeamSection.Id)
            {
                ShearDeformationFlag = false,
                StartReleases = new EndReleases(ReleaseMz: true),
                EndReleases = new EndReleases(ReleaseMz: true),
            })
            .WithMember(new FrameMember("COL_R", "N4", "N3", Steel.Id, ColumnSection.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithSupport(NodalSupport.Fixed("S4", "N4"))
            .WithLoadCase(new LoadCase("LC1", "Gravity", LoadCaseCategory.Live))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform(
                "DL1", "LC1", "BEAM", LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(w)));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(
            model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(result.IsSuccess);
        LoadCaseResult lc = result.LoadCaseResults["LC1"];

        // Zero moment transfer at both ends of beam and throughout columns
        MemberResult beamRes = lc.MemberResults["BEAM"];
        BenchmarkAssert.WithinPercent(0.0, beamRes.EndForces.MzI.NewtonMeters, zeroAbsoluteTolerance: 1e-4, label: "Release1.Beam.MzI");
        BenchmarkAssert.WithinPercent(0.0, beamRes.EndForces.MzJ.NewtonMeters, zeroAbsoluteTolerance: 1e-4, label: "Release1.Beam.MzJ");
        BenchmarkAssert.WithinPercent(0.0, lc.Reactions["N1"].Mz.NewtonMeters, zeroAbsoluteTolerance: 1e-4, label: "Release1.N1.Mz");
        BenchmarkAssert.WithinPercent(0.0, lc.Reactions["N4"].Mz.NewtonMeters, zeroAbsoluteTolerance: 1e-4, label: "Release1.N4.Mz");
        BenchmarkAssert.WithinPercent(0.0, lc.Reactions["N1"].Fx.Newtons, zeroAbsoluteTolerance: 1e-4, label: "Release1.N1.Fx");

        // Exact vertical reactions and simply-supported midspan moment
        double expectedRy = -w * l / 2.0;
        double expectedMidMz = -w * l * l / 8.0;
        BenchmarkAssert.WithinPercent(expectedRy, lc.Reactions["N1"].Fy.Newtons, label: "Release1.N1.Fy");
        BenchmarkAssert.WithinPercent(expectedRy, lc.Reactions["N4"].Fy.Newtons, label: "Release1.N4.Fy");
        BenchmarkAssert.WithinPercent(expectedMidMz, beamRes.Stations[5].MomentZ.NewtonMeters, label: "Release1.Beam.MidMz");

        // Exact midspan deflection = simply-supported bending + column axial shortening
        double e = Steel.ElasticModulus.Pascals;
        double expectedColShortening = w * l * h / (2.0 * e * ColumnSection.Area.SquareMeters);
        double expectedBeamMidDefl = 5.0 * w * Math.Pow(l, 4) / (384.0 * e * BeamSection.InertiaZ.MetersToFourth);
        BenchmarkAssert.WithinPercent(expectedColShortening, lc.Displacements["N2"].Dy.Meters, label: "Release1.N2.Dy");
        BenchmarkAssert.WithinPercent(expectedColShortening + expectedBeamMidDefl, beamRes.Stations[5].LocalV.Meters, label: "Release1.Beam.MidV");
    }

    [Fact]
    public void StaadPro_EndRelease_GerberBeamWithInternalHinge_MatchesExactDeterminateStaticsWithin01Percent()
    {
        // STAAD.Pro Internal Hinge Benchmark (Gerber / Cantilever-Suspended Continuous Beam):
        //   Span 1: N1(0) [Pin] -> N2(6 m) [RollerY]
        //   Overhang: N2(6 m) -> N3(8 m) [Internal hinge at N3 via END MZ release on M23]
        //   Suspended span: N3(8 m) -> N4(14 m) [RollerY]
        //   Full-length uniform load w = -15 kN/m downward.
        // Exact analytical statics:
        //   R4y = +45 kN, Hinge shear V = 45 kN, M(N3) = 0
        //   M(N2) = -120 kN*m (hogging), R2y = +140 kN, R1y = +25 kN
        //   Midspan moment of suspended span M34 = +67.5 kN*m
        double w = -15_000.0; // N/m downward

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(BeamSection)
            .WithNode(new StructuralNode("N1", Length.FromMeters(0.0), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(6.0), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N3", Length.FromMeters(8.0), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N4", Length.FromMeters(14.0), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("M12", "N1", "N2", Steel.Id, BeamSection.Id) { ShearDeformationFlag = false })
            .WithMember(new FrameMember("M23", "N2", "N3", Steel.Id, BeamSection.Id)
            {
                ShearDeformationFlag = false,
                EndReleases = new EndReleases(ReleaseMz: true),
            })
            .WithMember(new FrameMember("M34", "N3", "N4", Steel.Id, BeamSection.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Pinned("S1", "N1"))
            .WithSupport(NodalSupport.RollerY("S2", "N2"))
            .WithSupport(NodalSupport.RollerY("S4", "N4"))
            .WithLoadCase(new LoadCase("LC1", "UDL", LoadCaseCategory.Live))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform("D1", "LC1", "M12", LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(w)))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform("D2", "LC1", "M23", LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(w)))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform("D3", "LC1", "M34", LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(w)));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(
            model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(result.IsSuccess);
        LoadCaseResult lc = result.LoadCaseResults["LC1"];

        BenchmarkAssert.WithinPercent(25.0, lc.Reactions["N1"].Fy.ToKilonewtons(), label: "Gerber.R1y");
        BenchmarkAssert.WithinPercent(140.0, lc.Reactions["N2"].Fy.ToKilonewtons(), label: "Gerber.R2y");
        BenchmarkAssert.WithinPercent(45.0, lc.Reactions["N4"].Fy.ToKilonewtons(), label: "Gerber.R4y");

        // Zero moment at hinge N3
        BenchmarkAssert.WithinPercent(0.0, lc.MemberResults["M23"].Stations[^1].MomentZ.ToKilonewtonMeters(), zeroAbsoluteTolerance: 1e-4, label: "Gerber.Hinge.M23");
        BenchmarkAssert.WithinPercent(0.0, lc.MemberResults["M34"].Stations[0].MomentZ.ToKilonewtonMeters(), zeroAbsoluteTolerance: 1e-4, label: "Gerber.Hinge.M34");

        // Hogging moment over interior support N2 = -120 kN*m, midspan of suspended span M34 = +67.5 kN*m
        BenchmarkAssert.WithinPercent(-120.0, lc.MemberResults["M12"].Stations[^1].MomentZ.ToKilonewtonMeters(), label: "Gerber.M_N2");
        BenchmarkAssert.WithinPercent(67.5, lc.MemberResults["M34"].Stations[5].MomentZ.ToKilonewtonMeters(), label: "Gerber.M34.Mid");
    }

    [Fact]
    public void StaadPro_ContinuousBeam_TwoEqualSpansUDL_MatchesThreeMomentTheoremWithin01Percent()
    {
        // STAAD.Pro Two-Span Continuous Beam Benchmark:
        //   Two equal spans L = 6.0 m (N1-N2-N3), UDL w = -20 kN/m downward on both spans.
        // Exact Three-Moment Theorem results:
        //   M_B = -w*L^2 / 8 = -90 kN*m
        //   R_A = R_C = 3/8 * w * L = +45 kN, R_B = 10/8 * w * L = +150 kN
        //   M(L/2) = +w*L^2 / 16 = +45 kN*m
        //   v(L/2) = w * L^4 / (192 * E * Iz)
        double l = 6.0;
        double w = -20_000.0; // N/m downward
        double wMag = Math.Abs(w);

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(BeamSection)
            .WithNode(new StructuralNode("N1", Length.FromMeters(0.0), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(l), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N3", Length.FromMeters(2.0 * l), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("S1", "N1", "N2", Steel.Id, BeamSection.Id) { ShearDeformationFlag = false })
            .WithMember(new FrameMember("S2", "N2", "N3", Steel.Id, BeamSection.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Pinned("SUP1", "N1"))
            .WithSupport(NodalSupport.RollerY("SUP2", "N2"))
            .WithSupport(NodalSupport.RollerY("SUP3", "N3"))
            .WithLoadCase(new LoadCase("LC1", "UDL", LoadCaseCategory.Live))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform("D1", "LC1", "S1", LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(w)))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform("D2", "LC1", "S2", LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(w)));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(
            model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(result.IsSuccess);
        LoadCaseResult lc = result.LoadCaseResults["LC1"];

        BenchmarkAssert.WithinPercent(3.0 / 8.0 * wMag * l, lc.Reactions["N1"].Fy.Newtons, label: "Cont2.RA");
        BenchmarkAssert.WithinPercent(10.0 / 8.0 * wMag * l, lc.Reactions["N2"].Fy.Newtons, label: "Cont2.RB");
        BenchmarkAssert.WithinPercent(3.0 / 8.0 * wMag * l, lc.Reactions["N3"].Fy.Newtons, label: "Cont2.RC");

        BenchmarkAssert.WithinPercent(-wMag * l * l / 8.0, lc.MemberResults["S1"].Stations[^1].MomentZ.NewtonMeters, label: "Cont2.MB");
        BenchmarkAssert.WithinPercent(wMag * l * l / 16.0, lc.MemberResults["S1"].Stations[5].MomentZ.NewtonMeters, label: "Cont2.MidM");
        BenchmarkAssert.WithinPercent(0.0, lc.Displacements["N2"].Rz.Radians, zeroAbsoluteTolerance: 1e-10, label: "Cont2.ThetaB");

        double expectedMidV = w * Math.Pow(l, 4) / (192.0 * Steel.ElasticModulus.Pascals * BeamSection.InertiaZ.MetersToFourth);
        BenchmarkAssert.WithinPercent(expectedMidV, lc.MemberResults["S1"].Stations[5].LocalV.Meters, label: "Cont2.S1.MidV");
        BenchmarkAssert.WithinPercent(expectedMidV, lc.MemberResults["S2"].Stations[5].LocalV.Meters, label: "Cont2.S2.MidV");
    }

    [Fact]
    public void StaadPro_ContinuousBeam_ThreeUnequalSpansMixedLoads_MatchesThreeMomentTheoremWithin01Percent()
    {
        // STAAD.Pro Three-Span Unequal Continuous Beam Benchmark:
        //   Span 1 (N1-N2): L1 = 6.0 m, UDL w1 = -18 kN/m
        //   Span 2 (N2-N3): L2 = 8.0 m, UDL w2 = -12 kN/m + midspan point load P2 = -40 kN at xi = 0.5
        //   Span 3 (N3-N4): L3 = 5.0 m, UDL w3 = -24 kN/m
        // Exact Clapeyron Three-Moment Theorem (constant EI, MA = MD = 0, positive = sagging):
        //   2*MB*(L1 + L2) + MC*L2 = -(w1*L1^3/4 + w2*L2^3/4 + 3*P2*L2^2/8)
        //   MB*L2 + 2*MC*(L2 + L3) = -(w2*L2^3/4 + 3*P2*L2^2/8 + w3*L3^3/4)
        double l1 = 6.0, l2 = 8.0, l3 = 5.0;
        double w1 = 18_000.0, w2 = 12_000.0, w3 = 24_000.0; // downward magnitudes (N/m)
        double p2 = 40_000.0; // downward magnitude (N)

        // Analytical 2x2 Three-Moment solution:
        double a11 = 2.0 * (l1 + l2);
        double a12 = l2;
        double a21 = l2;
        double a22 = 2.0 * (l2 + l3);
        double rhs1 = -((w1 * Math.Pow(l1, 3) / 4.0) + (w2 * Math.Pow(l2, 3) / 4.0) + (3.0 * p2 * l2 * l2 / 8.0));
        double rhs2 = -((w2 * Math.Pow(l2, 3) / 4.0) + (3.0 * p2 * l2 * l2 / 8.0) + (w3 * Math.Pow(l3, 3) / 4.0));
        double det = (a11 * a22) - (a12 * a21);
        double expectedMb = ((rhs1 * a22) - (rhs2 * a12)) / det;
        double expectedMc = ((a11 * rhs2) - (a21 * rhs1)) / det;

        double expectedRa = (w1 * l1 / 2.0) + (expectedMb / l1);
        double expectedRb = (w1 * l1 / 2.0) - (expectedMb / l1) + ((w2 * l2 + p2) / 2.0) + ((expectedMc - expectedMb) / l2);
        double expectedRc = ((w2 * l2 + p2) / 2.0) - ((expectedMc - expectedMb) / l2) + (w3 * l3 / 2.0) - (expectedMc / l3);
        double expectedRd = (w3 * l3 / 2.0) + (expectedMc / l3);

        // Exact midspan bending moment on Span 2 (superposition of simple-span moment + linear end-moment interpolation):
        double expectedSpan2MidM = (w2 * l2 * l2 / 8.0) + (p2 * l2 / 4.0) + (0.5 * (expectedMb + expectedMc));

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(Steel)
            .WithCrossSection(BeamSection)
            .WithNode(new StructuralNode("N1", Length.FromMeters(0.0), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(l1), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N3", Length.FromMeters(l1 + l2), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N4", Length.FromMeters(l1 + l2 + l3), Length.Zero, Length.Zero))
            .WithMember(new FrameMember("SP1", "N1", "N2", Steel.Id, BeamSection.Id) { ShearDeformationFlag = false })
            .WithMember(new FrameMember("SP2", "N2", "N3", Steel.Id, BeamSection.Id) { ShearDeformationFlag = false })
            .WithMember(new FrameMember("SP3", "N3", "N4", Steel.Id, BeamSection.Id) { ShearDeformationFlag = false })
            .WithSupport(NodalSupport.Pinned("SUP1", "N1"))
            .WithSupport(NodalSupport.RollerY("SUP2", "N2"))
            .WithSupport(NodalSupport.RollerY("SUP3", "N3"))
            .WithSupport(NodalSupport.RollerY("SUP4", "N4"))
            .WithLoadCase(new LoadCase("LC1", "Mixed", LoadCaseCategory.Live))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform("D1", "LC1", "SP1", LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(-w1)))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform("D2", "LC1", "SP2", LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(-w2)))
            .WithMemberPointLoad(new MemberPointLoad("P2", "LC1", "SP2", LoadDirection.GlobalY, Force.FromNewtons(-p2), 0.5))
            .WithMemberDistributedLoad(MemberDistributedLoad.Uniform("D3", "LC1", "SP3", LoadDirection.GlobalY, DistributedLoad.FromNewtonsPerMeter(-w3)));

        LinearStaticAnalysisResult result = LinearStaticSolver.Solve(
            model, new LinearStaticOptions { Dimension = AnalysisDimension.PlaneXY2D });
        Assert.True(result.IsSuccess);
        LoadCaseResult lc = result.LoadCaseResults["LC1"];

        BenchmarkAssert.WithinPercent(expectedMb, lc.MemberResults["SP1"].Stations[^1].MomentZ.NewtonMeters, label: "Cont3.MB_left");
        BenchmarkAssert.WithinPercent(expectedMb, lc.MemberResults["SP2"].Stations[0].MomentZ.NewtonMeters, label: "Cont3.MB_right");
        BenchmarkAssert.WithinPercent(expectedMc, lc.MemberResults["SP2"].Stations[^1].MomentZ.NewtonMeters, label: "Cont3.MC_left");
        BenchmarkAssert.WithinPercent(expectedMc, lc.MemberResults["SP3"].Stations[0].MomentZ.NewtonMeters, label: "Cont3.MC_right");
        BenchmarkAssert.WithinPercent(expectedSpan2MidM, lc.MemberResults["SP2"].Stations[5].MomentZ.NewtonMeters, label: "Cont3.SP2.MidM");

        BenchmarkAssert.WithinPercent(expectedRa, lc.Reactions["N1"].Fy.Newtons, label: "Cont3.RA");
        BenchmarkAssert.WithinPercent(expectedRb, lc.Reactions["N2"].Fy.Newtons, label: "Cont3.RB");
        BenchmarkAssert.WithinPercent(expectedRc, lc.Reactions["N3"].Fy.Newtons, label: "Cont3.RC");
        BenchmarkAssert.WithinPercent(expectedRd, lc.Reactions["N4"].Fy.Newtons, label: "Cont3.RD");
    }
}
