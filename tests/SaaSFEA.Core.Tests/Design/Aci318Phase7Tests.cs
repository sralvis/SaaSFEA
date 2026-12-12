using SaaSFEA.Core.Design.Aci318;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Tests.Benchmarks;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Tests.Design;

/// <summary>
/// Verification suite for Phase 7 ACI 318-19 automated rebar catalog and beam flexural sizing
/// verified against ACI SP-17 Design Handbook and PCA Notes worked examples within 0.5% tolerance.
/// </summary>
public sealed class Aci318Phase7Tests
{
    private const double TolerancePercent = 0.5;

    private static IsotropicMaterial Concrete4000Psi() => MaterialPresets.Concrete4000Psi();

    private static IsotropicMaterial Concrete6000Psi() => MaterialPresets.Concrete4000Psi() with
    {
        CompressiveStrength = Stress.FromPsi(6000.0),
    };

    [Fact]
    public void Aci318RebarCatalog_AstmA615A706SizesNo3ThroughNo18_MatchPublishedProperties()
    {
        Assert.Equal(11, Aci318RebarCatalog.All.Count);
        Assert.Equal("#3", Aci318RebarCatalog.All[0].Designation);
        Assert.Equal("#18", Aci318RebarCatalog.All[^1].Designation);

        // Spot-check key ASTM A615 / A706 standard bar sizes
        var expected = new (int Number, double DiameterIn, double AreaIn2, double WeightLbPerFt)[]
        {
            (3, 0.375, 0.11, 0.376),
            (4, 0.500, 0.20, 0.668),
            (5, 0.625, 0.31, 1.043),
            (6, 0.750, 0.44, 1.502),
            (7, 0.875, 0.60, 2.044),
            (8, 1.000, 0.79, 2.670),
            (9, 1.128, 1.00, 3.400),
            (10, 1.270, 1.27, 4.303),
            (11, 1.410, 1.56, 5.313),
            (14, 1.693, 2.25, 7.650),
            (18, 2.257, 4.00, 13.600),
        };

        foreach ((int number, double dIn, double aIn2, double wLbFt) in expected)
        {
            Aci318RebarSize byNum = Aci318RebarCatalog.GetByNumber(number);
            Aci318RebarSize byDes = Aci318RebarCatalog.GetByDesignation($"#{number}");
            Assert.Same(byNum, byDes);
            BenchmarkAssert.WithinPercent(dIn, byNum.Diameter.ToInches(), 0.05, label: $"Rebar#{number}.d_b");
            BenchmarkAssert.WithinPercent(aIn2, byNum.Area.ToSquareInches(), 0.05, label: $"Rebar#{number}.A_b");
            BenchmarkAssert.WithinPercent(wLbFt, byNum.WeightPerFootLb, 0.05, label: $"Rebar#{number}.w");
        }

        Assert.Equal(Aci318RebarCatalog.No8, Aci318RebarCatalog.GetByDesignation("8"));
        Assert.False(Aci318RebarCatalog.TryGetByNumber(12, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => Aci318RebarCatalog.GetByNumber(12));
    }

    [Fact]
    public void AciSp17_SinglyReinforcedRectangularBeamSizing_MatchesClosedFormAndSelects4No8()
    {
        // ACI SP-17 / PCA Notes singly reinforced rectangular beam:
        // b = 12 in, h = 24 in, d = 21.5 in, f'c = 4000 psi, fy = 60 ksi, Mu = 270 kip-ft
        // Hand calculation:
        //   Mn,req = 270 / 0.90 = 300.0 kip-ft = 3600 kip-in
        //   0.85*f'c*b = 40.8 kip/in
        //   a = 21.5 * (1 - sqrt(1 - 2*3600 / (40.8 * 21.5^2))) = 4.5951 in
        //   As,req = 40.8 * 4.5951 / 60 = 3.1247 in^2
        //   As,min = max(3*sqrt(4000)/60000, 200/60000) * 12 * 21.5 = 0.860 in^2
        //   Smallest single-layer layout >= 3.1247 in^2: 4-#8 (As = 3.16 in^2, s_clear = 1.417 in >= 1.0 in)
        var input = new Aci318BeamSizingInput
        {
            WebWidth = Length.FromInches(12.0),
            OverallDepth = Length.FromInches(24.0),
            EffectiveDepth = Length.FromInches(21.5),
            ClearCover = Length.FromInches(1.5),
            StirrupBar = Aci318RebarCatalog.No3,
            SteelYieldStrength = Stress.FromKsi(60.0),
        };

        Aci318BeamSizingResult result = Aci318BeamDesignSizer.SizeFlexuralReinforcement(
            Concrete4000Psi(),
            input,
            Moment.FromKipFeet(270.0));

        Assert.True(result.IsDesignValid);
        Assert.False(result.IsDoublyReinforced);
        Assert.False(result.IsWebTBeam);

        BenchmarkAssert.WithinPercent(3.1247, result.StrengthRequiredTensionSteelArea.ToSquareInches(), TolerancePercent, label: "SP17.Size.AsStrength");
        BenchmarkAssert.WithinPercent(0.860, result.MinimumTensionSteelArea.ToSquareInches(), TolerancePercent, label: "SP17.Size.AsMin");
        BenchmarkAssert.WithinPercent(3.1247, result.RequiredTensionSteelArea.ToSquareInches(), TolerancePercent, label: "SP17.Size.AsReq");
        Assert.Equal(0.0, result.RequiredCompressionSteelArea.SquareMeters);
        BenchmarkAssert.WithinPercent(10.3125, result.MaxCrackControlSpacing.ToInches(), TolerancePercent, label: "SP17.Size.sMax");

        Assert.NotNull(result.SelectedTensionLayout);
        Assert.Equal("4-#8", result.SelectedTensionLayout.ShortCallout);
        Assert.Equal(1, result.SelectedTensionLayout.LayerCount);
        Assert.True(result.SelectedTensionLayout.MeetsClearSpacing);
        Assert.True(result.SelectedTensionLayout.MeetsCrackControlSpacing);

        Assert.NotNull(result.VerifiedFlexureResult);
        Assert.True(result.VerifiedFlexureResult.IsPassing);
        Assert.True(result.VerifiedFlexureResult.NetTensileStrain >= result.MinimumNetTensileStrainLimit);

        string traceText = result.Trace.FormatPlainText();
        Assert.Contains("9.3.3.1", traceText, StringComparison.Ordinal);
        Assert.Contains("9.6.1.2", traceText, StringComparison.Ordinal);
        Assert.Contains("24.3.2", traceText, StringComparison.Ordinal);
        Assert.Contains("25.2.1", traceText, StringComparison.Ordinal);
    }

    [Fact]
    public void PcaNotes_DoublyReinforcedBeamSizing_MatchesStrainCompatibilityWithin05Percent()
    {
        // PCA Notes / ACI SP-17 doubly reinforced rectangular beam:
        // b = 12 in, h = 22 in, d = 19.5 in, d' = 2.5 in, f'c = 4000 psi, fy = 60 ksi, Mu = 420 kip-ft
        // Hand calculation (ACI 318-19 Section 9.3.3.1: eps_t,min = 60/29000 + 0.003 = 0.005069):
        //   c_max = (0.003 / 0.008069) * 19.5 = 7.2500 in; a_max = 0.85 * 7.2500 = 6.1625 in
        //   Mn1 = 0.85 * 4 * 12 * 6.1625 * (19.5 - 3.08125) / 12 = 344.014 kip-ft
        //   Mn,req = 420 / 0.90 = 466.667 kip-ft; Mn2 = 122.653 kip-ft = 1471.83 kip-in
        //   eps'_s = 0.003 * (7.25 - 2.5) / 7.25 = 0.0019655 -> f'_s = 57.000 ksi (elastic!)
        //   f'_s,net = 57.000 - 0.85 * 4 = 53.600 ksi
        //   Cs = 1471.83 / (19.5 - 2.5) = 86.578 kips
        //   As'_req = 86.578 / 53.600 = 1.6153 in^2
        //   As1 = 40.8 * 6.1625 / 60 = 4.1905 in^2; As2 = 86.578 / 60 = 1.4430 in^2
        //   As_req = 5.6335 in^2
        var input = new Aci318BeamSizingInput
        {
            WebWidth = Length.FromInches(12.0),
            OverallDepth = Length.FromInches(22.0),
            EffectiveDepth = Length.FromInches(19.5),
            CompressionSteelDepth = Length.FromInches(2.5),
            ClearCover = Length.FromInches(1.5),
            StirrupBar = Aci318RebarCatalog.No3,
            SteelYieldStrength = Stress.FromKsi(60.0),
        };

        Aci318BeamSizingResult result = Aci318BeamDesignSizer.SizeFlexuralReinforcement(
            Concrete4000Psi(),
            input,
            Moment.FromKipFeet(420.0));

        Assert.True(result.IsDesignValid);
        Assert.True(result.IsDoublyReinforced);
        BenchmarkAssert.WithinPercent(7.2500, result.MaxTensionControlledNeutralAxisDepth.ToInches(), TolerancePercent, label: "PCA.Doubly.cMax");
        BenchmarkAssert.WithinPercent(6.1625, result.MaxTensionControlledBlockDepth.ToInches(), TolerancePercent, label: "PCA.Doubly.aMax");
        BenchmarkAssert.WithinPercent(5.6335, result.RequiredTensionSteelArea.ToSquareInches(), TolerancePercent, label: "PCA.Doubly.AsReq");
        BenchmarkAssert.WithinPercent(1.6153, result.RequiredCompressionSteelArea.ToSquareInches(), TolerancePercent, label: "PCA.Doubly.AsPrimeReq");

        Assert.NotNull(result.SelectedTensionLayout);
        Assert.NotNull(result.SelectedCompressionLayout);
        Assert.True(result.SelectedTensionLayout.TotalArea.ToSquareInches() >= 5.6335);
        Assert.True(result.SelectedCompressionLayout.TotalArea.ToSquareInches() >= 1.6153);
        Assert.True(result.SelectedTensionLayout.MeetsClearSpacing);
        Assert.True(result.SelectedTensionLayout.MeetsCrackControlSpacing);
        Assert.True(result.SelectedCompressionLayout.MeetsClearSpacing);

        Assert.NotNull(result.VerifiedFlexureResult);
        Assert.True(result.VerifiedFlexureResult.IsPassing);
        Assert.True(result.VerifiedFlexureResult.NetTensileStrain >= result.MinimumNetTensileStrainLimit);
    }

    [Fact]
    public void PcaNotes_TBeamSizing_FlangeAndWebCases_MatchClosedFormWithin05Percent()
    {
        // Case A: True T-beam (compression block extends into web, a > hf)
        // bf = 30 in, bw = 12 in, hf = 3 in, h = 24 in, d = 21.0 in, f'c = 4000 psi, fy = 60 ksi, Mu = 500 kip-ft
        // Hand calculation:
        //   Mn,req = 555.556 kip-ft; Mn,flange_full = 497.25 kip-ft -> a > hf
        //   Cf = 0.85 * 4 * (30 - 12) * 3 = 183.6 kips; Asf = 3.060 in^2; Mnf = 298.35 kip-ft
        //   Mnw,req = 257.206 kip-ft = 3086.47 kip-in
        //   a = 21 * (1 - sqrt(1 - 2*3086.47 / (40.8 * 21^2))) = 3.9793 in (> 3.0 in)
        //   Asw = 40.8 * 3.9793 / 60 = 2.7060 in^2
        //   As,req = 3.060 + 2.7060 = 5.7660 in^2
        var webTBeamInput = new Aci318BeamSizingInput
        {
            WebWidth = Length.FromInches(12.0),
            EffectiveFlangeWidth = Length.FromInches(30.0),
            FlangeThickness = Length.FromInches(3.0),
            OverallDepth = Length.FromInches(24.0),
            EffectiveDepth = Length.FromInches(21.0),
            SteelYieldStrength = Stress.FromKsi(60.0),
        };

        Aci318BeamSizingResult webResult = Aci318BeamDesignSizer.SizeFlexuralReinforcement(
            Concrete4000Psi(),
            webTBeamInput,
            Moment.FromKipFeet(500.0));

        Assert.True(webResult.IsDesignValid);
        Assert.True(webResult.IsWebTBeam);
        Assert.False(webResult.IsDoublyReinforced);
        BenchmarkAssert.WithinPercent(5.7660, webResult.RequiredTensionSteelArea.ToSquareInches(), TolerancePercent, label: "PCA.TBeamWeb.AsReq");
        Assert.NotNull(webResult.VerifiedFlexureResult);
        Assert.True(webResult.VerifiedFlexureResult.IsPassing);

        // Case B: T-beam with compression block wholly within flange (a <= hf)
        // Same geometry, Mu = 300 kip-ft -> Mn,req = 333.333 kip-ft < 497.25 kip-ft
        //   0.85*f'c*bf = 102 kip/in
        //   a = 21 * (1 - sqrt(1 - 2*4000 / (102 * 21^2))) = 1.9549 in (<= 3.0 in)
        //   As,req = 102 * 1.9549 / 60 = 3.3233 in^2
        Aci318BeamSizingResult flangeResult = Aci318BeamDesignSizer.SizeFlexuralReinforcement(
            Concrete4000Psi(),
            webTBeamInput,
            Moment.FromKipFeet(300.0));

        Assert.True(flangeResult.IsDesignValid);
        Assert.False(flangeResult.IsWebTBeam);
        BenchmarkAssert.WithinPercent(3.3233, flangeResult.RequiredTensionSteelArea.ToSquareInches(), TolerancePercent, label: "PCA.TBeamFlange.AsReq");
        Assert.NotNull(flangeResult.VerifiedFlexureResult);
        Assert.True(flangeResult.VerifiedFlexureResult.IsPassing);
    }

    [Fact]
    public void Aci318_MinimumSteel_CrackControlAndClearSpacing_AreEnforced()
    {
        // 1. Section 9.6.1.2: High-strength concrete (f'c = 6000 psi) where 3*sqrt(f'c)/fy governs over 200/fy
        //    bw = 14 in, h = 24 in, d = 21.5 in, Mu = 40 kip-ft
        //    As,min = (3*sqrt(6000)/60000) * 14 * 21.5 = 1.1657 in^2
        var minSteelInput = new Aci318BeamSizingInput
        {
            WebWidth = Length.FromInches(14.0),
            OverallDepth = Length.FromInches(24.0),
            EffectiveDepth = Length.FromInches(21.5),
            SteelYieldStrength = Stress.FromKsi(60.0),
        };

        Aci318BeamSizingResult minSteelResult = Aci318BeamDesignSizer.SizeFlexuralReinforcement(
            Concrete6000Psi(),
            minSteelInput,
            Moment.FromKipFeet(40.0));

        Assert.True(minSteelResult.IsDesignValid);
        BenchmarkAssert.WithinPercent(1.1657, minSteelResult.MinimumTensionSteelArea.ToSquareInches(), TolerancePercent, label: "ACI9612.AsMin6000");
        BenchmarkAssert.WithinPercent(1.1657, minSteelResult.RequiredTensionSteelArea.ToSquareInches(), TolerancePercent, label: "ACI9612.AsReqGoverns");
        Assert.True(minSteelResult.RequiredTensionSteelArea.SquareMeters > minSteelResult.StrengthRequiredTensionSteelArea.SquareMeters);

        // 2. Section 24.3.2: Wide shallow beam where 2 bars violate s_max = 10.3125 in -> sizer must place >= 3 bars
        var wideBeamInput = new Aci318BeamSizingInput
        {
            WebWidth = Length.FromInches(24.0),
            OverallDepth = Length.FromInches(14.0),
            EffectiveDepth = Length.FromInches(11.5),
            ClearCover = Length.FromInches(1.5),
            StirrupBar = Aci318RebarCatalog.No3,
            SteelYieldStrength = Stress.FromKsi(60.0),
        };

        Aci318BeamSizingResult wideResult = Aci318BeamDesignSizer.SizeFlexuralReinforcement(
            Concrete4000Psi(),
            wideBeamInput,
            Moment.FromKipFeet(40.0));

        Assert.True(wideResult.IsDesignValid);
        Assert.NotNull(wideResult.SelectedTensionLayout);
        Assert.True(wideResult.SelectedTensionLayout.BarCount >= 3);
        Assert.True(wideResult.SelectedTensionLayout.MeetsCrackControlSpacing);
        Assert.True(wideResult.SelectedTensionLayout.ActualCenterToCenterSpacing.ToInches() <= wideResult.MaxCrackControlSpacing.ToInches() + 1e-6);

        // 3. Section 25.2.1: Minimum clear spacing with large coarse aggregate (d_agg = 1.5 in -> 4/3 * 1.5 = 2.0 in)
        Length sClearMin = Aci318BeamDesignSizer.ComputeMinimumClearBarSpacing(
            Aci318RebarCatalog.No8.Diameter,
            Length.FromInches(1.5));
        BenchmarkAssert.WithinPercent(2.0, sClearMin.ToInches(), 0.05, label: "ACI2521.sClearMinAgg");
    }

    [Fact]
    public void AciSp17_BiaxialColumn_BreslerLoadContourAndReciprocalLoad_MatchClosedFormWithin05Percent()
    {
        // ACI SP-17 / PCA Notes rectangular tied column:
        // b_x = 16 in, h_y = 20 in (Ag = 320 in^2), f'c = 4000 psi, fy = 60 ksi, 8-#9 perimeter bars (Ast = 8.00 in^2, d' = 2.5 in)
        // Hand calculations:
        //   P0 = 0.85 * 4 * (320 - 8) + 60 * 8 = 1540.80 kips
        //   phi*Pn,max = 0.65 * 0.80 * 1540.80 = 801.216 kips
        //   phi*Pnt = -0.90 * 60 * 8.00 = -432.00 kips
        //   X-axis Balanced Point (d_t = 17.5 in):
        //     c_b = (0.003 / (0.003 + 60/29000)) * 17.5 = 10.35714 in
        //     P_nb = 474.714 kips, M_nb = 442.047 kip-ft -> phi*P_nb = 308.564 kips, phi*M_nb = 287.330 kip-ft
        // Demands: Pu = 450 kips, Mux = 150 kip-ft (ey = 4.000 in), Muy = 100 kip-ft (ex = 2.667 in), alpha = 1.5
        Aci318BiaxialColumnParameters parameters = Aci318BiaxialColumnParameters.CreateSymmetricRectangular(
            widthX: Length.FromInches(16.0),
            depthY: Length.FromInches(20.0),
            coverToBarCentroid: Length.FromInches(2.5),
            barsAlongX: 3,
            barsAlongY: 3,
            barSize: Aci318RebarCatalog.No9,
            confinement: Aci318ConfinementType.Tied,
            steelYieldStrength: Stress.FromKsi(60.0),
            breslerAlpha: 1.5);

        Assert.Equal(8, parameters.Bars.Count);

        var demands = new Aci318BiaxialColumnDemands
        {
            FactoredAxialForce = Force.FromKips(450.0),
            FactoredMomentX = Moment.FromKipFeet(150.0),
            FactoredMomentY = Moment.FromKipFeet(100.0),
            LoadCombinationId = "1.2D+1.6L",
        };

        Aci318BiaxialColumnResult result = Aci318BiaxialColumn.Evaluate(Concrete4000Psi(), parameters, demands);

        // Verify gross section, P0, phi*Pn,max, phi*Pnt, and balanced point
        BenchmarkAssert.WithinPercent(320.0, result.GrossArea.ToSquareInches(), 0.05, label: "SP17.Biax.Ag");
        BenchmarkAssert.WithinPercent(8.0, result.TotalSteelArea.ToSquareInches(), 0.05, label: "SP17.Biax.Ast");
        BenchmarkAssert.WithinPercent(0.025, result.ReinforcementRatioRhoG, 0.05, label: "SP17.Biax.RhoG");
        BenchmarkAssert.WithinPercent(1540.80, result.PureCompressionNominalP0.ToKips(), TolerancePercent, label: "SP17.Biax.P0");
        BenchmarkAssert.WithinPercent(801.216, result.MaxDesignAxialStrength.ToKips(), TolerancePercent, label: "SP17.Biax.PhiPnMax");
        BenchmarkAssert.WithinPercent(-432.0, result.PureTensionDesignStrength.ToKips(), TolerancePercent, label: "SP17.Biax.PhiPnt");

        BenchmarkAssert.WithinPercent(474.714, result.CurveX.BalancedPoint.NominalAxialKips, TolerancePercent, label: "SP17.Biax.PnbX");
        BenchmarkAssert.WithinPercent(442.047, result.CurveX.BalancedPoint.NominalMomentKipFt, TolerancePercent, label: "SP17.Biax.MnbX");
        BenchmarkAssert.WithinPercent(308.564, result.CurveX.BalancedPoint.DesignAxialKips, TolerancePercent, label: "SP17.Biax.PhiPnbX");
        BenchmarkAssert.WithinPercent(287.330, result.CurveX.BalancedPoint.DesignMomentKipFt, TolerancePercent, label: "SP17.Biax.PhiMnbX");

        // Verify Bresler Load Contour equation identity: (Mux/phi*Mnx)^1.5 + (Muy/phi*Mny)^1.5
        double phiMnxKipFt = result.LoadContour.UniaxialDesignMomentX.ToKipFeet();
        double phiMnyKipFt = result.LoadContour.UniaxialDesignMomentY.ToKipFeet();
        Assert.True(phiMnxKipFt > 200.0 && phiMnxKipFt < 300.0);
        Assert.True(phiMnyKipFt > 150.0 && phiMnyKipFt < phiMnxKipFt); // h_y = 20 in > b_x = 16 in

        double expectedContourSum = Math.Pow(150.0 / phiMnxKipFt, 1.5) + Math.Pow(100.0 / phiMnyKipFt, 1.5);
        double expectedContourDcr = Math.Pow(expectedContourSum, 1.0 / 1.5);
        BenchmarkAssert.WithinPercent(expectedContourSum, result.LoadContour.InteractionSum, 0.05, label: "SP17.Biax.ContourSum");
        BenchmarkAssert.WithinPercent(expectedContourDcr, result.LoadContour.DemandCapacityRatio, 0.05, label: "SP17.Biax.ContourDcr");
        Assert.True(result.LoadContour.IsPassing);

        // Verify Bresler Reciprocal Load equation identity: 1/P_ni = 1/P_nx + 1/P_ny - 1/P_0
        Assert.True(result.ReciprocalLoad.IsApplicable);
        BenchmarkAssert.WithinPercent(4.000, result.ReciprocalLoad.EccentricityY.ToInches(), 0.05, label: "SP17.Biax.ey");
        BenchmarkAssert.WithinPercent(2.6667, result.ReciprocalLoad.EccentricityX.ToInches(), 0.05, label: "SP17.Biax.ex");

        double p0Kips = result.ReciprocalLoad.PureCompressionNominalP0.ToKips();
        double pnxKips = result.ReciprocalLoad.UniaxialNominalAxialX.ToKips();
        double pnyKips = result.ReciprocalLoad.UniaxialNominalAxialY.ToKips();
        double expectedPniKips = 1.0 / ((1.0 / pnxKips) + (1.0 / pnyKips) - (1.0 / p0Kips));
        BenchmarkAssert.WithinPercent(expectedPniKips, result.ReciprocalLoad.BiaxialNominalAxialPni.ToKips(), 0.05, label: "SP17.Biax.Pni");
        BenchmarkAssert.WithinPercent(0.65, result.ReciprocalLoad.EffectivePhi, 0.05, label: "SP17.Biax.PhiRecip");
        BenchmarkAssert.WithinPercent(0.65 * expectedPniKips, result.ReciprocalLoad.BiaxialDesignAxialPhiPni.ToKips(), 0.05, label: "SP17.Biax.PhiPni");
        BenchmarkAssert.WithinPercent(450.0 / (0.65 * expectedPniKips), result.ReciprocalLoad.DemandCapacityRatio, 0.05, label: "SP17.Biax.RecipDcr");
        Assert.True(result.ReciprocalLoad.IsPassing);
        Assert.True(result.IsPassing);

        // Verify structured CalculationTrace citations
        string traceText = result.Trace.FormatPlainText();
        Assert.Contains("22.4.2.1", traceText, StringComparison.Ordinal);
        Assert.Contains("R10.4.2", traceText, StringComparison.Ordinal);
        Assert.Contains("Bresler Load Contour", traceText, StringComparison.Ordinal);
        Assert.Contains("Bresler Reciprocal Load", traceText, StringComparison.Ordinal);
    }

    [Fact]
    public void PcaNotes_SlenderNonswayColumn_Aci318Section664_MatchesClosedFormWithin05Percent()
    {
        // PCA Notes / ACI SP-17 Slender Nonsway Tied Column (ACI 318-19 Section 6.6.4):
        // 16 in x 16 in, f'c = 4000 psi (Ec = 3605.00 ksi), fy = 60 ksi, 8-#9 perimeter bars (d' = 2.5 in)
        //   Ig = 16^4 / 12 = 5461.333 in^4; Ise = 6 * 1.00 * 5.5^2 = 181.500 in^4
        //   lu = 18 ft = 216 in, k = 1.0, r = 0.30 * 16 = 4.80 in -> k*lu/r = 45.00
        //   Pu = 400 kips, beta_dns = 0.60, M1x = 60 kip-ft, M2x = 120 kip-ft (Single Curvature -> M1/M2 = -0.50)
        //   Slenderness limit = min(34 + 12*(-0.50), 40) = 28.00 -> Slender!
        //   Cm = 0.6 - 0.4*(-0.50) = 0.8000
        //   Eq. 6.6.4.4.4(b): (EI)_eff = (0.2*3604.9965*5461.333 + 29000*181.5) / 1.60 = 5,750,698.5 kip-in^2
        //   Pc = pi^2 * 5,750,698.5 / 216^2 = 1216.50 kips
        //   M2,min = 400 * (0.6 + 0.03*16) / 12 = 36.00 kip-ft (< 120 kip-ft)
        //   delta_ns = 0.80 / (1 - 400 / (0.75 * 1216.50)) = 1.42454
        //   Mc = 1.42454 * 120 = 170.945 kip-ft
        Aci318BiaxialColumnParameters parametersB = Aci318BiaxialColumnParameters.CreateSymmetricRectangular(
            widthX: Length.FromInches(16.0),
            depthY: Length.FromInches(16.0),
            coverToBarCentroid: Length.FromInches(2.5),
            barsAlongX: 3,
            barsAlongY: 3,
            barSize: Aci318RebarCatalog.No9,
            stiffnessMethod: Aci318EffectiveStiffnessMethod.ConcreteAndSteel);

        var demands = new Aci318BiaxialColumnDemands
        {
            FactoredAxialForce = Force.FromKips(400.0),
            SlendernessX = new Aci318SlendernessAxisInput
            {
                UnsupportedLength = Length.FromFeet(18.0),
                EffectiveLengthFactor = 1.0,
                SmallerEndMomentM1 = Moment.FromKipFeet(60.0),
                LargerEndMomentM2 = Moment.FromKipFeet(120.0),
                Curvature = Aci318CurvatureMode.SingleCurvature,
                SustainedLoadRatioBetaDns = 0.60,
            },
            SlendernessY = new Aci318SlendernessAxisInput
            {
                UnsupportedLength = Length.FromFeet(18.0),
                EffectiveLengthFactor = 1.0,
                SmallerEndMomentM1 = Moment.FromKipFeet(10.0),
                LargerEndMomentM2 = Moment.FromKipFeet(20.0),
                Curvature = Aci318CurvatureMode.SingleCurvature,
                SustainedLoadRatioBetaDns = 0.60,
            },
        };

        Aci318BiaxialColumnResult resultB = Aci318BiaxialColumn.Evaluate(Concrete4000Psi(), parametersB, demands);

        // X-axis checks (M2 governs over M2,min)
        Aci318SlendernessAxisResult sx = resultB.SlendernessX;
        Assert.True(sx.IsSlender);
        Assert.True(sx.IsStable);
        BenchmarkAssert.WithinPercent(45.00, sx.SlendernessRatio, TolerancePercent, label: "PCA.SlenderX.klr");
        BenchmarkAssert.WithinPercent(28.00, sx.SlendernessLimit, TolerancePercent, label: "PCA.SlenderX.Limit");
        BenchmarkAssert.WithinPercent(0.8000, sx.CmFactor, TolerancePercent, label: "PCA.SlenderX.Cm");
        BenchmarkAssert.WithinPercent(1216.50, sx.CriticalBucklingLoadPc.ToKips(), TolerancePercent, label: "PCA.SlenderX.Pc");
        BenchmarkAssert.WithinPercent(36.00, sx.MinimumEccentricityMomentM2Min.ToKipFeet(), TolerancePercent, label: "PCA.SlenderX.M2min");
        BenchmarkAssert.WithinPercent(1.42454, sx.MomentMagnifierDeltaNs, TolerancePercent, label: "PCA.SlenderX.DeltaNs");
        BenchmarkAssert.WithinPercent(170.945, sx.MagnifiedMomentMc.ToKipFeet(), TolerancePercent, label: "PCA.SlenderX.Mc");

        // Y-axis checks (M2,min = 36.00 kip-ft > M2 = 20.0 kip-ft -> Cm = 1.0, delta_ns = 1.78068, Mc = 64.104 kip-ft)
        Aci318SlendernessAxisResult sy = resultB.SlendernessY;
        Assert.True(sy.IsSlender);
        Assert.True(sy.IsStable);
        BenchmarkAssert.WithinPercent(1.0000, sy.CmFactor, TolerancePercent, label: "PCA.SlenderY.CmMinEcc");
        BenchmarkAssert.WithinPercent(36.00, sy.GoverningBaseMoment.ToKipFeet(), TolerancePercent, label: "PCA.SlenderY.BaseM");
        BenchmarkAssert.WithinPercent(1.78068, sy.MomentMagnifierDeltaNs, TolerancePercent, label: "PCA.SlenderY.DeltaNs");
        BenchmarkAssert.WithinPercent(64.104, sy.MagnifiedMomentMc.ToKipFeet(), TolerancePercent, label: "PCA.SlenderY.Mc");

        // Verify Eq. 6.6.4.4.4(a) SimplifiedConcrete: Pc = 1041.20 kips, delta_ns = 1.63981, Mc = 196.78 kip-ft
        Aci318BiaxialColumnParameters parametersA = parametersB with
        {
            EffectiveStiffnessMethod = Aci318EffectiveStiffnessMethod.SimplifiedConcrete,
        };

        Aci318BiaxialColumnResult resultA = Aci318BiaxialColumn.Evaluate(Concrete4000Psi(), parametersA, demands);
        BenchmarkAssert.WithinPercent(1041.20, resultA.SlendernessX.CriticalBucklingLoadPc.ToKips(), TolerancePercent, label: "PCA.SlenderEqA.Pc");
        BenchmarkAssert.WithinPercent(1.63981, resultA.SlendernessX.MomentMagnifierDeltaNs, TolerancePercent, label: "PCA.SlenderEqA.DeltaNs");
        BenchmarkAssert.WithinPercent(196.78, resultA.SlendernessX.MagnifiedMomentMc.ToKipFeet(), TolerancePercent, label: "PCA.SlenderEqA.Mc");

        // Verify double curvature reduces Cm to 0.6 - 0.4*(0.75) = 0.30 and clamps delta_ns >= 1.0
        var doubleCurvatureDemands = new Aci318BiaxialColumnDemands
        {
            FactoredAxialForce = Force.FromKips(400.0),
            SlendernessX = new Aci318SlendernessAxisInput
            {
                UnsupportedLength = Length.FromFeet(18.0),
                EffectiveLengthFactor = 1.0,
                SmallerEndMomentM1 = Moment.FromKipFeet(90.0),
                LargerEndMomentM2 = Moment.FromKipFeet(120.0),
                Curvature = Aci318CurvatureMode.DoubleCurvature,
                SustainedLoadRatioBetaDns = 0.60,
            },
        };

        Aci318BiaxialColumnResult doubleCurvResult = Aci318BiaxialColumn.Evaluate(Concrete4000Psi(), parametersB, doubleCurvatureDemands);
        BenchmarkAssert.WithinPercent(40.00, doubleCurvResult.SlendernessX.SlendernessLimit, TolerancePercent, label: "PCA.DoubleCurv.Limit");
        BenchmarkAssert.WithinPercent(0.3000, doubleCurvResult.SlendernessX.CmFactor, TolerancePercent, label: "PCA.DoubleCurv.Cm");
        BenchmarkAssert.WithinPercent(1.0000, doubleCurvResult.SlendernessX.MomentMagnifierDeltaNs, TolerancePercent, label: "PCA.DoubleCurv.DeltaNs");

        // Verify buckling instability when Pu >= 0.75 * Pc
        var unstableDemands = demands with { FactoredAxialForce = Force.FromKips(950.0) };
        Aci318BiaxialColumnResult unstableResult = Aci318BiaxialColumn.Evaluate(Concrete4000Psi(), parametersB, unstableDemands);
        Assert.False(unstableResult.SlendernessX.IsStable);
        Assert.False(unstableResult.IsPassing);
        Assert.True(double.IsPositiveInfinity(unstableResult.GoverningDcr));

        string traceText = resultB.Trace.FormatPlainText();
        Assert.Contains("6.2.5(b)", traceText, StringComparison.Ordinal);
        Assert.Contains("6.6.4.4", traceText, StringComparison.Ordinal);
        Assert.Contains("6.6.4.5", traceText, StringComparison.Ordinal);
    }

    [Fact]
    public void Aci318BiaxialColumn_InteractionCurveExportSvgProjectionAndTensionCheck_AreConsistent()
    {
        Aci318BiaxialColumnParameters parameters = Aci318BiaxialColumnParameters.CreateSymmetricRectangular(
            widthX: Length.FromInches(16.0),
            depthY: Length.FromInches(20.0),
            coverToBarCentroid: Length.FromInches(2.5),
            barsAlongX: 3,
            barsAlongY: 3,
            barSize: Aci318RebarCatalog.No9);

        // Tension axial load: Reciprocal Load not applicable, Load Contour governs
        var tensionDemands = new Aci318BiaxialColumnDemands
        {
            FactoredAxialForce = Force.FromKips(-100.0),
            FactoredMomentX = Moment.FromKipFeet(80.0),
            FactoredMomentY = Moment.FromKipFeet(50.0),
        };

        Aci318BiaxialColumnResult result = Aci318BiaxialColumn.Evaluate(Concrete4000Psi(), parameters, tensionDemands);

        Assert.False(result.ReciprocalLoad.IsApplicable);
        Assert.True(result.LoadContour.IsPassing);
        Assert.True(result.IsPassing);
        BenchmarkAssert.WithinPercent(result.LoadContour.DemandCapacityRatio, result.GoverningDcr, 0.05, label: "Biax.Tension.Dcr");

        // Verify full (phi*Pn, phi*Mn) curve export structure
        Aci318PmCurveExport curveX = result.CurveX;
        Assert.True(curveX.Points.Count >= 30);
        Assert.Equal("Pure Compression", curveX.Points[0].Label);
        Assert.Equal("Pure Tension", curveX.Points[^1].Label);
        Assert.Contains(curveX.Points, p => p.Label == "Balanced");
        Assert.Contains(curveX.Points, p => p.Label == "Tension-Controlled Limit");
        Assert.Contains(curveX.Points, p => p.Label == "Pure Bending");
        Assert.Contains(curveX.Points, p => p.Label == "Max Axial Cap");

        // Verify SVG viewport projection bounds and orientation
        const double svgW = 400.0;
        const double svgH = 500.0;
        const double pad = 20.0;
        IReadOnlyList<Aci318SvgPoint> svgPoints = curveX.ProjectToSvg(svgW, svgH, pad, useDesignCurve: true);
        Assert.Equal(curveX.Points.Count, svgPoints.Count);

        foreach (Aci318SvgPoint pt in svgPoints)
        {
            Assert.True(double.IsFinite(pt.X) && pt.X >= pad - 1e-6 && pt.X <= svgW - pad + 1e-6);
            Assert.True(double.IsFinite(pt.Y) && pt.Y >= pad - 1e-6 && pt.Y <= svgH - pad + 1e-6);
        }

        // Pure Compression is at top-left (X = pad, Y = pad); Pure Tension is at bottom-left (X = pad, Y = svgH - pad)
        Assert.InRange(svgPoints[0].X, pad - 1e-6, pad + 1e-6);
        Assert.InRange(svgPoints[0].Y, pad - 1e-6, pad + 1e-6);
        Assert.InRange(svgPoints[^1].X, pad - 1e-6, pad + 1e-6);
        Assert.InRange(svgPoints[^1].Y, svgH - pad - 1e-6, svgH - pad + 1e-6);

        // Demand point projects cleanly inside viewport
        Aci318SvgPoint demandSvg = curveX.ProjectPointToSvg(
            curveX.DemandAxial,
            curveX.DemandMagnifiedMoment,
            svgW,
            svgH,
            pad,
            useDesignCurve: true);
        Assert.True(demandSvg.X > pad && demandSvg.X < svgW - pad);
        Assert.True(demandSvg.Y > pad && demandSvg.Y < svgH - pad);
    }
}
