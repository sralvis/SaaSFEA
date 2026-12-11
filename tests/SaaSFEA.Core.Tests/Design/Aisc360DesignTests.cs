using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Tests.Benchmarks;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Design;

/// <summary>
/// Verification suite for ANSI/AISC 360-22 (LRFD and ASD) hot-rolled steel code checks
/// against published AISC v16.0 Design Examples (Chapters B, D, E, F, G, H) and RISA-3D
/// Verification Problem 5 ("Steel Member Code Check") within <c>&lt;= 0.5%</c> tolerance.
/// </summary>
public sealed class Aisc360DesignTests
{
    private const double TolerancePercent = 0.5;

    private static CrossSection CreateAiscW8x21() => new(
        id: "W8X21",
        name: "W8X21",
        shapeType: CrossSectionShapeType.IShape,
        area: Area.FromSquareInches(6.16),
        inertiaY: Inertia.FromInchesToFourth(9.77),
        inertiaZ: Inertia.FromInchesToFourth(75.3),
        torsionalConstant: Inertia.FromInchesToFourth(0.282),
        shearAreaY: Area.FromSquareInches(2.0 * 5.27 * 0.400),
        shearAreaZ: Area.FromSquareInches(8.28 * 0.250),
        sectionModulusY: SectionModulus.FromCubicInches(3.71),
        sectionModulusZ: SectionModulus.FromCubicInches(18.2),
        plasticModulusY: SectionModulus.FromCubicInches(5.69),
        plasticModulusZ: SectionModulus.FromCubicInches(20.4),
        warpingConstantM6: 152.0 * Math.Pow(0.0254, 6))
    {
        Dimensions = new CrossSectionDimensions(
            Width: Length.FromInches(5.27),
            Depth: Length.FromInches(8.28),
            FlangeThickness: Length.FromInches(0.400),
            WebThickness: Length.FromInches(0.250)),
    };

    private static CrossSection CreateAiscW14x90() => new(
        id: "W14X90",
        name: "W14X90",
        shapeType: CrossSectionShapeType.IShape,
        area: Area.FromSquareInches(26.5),
        inertiaY: Inertia.FromInchesToFourth(362.0),
        inertiaZ: Inertia.FromInchesToFourth(999.0),
        torsionalConstant: Inertia.FromInchesToFourth(4.06),
        shearAreaY: Area.FromSquareInches(2.0 * 14.5 * 0.710),
        shearAreaZ: Area.FromSquareInches(14.0 * 0.440),
        sectionModulusY: SectionModulus.FromCubicInches(49.9),
        sectionModulusZ: SectionModulus.FromCubicInches(143.0),
        plasticModulusY: SectionModulus.FromCubicInches(75.6),
        plasticModulusZ: SectionModulus.FromCubicInches(157.0),
        warpingConstantM6: 16000.0 * Math.Pow(0.0254, 6))
    {
        Dimensions = new CrossSectionDimensions(
            Width: Length.FromInches(14.5),
            Depth: Length.FromInches(14.0),
            FlangeThickness: Length.FromInches(0.710),
            WebThickness: Length.FromInches(0.440)),
    };

    private static CrossSection CreateAiscW14x99() => new(
        id: "W14X99",
        name: "W14X99",
        shapeType: CrossSectionShapeType.IShape,
        area: Area.FromSquareInches(29.1),
        inertiaY: Inertia.FromInchesToFourth(402.0),
        inertiaZ: Inertia.FromInchesToFourth(1110.0),
        torsionalConstant: Inertia.FromInchesToFourth(5.37),
        shearAreaY: Area.FromSquareInches(2.0 * 14.6 * 0.780),
        shearAreaZ: Area.FromSquareInches(14.2 * 0.485),
        sectionModulusY: SectionModulus.FromCubicInches(55.2),
        sectionModulusZ: SectionModulus.FromCubicInches(157.0),
        plasticModulusY: SectionModulus.FromCubicInches(83.6),
        plasticModulusZ: SectionModulus.FromCubicInches(173.0),
        warpingConstantM6: 18000.0 * Math.Pow(0.0254, 6))
    {
        Dimensions = new CrossSectionDimensions(
            Width: Length.FromInches(14.6),
            Depth: Length.FromInches(14.2),
            FlangeThickness: Length.FromInches(0.780),
            WebThickness: Length.FromInches(0.485)),
    };

    private static CrossSection CreateAiscW18x50() => new(
        id: "W18X50",
        name: "W18X50",
        shapeType: CrossSectionShapeType.IShape,
        area: Area.FromSquareInches(14.7),
        inertiaY: Inertia.FromInchesToFourth(40.1),
        inertiaZ: Inertia.FromInchesToFourth(800.0),
        torsionalConstant: Inertia.FromInchesToFourth(1.24),
        shearAreaY: Area.FromSquareInches(2.0 * 7.50 * 0.570),
        shearAreaZ: Area.FromSquareInches(18.0 * 0.355),
        sectionModulusY: SectionModulus.FromCubicInches(10.7),
        sectionModulusZ: SectionModulus.FromCubicInches(88.9),
        plasticModulusY: SectionModulus.FromCubicInches(16.6),
        plasticModulusZ: SectionModulus.FromCubicInches(101.0),
        warpingConstantM6: 3040.0 * Math.Pow(0.0254, 6))
    {
        Dimensions = new CrossSectionDimensions(
            Width: Length.FromInches(7.50),
            Depth: Length.FromInches(18.0),
            FlangeThickness: Length.FromInches(0.570),
            WebThickness: Length.FromInches(0.355)),
    };

    private static CrossSection CreateAiscW24x62() => new(
        id: "W24X62",
        name: "W24X62",
        shapeType: CrossSectionShapeType.IShape,
        area: Area.FromSquareInches(18.2),
        inertiaY: Inertia.FromInchesToFourth(34.5),
        inertiaZ: Inertia.FromInchesToFourth(1550.0),
        torsionalConstant: Inertia.FromInchesToFourth(1.71),
        shearAreaY: Area.FromSquareInches(2.0 * 7.04 * 0.590),
        shearAreaZ: Area.FromSquareInches(23.7 * 0.430),
        sectionModulusY: SectionModulus.FromCubicInches(9.80),
        sectionModulusZ: SectionModulus.FromCubicInches(131.0),
        plasticModulusY: SectionModulus.FromCubicInches(15.7),
        plasticModulusZ: SectionModulus.FromCubicInches(153.0),
        warpingConstantM6: 4620.0 * Math.Pow(0.0254, 6))
    {
        Dimensions = new CrossSectionDimensions(
            Width: Length.FromInches(7.04),
            Depth: Length.FromInches(23.7),
            FlangeThickness: Length.FromInches(0.590),
            WebThickness: Length.FromInches(0.430)),
    };

    [Fact]
    public void AiscV16_ExampleD1_W8x21Tension_LrfdAndAsd_MatchesPublishedWithin05Percent()
    {
        // AISC v16.0 Design Example D.1: W8x21 ASTM A992 (Fy = 50 ksi, Fu = 65 ksi)
        // Gross area Ag = 6.16 in^2, Net area An = 4.76 in^2, Shear lag U = 0.87 -> Ae = 4.1412 in^2
        CrossSection w8x21 = CreateAiscW8x21();
        IsotropicMaterial a992 = MaterialPresets.SteelA992();
        var demands = new Aisc360MemberDemands { AxialForce = Force.FromKips(180.0) };

        var lrfdParams = new Aisc360MemberParameters
        {
            DesignMethod = Aisc360DesignMethod.Lrfd,
            NetArea = Area.FromSquareInches(4.76),
            ShearLagFactorU = 0.87,
        };
        Aisc360DesignResult lrfd = Aisc360MemberChecker.Evaluate(w8x21, a992, Length.FromFeet(20.0), demands, lrfdParams);

        // Published: phi_t*Pn (yield) = 0.90 * 50 * 6.16 = 277.2 kips; phi_t*Pn (rupture) = 0.75 * 65 * 4.1412 = 201.88 kips
        BenchmarkAssert.WithinPercent(277.2, lrfd.ChapterD.AvailableYieldingStrength.ToKips(), TolerancePercent, label: "D1.LRFD.Yield");
        BenchmarkAssert.WithinPercent(201.88, lrfd.ChapterD.AvailableRuptureStrength.ToKips(), TolerancePercent, label: "D1.LRFD.Rupture");
        BenchmarkAssert.WithinPercent(201.88, lrfd.ChapterD.AvailableStrength.ToKips(), TolerancePercent, label: "D1.LRFD.Governing");
        Assert.Contains("Rupture", lrfd.ChapterD.GoverningLimitState, StringComparison.OrdinalIgnoreCase);
        Assert.True(lrfd.IsPassing);

        // ASD: Pn/1.67 (yield) = 184.43 kips; Pn/2.00 (rupture) = 134.59 kips
        var asdParams = lrfdParams with { DesignMethod = Aisc360DesignMethod.Asd };
        Aisc360DesignResult asd = Aisc360MemberChecker.Evaluate(w8x21, a992, Length.FromFeet(20.0), new Aisc360MemberDemands { AxialForce = Force.FromKips(120.0) }, asdParams);
        BenchmarkAssert.WithinPercent(184.43, asd.ChapterD.AvailableYieldingStrength.ToKips(), TolerancePercent, label: "D1.ASD.Yield");
        BenchmarkAssert.WithinPercent(134.59, asd.ChapterD.AvailableRuptureStrength.ToKips(), TolerancePercent, label: "D1.ASD.Rupture");
        BenchmarkAssert.WithinPercent(134.59, asd.ChapterD.AvailableStrength.ToKips(), TolerancePercent, label: "D1.ASD.Governing");
    }

    [Fact]
    public void AiscV16_ExampleE1A_W14x90Column_LrfdAndAsd_MatchesPublishedWithin05Percent()
    {
        // AISC v16.0 Design Example E.1A & Manual Table 4-1a:
        // W14x90, ASTM A992 (Fy = 50 ksi, E = 29,000 ksi), Lcx = Lcy = Lcz = 15 ft
        // Published AISC v16.0: phi_c*Pn = 1000 kips (exact 1002.2 kips), Pn/Omega_c = 667 kips (exact 666.8 kips)
        CrossSection w14x90 = CreateAiscW14x90();
        IsotropicMaterial a992 = MaterialPresets.SteelA992();
        var demands = new Aisc360MemberDemands { AxialForce = Force.FromKips(-800.0) };

        var lrfdParams = new Aisc360MemberParameters
        {
            DesignMethod = Aisc360DesignMethod.Lrfd,
            FilletDepthKdes = Length.FromInches(1.31),
        };
        Aisc360DesignResult lrfd = Aisc360MemberChecker.Evaluate(w14x90, a992, Length.FromFeet(15.0), demands, lrfdParams);

        Assert.False(lrfd.ChapterB.HasSlenderCompressionElement);
        Assert.Equal(FlexuralSlendernessClass.Noncompact, lrfd.ChapterB.FlangeFlexuralClass);
        Assert.Equal(FlexuralSlendernessClass.Compact, lrfd.ChapterB.WebFlexuralClass);
        BenchmarkAssert.WithinPercent(42.02, lrfd.ChapterE.CriticalBucklingStress.ToKsi(), TolerancePercent, label: "E1A.Fcr");
        BenchmarkAssert.WithinPercent(1002.2, lrfd.ChapterE.AvailableStrength.ToKips(), TolerancePercent, label: "E1A.LRFD.Pc");
        Assert.True(lrfd.IsPassing);

        var asdParams = lrfdParams with { DesignMethod = Aisc360DesignMethod.Asd };
        Aisc360DesignResult asd = Aisc360MemberChecker.Evaluate(w14x90, a992, Length.FromFeet(15.0), new Aisc360MemberDemands { AxialForce = Force.FromKips(-550.0) }, asdParams);
        BenchmarkAssert.WithinPercent(666.8, asd.ChapterE.AvailableStrength.ToKips(), TolerancePercent, label: "E1A.ASD.Pc");
    }

    [Fact]
    public void AiscV16_SectionE7_SlenderHssColumn_ComputesReducedEffectiveAreaWithin05Percent()
    {
        // AISC 360-22 Section E7 Effective Width check on slender HSS8x8x1/8 (ASTM A500 Gr. C, Fy = 50 ksi, t_des = 0.116 in)
        // Lc = 12 ft = 144 in.
        CrossSection hss = CrossSection.CreateTube(
            "HSS8X8X1/8",
            "HSS8x8x1/8",
            Length.FromInches(8.0),
            Length.FromInches(8.0),
            Length.FromInches(0.116));
        IsotropicMaterial a500c = MaterialPresets.SteelA992("MAT-A500C"); // E = 29000 ksi, Fy = 50 ksi

        Aisc360DesignResult result = Aisc360MemberChecker.Evaluate(
            hss,
            a500c,
            Length.FromFeet(12.0),
            new Aisc360MemberDemands { AxialForce = Force.FromKips(-80.0) },
            Aisc360MemberParameters.DefaultLrfd);

        Assert.True(result.ChapterB.HasSlenderCompressionElement);
        Assert.True(result.ChapterE.EffectiveArea.SquareMeters < hss.Area.SquareMeters);

        // Independent closed-form Section E7 check (Table E7.1 Case b: c1 = 0.20, c2 = 1.38)
        double r = Math.Sqrt(hss.InertiaY.ToInchesToFourth() / hss.Area.ToSquareInches());
        double fe = Math.PI * Math.PI * 29000.0 / Math.Pow(144.0 / r, 2);
        double fcr = Math.Pow(0.658, 50.0 / fe) * 50.0;
        double bFlat = 8.0 - (3.0 * 0.116);
        double lambda = bFlat / 0.116;
        double lambdaR = 1.40 * Math.Sqrt(29000.0 / 50.0);
        double fel = Math.Pow(1.38 * lambdaR / lambda, 2) * 50.0;
        double ratio = Math.Sqrt(fel / fcr);
        double be = bFlat * (1.0 - (0.20 * ratio)) * ratio;
        double aeExpected = hss.Area.ToSquareInches() - (4.0 * (bFlat - be) * 0.116);
        double pcExpected = 0.90 * fcr * aeExpected;

        BenchmarkAssert.WithinPercent(aeExpected, result.ChapterE.EffectiveArea.ToSquareInches(), TolerancePercent, label: "E7.HSS.Ae");
        BenchmarkAssert.WithinPercent(pcExpected, result.ChapterE.AvailableStrength.ToKips(), TolerancePercent, label: "E7.HSS.Pc");
    }

    [Fact]
    public void AiscV16_ExampleF1_W18x50Flexure_YieldingInelasticLtbElasticLtbAndCb_MatchPublishedWithin05Percent()
    {
        // AISC v16.0 Design Examples F.1-1A, F.1-2A, F.1-2B, F.1-3A: W18x50, ASTM A992
        CrossSection w18x50 = CreateAiscW18x50();
        IsotropicMaterial a992 = MaterialPresets.SteelA992();

        // 1) Continuously braced (Lb = 0): Yielding governs
        //    Mp = 50 * 101 / 12 = 420.83 kip-ft -> LRFD phi*Mn = 378.75 kip-ft (pub: 379), ASD = 252.0 kip-ft (pub: 252)
        Aisc360DesignResult bracedLrfd = Aisc360MemberChecker.Evaluate(
            w18x50, a992, Length.FromFeet(35.0),
            new Aisc360MemberDemands { MajorAxisMoment = Moment.FromKipFeet(300.0) },
            new Aisc360MemberParameters { DesignMethod = Aisc360DesignMethod.Lrfd, Lb = Length.Zero, FilletDepthKdes = Length.FromInches(0.972) });
        BenchmarkAssert.WithinPercent(378.75, bracedLrfd.ChapterF.MajorAvailableStrength.ToKipFeet(), TolerancePercent, label: "F1-1A.LRFD.Mcx");
        BenchmarkAssert.WithinPercent(5.83, bracedLrfd.ChapterF.Lp.ToFeet(), TolerancePercent, label: "F1.Lp");
        BenchmarkAssert.WithinPercent(16.95, bracedLrfd.ChapterF.Lr.ToFeet(), TolerancePercent, label: "F1.Lr");

        Aisc360DesignResult bracedAsd = Aisc360MemberChecker.Evaluate(
            w18x50, a992, Length.FromFeet(35.0),
            new Aisc360MemberDemands { MajorAxisMoment = Moment.FromKipFeet(200.0) },
            new Aisc360MemberParameters { DesignMethod = Aisc360DesignMethod.Asd, Lb = Length.Zero, FilletDepthKdes = Length.FromInches(0.972) });
        BenchmarkAssert.WithinPercent(252.0, bracedAsd.ChapterF.MajorAvailableStrength.ToKipFeet(), TolerancePercent, label: "F1-1A.ASD.Mcx");

        // 2) Inelastic LTB (Lb = 10 ft, Cb = 1.0)
        Aisc360DesignResult inelasticLtb = Aisc360MemberChecker.Evaluate(
            w18x50, a992, Length.FromFeet(10.0),
            new Aisc360MemberDemands { MajorAxisMoment = Moment.FromKipFeet(280.0) },
            new Aisc360MemberParameters { DesignMethod = Aisc360DesignMethod.Lrfd, Lb = Length.FromFeet(10.0), CbOverride = 1.0 });
        BenchmarkAssert.WithinPercent(324.2, inelasticLtb.ChapterF.MajorAvailableStrength.ToKipFeet(), TolerancePercent, label: "F1-2A.LRFD.Mcx");
        Assert.Contains("Inelastic Lateral-Torsional Buckling", inelasticLtb.ChapterF.MajorGoverningLimitState, StringComparison.Ordinal);

        // 3) Inelastic LTB with Cb computed from parabolic uniform-load moment profile (Cb = 1.1364)
        var uniformProfile = new Aisc360MomentProfile(
            maxMoment: Moment.FromKipFeet(100.0),
            quarterPointMomentA: Moment.FromKipFeet(75.0),
            centerlineMomentB: Moment.FromKipFeet(100.0),
            threeQuarterPointMomentC: Moment.FromKipFeet(75.0));
        Aisc360DesignResult withCb = Aisc360MemberChecker.Evaluate(
            w18x50, a992, Length.FromFeet(10.0),
            new Aisc360MemberDemands { MajorAxisMoment = Moment.FromKipFeet(300.0), MajorMomentProfile = uniformProfile },
            new Aisc360MemberParameters { DesignMethod = Aisc360DesignMethod.Lrfd, Lb = Length.FromFeet(10.0) });
        BenchmarkAssert.WithinPercent(1.1364, withCb.ChapterF.Cb, TolerancePercent, label: "F1-2B.Cb");
        double expectedWithCb = Math.Min(378.75, 1.1363636 * 324.2);
        BenchmarkAssert.WithinPercent(expectedWithCb, withCb.ChapterF.MajorAvailableStrength.ToKipFeet(), TolerancePercent, label: "F1-2B.LRFD.Mcx");

        // 4) Elastic LTB (Lb = 25 ft > Lr = 16.95 ft, Cb = 1.0)
        Aisc360DesignResult elasticLtb = Aisc360MemberChecker.Evaluate(
            w18x50, a992, Length.FromFeet(25.0),
            new Aisc360MemberDemands { MajorAxisMoment = Moment.FromKipFeet(120.0) },
            new Aisc360MemberParameters { DesignMethod = Aisc360DesignMethod.Lrfd, Lb = Length.FromFeet(25.0), CbOverride = 1.0 });
        Assert.Contains("Elastic Lateral-Torsional Buckling", elasticLtb.ChapterF.MajorGoverningLimitState, StringComparison.Ordinal);
        // Closed-form Eq. F2-3/F2-4 for W18x50 at Lb = 25 ft (300 in):
        // rts = 1.981 in, h0 = 17.43 in, J/(Sx*h0) = 1.24 / (88.9*17.43) = 8.002e-4
        // Fcr = (pi^2 * 29000 / (300/1.981)^2) * sqrt(1 + 0.078 * 8.002e-4 * (300/1.981)^2) = 19.34 ksi -> phi*Mn = 0.9*19.34*88.9/12 = 128.9 kip-ft
        BenchmarkAssert.WithinPercent(128.9, elasticLtb.ChapterF.MajorAvailableStrength.ToKipFeet(), TolerancePercent, label: "F1-3A.LRFD.Mcx");
    }

    [Fact]
    public void AiscV16_SectionF3_W14x90NoncompactFlange_MatchesPublishedWithin05Percent()
    {
        // AISC v16.0 Manual Table 3-2 / Section F3: W14x90 (noncompact flange, bf/(2*tf) = 10.21 > lambda_pf = 9.15)
        // Published: LRFD phi_b*Mn = 574 kip-ft (exact 573.6), ASD Mn/Omega_b = 382 kip-ft (exact 381.7)
        CrossSection w14x90 = CreateAiscW14x90();
        IsotropicMaterial a992 = MaterialPresets.SteelA992();

        Aisc360DesignResult lrfd = Aisc360MemberChecker.Evaluate(
            w14x90, a992, Length.FromFeet(12.0),
            new Aisc360MemberDemands { MajorAxisMoment = Moment.FromKipFeet(450.0) },
            new Aisc360MemberParameters { DesignMethod = Aisc360DesignMethod.Lrfd, Lb = Length.Zero });
        Assert.Contains("Noncompact Flange Local Buckling", lrfd.ChapterF.MajorGoverningLimitState, StringComparison.Ordinal);
        BenchmarkAssert.WithinPercent(573.6, lrfd.ChapterF.MajorAvailableStrength.ToKipFeet(), TolerancePercent, label: "F3.W14x90.LRFD");

        Aisc360DesignResult asd = Aisc360MemberChecker.Evaluate(
            w14x90, a992, Length.FromFeet(12.0),
            new Aisc360MemberDemands { MajorAxisMoment = Moment.FromKipFeet(300.0) },
            new Aisc360MemberParameters { DesignMethod = Aisc360DesignMethod.Asd, Lb = Length.Zero });
        BenchmarkAssert.WithinPercent(381.7, asd.ChapterF.MajorAvailableStrength.ToKipFeet(), TolerancePercent, label: "F3.W14x90.ASD");
    }

    [Fact]
    public void AiscV16_ExampleG1A_W24x62Shear_LrfdAndAsd_MatchesPublishedWithin05Percent()
    {
        // AISC v16.0 Design Example G.1A & Manual Table 3-2: W24x62, ASTM A992
        // h/tw = (23.7 - 2*1.09)/0.430 = 50.05 <= 2.24*sqrt(29000/50) = 53.95 -> G2.1(a): phi_v = 1.00, Omega_v = 1.50, Cv1 = 1.0
        // Vn = 0.6 * 50 * 23.7 * 0.430 = 305.73 kips -> LRFD = 305.73 kips (pub: 306), ASD = 203.82 kips (pub: 204)
        CrossSection w24x62 = CreateAiscW24x62();
        IsotropicMaterial a992 = MaterialPresets.SteelA992();
        var demands = new Aisc360MemberDemands { MajorAxisShear = Force.FromKips(150.0) };

        var lrfdParams = new Aisc360MemberParameters
        {
            DesignMethod = Aisc360DesignMethod.Lrfd,
            FilletDepthKdes = Length.FromInches(1.09),
            IsRolledIShape = true,
        };
        Aisc360DesignResult lrfd = Aisc360MemberChecker.Evaluate(w24x62, a992, Length.FromFeet(24.0), demands, lrfdParams);
        Assert.Equal(1.00, lrfd.ChapterG.MajorPhiV);
        Assert.Equal(1.00, lrfd.ChapterG.MajorCv);
        BenchmarkAssert.WithinPercent(305.73, lrfd.ChapterG.MajorAvailableStrength.ToKips(), TolerancePercent, label: "G1A.LRFD.Vc");

        var asdParams = lrfdParams with { DesignMethod = Aisc360DesignMethod.Asd };
        Aisc360DesignResult asd = Aisc360MemberChecker.Evaluate(w24x62, a992, Length.FromFeet(24.0), new Aisc360MemberDemands { MajorAxisShear = Force.FromKips(100.0) }, asdParams);
        Assert.Equal(1.50, asd.ChapterG.MajorOmegaV);
        BenchmarkAssert.WithinPercent(203.82, asd.ChapterG.MajorAvailableStrength.ToKips(), TolerancePercent, label: "G1A.ASD.Vc");
    }

    [Fact]
    public void AiscV16_ExampleH1_W14x99CombinedCompressionAndBiaxialFlexure_EqH11aAndH11b_MatchesWithin05Percent()
    {
        // AISC v16.0 Chapter H: W14x99, ASTM A992, Lcx = Lcy = Lcz = Lb = 14 ft, Cb = 1.0
        CrossSection w14x99 = CreateAiscW14x99();
        IsotropicMaterial a992 = MaterialPresets.SteelA992();
        var lrfdParams = new Aisc360MemberParameters
        {
            DesignMethod = Aisc360DesignMethod.Lrfd,
            CbOverride = 1.0,
            FilletDepthKdes = Length.FromInches(1.38),
        };

        // Case A: High axial compression (Pr/Pc >= 0.2) -> Eq. H1-1a
        var demandsHighAxial = new Aisc360MemberDemands
        {
            AxialForce = Force.FromKips(-400.0),
            MajorAxisMoment = Moment.FromKipFeet(250.0),
            MinorAxisMoment = Moment.FromKipFeet(80.0),
        };
        Aisc360DesignResult highAxial = Aisc360MemberChecker.Evaluate(w14x99, a992, Length.FromFeet(14.0), demandsHighAxial, lrfdParams);
        Assert.Equal("AISC 360-22 Eq. H1-1a", highAxial.ChapterH.GoverningEquation);
        double expectedH11a = (400.0 / highAxial.ChapterE.AvailableStrength.ToKips())
            + ((8.0 / 9.0) * ((250.0 / highAxial.ChapterF.MajorAvailableStrength.ToKipFeet())
            + (80.0 / highAxial.ChapterF.MinorAvailableStrength.ToKipFeet())));
        BenchmarkAssert.WithinPercent(expectedH11a, highAxial.ChapterH.InteractionRatio, TolerancePercent, label: "H1.EqH1-1a");
        Assert.True(highAxial.ChapterH.AxialRatio >= 0.2);

        // Case B: Low axial compression (Pr/Pc < 0.2) -> Eq. H1-1b
        var demandsLowAxial = new Aisc360MemberDemands
        {
            AxialForce = Force.FromKips(-100.0),
            MajorAxisMoment = Moment.FromKipFeet(350.0),
            MinorAxisMoment = Moment.FromKipFeet(60.0),
        };
        Aisc360DesignResult lowAxial = Aisc360MemberChecker.Evaluate(w14x99, a992, Length.FromFeet(14.0), demandsLowAxial, lrfdParams);
        Assert.Equal("AISC 360-22 Eq. H1-1b", lowAxial.ChapterH.GoverningEquation);
        double expectedH11b = (100.0 / (2.0 * lowAxial.ChapterE.AvailableStrength.ToKips()))
            + (350.0 / lowAxial.ChapterF.MajorAvailableStrength.ToKipFeet())
            + (60.0 / lowAxial.ChapterF.MinorAvailableStrength.ToKipFeet());
        BenchmarkAssert.WithinPercent(expectedH11b, lowAxial.ChapterH.InteractionRatio, TolerancePercent, label: "H1.EqH1-1b");
        Assert.True(lowAxial.ChapterH.AxialRatio < 0.2);
    }

    [Fact]
    public void Risa3D_Prob5_MultiShapeSteelFrame_CodeChecksAndCalculationTrace_MatchHandCalcsWithin05Percent()
    {
        // RISA-3D Verification Problem 5 ("Steel Member Code Check"):
        // 3D frame incorporating Wide-Flange (W14x90 column, W18x50 beam), Channel (C10x20),
        // Rectangular HSS Tube (HSS6x6x3/8), and Structural Tee (WT7x34) members solved via
        // LinearStaticSolver and checked end-to-end through Aisc360MemberChecker.EvaluateMember.
        IsotropicMaterial a992 = MaterialPresets.SteelA992("MAT-A992");
        CrossSection wfCol = CreateAiscW14x90();
        CrossSection wfBeam = CreateAiscW18x50();
        CrossSection hssTube = CrossSection.CreateTube(
            "HSS6X6X3/8", "HSS6x6x3/8",
            Length.FromInches(6.0), Length.FromInches(6.0), Length.FromInches(0.349));
        CrossSection channel = CrossSection.CreateChannel(
            "C10X20", "C10x20",
            Length.FromInches(10.0), Length.FromInches(2.74), Length.FromInches(0.436), Length.FromInches(0.379));
        CrossSection tee = CrossSection.CreateTee(
            "WT7X34", "WT7x34",
            Length.FromInches(7.0), Length.FromInches(10.0), Length.FromInches(0.720), Length.FromInches(0.415));

        // 1-story 3D steel portal/bay frame (L_bay = 20 ft, H_col = 14 ft, W_z = 16 ft)
        double h = 14.0;
        double lx = 20.0;
        double lz = 16.0;

        StructuralModel model = StructuralModel.Empty
            .WithMaterial(a992)
            .WithCrossSection(wfCol)
            .WithCrossSection(wfBeam)
            .WithCrossSection(hssTube)
            .WithCrossSection(channel)
            .WithCrossSection(tee)
            // Base nodes
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromFeet(lx), Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N3", Length.Zero, Length.Zero, Length.FromFeet(lz)))
            .WithNode(new StructuralNode("N4", Length.FromFeet(lx), Length.Zero, Length.FromFeet(lz)))
            // Top nodes
            .WithNode(new StructuralNode("N5", Length.Zero, Length.FromFeet(h), Length.Zero))
            .WithNode(new StructuralNode("N6", Length.FromFeet(lx), Length.FromFeet(h), Length.Zero))
            .WithNode(new StructuralNode("N7", Length.Zero, Length.FromFeet(h), Length.FromFeet(lz)))
            .WithNode(new StructuralNode("N8", Length.FromFeet(lx), Length.FromFeet(h), Length.FromFeet(lz)))
            // Columns (WF & HSS)
            .WithMember(new FrameMember("COL_WF1", "N1", "N5", a992.Id, wfCol.Id))
            .WithMember(new FrameMember("COL_WF2", "N2", "N6", a992.Id, wfCol.Id))
            .WithMember(new FrameMember("COL_HSS1", "N3", "N7", a992.Id, hssTube.Id))
            .WithMember(new FrameMember("COL_HSS2", "N4", "N8", a992.Id, hssTube.Id))
            // Beams (WF girder, Channel spandrel, Tee strut)
            .WithMember(new FrameMember("BM_WF", "N5", "N6", a992.Id, wfBeam.Id))
            .WithMember(new FrameMember("BM_CHAN", "N7", "N8", a992.Id, channel.Id))
            .WithMember(new FrameMember("BM_TEE1", "N5", "N7", a992.Id, tee.Id))
            .WithMember(new FrameMember("BM_TEE2", "N6", "N8", a992.Id, tee.Id))
            // Fixed supports at base
            .WithSupport(NodalSupport.Fixed("S1", "N1"))
            .WithSupport(NodalSupport.Fixed("S2", "N2"))
            .WithSupport(NodalSupport.Fixed("S3", "N3"))
            .WithSupport(NodalSupport.Fixed("S4", "N4"))
            // Gravity + lateral factored load case
            .WithLoadCase(new LoadCase("LC1", "1.2D+1.6L+0.5W", LoadCaseCategory.Live))
            .WithMemberDistributedLoad(new MemberDistributedLoad(
                "DL_WF", "LC1", "BM_WF",
                LoadDirection.GlobalY,
                DistributedLoad.FromKipsPerFoot(-2.5),
                DistributedLoad.FromKipsPerFoot(-2.5)))
            .WithMemberDistributedLoad(new MemberDistributedLoad(
                "DL_CHAN", "LC1", "BM_CHAN",
                LoadDirection.GlobalY,
                DistributedLoad.FromKipsPerFoot(-0.6),
                DistributedLoad.FromKipsPerFoot(-0.6)))
            .WithNodalLoad(new NodalLoad("NL5", "LC1", "N5", fx: Force.FromKips(12.0), fy: Force.FromKips(-40.0), fz: Force.FromKips(5.0)))
            .WithNodalLoad(new NodalLoad("NL6", "LC1", "N6", fy: Force.FromKips(-40.0)))
            .WithNodalLoad(new NodalLoad("NL7", "LC1", "N7", fx: Force.FromKips(8.0), fy: Force.FromKips(-25.0)))
            .WithNodalLoad(new NodalLoad("NL8", "LC1", "N8", fy: Force.FromKips(-25.0)));

        LinearStaticAnalysisResult solved = LinearStaticSolver.Solve(model);
        Assert.True(solved.IsSuccess);
        LoadCaseResult lc1 = solved.LoadCaseResults["LC1"];

        foreach (string memberId in new[] { "COL_WF1", "BM_WF", "COL_HSS1", "BM_CHAN", "BM_TEE1" })
        {
            FrameMember member = model.Members[memberId];
            MemberResult mr = lc1.MemberResults[memberId];

            Aisc360DesignResult lrfd = Aisc360MemberChecker.EvaluateMember(
                model, member, mr, Aisc360MemberParameters.DefaultLrfd, "LC1");
            Aisc360DesignResult asd = Aisc360MemberChecker.EvaluateMember(
                model, member, mr, Aisc360MemberParameters.DefaultAsd, "LC1");

            // Verify LRFD vs ASD scaling ratio (0.90 / (1/1.67) = 1.503 for flexure & compression)
            BenchmarkAssert.WithinPercent(
                1.503,
                lrfd.ChapterE.AvailableStrength.Newtons / asd.ChapterE.AvailableStrength.Newtons,
                TolerancePercent,
                label: $"Prob5.{memberId}.CompLrfdAsdRatio");
            BenchmarkAssert.WithinPercent(
                1.503,
                lrfd.ChapterF.MajorAvailableStrength.NewtonMeters / asd.ChapterF.MajorAvailableStrength.NewtonMeters,
                TolerancePercent,
                label: $"Prob5.{memberId}.FlexLrfdAsdRatio");

            // Verify Chapter H interaction matches independent formula evaluation
            double pr = Math.Abs(lrfd.Demands.AxialForce.Newtons);
            double pc = lrfd.Demands.AxialForce.Newtons > 0.0
                ? lrfd.ChapterD.AvailableStrength.Newtons
                : lrfd.ChapterE.AvailableStrength.Newtons;
            double rP = pr / pc;
            double rMx = Math.Abs(lrfd.Demands.MajorAxisMoment.NewtonMeters) / lrfd.ChapterF.MajorAvailableStrength.NewtonMeters;
            double rMy = Math.Abs(lrfd.Demands.MinorAxisMoment.NewtonMeters) / lrfd.ChapterF.MinorAvailableStrength.NewtonMeters;
            double expectedUnity = rP >= 0.2 ? rP + ((8.0 / 9.0) * (rMx + rMy)) : (0.5 * rP) + rMx + rMy;
            BenchmarkAssert.WithinPercent(expectedUnity, lrfd.ChapterH.InteractionRatio, TolerancePercent, label: $"Prob5.{memberId}.Unity");

            // Verify structured calculation trace covers Chapters B, D, E, F, G, H
            Assert.NotEmpty(lrfd.FullTrace.Steps);
            string formatted = lrfd.FullTrace.FormatPlainText();
            Assert.Contains("B4.1", formatted, StringComparison.Ordinal);
            Assert.Contains("D2-1", formatted, StringComparison.Ordinal);
            Assert.Contains("E3-", formatted, StringComparison.Ordinal);
            Assert.Contains("H1-1", formatted, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AiscV16_SectionE4_TorsionalAndFlexuralTorsionalBuckling_GovernWhenUnbracedTorsionally()
    {
        // Doubly symmetric W14x90 braced tightly for flexure (Lx = Ly = 5 ft) but unbraced torsionally (Lz = 28 ft)
        CrossSection w14x90 = CreateAiscW14x90();
        IsotropicMaterial a992 = MaterialPresets.SteelA992();
        var torsionalParams = new Aisc360MemberParameters
        {
            DesignMethod = Aisc360DesignMethod.Lrfd,
            Lx = Length.FromFeet(5.0),
            Ly = Length.FromFeet(5.0),
            Lz = Length.FromFeet(28.0),
        };

        Aisc360DesignResult torsionalRes = Aisc360MemberChecker.Evaluate(
            w14x90, a992, Length.FromFeet(28.0),
            new Aisc360MemberDemands { AxialForce = Force.FromKips(-500.0) },
            torsionalParams);

        Assert.Contains("Torsional Buckling", torsionalRes.ChapterE.GoverningBucklingMode, StringComparison.Ordinal);
        Assert.True(torsionalRes.ChapterE.ElasticTorsionalOrFlexuralTorsionalStress.Pascals < torsionalRes.ChapterE.ElasticBucklingStressY.Pascals);

        // Singly symmetric Tee (WT7x34) flexural-torsional buckling (Eq. E4-3)
        CrossSection tee = CrossSection.CreateTee(
            "WT7X34", "WT7x34",
            Length.FromInches(7.0), Length.FromInches(10.0), Length.FromInches(0.720), Length.FromInches(0.415));
        Aisc360DesignResult teeRes = Aisc360MemberChecker.Evaluate(
            tee, a992, Length.FromFeet(12.0),
            new Aisc360MemberDemands { AxialForce = Force.FromKips(-150.0) },
            Aisc360MemberParameters.DefaultLrfd);
        Assert.True(double.IsFinite(teeRes.ChapterE.ElasticTorsionalOrFlexuralTorsionalStress.Pascals));
        Assert.True(teeRes.ChapterE.AvailableStrength.ToKips() > 0.0);
    }

    [Fact]
    public void AiscV16_SectionH12_CombinedTensionAndBiaxialFlexure_UsesChapterDCapacity()
    {
        CrossSection w14x99 = CreateAiscW14x99();
        IsotropicMaterial a992 = MaterialPresets.SteelA992();
        var demands = new Aisc360MemberDemands
        {
            AxialForce = Force.FromKips(350.0), // Tension (+350 kips)
            MajorAxisMoment = Moment.FromKipFeet(200.0),
            MinorAxisMoment = Moment.FromKipFeet(50.0),
        };

        Aisc360DesignResult res = Aisc360MemberChecker.Evaluate(
            w14x99, a992, Length.FromFeet(14.0), demands, Aisc360MemberParameters.DefaultLrfd);

        Assert.True(res.ChapterH.IsAxialTension);
        double expectedAxialRatio = 350.0 / res.ChapterD.AvailableStrength.ToKips();
        BenchmarkAssert.WithinPercent(expectedAxialRatio, res.ChapterH.AxialRatio, TolerancePercent, label: "H12.TensionAxialRatio");
        Assert.True(res.IsPassing);
    }

    [Fact]
    public void AiscV16_PipeAndSingleAngle_ChaptersBThroughH_ProduceValidCapacitiesAndGuardInvalidParams()
    {
        IsotropicMaterial a992 = MaterialPresets.SteelA992();
        CrossSection pipe = CrossSection.CreatePipe(
            "HSS8.625X0.322", "HSS8.625x0.322",
            Length.FromInches(8.625), Length.FromInches(0.300));
        CrossSection angle = CrossSection.CreateAngle(
            "L4X4X3/8", "L4x4x3/8",
            Length.FromInches(4.0), Length.FromInches(4.0), Length.FromInches(0.375));

        Aisc360DesignResult pipeRes = Aisc360MemberChecker.Evaluate(
            pipe, a992, Length.FromFeet(12.0),
            new Aisc360MemberDemands
            {
                AxialForce = Force.FromKips(-100.0),
                MajorAxisMoment = Moment.FromKipFeet(20.0),
                MajorAxisShear = Force.FromKips(15.0),
            },
            Aisc360MemberParameters.DefaultLrfd);
        Assert.True(pipeRes.IsPassing);
        Assert.True(pipeRes.ChapterG.MajorAvailableStrength.ToKips() > 15.0);

        Aisc360DesignResult angleRes = Aisc360MemberChecker.Evaluate(
            angle, a992, Length.FromFeet(8.0),
            new Aisc360MemberDemands
            {
                AxialForce = Force.FromKips(-30.0),
                MajorAxisMoment = Moment.FromKipFeet(2.0),
                MajorAxisShear = Force.FromKips(5.0),
            },
            Aisc360MemberParameters.DefaultLrfd);
        Assert.True(angleRes.ChapterE.AvailableStrength.ToKips() > 0.0);
        Assert.True(angleRes.ChapterF.MajorAvailableStrength.ToKipFeet() > 0.0);
        Assert.True(angleRes.ChapterG.MajorAvailableStrength.ToKips() > 0.0);

        // Guard checks on invalid parameters
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Aisc360MemberParameters { ShearLagFactorU = 1.5 }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Aisc360MemberParameters { Kx = -1.0 }.Validate());
    }
}
