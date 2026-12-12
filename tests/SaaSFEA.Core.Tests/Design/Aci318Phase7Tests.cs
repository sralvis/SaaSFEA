using SaaSFEA.Core.Design.Aci318;
using SaaSFEA.Core.Elements.Shells;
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

    [Fact]
    public void AciSp17_CombinedShearAndEquilibriumTorsion_MatchesClosedFormWithin05Percent()
    {
        // ACI SP-17 / PCA Notes rectangular beam under combined shear and equilibrium torsion:
        // b_w = 16 in, h = 24 in, d = 21.5 in, cover = 1.5 in, #4 closed stirrups (d_bt = 0.50 in)
        // f'c = 4000 psi, f_y = f_yt = 60 ksi, lambda = 1.0, theta = 45 deg
        // Demands: V_u = 45 kips, T_u = 25 kip-ft (equilibrium torsion)
        // Hand calculation:
        //   A_cp = 384 in^2, p_cp = 80 in, x_1 = 12.5 in, y_1 = 20.5 in
        //   A_oh = 256.25 in^2, A_o = 217.8125 in^2, p_h = 66.0 in
        //   T_th = 9.7145 kip-ft, phi*T_th = 7.2859 kip-ft, T_cr = 38.8581 kip-ft, phi*T_cr = 29.1436 kip-ft
        //   V_c = 43.5129 kips, v_u = 130.814 psi, v_tu = 177.373 psi
        //   Eq. 22.7.7.1a combined stress = 220.394 psi vs phi*(v_c + 8*sqrt(f'c)) = 474.342 psi (DCR = 0.4646)
        //   A_t/s = 0.015304 in^2/in, A_v/s = 0.012781 in^2/in, (A_v + 2*A_t)/s = 0.043388 in^2/in
        //   s_max = min(66/8, 12) = 8.25 in
        //   A_l,req = 1.0100 in^2, A_l,min = 1.0138 in^2 -> A_l,gov = 1.0138 in^2
        var parameters = new Aci318TorsionParameters
        {
            WebWidth = Length.FromInches(16.0),
            OverallDepth = Length.FromInches(24.0),
            EffectiveDepth = Length.FromInches(21.5),
            ClearCover = Length.FromInches(1.5),
            StirrupBarDiameter = Aci318RebarCatalog.No4.Diameter,
            LongitudinalYieldStrength = Stress.FromKsi(60.0),
            TransverseYieldStrength = Stress.FromKsi(60.0),
            CompressionStrutAngleDegrees = 45.0,
            TorsionType = Aci318TorsionType.Equilibrium,
            ProvidedSingleLegStirrupArea = Aci318RebarCatalog.No4.Area,
            ProvidedStirrupSpacing = Length.FromInches(8.0),
            ProvidedLongitudinalTorsionSteelArea = Area.FromSquareInches(1.24), // 4-#5
        };

        Aci318TorsionShearResult result = Aci318TorsionAndDeflection.EvaluateTorsionAndShear(
            Concrete4000Psi(),
            parameters,
            Moment.FromKipFeet(25.0),
            Force.FromKips(45.0));

        Assert.True(result.IsTorsionRequired);
        Assert.False(result.WasReducedForCompatibility);
        Assert.False(result.ExceedsCrossSectionLimit);
        Assert.True(result.IsPassing);

        BenchmarkAssert.WithinPercent(384.0, result.AreaEnclosedByOutsidePerimeterAcp.ToSquareInches(), TolerancePercent, label: "Torsion.Acp");
        BenchmarkAssert.WithinPercent(80.0, result.OutsidePerimeterPcp.ToInches(), TolerancePercent, label: "Torsion.Pcp");
        BenchmarkAssert.WithinPercent(256.25, result.ClosedStirrupAreaAoh.ToSquareInches(), TolerancePercent, label: "Torsion.Aoh");
        BenchmarkAssert.WithinPercent(217.8125, result.ShearFlowAreaAo.ToSquareInches(), TolerancePercent, label: "Torsion.Ao");
        BenchmarkAssert.WithinPercent(66.0, result.ClosedStirrupPerimeterPh.ToInches(), TolerancePercent, label: "Torsion.Ph");

        BenchmarkAssert.WithinPercent(9.7145, result.ThresholdTorsionTth.ToKipFeet(), TolerancePercent, label: "Torsion.Tth");
        BenchmarkAssert.WithinPercent(7.2859, result.DesignThresholdTorsionPhiTth.ToKipFeet(), TolerancePercent, label: "Torsion.PhiTth");
        BenchmarkAssert.WithinPercent(38.8581, result.CrackingTorsionTcr.ToKipFeet(), TolerancePercent, label: "Torsion.Tcr");
        BenchmarkAssert.WithinPercent(29.1436, result.DesignCrackingTorsionPhiTcr.ToKipFeet(), TolerancePercent, label: "Torsion.PhiTcr");

        BenchmarkAssert.WithinPercent(43.5129, result.ConcreteShearStrengthVc.ToKips(), TolerancePercent, label: "Torsion.Vc");
        BenchmarkAssert.WithinPercent(130.814, result.ShearStressVu.ToPsi(), TolerancePercent, label: "Torsion.vu");
        BenchmarkAssert.WithinPercent(177.373, result.TorsionalStressVtu.ToPsi(), TolerancePercent, label: "Torsion.vtu");
        BenchmarkAssert.WithinPercent(220.394, result.CombinedShearTorsionStress.ToPsi(), TolerancePercent, label: "Torsion.vComb");
        BenchmarkAssert.WithinPercent(474.342, result.MaxAllowableCombinedStress.ToPsi(), TolerancePercent, label: "Torsion.vMax");
        BenchmarkAssert.WithinPercent(0.4646, result.CrossSectionStressDcr, TolerancePercent, label: "Torsion.CrossSectionDcr");

        BenchmarkAssert.WithinPercent(0.015304, result.RequiredTorsionStirrupRatioAtOverSIn2PerIn, TolerancePercent, label: "Torsion.AtOverS");
        BenchmarkAssert.WithinPercent(0.012781, result.RequiredShearStirrupRatioAvOverSIn2PerIn, TolerancePercent, label: "Torsion.AvOverS");
        BenchmarkAssert.WithinPercent(0.043388, result.GoverningCombinedStirrupRatioIn2PerIn, TolerancePercent, label: "Torsion.CombinedRatio");
        BenchmarkAssert.WithinPercent(8.25, result.MaxTorsionStirrupSpacing.ToInches(), TolerancePercent, label: "Torsion.sMax");

        BenchmarkAssert.WithinPercent(1.0100, result.RequiredLongitudinalTorsionSteelStrength.ToSquareInches(), TolerancePercent, label: "Torsion.AlReq");
        BenchmarkAssert.WithinPercent(1.0138, result.MinimumLongitudinalTorsionSteel.ToSquareInches(), TolerancePercent, label: "Torsion.AlMin");
        BenchmarkAssert.WithinPercent(1.0138, result.GoverningLongitudinalTorsionSteel.ToSquareInches(), TolerancePercent, label: "Torsion.AlGov");

        Assert.NotNull(result.ProvidedStirrupDcr);
        Assert.NotNull(result.ProvidedLongitudinalSteelDcr);
        BenchmarkAssert.WithinPercent(0.043388 / 0.050, result.ProvidedStirrupDcr.Value, TolerancePercent, label: "Torsion.ProvStirrupDcr");
        BenchmarkAssert.WithinPercent(1.0138 / 1.24, result.ProvidedLongitudinalSteelDcr.Value, TolerancePercent, label: "Torsion.ProvAlDcr");

        string traceText = result.Trace.FormatPlainText();
        Assert.Contains("22.7.4.1", traceText, StringComparison.Ordinal);
        Assert.Contains("22.7.5.1", traceText, StringComparison.Ordinal);
        Assert.Contains("22.7.7.1a", traceText, StringComparison.Ordinal);
        Assert.Contains("22.7.6.1a", traceText, StringComparison.Ordinal);
        Assert.Contains("22.7.6.1b", traceText, StringComparison.Ordinal);
        Assert.Contains("9.6.4.3", traceText, StringComparison.Ordinal);
    }

    [Fact]
    public void AciSp17_CompatibilityTorsionSpandrelAndOverstressedSection_RespectCodeLimits()
    {
        // Spandrel L-beam with 1 overhanging flange (h_f = 6 in, overhang capped at min(24-6, 4*6) = 18 in per §9.2.4.4)
        // A_cp = 14*24 + 18*6 = 444 in^2, p_cp = 2*(14+24) + 2*18 = 112 in
        // phi*T_cr = 0.75 * 4 * sqrt(4000) * (444^2 / 112) / 12000 = 27.8304 kip-ft
        var spandrelParams = new Aci318TorsionParameters
        {
            WebWidth = Length.FromInches(14.0),
            OverallDepth = Length.FromInches(24.0),
            EffectiveDepth = Length.FromInches(21.5),
            OverhangingFlangeCount = 1,
            OverhangingFlangeWidth = Length.FromInches(24.0),
            FlangeThickness = Length.FromInches(6.0),
            TorsionType = Aci318TorsionType.Compatibility,
        };

        Aci318TorsionShearResult compatResult = Aci318TorsionAndDeflection.EvaluateTorsionAndShear(
            Concrete4000Psi(),
            spandrelParams,
            Moment.FromKipFeet(45.0),
            Force.FromKips(30.0));

        Assert.True(compatResult.IsTorsionRequired);
        Assert.True(compatResult.WasReducedForCompatibility);
        BenchmarkAssert.WithinPercent(444.0, compatResult.AreaEnclosedByOutsidePerimeterAcp.ToSquareInches(), TolerancePercent, label: "Spandrel.Acp");
        BenchmarkAssert.WithinPercent(112.0, compatResult.OutsidePerimeterPcp.ToInches(), TolerancePercent, label: "Spandrel.Pcp");
        BenchmarkAssert.WithinPercent(27.8304, compatResult.DesignCrackingTorsionPhiTcr.ToKipFeet(), TolerancePercent, label: "Spandrel.PhiTcr");
        BenchmarkAssert.WithinPercent(27.8304, compatResult.DesignTorsion.ToKipFeet(), TolerancePercent, label: "Spandrel.TuDesign");

        // Below threshold torsion (T_u < phi*T_th): torsion may be neglected per Section 22.7.1.1
        Aci318TorsionShearResult neglectedResult = Aci318TorsionAndDeflection.EvaluateTorsionAndShear(
            Concrete4000Psi(),
            spandrelParams,
            Moment.FromKipFeet(4.0),
            Force.FromKips(20.0));

        Assert.False(neglectedResult.IsTorsionRequired);
        Assert.Equal(0.0, neglectedResult.RequiredTorsionStirrupRatioAtOverSIn2PerIn);
        Assert.Equal(0.0, neglectedResult.GoverningLongitudinalTorsionSteel.SquareMeters);

        // Overstressed small section under heavy equilibrium torsion must fail Eq. 22.7.7.1a
        var smallSection = new Aci318TorsionParameters
        {
            WebWidth = Length.FromInches(12.0),
            OverallDepth = Length.FromInches(18.0),
            EffectiveDepth = Length.FromInches(15.5),
            TorsionType = Aci318TorsionType.Equilibrium,
        };

        Aci318TorsionShearResult overstressed = Aci318TorsionAndDeflection.EvaluateTorsionAndShear(
            Concrete4000Psi(),
            smallSection,
            Moment.FromKipFeet(45.0),
            Force.FromKips(40.0));

        Assert.True(overstressed.ExceedsCrossSectionLimit);
        Assert.True(overstressed.CrossSectionStressDcr > 1.0);
        Assert.False(overstressed.IsPassing);
    }

    [Fact]
    public void AciSp17_Section242CrackedDeflection_BischoffIeAndLongTermMultiplier_MatchWithin05Percent()
    {
        // ACI 318-19 / SP-17 simply supported rectangular beam deflection benchmark:
        // L = 24 ft (288 in), b_w = 12 in, h = 24 in, d = 21.5 in, A_s = 3.16 in^2 (4-#8), A'_s = 0
        // f'c = 4000 psi, E_c = 3605.00 ksi, n = 8.0444, f_r = 474.34 psi
        // M_D = 60 kip-ft, M_L = 50 kip-ft (M_D+L = 110 kip-ft), duration = 60 mo (xi = 2.0)
        // Hand calculation:
        //   I_g = 13,824 in^4, M_cr = 45.5368 kip-ft, 2/3*M_cr = 30.3579 kip-ft
        //   c_cr = 7.6580 in, I_cr = 6667.12 in^4
        //   Bischoff I_e,D = 7685.75 in^4, I_e,D+L = 6940.81 in^4
        //   Delta_i,D = 0.22452 in, Delta_i,D+L = 0.45580 in, Delta_i,L = 0.23128 in
        //   lambda_delta = 2.0, Delta_lt = 0.44904 in, Delta_total,post = 0.68032 in
        var input = new Aci318DeflectionInput
        {
            SpanLength = Length.FromFeet(24.0),
            WebWidth = Length.FromInches(12.0),
            OverallDepth = Length.FromInches(24.0),
            EffectiveDepth = Length.FromInches(21.5),
            TensionSteelArea = Area.FromSquareInches(3.16),
            ServiceDeadMoment = Moment.FromKipFeet(60.0),
            ServiceLiveMoment = Moment.FromKipFeet(50.0),
            SustainedDurationMonths = 60.0,
            SupportCondition = Aci318DeflectionSupportCondition.SimplySupportedUniform,
            LiveLoadDeflectionLimitRatio = 360.0,
            TotalDeflectionLimitRatio = 240.0,
        };

        Aci318DeflectionResult result = Aci318TorsionAndDeflection.EvaluateCrackedDeflection(
            Concrete4000Psi(),
            input);

        Assert.True(result.IsCrackedUnderDeadLoad);
        Assert.True(result.IsCrackedUnderDeadPlusLive);
        Assert.True(result.IsPassing);

        BenchmarkAssert.WithinPercent(3605.00, result.ConcreteElasticModulusEc.ToKsi(), TolerancePercent, label: "Defl.Ec");
        BenchmarkAssert.WithinPercent(8.0444, result.ModularRatioN, TolerancePercent, label: "Defl.n");
        BenchmarkAssert.WithinPercent(474.342, result.ModulusOfRuptureFr.ToPsi(), TolerancePercent, label: "Defl.fr");
        BenchmarkAssert.WithinPercent(13824.0, result.GrossMomentOfInertiaIg.ToInchesToFourth(), TolerancePercent, label: "Defl.Ig");
        BenchmarkAssert.WithinPercent(45.5368, result.CrackingMomentMcr.ToKipFeet(), TolerancePercent, label: "Defl.Mcr");
        BenchmarkAssert.WithinPercent(7.6580, result.CrackedNeutralAxisDepth.ToInches(), TolerancePercent, label: "Defl.cCr");
        BenchmarkAssert.WithinPercent(6667.12, result.CrackedMomentOfInertiaIcr.ToInchesToFourth(), TolerancePercent, label: "Defl.Icr");
        BenchmarkAssert.WithinPercent(7685.75, result.EffectiveMomentOfInertiaDead.ToInchesToFourth(), TolerancePercent, label: "Defl.IeD");
        BenchmarkAssert.WithinPercent(6940.81, result.EffectiveMomentOfInertiaDeadPlusLive.ToInchesToFourth(), TolerancePercent, label: "Defl.IeDL");

        BenchmarkAssert.WithinPercent(0.22452, result.ImmediateDeadDeflection.ToInches(), TolerancePercent, label: "Defl.DeltaD");
        BenchmarkAssert.WithinPercent(0.45580, result.ImmediateDeadPlusLiveDeflection.ToInches(), TolerancePercent, label: "Defl.DeltaDL");
        BenchmarkAssert.WithinPercent(0.23128, result.ImmediateLiveDeflection.ToInches(), TolerancePercent, label: "Defl.DeltaL");
        BenchmarkAssert.WithinPercent(2.0, result.LongTermMultiplierLambdaDelta, TolerancePercent, label: "Defl.LambdaDelta");
        BenchmarkAssert.WithinPercent(0.44904, result.AdditionalLongTermDeflection.ToInches(), TolerancePercent, label: "Defl.DeltaLt");
        BenchmarkAssert.WithinPercent(0.68032, result.TotalPostAttachmentDeflection.ToInches(), TolerancePercent, label: "Defl.DeltaPost");

        BenchmarkAssert.WithinPercent(0.800, result.AllowableLiveLoadDeflection.ToInches(), TolerancePercent, label: "Defl.AllowL");
        BenchmarkAssert.WithinPercent(1.200, result.AllowableTotalDeflection.ToInches(), TolerancePercent, label: "Defl.AllowTotal");

        string traceText = result.Trace.FormatPlainText();
        Assert.Contains("24.2.3.5a", traceText, StringComparison.Ordinal);
        Assert.Contains("24.2.3.5b", traceText, StringComparison.Ordinal);
        Assert.Contains("24.2.4.1", traceText, StringComparison.Ordinal);
        Assert.Contains("24.2.2", traceText, StringComparison.Ordinal);
    }

    [Fact]
    public void Aci318Section242_DoublyReinforcedLambdaDeltaAndUncrackedThreshold_VerifyExactBehavior()
    {
        // Verify Table 24.2.4.1.3 exact published time-dependent factor xi points
        Assert.Equal(1.0, Aci318TorsionAndDeflection.ComputeTimeDependentFactorXi(3.0), precision: 6);
        Assert.Equal(1.2, Aci318TorsionAndDeflection.ComputeTimeDependentFactorXi(6.0), precision: 6);
        Assert.Equal(1.4, Aci318TorsionAndDeflection.ComputeTimeDependentFactorXi(12.0), precision: 6);
        Assert.Equal(2.0, Aci318TorsionAndDeflection.ComputeTimeDependentFactorXi(60.0), precision: 6);
        Assert.Equal(2.0, Aci318TorsionAndDeflection.ComputeTimeDependentFactorXi(120.0), precision: 6);

        // Doubly reinforced beam with A'_s = 1.20 in^2 (2-#7 at d' = 2.5 in) and 12-month duration:
        // rho' = 1.20 / (12 * 21.5) = 0.00465116, xi = 1.4 -> lambda_delta = 1.4 / (1 + 50 * 0.00465116) = 1.13585
        // Also test uncracked dead load (M_D = 20 kip-ft <= 2/3 * M_cr = 30.36 kip-ft -> I_e,D = I_g)
        var input = new Aci318DeflectionInput
        {
            SpanLength = Length.FromFeet(24.0),
            WebWidth = Length.FromInches(12.0),
            OverallDepth = Length.FromInches(24.0),
            EffectiveDepth = Length.FromInches(21.5),
            TensionSteelArea = Area.FromSquareInches(3.16),
            CompressionSteelArea = Area.FromSquareInches(1.20),
            CompressionSteelDepth = Length.FromInches(2.5),
            ServiceDeadMoment = Moment.FromKipFeet(20.0),
            ServiceLiveMoment = Moment.FromKipFeet(25.0),
            SustainedDurationMonths = 12.0,
        };

        Aci318DeflectionResult result = Aci318TorsionAndDeflection.EvaluateCrackedDeflection(
            Concrete4000Psi(),
            input);

        Assert.False(result.IsCrackedUnderDeadLoad);
        Assert.True(result.IsCrackedUnderDeadPlusLive);
        BenchmarkAssert.WithinPercent(
            result.GrossMomentOfInertiaIg.ToInchesToFourth(),
            result.EffectiveMomentOfInertiaDead.ToInchesToFourth(),
            0.001,
            label: "Defl.UncrackedIeEqualsIg");
        BenchmarkAssert.WithinPercent(0.0046512, result.CompressionSteelRatioRhoPrime, TolerancePercent, label: "Defl.RhoPrime");
        BenchmarkAssert.WithinPercent(1.4, result.TimeDependentFactorXi, 0.001, label: "Defl.Xi12Mo");
        BenchmarkAssert.WithinPercent(1.13585, result.LongTermMultiplierLambdaDelta, TolerancePercent, label: "Defl.LambdaDeltaDoubly");
        Assert.True(result.IsPassing);
    }

    [Fact]
    public void WoodArmer1968_OrthogonalMomentTransformation_AllSignCasesMatchPublishedClosedForm()
    {
        // Case A: All positive sagging moments with twist (Mx = 100, My = 60, Mxy = 40 kN*m/m)
        WoodArmerMoments caseA = Aci318TwoWaySlab.TransformWoodArmer(100_000.0, 60_000.0, 40_000.0);
        BenchmarkAssert.WithinPercent(140_000.0, caseA.BottomMomentXNmPerM, TolerancePercent, label: "WA.CaseA.MxBot");
        BenchmarkAssert.WithinPercent(100_000.0, caseA.BottomMomentYNmPerM, TolerancePercent, label: "WA.CaseA.MyBot");
        Assert.Equal(0.0, caseA.TopMomentXNmPerM, precision: 6);
        Assert.Equal(0.0, caseA.TopMomentYNmPerM, precision: 6);

        // Case B: Mixed signs (Mx = -80, My = 20, Mxy = 40 kN*m/m) -> Mxb = -40 < 0 -> MxBot = 0, MyBot = 20 + |40^2/(-80)| = 40
        WoodArmerMoments caseB = Aci318TwoWaySlab.TransformWoodArmer(-80_000.0, 20_000.0, 40_000.0);
        Assert.Equal(0.0, caseB.BottomMomentXNmPerM, precision: 6);
        BenchmarkAssert.WithinPercent(40_000.0, caseB.BottomMomentYNmPerM, TolerancePercent, label: "WA.CaseB.MyBot");
        BenchmarkAssert.WithinPercent(-120_000.0, caseB.TopMomentXNmPerM, TolerancePercent, label: "WA.CaseB.MxTop");
        BenchmarkAssert.WithinPercent(-20_000.0, caseB.TopMomentYNmPerM, TolerancePercent, label: "WA.CaseB.MyTop");

        // Case C: Mixed signs (Mx = 80, My = -20, Mxy = -40 kN*m/m) -> Mxt = 40 > 0 -> MxTop = 0, MyTop = -20 - |40^2/80| = -40
        WoodArmerMoments caseC = Aci318TwoWaySlab.TransformWoodArmer(80_000.0, -20_000.0, -40_000.0);
        BenchmarkAssert.WithinPercent(120_000.0, caseC.BottomMomentXNmPerM, TolerancePercent, label: "WA.CaseC.MxBot");
        BenchmarkAssert.WithinPercent(20_000.0, caseC.BottomMomentYNmPerM, TolerancePercent, label: "WA.CaseC.MyBot");
        Assert.Equal(0.0, caseC.TopMomentXNmPerM, precision: 6);
        BenchmarkAssert.WithinPercent(-40_000.0, caseC.TopMomentYNmPerM, TolerancePercent, label: "WA.CaseC.MyTop");

        // Case D: Pure twisting (Mx = 0, My = 0, Mxy = 50 kN*m/m) -> +/- 50 in both directions
        WoodArmerMoments caseD = Aci318TwoWaySlab.TransformWoodArmer(0.0, 0.0, 50_000.0);
        BenchmarkAssert.WithinPercent(50_000.0, caseD.BottomMomentXNmPerM, TolerancePercent, label: "WA.CaseD.MxBot");
        BenchmarkAssert.WithinPercent(50_000.0, caseD.BottomMomentYNmPerM, TolerancePercent, label: "WA.CaseD.MyBot");
        BenchmarkAssert.WithinPercent(-50_000.0, caseD.TopMomentXNmPerM, TolerancePercent, label: "WA.CaseD.MxTop");
        BenchmarkAssert.WithinPercent(-50_000.0, caseD.TopMomentYNmPerM, TolerancePercent, label: "WA.CaseD.MyTop");

        string traceText = caseB.Trace.FormatPlainText();
        Assert.Contains("Wood (1968)", traceText, StringComparison.Ordinal);
        Assert.Contains("Armer (1968)", traceText, StringComparison.Ordinal);
    }

    [Fact]
    public void Aci318TwoWaySlab_WoodArmerReinforcementSpacingAndShellEnvelope_MatchClosedFormWithin05Percent()
    {
        // 8 in flat plate, f'c = 4000 psi, fy = 60 ksi, cover = 0.75 in, #5 bars (db = 0.625 in, Ab = 0.31 in^2)
        // dx = 6.9375 in, dy = 6.3125 in, As,min = 0.0018*12*8 = 0.1728 in^2/ft, smax = min(2*8, 18) = 16.0 in
        // Mx = 12.0 kip-ft/ft, My = 8.0 kip-ft/ft, Mxy = 3.0 kip-ft/ft
        //   MxBot* = 15.0 kip-ft/ft -> As,req = 0.50781 in^2/ft, s_req = 7.3256 in -> #5 @ 7.0 in o.c.
        //   MyBot* = 11.0 kip-ft/ft -> As,req = 0.40648 in^2/ft, s_req = 9.1517 in -> #5 @ 9.0 in o.c.
        const double KipFtPerFtToNmPerM = 4448.2216152605;
        var slabParams = new Aci318TwoWaySlabParameters
        {
            SlabThickness = Length.FromInches(8.0),
            ClearCover = Length.FromInches(0.75),
            BarSizeX = Aci318RebarCatalog.No5,
            BarSizeY = Aci318RebarCatalog.No5,
            IsXBarOuterLayer = true,
            SteelYieldStrength = Stress.FromKsi(60.0),
        };

        Aci318SlabFlexureResult result = Aci318TwoWaySlab.EvaluateWoodArmerFlexure(
            Concrete4000Psi(),
            slabParams,
            12.0 * KipFtPerFtToNmPerM,
            8.0 * KipFtPerFtToNmPerM,
            3.0 * KipFtPerFtToNmPerM);

        Assert.True(result.IsPassing);
        BenchmarkAssert.WithinPercent(0.0018, result.MinimumSteelRatioRhoMin, TolerancePercent, label: "Slab.RhoMin");
        BenchmarkAssert.WithinPercent(16.0, result.MaxBarSpacing.ToInches(), TolerancePercent, label: "Slab.sMax");

        BenchmarkAssert.WithinPercent(6.9375, result.BottomX.EffectiveDepth.ToInches(), TolerancePercent, label: "Slab.dx");
        BenchmarkAssert.WithinPercent(6.3125, result.BottomY.EffectiveDepth.ToInches(), TolerancePercent, label: "Slab.dy");
        BenchmarkAssert.WithinPercent(0.50781, result.BottomX.GoverningSteelAreaPerFootIn2, TolerancePercent, label: "Slab.BotX.As");
        BenchmarkAssert.WithinPercent(7.3256, result.BottomX.ExactRequiredSpacing.ToInches(), TolerancePercent, label: "Slab.BotX.sReq");
        BenchmarkAssert.WithinPercent(7.0, result.BottomX.RecommendedSpacing.ToInches(), TolerancePercent, label: "Slab.BotX.sRec");
        Assert.Equal("#5 @ 7.0 in o.c.", result.BottomX.Callout);

        BenchmarkAssert.WithinPercent(0.40648, result.BottomY.GoverningSteelAreaPerFootIn2, TolerancePercent, label: "Slab.BotY.As");
        BenchmarkAssert.WithinPercent(9.1517, result.BottomY.ExactRequiredSpacing.ToInches(), TolerancePercent, label: "Slab.BotY.sReq");
        BenchmarkAssert.WithinPercent(9.0, result.BottomY.RecommendedSpacing.ToInches(), TolerancePercent, label: "Slab.BotY.sRec");
        Assert.Equal("#5 @ 9.0 in o.c.", result.BottomY.Callout);

        Assert.Equal("None required", result.TopX.Callout);
        Assert.Equal("None required", result.TopY.Callout);

        // Verify ShellElementResult FEA integration (centroid sagging + corner node hogging over column)
        double tMeters = Length.FromInches(8.0).Meters;
        ShellStressPoint centroid = ShellStressPoint.FromSectionResultants(
            0, 0, 0,
            -12.0 * KipFtPerFtToNmPerM, -8.0 * KipFtPerFtToNmPerM, -3.0 * KipFtPerFtToNmPerM,
            0, 0, tMeters);
        ShellStressPoint cornerHogging = ShellStressPoint.FromSectionResultants(
            0, 0, 0,
            10.0 * KipFtPerFtToNmPerM, 6.0 * KipFtPerFtToNmPerM, 2.0 * KipFtPerFtToNmPerM,
            0, 0, tMeters);

        var shellResult = new ShellElementResult(
            "SH-1",
            ShellElementType.MindlinQuad4,
            Length.FromInches(8.0),
            Area.FromSquareMeters(1.0),
            centroid,
            new Dictionary<string, ShellStressPoint> { ["N1"] = cornerHogging });

        Aci318SlabFlexureResult envelope = Aci318TwoWaySlab.EvaluateShellElementFlexure(
            Concrete4000Psi(),
            slabParams,
            shellResult,
            positiveMomentCausesBottomTension: false);

        Assert.True(envelope.IsPassing);
        BenchmarkAssert.WithinPercent(15.0, envelope.WoodArmerMoments.BottomMomentXKipFtPerFt, TolerancePercent, label: "ShellEnv.MxBot");
        BenchmarkAssert.WithinPercent(-12.0, envelope.WoodArmerMoments.TopMomentXKipFtPerFt, TolerancePercent, label: "ShellEnv.MxTop");
        Assert.True(envelope.TopX.GoverningSteelAreaPerFootIn2 > 0.0);

        string traceText = envelope.Trace.FormatPlainText();
        Assert.Contains("8.6.1.1", traceText, StringComparison.Ordinal);
        Assert.Contains("8.7.2.2", traceText, StringComparison.Ordinal);
    }

    [Fact]
    public void AciSp17_InteriorColumnPunchingShearWithUnbalancedMoment_MatchesPublishedWithin05Percent()
    {
        // ACI SP-17 / PCA Notes interior column:
        // c1 = c2 = 18 in, d = 6.75 in, f'c = 4000 psi, Vu = 125 kips, Mu1 = 50 kip-ft
        // b1 = b2 = 24.75 in, b0 = 99.0 in, alpha_s = 40, beta = 1.0, lambda_s = 1.0
        // vc = 4*sqrt(4000) = 252.982 psi, phi*vc = 189.737 psi, phi*Vc = 126.791 kips
        // gamma_f = 0.600, gamma_v = 0.400, Jc = 69492.50 in^4, c_AB = 12.375 in
        // v_direct = 187.056 psi, v_M = 42.738 psi, v_u,max = 229.794 psi, DCR = 1.2111 (requires shear reinf)
        var parameters = new Aci318PunchingShearParameters
        {
            ColumnLocation = Aci318ColumnLocation.Interior,
            ColumnDimensionC1 = Length.FromInches(18.0),
            ColumnDimensionC2 = Length.FromInches(18.0),
            EffectiveDepth = Length.FromInches(6.75),
        };

        var demands = new Aci318PunchingShearDemands
        {
            FactoredShear = Force.FromKips(125.0),
            UnbalancedMoment1 = Moment.FromKipFeet(50.0),
        };

        Aci318PunchingShearResult result = Aci318TwoWaySlab.EvaluatePunchingShear(
            Concrete4000Psi(),
            parameters,
            demands);

        BenchmarkAssert.WithinPercent(24.75, result.CriticalSectionB1.ToInches(), TolerancePercent, label: "PunchInt.b1");
        BenchmarkAssert.WithinPercent(99.0, result.CriticalPerimeterB0.ToInches(), TolerancePercent, label: "PunchInt.b0");
        BenchmarkAssert.WithinPercent(40.0, result.AlphaS, 0.001, label: "PunchInt.alphaS");
        BenchmarkAssert.WithinPercent(1.0, result.SizeEffectFactorLambdaS, 0.001, label: "PunchInt.lambdaS");
        BenchmarkAssert.WithinPercent(252.982, result.GoverningConcreteShearStressVc.ToPsi(), TolerancePercent, label: "PunchInt.vc");
        BenchmarkAssert.WithinPercent(189.737, result.DesignConcreteShearStressPhiVc.ToPsi(), TolerancePercent, label: "PunchInt.phiVcStress");
        BenchmarkAssert.WithinPercent(126.791, result.DesignConcreteShearCapacityPhiVc.ToKips(), TolerancePercent, label: "PunchInt.phiVcForce");
        BenchmarkAssert.WithinPercent(0.400, result.ShearTransferFactorGammaV1, TolerancePercent, label: "PunchInt.gammaV");
        BenchmarkAssert.WithinPercent(69_492.50, result.PolarMomentOfInertiaJc1In4, TolerancePercent, label: "PunchInt.Jc");
        BenchmarkAssert.WithinPercent(187.056, result.DirectShearStress.ToPsi(), TolerancePercent, label: "PunchInt.vDirect");
        BenchmarkAssert.WithinPercent(42.738, result.MomentTransferShearStress1.ToPsi(), TolerancePercent, label: "PunchInt.vM1");
        BenchmarkAssert.WithinPercent(229.794, result.MaxFactoredShearStress.ToPsi(), TolerancePercent, label: "PunchInt.vMax");
        BenchmarkAssert.WithinPercent(1.2111, result.GoverningDcr, TolerancePercent, label: "PunchInt.DCR");

        Assert.False(result.IsPassing);
        Assert.True(result.RequiresShearReinforcement);
        Assert.False(result.ExceedsMaxStudShearLimit);

        string traceText = result.Trace.FormatPlainText();
        Assert.Contains("22.6.4.1", traceText, StringComparison.Ordinal);
        Assert.Contains("22.6.5.2", traceText, StringComparison.Ordinal);
        Assert.Contains("8.4.4.2", traceText, StringComparison.Ordinal);
    }

    [Fact]
    public void AciSp17_EdgeColumnPunchingShearWithUnbalancedMoment_MatchesPublishedWithin05Percent()
    {
        // ACI SP-17 / PCA Notes edge column (3-sided critical section):
        // c1 = 16 in (perp to edge), c2 = 16 in (parallel to edge), d = 6.75 in, f'c = 4000 psi
        // Vu = 60 kips, Mu1 = 90 kip-ft (at critical section centroid)
        // b1 = 19.375 in, b2 = 22.75 in, b0 = 61.50 in, alpha_s = 30
        // gamma_v1 = 0.38089, c_AB = 6.1039 in, c_CD = 13.2711 in, Jc1 = 18255.87 in^4
        // v_direct = 144.535 psi, v_u,AB = 282.073 psi, v_u,CD = -154.500 psi, v_u,max = 282.073 psi
        var parameters = new Aci318PunchingShearParameters
        {
            ColumnLocation = Aci318ColumnLocation.Edge,
            ColumnDimensionC1 = Length.FromInches(16.0),
            ColumnDimensionC2 = Length.FromInches(16.0),
            EffectiveDepth = Length.FromInches(6.75),
        };

        var demands = new Aci318PunchingShearDemands
        {
            FactoredShear = Force.FromKips(60.0),
            UnbalancedMoment1 = Moment.FromKipFeet(90.0),
        };

        Aci318PunchingShearResult result = Aci318TwoWaySlab.EvaluatePunchingShear(
            Concrete4000Psi(),
            parameters,
            demands);

        BenchmarkAssert.WithinPercent(19.375, result.CriticalSectionB1.ToInches(), TolerancePercent, label: "PunchEdge.b1");
        BenchmarkAssert.WithinPercent(22.75, result.CriticalSectionB2.ToInches(), TolerancePercent, label: "PunchEdge.b2");
        BenchmarkAssert.WithinPercent(61.50, result.CriticalPerimeterB0.ToInches(), TolerancePercent, label: "PunchEdge.b0");
        BenchmarkAssert.WithinPercent(30.0, result.AlphaS, 0.001, label: "PunchEdge.alphaS");
        BenchmarkAssert.WithinPercent(0.38089, result.ShearTransferFactorGammaV1, TolerancePercent, label: "PunchEdge.gammaV");
        BenchmarkAssert.WithinPercent(6.1039, result.CentroidDistanceCab1.ToInches(), TolerancePercent, label: "PunchEdge.cAB");
        BenchmarkAssert.WithinPercent(13.2711, result.CentroidDistanceCcd1.ToInches(), TolerancePercent, label: "PunchEdge.cCD");
        BenchmarkAssert.WithinPercent(18_255.87, result.PolarMomentOfInertiaJc1In4, TolerancePercent, label: "PunchEdge.Jc1");
        BenchmarkAssert.WithinPercent(144.535, result.DirectShearStress.ToPsi(), TolerancePercent, label: "PunchEdge.vDirect");
        BenchmarkAssert.WithinPercent(282.073, result.InteriorFaceShearStress.ToPsi(), TolerancePercent, label: "PunchEdge.vAB");
        BenchmarkAssert.WithinPercent(-154.500, result.ExteriorFaceShearStress.ToPsi(), TolerancePercent, label: "PunchEdge.vCD");
        BenchmarkAssert.WithinPercent(282.073, result.MaxFactoredShearStress.ToPsi(), TolerancePercent, label: "PunchEdge.vMax");
        Assert.False(result.IsPassing);
        Assert.True(result.RequiresShearReinforcement);
    }

    [Fact]
    public void Aci318Section226_CornerColumnAndSizeEffectAspectRatioReduction_MatchClosedFormWithin05Percent()
    {
        // 1. Corner column (2-sided L-shaped critical section) with biaxial unbalanced moments:
        //    c1 = c2 = 16 in, d = 6.75 in, f'c = 4000 psi, Vu = 28 kips, Mu1 = 20 kip-ft, Mu2 = 15 kip-ft
        //    b1 = b2 = 19.375 in, b0 = 38.75 in, alpha_s = 20, gamma_v1 = gamma_v2 = 0.400
        //    c_AB = 4.84375 in, Jc = 10724.47 in^4
        //    v_u,A = 107.048 + 43.359 + 32.519 = 182.926 psi <= phi*vc = 189.737 psi (PASS)
        var cornerParams = new Aci318PunchingShearParameters
        {
            ColumnLocation = Aci318ColumnLocation.Corner,
            ColumnDimensionC1 = Length.FromInches(16.0),
            ColumnDimensionC2 = Length.FromInches(16.0),
            EffectiveDepth = Length.FromInches(6.75),
        };

        var cornerDemands = new Aci318PunchingShearDemands
        {
            FactoredShear = Force.FromKips(28.0),
            UnbalancedMoment1 = Moment.FromKipFeet(20.0),
            UnbalancedMoment2 = Moment.FromKipFeet(15.0),
        };

        Aci318PunchingShearResult cornerResult = Aci318TwoWaySlab.EvaluatePunchingShear(
            Concrete4000Psi(),
            cornerParams,
            cornerDemands);

        BenchmarkAssert.WithinPercent(38.75, cornerResult.CriticalPerimeterB0.ToInches(), TolerancePercent, label: "PunchCorner.b0");
        BenchmarkAssert.WithinPercent(20.0, cornerResult.AlphaS, 0.001, label: "PunchCorner.alphaS");
        BenchmarkAssert.WithinPercent(4.84375, cornerResult.CentroidDistanceCab1.ToInches(), TolerancePercent, label: "PunchCorner.cAB");
        BenchmarkAssert.WithinPercent(10_724.47, cornerResult.PolarMomentOfInertiaJc1In4, TolerancePercent, label: "PunchCorner.Jc1");
        BenchmarkAssert.WithinPercent(182.926, cornerResult.MaxFactoredShearStress.ToPsi(), TolerancePercent, label: "PunchCorner.vMax");
        Assert.True(cornerResult.IsPassing);

        // 2. Deep slab / mat foundation (d = 18 in > 10 in) with rectangular column (beta = 3.0):
        //    lambda_s = sqrt(2 / (1 + 18/10)) = 0.845154
        //    vc2 = (2 + 4/3) * 0.845154 * sqrt(4000) = 178.174 psi governs over vc1 = 4*lambda_s*sqrt(4000)
        var deepMatParams = new Aci318PunchingShearParameters
        {
            ColumnLocation = Aci318ColumnLocation.Interior,
            ColumnDimensionC1 = Length.FromInches(36.0),
            ColumnDimensionC2 = Length.FromInches(12.0),
            EffectiveDepth = Length.FromInches(18.0),
            ApplySizeEffectFactor = true,
        };

        Aci318PunchingShearResult deepMatResult = Aci318TwoWaySlab.EvaluatePunchingShear(
            Concrete4000Psi(),
            deepMatParams,
            new Aci318PunchingShearDemands { FactoredShear = Force.FromKips(350.0) });

        BenchmarkAssert.WithinPercent(3.0, deepMatResult.ColumnAspectRatioBeta, 0.001, label: "PunchDeep.beta");
        BenchmarkAssert.WithinPercent(0.845154, deepMatResult.SizeEffectFactorLambdaS, TolerancePercent, label: "PunchDeep.lambdaS");
        BenchmarkAssert.WithinPercent(178.174, deepMatResult.GoverningConcreteShearStressVc.ToPsi(), TolerancePercent, label: "PunchDeep.vc2Governs");
        Assert.Equal(deepMatResult.ConcreteShearStressVc2.Pascals, deepMatResult.GoverningConcreteShearStressVc.Pascals, precision: 6);
    }
}
