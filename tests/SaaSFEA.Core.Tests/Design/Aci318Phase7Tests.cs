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
}
