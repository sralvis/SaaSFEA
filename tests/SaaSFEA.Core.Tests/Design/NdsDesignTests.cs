using SaaSFEA.Core.Design.Nds;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Tests.Benchmarks;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Design;

/// <summary>
/// Verification suite for AWC NDS wood member design checks (adjustment factors C_D, C_M, C_t, C_L, C_F, C_P, C_r
/// and combined bending/axial interaction) against AWC NDS worked examples and RISA-3D Verification Problem 10.
/// </summary>
public sealed class NdsDesignTests
{
    private const double TolerancePercent = 0.5;

    private static NdsReferenceValues DouglasFirLarchNo1() => new()
    {
        Fb = Stress.FromPsi(1000.0),
        Ft = Stress.FromPsi(675.0),
        Fv = Stress.FromPsi(180.0),
        Fc = Stress.FromPsi(1500.0),
        FcPerp = Stress.FromPsi(625.0),
        E = Stress.FromPsi(1_700_000.0),
        EMin = Stress.FromPsi(620_000.0),
    };

    private static NdsReferenceValues DouglasFirLarchNo2() => new()
    {
        Fb = Stress.FromPsi(900.0),
        Ft = Stress.FromPsi(575.0),
        Fv = Stress.FromPsi(180.0),
        Fc = Stress.FromPsi(1350.0),
        FcPerp = Stress.FromPsi(625.0),
        E = Stress.FromPsi(1_600_000.0),
        EMin = Stress.FromPsi(580_000.0),
    };

    [Fact]
    public void AwcNds_WorkedExample_FloorJoistWithCdCfCr_MatchesPublishedWithin05Percent()
    {
        // AWC NDS Dimension Lumber Joist Example: 2x10 (1.5 in x 9.25 in) DF-L No. 2, continuously braced compression edge
        // C_D = 1.0, C_M = 1.0, C_t = 1.0, C_F (Fb) = 1.1, C_r = 1.15, C_L = 1.0
        // F'_b = 900 * 1.0 * 1.1 * 1.15 = 1138.5 psi
        // F'_v = 180 * 1.0 = 180.0 psi
        // Applied M = 1800 lb-ft = 21600 lb-in, V = 1100 lb
        // S = 1.5 * 9.25^2 / 6 = 21.3906 in^3 -> fb = 21600 / 21.3906 = 1009.79 psi -> DCR_b = 0.8869
        // A = 1.5 * 9.25 = 13.875 in^2 -> fv = 1.5 * 1100 / 13.875 = 118.92 psi -> DCR_v = 0.6607
        var parameters = new NdsMemberParameters
        {
            DesignMethod = NdsDesignMethod.Asd,
            LoadDurationFactorCd = 1.0,
            Size = new NdsSizeFactors(Fb: 1.1, Ft: 1.1, Fc: 1.0),
            RepetitiveMemberFactorCr = 1.15,
            CompressionEdgeUnbracedLength = Length.Zero,
        };

        var demands = new NdsMemberDemands
        {
            MajorAxisMoment = Moment.FromPoundFeet(1800.0),
            MajorAxisShear = Force.FromPounds(1100.0),
        };

        NdsDesignResult result = NdsMemberChecker.Evaluate(
            width: Length.FromInches(1.5),
            depth: Length.FromInches(9.25),
            memberLength: Length.FromFeet(14.0),
            referenceValues: DouglasFirLarchNo2(),
            demands: demands,
            parameters: parameters,
            sectionName: "2x10 DF-L No.2");

        BenchmarkAssert.WithinPercent(1.0, result.AdjustedValues.BeamStabilityFactorCl, TolerancePercent, label: "NDS.Joist.CL");
        BenchmarkAssert.WithinPercent(1138.5, result.AdjustedValues.FbPrimeMajor.ToPsi(), TolerancePercent, label: "NDS.Joist.FbPrime");
        BenchmarkAssert.WithinPercent(1009.79, result.ActualMajorBendingStress.ToPsi(), TolerancePercent, label: "NDS.Joist.fb");
        BenchmarkAssert.WithinPercent(0.8869, result.AxialBendingInteractionRatio, TolerancePercent, label: "NDS.Joist.DCR_b");
        BenchmarkAssert.WithinPercent(118.92, result.ActualMajorShearStress.ToPsi(), TolerancePercent, label: "NDS.Joist.fv");
        BenchmarkAssert.WithinPercent(0.6607, result.MajorShearDcr, TolerancePercent, label: "NDS.Joist.DCR_v");
        Assert.True(result.IsPassing);
    }

    [Fact]
    public void AwcNds_WorkedExample_UnbracedTimberBeam_BeamStabilityCL_AndWetServiceCM()
    {
        // AWC NDS Beam Stability Example: 6x12 (5.5 in x 11.5 in), DF-L No. 1, L = 16 ft, unbraced lu = 16 ft (192 in)
        // Uniform load: lu/d = 192 / 11.5 = 16.696 > 14.3 -> le = 1.84 * 192 = 353.28 in
        // R_B = sqrt(le * d / b^2) = sqrt(353.28 * 11.5 / 5.5^2) = 11.588
        // Wet service C_M: Fb = 0.85, E = 0.90; Snow load C_D = 1.15; Temperature C_t = 0.90 (E), 0.80 (Fb)
        // E'_min = 620,000 * 0.90 * 0.90 = 502,200 psi
        // F_bE = 1.20 * 502,200 / 11.588^2 = 4487.98 psi
        // F_b* = 1000 * 1.15 * 0.85 * 0.80 = 782.0 psi
        // r_b = 4487.98 / 782.0 = 5.7391
        // C_L = (1 + 5.7391)/1.9 - sqrt(((1 + 5.7391)/1.9)^2 - 5.7391/0.95) = 0.9896
        // F'_b = 782.0 * 0.9896 = 773.85 psi
        var parameters = new NdsMemberParameters
        {
            LoadDurationFactorCd = 1.15,
            WetService = new NdsWetServiceFactors(Fb: 0.85, Ft: 1.0, Fv: 0.97, Fc: 0.80, E: 0.90),
            Temperature = new NdsTemperatureFactors(Fb: 0.80, Ft: 0.90, Fv: 0.80, Fc: 0.80, E: 0.90),
            CompressionEdgeUnbracedLength = Length.FromFeet(16.0),
            BeamLoadingCondition = NdsBeamLoadingCondition.SingleSpanUniformLoad,
        };

        NdsAdjustedValues adj = NdsAdjustmentFactors.Compute(
            width: Length.FromInches(5.5),
            depth: Length.FromInches(11.5),
            memberLength: Length.FromFeet(16.0),
            referenceValues: DouglasFirLarchNo1(),
            parameters: parameters);

        BenchmarkAssert.WithinPercent(11.588, adj.BeamSlendernessRatioRb, TolerancePercent, label: "NDS.Beam.RB");
        BenchmarkAssert.WithinPercent(4487.98, adj.CriticalBucklingBendingFbe.ToPsi(), TolerancePercent, label: "NDS.Beam.FbE");
        BenchmarkAssert.WithinPercent(0.9896, adj.BeamStabilityFactorCl, TolerancePercent, label: "NDS.Beam.CL");
        BenchmarkAssert.WithinPercent(773.85, adj.FbPrimeMajor.ToPsi(), TolerancePercent, label: "NDS.Beam.FbPrime");
    }

    [Fact]
    public void AwcNds_WorkedExample_SawnColumnStabilityCP_MatchesPublishedWithin05Percent()
    {
        // AWC NDS Column Example: 4x6 (3.5 in x 5.5 in), DF-L No. 1, L = 10 ft (120 in), K_e = 1.0
        // C_D = 1.0, C_F (Fc) = 1.10, dry, normal temp
        // Governing slenderness: le2/d2 = 120 / 3.5 = 34.2857 <= 50
        // E'_min = 620,000 psi
        // F_cE = 0.822 * 620,000 / 34.2857^2 = 433.54 psi
        // F_c* = 1500 * 1.0 * 1.10 = 1650.0 psi
        // c = 0.80 (sawn lumber), r_c = 433.54 / 1650.0 = 0.26275
        // C_P = (1 + 0.26275)/1.6 - sqrt(((1 + 0.26275)/1.6)^2 - 0.26275/0.8) = 0.2463
        // F'_c = 1650.0 * 0.2463 = 406.45 psi
        var parameters = new NdsMemberParameters
        {
            LoadDurationFactorCd = 1.0,
            Size = new NdsSizeFactors(Fb: 1.3, Ft: 1.3, Fc: 1.1),
        };

        NdsAdjustedValues adj = NdsAdjustmentFactors.Compute(
            width: Length.FromInches(3.5),
            depth: Length.FromInches(5.5),
            memberLength: Length.FromFeet(10.0),
            referenceValues: DouglasFirLarchNo1(),
            parameters: parameters);

        BenchmarkAssert.WithinPercent(34.2857, adj.GoverningColumnSlenderness, TolerancePercent, label: "NDS.Col.le_d");
        BenchmarkAssert.WithinPercent(433.54, adj.GoverningFce.ToPsi(), TolerancePercent, label: "NDS.Col.FcE");
        BenchmarkAssert.WithinPercent(0.2463, adj.ColumnStabilityFactorCp, TolerancePercent, label: "NDS.Col.CP");
        BenchmarkAssert.WithinPercent(406.45, adj.FcPrime.ToPsi(), TolerancePercent, label: "NDS.Col.FcPrime");
    }

    [Fact]
    public void Risa3D_Problem10_WoodBeamColumnEndToEndSolveAndCombinedCheck_MatchesNdsEq39_3()
    {
        // RISA-3D Verification Problem 10 style wood beam-column:
        // Simply supported vertical/horizontal 6x10 (5.5 in x 9.5 in) DF-L No. 1 member, L = 12 ft (144 in)
        // Axial compression P = 15 kips + uniform transverse load w = 0.25 kip/ft -> M = wL^2/8 = 4.5 kip-ft = 54 kip-in, V = 1.5 kips
        // Continuously braced compression edge (C_L = 1.0), C_D = 1.15 (snow), C_F = 1.0
        var woodMat = new IsotropicMaterial(
            id: "DFL1",
            name: "Douglas Fir-Larch No. 1",
            category: MaterialCategory.Wood,
            elasticModulus: Stress.FromPsi(1_700_000.0),
            poissonsRatio: 0.30,
            densityKgPerCubicMeter: 500.0);
        CrossSection sec6x10 = CrossSection.CreateRectangular("6X10", "6x10 Sawn Timber", Length.FromInches(5.5), Length.FromInches(9.5));

        var member = new FrameMember("W1", "N1", "N2", woodMat.Id, sec6x10.Id);
        var lc = new LoadCase("COMB1", "Snow + Axial", LoadCaseCategory.Snow);

        StructuralModel model = new StructuralModel()
            .WithMaterial(woodMat)
            .WithCrossSection(sec6x10)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromFeet(12.0), Length.Zero, Length.Zero))
            .WithSupport(NodalSupport.Pinned("S1", "N1"))
            .WithSupport(new NodalSupport("S2", "N2", restrainDx: false, restrainDy: true, restrainDz: true, restrainRx: true, restrainRy: false, restrainRz: false))
            .WithMember(member)
            .WithLoadCase(lc)
            .WithNodalLoad(new NodalLoad("NL1", lc.Id, "N2", fx: -Force.FromKips(15.0)))
            .WithMemberDistributedLoad(new MemberDistributedLoad(
                "DL1",
                lc.Id,
                member.Id,
                LoadDirection.GlobalY,
                DistributedLoad.FromKipsPerFoot(-0.25),
                DistributedLoad.FromKipsPerFoot(-0.25)));

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model);
        Assert.True(analysis.IsSuccess);
        MemberResult res = analysis.LoadCaseResults[lc.Id].MemberResults[member.Id];

        BenchmarkAssert.WithinPercent(-15.0, res.MinAxialForce.ToKips(), 0.1, label: "RISA10.FEA.P");
        BenchmarkAssert.WithinPercent(4.5, res.MaxAbsMomentZ.ToKipFeet(), 0.1, label: "RISA10.FEA.M");
        BenchmarkAssert.WithinPercent(1.5, res.MaxAbsShearY.ToKips(), 0.1, label: "RISA10.FEA.V");

        var parameters = new NdsMemberParameters
        {
            LoadDurationFactorCd = 1.15,
            CompressionEdgeUnbracedLength = Length.Zero,
        };

        NdsDesignResult design = NdsMemberChecker.EvaluateMember(
            model,
            member,
            res,
            DouglasFirLarchNo1(),
            parameters,
            lc.Id);

        // Hand verification of NDS Eq. 3.9-3:
        //   A = 5.5 * 9.5 = 52.25 in^2, S1 = 5.5 * 9.5^2 / 6 = 82.7292 in^3
        //   fc = 15,000 / 52.25 = 287.081 psi; fb1 = 54,000 / 82.7292 = 652.732 psi
        //   le1/d1 = 144 / 9.5 = 15.1579 -> FcE1 = 0.822 * 620,000 / 15.1579^2 = 2218.06 psi
        //   le2/d2 = 144 / 5.5 = 26.1818 -> FcE2 = 0.822 * 620,000 / 26.1818^2 = 743.54 psi (governs CP)
        //   Fc* = 1500 * 1.15 = 1725 psi -> rc = 743.54 / 1725 = 0.43104 -> CP = 0.38275 -> F'c = 660.24 psi
        //   F'b1 = 1000 * 1.15 = 1150 psi
        //   Interaction = (287.081/660.24)^2 + 652.732 / (1150 * (1 - 287.081/2218.06)) = 0.18907 + 0.65194 = 0.8410
        BenchmarkAssert.WithinPercent(0.3828, design.AdjustedValues.ColumnStabilityFactorCp, TolerancePercent, label: "RISA10.NDS.CP");
        BenchmarkAssert.WithinPercent(660.24, design.AdjustedValues.FcPrime.ToPsi(), TolerancePercent, label: "RISA10.NDS.FcPrime");
        BenchmarkAssert.WithinPercent(0.8410, design.AxialBendingInteractionRatio, TolerancePercent, label: "RISA10.NDS.Eq39_3");
        Assert.True(design.IsPassing);
        Assert.Contains("3.9-3", design.AxialBendingEquation, StringComparison.Ordinal);
        Assert.Contains("AWC NDS", design.FullTrace.FormatPlainText(), StringComparison.Ordinal);
    }

    [Fact]
    public void AwcNds_CombinedTensionAndBending_EvaluatesEq39_1AndEq39_2()
    {
        var demands = new NdsMemberDemands
        {
            AxialForce = Force.FromPounds(3000.0), // Tension
            MajorAxisMoment = Moment.FromPoundFeet(1500.0),
        };

        NdsDesignResult result = NdsMemberChecker.Evaluate(
            width: Length.FromInches(1.5),
            depth: Length.FromInches(9.25),
            memberLength: Length.FromFeet(12.0),
            referenceValues: DouglasFirLarchNo1(),
            demands: demands,
            parameters: new NdsMemberParameters { LoadDurationFactorCd = 1.15, CompressionEdgeUnbracedLength = Length.Zero });

        // ft = 3000 / 13.875 = 216.22 psi; F't = 675 * 1.15 = 776.25 psi -> ft/F't = 0.2785
        // fb1 = 18000 / 21.3906 = 841.49 psi; Fb* = 1000 * 1.15 = 1150 psi -> fb1/Fb* = 0.7317
        // Eq. 3.9-1 = 0.2785 + 0.7317 = 1.0103 (fails > 1.0)
        BenchmarkAssert.WithinPercent(1.0103, result.AxialBendingInteractionRatio, TolerancePercent, label: "NDS.TensionBend.Eq39_1");
        Assert.False(result.IsPassing);
    }
}
