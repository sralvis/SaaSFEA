using SaaSFEA.Core.Design.AisiS100;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Tests.Benchmarks;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Design;

/// <summary>
/// Verification suite for AISI S100 cold-formed steel basic strength checks
/// (Chapters D, E, F, G, H including DSM local/distortional buckling and web shear regimes).
/// </summary>
public sealed class AisiS100DesignTests
{
    private const double TolerancePercent = 0.5;

    private static IsotropicMaterial ColdFormedSteel50Ksi() => new(
        id: "CFS50",
        name: "ASTM A1003 Grade 50",
        category: MaterialCategory.ColdFormed,
        elasticModulus: Stress.FromKsi(29_500.0),
        poissonsRatio: 0.30,
        densityKgPerCubicMeter: 7850.0)
    {
        YieldStrength = Stress.FromKsi(50.0),
        UltimateStrength = Stress.FromKsi(65.0),
    };

    private static CrossSection Create600S162_54Stud() => new(
        id: "600S162-54",
        name: "600S162-54",
        shapeType: CrossSectionShapeType.Channel,
        area: Area.FromSquareInches(0.558),
        inertiaY: Inertia.FromInchesToFourth(0.181),
        inertiaZ: Inertia.FromInchesToFourth(2.944),
        torsionalConstant: Inertia.FromInchesToFourth(0.000592),
        shearAreaY: Area.FromSquareInches(0.558),
        shearAreaZ: Area.FromSquareInches(5.68 * 0.0566),
        sectionModulusY: SectionModulus.FromCubicInches(0.157),
        sectionModulusZ: SectionModulus.FromCubicInches(0.981),
        plasticModulusY: SectionModulus.FromCubicInches(0.157),
        plasticModulusZ: SectionModulus.FromCubicInches(0.981),
        warpingConstantM6: 1.38 * Math.Pow(0.0254, 6))
    {
        Dimensions = new CrossSectionDimensions(
            Width: Length.FromInches(1.625),
            Depth: Length.FromInches(6.000),
            FlangeThickness: Length.FromInches(0.0566),
            WebThickness: Length.FromInches(0.0566)),
    };

    [Fact]
    public void AisiS100_TensionCompressionFlexureShear_LrfdAndAsd_MatchesClosedForm()
    {
        CrossSection stud = Create600S162_54Stud();
        IsotropicMaterial steel = ColdFormedSteel50Ksi();

        // Braced stud (Lb = 0, Ly = 4 ft, Lx = 8 ft), flat web h = 5.68 in, t = 0.0566 in
        // Tension: Tn = 0.558 * 50 = 27.90 kips -> LRFD phi*Tn = 0.90*27.90 = 25.11 kips; ASD Tn/1.67 = 16.707 kips
        // Compression (Ly = 48 in, ry = sqrt(0.181/0.558) = 0.56954 in -> KL/r = 84.279):
        //   Fcre = pi^2 * 29500 / 84.279^2 = 40.994 ksi
        //   lambda_c = sqrt(50 / 40.994) = 1.1044 <= 1.5 -> Fn = 0.658^(1.1044^2) * 50 = 30.020 ksi
        //   Pne = 0.558 * 30.020 = 16.751 kips -> LRFD phi*Pn = 0.85*16.751 = 14.239 kips; ASD = 16.751/1.80 = 9.306 kips
        // Flexure (braced Lb = 0 -> Mn = Se*Fy = 0.85 * 50 / 12 = 3.5417 kip-ft -> LRFD phi*Mn = 3.1875 kip-ft)
        // Web Shear (h/t = 5.68/0.0566 = 100.353, kv = 5.34, Aw = 0.32149 in^2):
        //   Vy = 0.6 * 0.32149 * 50 = 9.6446 kips
        //   Fcr = pi^2 * 29500 * 5.34 / (12 * 0.91 * 100.353^2) = 14.139 ksi -> Vcr = 0.32149 * 14.139 = 4.5455 kips
        //   lambda_v = sqrt(9.6446 / 4.5455) = 1.4566 > 1.227 -> Vn = Vcr = 4.5455 kips
        //   LRFD phi_v*Vn = 0.95 * 4.5455 = 4.318 kips; ASD = 4.5455 / 1.60 = 2.841 kips
        var lrfdParams = new AisiS100MemberParameters
        {
            DesignMethod = AisiS100DesignMethod.Lrfd,
            UnbracedLengthX = Length.FromFeet(8.0),
            UnbracedLengthY = Length.FromFeet(4.0),
            UnbracedLengthLb = Length.Zero,
            EffectiveMajorSectionModulus = SectionModulus.FromCubicInches(0.85),
            WebFlatDepth = Length.FromInches(5.68),
            WebThickness = Length.FromInches(0.0566),
        };

        var demands = new AisiS100MemberDemands
        {
            AxialForce = -Force.FromKips(5.0),
            MajorAxisMoment = Moment.FromKipFeet(1.5),
            MajorAxisShear = Force.FromKips(2.0),
        };

        AisiS100DesignResult lrfd = AisiS100MemberChecker.Evaluate(stud, steel, Length.FromFeet(8.0), demands, lrfdParams);

        BenchmarkAssert.WithinPercent(25.11, lrfd.AvailableTensionStrength.ToKips(), TolerancePercent, label: "S100.LRFD.Ta");
        BenchmarkAssert.WithinPercent(14.239, lrfd.AvailableCompressionStrength.ToKips(), TolerancePercent, label: "S100.LRFD.Pa");
        BenchmarkAssert.WithinPercent(3.1875, lrfd.AvailableMajorMomentStrength.ToKipFeet(), TolerancePercent, label: "S100.LRFD.Max");
        BenchmarkAssert.WithinPercent(4.318, lrfd.AvailableShearStrength.ToKips(), TolerancePercent, label: "S100.LRFD.Va");
        BenchmarkAssert.WithinPercent((5.0 / 14.239) + (1.5 / 3.1875), lrfd.AxialMomentInteractionRatio, TolerancePercent, label: "S100.LRFD.H1");
        Assert.True(lrfd.IsPassing);
        Assert.Contains("AISI S100", lrfd.FullTrace.FormatPlainText(), StringComparison.Ordinal);

        AisiS100DesignResult asd = AisiS100MemberChecker.Evaluate(
            stud,
            steel,
            Length.FromFeet(8.0),
            demands,
            lrfdParams with { DesignMethod = AisiS100DesignMethod.Asd });

        BenchmarkAssert.WithinPercent(16.707, asd.AvailableTensionStrength.ToKips(), TolerancePercent, label: "S100.ASD.Ta");
        BenchmarkAssert.WithinPercent(9.306, asd.AvailableCompressionStrength.ToKips(), TolerancePercent, label: "S100.ASD.Pa");
        BenchmarkAssert.WithinPercent(2.841, asd.AvailableShearStrength.ToKips(), TolerancePercent, label: "S100.ASD.Va");
    }

    [Fact]
    public void AisiS100_DirectStrengthMethod_LocalAndDistortionalBuckling_MatchesEquations()
    {
        CrossSection stud = Create600S162_54Stud();
        IsotropicMaterial steel = ColdFormedSteel50Ksi();

        // DSM Compression & Flexure check:
        // Py = 27.90 kips, Pcre = 35.0 kips -> lambda_c = sqrt(27.9/35) = 0.8928 -> Pne = 0.658^(0.8928^2)*27.9 = 19.985 kips
        // Pcrl = 10.0 kips -> lambda_l = sqrt(19.985/10.0) = 1.4137 > 0.776 -> Pnl = (1 - 0.15*(10/19.985)^0.4)*(10/19.985)^0.4*19.985 = 13.431 kips
        // Pcrd = 12.0 kips -> lambda_d = sqrt(27.9/12.0) = 1.5248 > 0.561 -> Pnd = (1 - 0.25*(12/27.9)^0.6)*(12/27.9)^0.6*27.9 = 14.294 kips
        // Governing Pn = 13.431 kips (Local)
        // My = 0.981 * 50 / 12 = 4.0875 kip-ft; Mcre = 15.0 kip-ft (>= 2.78*My) -> Mne = My = 4.0875 kip-ft
        // Mcrd = 2.5 kip-ft -> lambda_d = sqrt(4.0875/2.5) = 1.2787 > 0.673 -> Mnd = (1 - 0.22*(2.5/4.0875)^0.5)*(2.5/4.0875)^0.5*4.0875 = 2.6475 kip-ft
        var dsmParams = new AisiS100MemberParameters
        {
            DesignMethod = AisiS100DesignMethod.Lrfd,
            ElasticGlobalBucklingLoadPcre = Force.FromKips(35.0),
            ElasticLocalBucklingLoadPcrl = Force.FromKips(10.0),
            ElasticDistortionalBucklingLoadPcrd = Force.FromKips(12.0),
            ElasticGlobalBucklingMomentMcre = Moment.FromKipFeet(15.0),
            ElasticDistortionalBucklingMomentMcrd = Moment.FromKipFeet(2.5),
            WebFlatDepth = Length.FromInches(5.68),
            WebThickness = Length.FromInches(0.0566),
        };

        AisiS100DesignResult result = AisiS100MemberChecker.Evaluate(
            stud,
            steel,
            Length.FromFeet(10.0),
            new AisiS100MemberDemands { AxialForce = -Force.FromKips(6.0), MajorAxisMoment = Moment.FromKipFeet(1.0) },
            dsmParams);

        BenchmarkAssert.WithinPercent(13.431, result.NominalCompressionStrength.ToKips(), TolerancePercent, label: "S100.DSM.Pnl");
        Assert.Contains("Local", result.CompressionLimitState, StringComparison.OrdinalIgnoreCase);
        BenchmarkAssert.WithinPercent(2.6475, result.NominalMajorMomentStrength.ToKipFeet(), TolerancePercent, label: "S100.DSM.Mnd");
        Assert.Contains("Distortional", result.MajorFlexureLimitState, StringComparison.OrdinalIgnoreCase);
        Assert.True(result.IsPassing);
    }

    [Fact]
    public void AisiS100_EndToEndEvaluateMemberFromSolvedModel_Succeeds()
    {
        IsotropicMaterial steel = ColdFormedSteel50Ksi();
        CrossSection stud = Create600S162_54Stud();

        var member = new FrameMember("M1", "N1", "N2", steel.Id, stud.Id);
        var lc = new LoadCase("L1", "Uniform", LoadCaseCategory.Live);

        StructuralModel model = new StructuralModel()
            .WithMaterial(steel)
            .WithCrossSection(stud)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromFeet(10.0), Length.Zero, Length.Zero))
            .WithSupport(NodalSupport.Pinned("S1", "N1"))
            .WithSupport(new NodalSupport("S2", "N2", restrainDx: false, restrainDy: true, restrainDz: true, restrainRx: true, restrainRy: false, restrainRz: false))
            .WithMember(member)
            .WithLoadCase(lc)
            .WithMemberDistributedLoad(new MemberDistributedLoad(
                "DL1",
                lc.Id,
                member.Id,
                LoadDirection.GlobalY,
                DistributedLoad.FromKipsPerFoot(-0.15),
                DistributedLoad.FromKipsPerFoot(-0.15)));

        LinearStaticAnalysisResult analysis = LinearStaticSolver.Solve(model);
        Assert.True(analysis.IsSuccess);
        MemberResult res = analysis.LoadCaseResults[lc.Id].MemberResults[member.Id];

        AisiS100DesignResult design = AisiS100MemberChecker.EvaluateMember(
            model,
            member,
            res,
            new AisiS100MemberParameters
            {
                DesignMethod = AisiS100DesignMethod.Lrfd,
                UnbracedLengthLb = Length.Zero,
                WebFlatDepth = Length.FromInches(5.68),
                WebThickness = Length.FromInches(0.0566),
            },
            lc.Id);

        // Mu = 0.15 * 10^2 / 8 = 1.875 kip-ft; phi*Mn = 0.90 * 0.981 * 50 / 12 = 3.67875 kip-ft -> DCR = 0.5097
        BenchmarkAssert.WithinPercent(0.5097, design.GoverningDcr, TolerancePercent, label: "S100.FEA.DCR");
        Assert.True(design.IsPassing);
    }
}
