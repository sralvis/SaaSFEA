using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aci318;

/// <summary>
/// Specifies cross-section geometry, material properties, and detailing constraints for
/// ACI 318-19 automated reinforced concrete beam flexural sizing.
/// </summary>
public sealed record Aci318BeamSizingInput
{
    /// <summary>Gets the web width (<c>b_w</c>) of the beam.</summary>
    public required Length WebWidth { get; init; }

    /// <summary>Gets the optional effective flange width (<c>b_f</c>) for T-beams; defaults to <see cref="WebWidth"/>.</summary>
    public Length? EffectiveFlangeWidth { get; init; }

    /// <summary>Gets the optional flange thickness (<c>h_f</c>) for T-beams.</summary>
    public Length? FlangeThickness { get; init; }

    /// <summary>Gets the overall section depth (<c>h</c>).</summary>
    public required Length OverallDepth { get; init; }

    /// <summary>
    /// Gets the optional explicit effective depth (<c>d</c>) from the extreme compression fiber
    /// to the centroid of single-layer tension reinforcement. When omitted, <c>d</c> is computed
    /// from <see cref="OverallDepth"/>, <see cref="ClearCover"/>, <see cref="StirrupBar"/>, and bar diameter.
    /// </summary>
    public Length? EffectiveDepth { get; init; }

    /// <summary>
    /// Gets the optional depth from the extreme compression fiber to the centroid of compression steel (<c>d'</c>).
    /// When omitted, defaults to <c>ClearCover + d_stirrup + 0.5 * d_b</c>.
    /// </summary>
    public Length? CompressionSteelDepth { get; init; }

    /// <summary>Gets the clear concrete cover to transverse stirrups (default 1.5 in per ACI 318-19 Table 20.5.1.3.1).</summary>
    public Length ClearCover { get; init; } = Length.FromInches(1.5);

    /// <summary>Gets the transverse stirrup bar size used for cover and spacing geometry (default <c>#3</c>).</summary>
    public Aci318RebarSize StirrupBar { get; init; } = Aci318RebarCatalog.No3;

    /// <summary>Gets the nominal maximum coarse aggregate size (<c>d_agg</c>, default 0.75 in for Section 25.2.1).</summary>
    public Length MaxAggregateSize { get; init; } = Length.FromInches(0.75);

    /// <summary>Gets the specified yield strength of longitudinal reinforcement (<c>f_y</c>, default 60 ksi).</summary>
    public Stress SteelYieldStrength { get; init; } = Aci318CodeParameters.DefaultSteelYieldStrength;

    /// <summary>Gets the modulus of elasticity of reinforcement (<c>E_s</c>, default 29,000 ksi).</summary>
    public Stress SteelElasticModulus { get; init; } = Aci318CodeParameters.DefaultSteelElasticModulus;

    /// <summary>
    /// Gets the optional service-load steel stress (<c>f_s</c>) for ACI 318-19 Section 24.3.2 crack control.
    /// When omitted, defaults to <c>(2/3) * f_y</c> per Section 24.3.2.1.
    /// </summary>
    public Stress? ServiceSteelStress { get; init; }

    /// <summary>Gets whether doubly reinforced design is permitted when <c>M_u</c> exceeds tension-controlled singly reinforced capacity (default true).</summary>
    public bool AllowDoublyReinforced { get; init; } = true;

    /// <summary>Gets whether displaced concrete area (<c>0.85 * f'c * A'_s</c>) is deducted from compression steel force (default true).</summary>
    public bool DeductDisplacedConcreteInCompressionSteel { get; init; } = true;

    /// <summary>Gets the maximum number of horizontal reinforcement layers allowed for tension steel (1 or 2, default 2).</summary>
    public int MaxTensionLayers { get; init; } = 2;

    /// <summary>Gets the minimum clear vertical spacing between horizontal bar layers (default 1.0 in per ACI 318-19 Section 25.2.2).</summary>
    public Length VerticalLayerClearSpacing { get; init; } = Length.FromInches(1.0);

    /// <summary>Gets the candidate longitudinal bar sizes considered during practical layout selection (default <c>#4</c>–<c>#11</c>).</summary>
    public IReadOnlyList<Aci318RebarSize>? CandidateBarSizes { get; init; }

    /// <summary>Validates all beam sizing input geometry and detailing constraints.</summary>
    public void Validate()
    {
        GeometryGuard.EnsurePositive(WebWidth);
        GeometryGuard.EnsurePositive(OverallDepth);
        GeometryGuard.EnsureNonNegative(ClearCover);
        GeometryGuard.EnsurePositive(MaxAggregateSize);
        GeometryGuard.EnsurePositive(SteelYieldStrength.Pascals, nameof(SteelYieldStrength));
        GeometryGuard.EnsurePositive(SteelElasticModulus.Pascals, nameof(SteelElasticModulus));
        GeometryGuard.EnsurePositive(VerticalLayerClearSpacing);
        ArgumentNullException.ThrowIfNull(StirrupBar);

        if (MaxTensionLayers is < 1 or > 2)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxTensionLayers), "MaxTensionLayers must be 1 or 2.");
        }

        if (EffectiveDepth.HasValue)
        {
            GeometryGuard.EnsurePositive(EffectiveDepth.Value, nameof(EffectiveDepth));
            if (EffectiveDepth.Value.Meters >= OverallDepth.Meters)
            {
                throw new ArgumentOutOfRangeException(nameof(EffectiveDepth), "Effective depth (d) must be less than overall depth (h).");
            }
        }

        if (CompressionSteelDepth.HasValue)
        {
            GeometryGuard.EnsurePositive(CompressionSteelDepth.Value, nameof(CompressionSteelDepth));
            double refD = EffectiveDepth?.Meters ?? (OverallDepth.Meters - ClearCover.Meters - StirrupBar.Diameter.Meters);
            if (CompressionSteelDepth.Value.Meters >= refD)
            {
                throw new ArgumentOutOfRangeException(nameof(CompressionSteelDepth), "Compression steel depth (d') must be less than effective depth (d).");
            }
        }

        if (EffectiveFlangeWidth.HasValue)
        {
            GeometryGuard.EnsurePositive(EffectiveFlangeWidth.Value, nameof(EffectiveFlangeWidth));
            if (EffectiveFlangeWidth.Value.Meters < WebWidth.Meters)
            {
                throw new ArgumentOutOfRangeException(nameof(EffectiveFlangeWidth), "Effective flange width (b_f) cannot be less than web width (b_w).");
            }
        }

        if (FlangeThickness.HasValue)
        {
            GeometryGuard.EnsurePositive(FlangeThickness.Value, nameof(FlangeThickness));
            if (FlangeThickness.Value.Meters >= OverallDepth.Meters)
            {
                throw new ArgumentOutOfRangeException(nameof(FlangeThickness), "Flange thickness (h_f) must be less than overall depth (h).");
            }
        }

        if (ServiceSteelStress.HasValue)
        {
            GeometryGuard.EnsurePositive(ServiceSteelStress.Value.Pascals, nameof(ServiceSteelStress));
        }

        if (CandidateBarSizes is not null && CandidateBarSizes.Count == 0)
        {
            throw new ArgumentException("CandidateBarSizes cannot be empty when specified.", nameof(CandidateBarSizes));
        }
    }
}

/// <summary>
/// Describes a practical reinforced concrete bar layout (e.g., <c>4-#8</c>) with detailing compliance metrics.
/// </summary>
public sealed record Aci318RebarLayout(
    Aci318RebarSize BarSize,
    int BarCount,
    int LayerCount,
    IReadOnlyList<int> BarsPerLayer,
    Area TotalArea,
    Length EffectiveDepth,
    Length ExtremeLayerDepth,
    Length ActualClearSpacing,
    Length MinClearSpacingRequired,
    Length ActualCenterToCenterSpacing,
    Length MaxCrackControlSpacingAllowed,
    bool MeetsClearSpacing,
    bool MeetsCrackControlSpacing,
    double TotalWeightPerFootLb)
{
    /// <summary>Gets the concise engineering callout (e.g., <c>4-#8</c> or <c>6-#8 (2 layers)</c>).</summary>
    public string Callout => LayerCount > 1
        ? $"{BarCount}-{BarSize.Designation} ({LayerCount} layers)"
        : $"{BarCount}-{BarSize.Designation}";

    /// <summary>Gets the short bar callout without layer suffix (e.g., <c>4-#8</c>).</summary>
    public string ShortCallout => $"{BarCount}-{BarSize.Designation}";
}

/// <summary>
/// Complete result of an ACI 318-19 automated reinforced concrete beam flexural sizing run.
/// </summary>
public sealed record Aci318BeamSizingResult(
    Moment RequiredMoment,
    Area StrengthRequiredTensionSteelArea,
    Area MinimumTensionSteelArea,
    Area RequiredTensionSteelArea,
    Area RequiredCompressionSteelArea,
    bool IsDoublyReinforced,
    bool IsWebTBeam,
    double Beta1,
    double MinimumNetTensileStrainLimit,
    Length MaxTensionControlledNeutralAxisDepth,
    Length MaxTensionControlledBlockDepth,
    Length MaxCrackControlSpacing,
    Aci318RebarLayout? SelectedTensionLayout,
    Aci318RebarLayout? SelectedCompressionLayout,
    IReadOnlyList<Aci318RebarLayout> CandidateTensionLayouts,
    Aci318BeamFlexureResult? VerifiedFlexureResult,
    bool IsDesignValid,
    string StatusMessage,
    CalculationTrace Trace);

/// <summary>
/// Solves for required tension and compression flexural reinforcement (<c>A_s,req</c>, <c>A'_s,req</c>)
/// and selects practical ASTM rebar layouts for rectangular and T-section reinforced concrete beams
/// per ACI 318-19 Sections 9.3.3.1, 9.6.1.2, 22.2, 24.3.2, and 25.2.1.
/// </summary>
public static class Aci318BeamDesignSizer
{
    /// <summary>
    /// Computes the ACI 318-19 Section 9.6.1.2 minimum flexural tension steel area <c>A_s,min</c>.
    /// </summary>
    public static Area ComputeMinimumFlexuralSteel(Stress fc, Stress fy, Length webWidth, Length effectiveDepth)
    {
        double fcPsi = fc.ToPsi();
        double fyPsi = fy.ToPsi();
        GeometryGuard.EnsurePositive(fcPsi, nameof(fc));
        GeometryGuard.EnsurePositive(fyPsi, nameof(fy));
        GeometryGuard.EnsurePositive(webWidth);
        GeometryGuard.EnsurePositive(effectiveDepth);

        double bwIn = webWidth.ToInches();
        double dIn = effectiveDepth.ToInches();
        double asMin1In2 = (3.0 * Math.Sqrt(fcPsi) / fyPsi) * bwIn * dIn;
        double asMin2In2 = (200.0 / fyPsi) * bwIn * dIn;
        return Area.FromSquareInches(Math.Max(asMin1In2, asMin2In2));
    }

    /// <summary>
    /// Computes the ACI 318-19 Section 24.3.2 maximum crack-control center-to-center bar spacing <c>s_max</c>.
    /// </summary>
    /// <param name="serviceSteelStress">Service-load steel stress <c>f_s</c> (typically <c>(2/3) * f_y</c> per Section 24.3.2.1).</param>
    /// <param name="leastClearCoverToBarSurface">Least distance <c>c_c</c> from tension face to nearest surface of longitudinal tension reinforcement.</param>
    public static Length ComputeMaxCrackControlSpacing(Stress serviceSteelStress, Length leastClearCoverToBarSurface)
    {
        double fsPsi = serviceSteelStress.ToPsi();
        double ccIn = leastClearCoverToBarSurface.ToInches();
        GeometryGuard.EnsurePositive(fsPsi, nameof(serviceSteelStress));
        GeometryGuard.EnsureNonNegative(ccIn, nameof(leastClearCoverToBarSurface));

        double s1In = (15.0 * (40_000.0 / fsPsi)) - (2.5 * ccIn);
        double s2In = 12.0 * (40_000.0 / fsPsi);
        return Length.FromInches(Math.Max(0.0, Math.Min(s1In, s2In)));
    }

    /// <summary>
    /// Computes the ACI 318-19 Section 25.2.1 minimum clear horizontal spacing between parallel bars in a layer.
    /// </summary>
    public static Length ComputeMinimumClearBarSpacing(Length barDiameter, Length maxAggregateSize)
    {
        GeometryGuard.EnsurePositive(barDiameter);
        GeometryGuard.EnsurePositive(maxAggregateSize);

        double dbIn = barDiameter.ToInches();
        double dAggIn = maxAggregateSize.ToInches();
        double sClearMinIn = Math.Max(1.0, Math.Max(dbIn, (4.0 / 3.0) * dAggIn));
        return Length.FromInches(sClearMinIn);
    }

    /// <summary>
    /// Sizes flexural reinforcement and selects a practical bar layout for a rectangular or T-beam
    /// subjected to factored moment <paramref name="requiredMoment"/>.
    /// </summary>
    public static Aci318BeamSizingResult SizeFlexuralReinforcement(
        Material concreteMaterial,
        Aci318BeamSizingInput input,
        Moment requiredMoment)
    {
        ArgumentNullException.ThrowIfNull(concreteMaterial);
        ArgumentNullException.ThrowIfNull(input);
        input.Validate();

        Stress fc = Aci318CodeParameters.ExtractConcreteStrength(concreteMaterial);
        double fcPa = fc.Pascals;
        double fcPsi = fc.ToPsi();
        double fyPa = input.SteelYieldStrength.Pascals;
        double fyPsi = input.SteelYieldStrength.ToPsi();
        double esPa = input.SteelElasticModulus.Pascals;
        double epsTy = fyPa / esPa;
        double epsTMin = epsTy + 0.003; // ACI 318-19 Section 9.3.3.1 tension-controlled limit
        double phi = Aci318CodeParameters.PhiTensionControlled;
        double beta1 = Aci318CodeParameters.ComputeBeta1(fc);

        double bw = input.WebWidth.Meters;
        double bf = (input.EffectiveFlangeWidth ?? input.WebWidth).Meters;
        double hf = input.FlangeThickness?.Meters ?? 0.0;
        bool isTBeam = bf > bw + 1e-12 && hf > 0.0;
        double h = input.OverallDepth.Meters;
        double cover = input.ClearCover.Meters;
        double dStirrup = input.StirrupBar.Diameter.Meters;

        // Reference effective depth for initial theoretical sizing (default assumes #8 longitudinal bar if not explicitly given)
        double d = input.EffectiveDepth?.Meters ?? (h - cover - dStirrup - (0.5 * Aci318RebarCatalog.No8.Diameter.Meters));
        GeometryGuard.EnsurePositive(d, nameof(input.EffectiveDepth));
        double dPrime = input.CompressionSteelDepth?.Meters ?? (cover + dStirrup + (0.5 * Aci318RebarCatalog.No8.Diameter.Meters));

        double muNm = Math.Abs(GeometryGuard.EnsureFinite(requiredMoment.NewtonMeters, nameof(requiredMoment)));
        double mnReqNm = muNm / phi;

        var trace = new CalculationTraceBuilder();

        trace.Add(
            "ACI 318-19 Table 22.2.2.4.3",
            "Stress block factor beta_1",
            "beta_1 = clamp(0.85 - 0.05*(f'c - 4000)/1000, 0.65, 0.85)",
            $"f'c = {Aci318Format.Fmt(fcPsi, "F0")} psi, f_y = {Aci318Format.Fmt(fyPsi / 1000.0, "F1")} ksi",
            $"beta_1 = {Aci318Format.Fmt(beta1, "F4")}",
            beta1);

        // ACI 318-19 Section 9.3.3.1: nonprestressed beams shall be tension-controlled (eps_t >= eps_ty + 0.003)
        double cMax = (Aci318CodeParameters.UltimateConcreteStrain / (Aci318CodeParameters.UltimateConcreteStrain + epsTMin)) * d;
        double aMax = Math.Min(beta1 * cMax, h);

        trace.Add(
            "ACI 318-19 Section 9.3.3.1 & Table 21.2.2",
            "Net tensile strain limit and maximum tension-controlled stress block depth",
            "epsilon_t >= epsilon_ty + 0.003; c_max = (0.003 / (0.003 + epsilon_t,min)) * d; a_max = beta_1 * c_max",
            $"epsilon_ty = {Aci318Format.Fmt(epsTy, "F5")}, d = {Aci318Format.Fmt(Length.FromMeters(d).ToInches(), "F3")} in",
            $"epsilon_t,min = {Aci318Format.Fmt(epsTMin, "F5")}, c_max = {Aci318Format.Fmt(Length.FromMeters(cMax).ToInches(), "F3")} in, a_max = {Aci318Format.Fmt(Length.FromMeters(aMax).ToInches(), "F3")} in (phi = {Aci318Format.Fmt(phi, "F2")})",
            aMax);

        // Solve required tension and compression reinforcement areas
        bool isWebTBeam = false;
        bool isDoublyReinforced = false;
        bool geometryFeasible = true;
        string infeasibilityReason = string.Empty;
        double asStrengthM2 = 0.0;
        double asPrimeReqM2 = 0.0;

        if (mnReqNm > 0.0)
        {
            // Determine whether T-beam neutral axis falls in flange or web
            double mnFlangeFull = isTBeam ? 0.85 * fcPa * bf * hf * (d - (0.5 * hf)) : 0.0;
            bool behavesAsRectangularOfWidthBf = !isTBeam || (mnReqNm <= mnFlangeFull && hf <= aMax + 1e-12);

            if (behavesAsRectangularOfWidthBf)
            {
                double bEff = isTBeam ? bf : bw;
                double mnMaxSingly = 0.85 * fcPa * bEff * aMax * (d - (0.5 * aMax));

                if (mnReqNm <= mnMaxSingly + 1e-6)
                {
                    double disc = 1.0 - ((2.0 * mnReqNm) / (0.85 * fcPa * bEff * d * d));
                    double a = d * (1.0 - Math.Sqrt(Math.Max(0.0, disc)));
                    asStrengthM2 = (0.85 * fcPa * bEff * a) / fyPa;

                    trace.Add(
                        "ACI 318-19 Section 22.2",
                        isTBeam ? "Singly reinforced T-beam (compression block within flange)" : "Singly reinforced rectangular beam flexure sizing",
                        "M_n,req = M_u / phi; a = d * (1 - sqrt(1 - 2*M_n,req / (0.85*f'c*b*d^2))); A_s,req = 0.85*f'c*b*a / f_y",
                        $"M_u = {Aci318Format.Fmt(Moment.FromNewtonMeters(muNm).ToKipFeet(), "F2")} kip-ft, b = {Aci318Format.Fmt(Length.FromMeters(bEff).ToInches(), "F2")} in, a = {Aci318Format.Fmt(Length.FromMeters(a).ToInches(), "F3")} in <= a_max",
                        $"A_s,req(strength) = {Aci318Format.Fmt(Area.FromSquareMeters(asStrengthM2).ToSquareInches(), "F3")} in^2",
                        asStrengthM2);
                }
                else
                {
                    isDoublyReinforced = true;
                    if (!input.AllowDoublyReinforced)
                    {
                        geometryFeasible = false;
                        infeasibilityReason = "Factored moment exceeds singly reinforced tension-controlled capacity (Section 9.3.3.1) and doubly reinforced design is disabled.";
                    }
                    else
                    {
                        (geometryFeasible, infeasibilityReason, asStrengthM2, asPrimeReqM2) = SolveDoublyReinforcedCouple(
                            fcPa, fyPa, esPa, bEff, d, dPrime, cMax, aMax, mnReqNm, mnMaxSingly,
                            input.DeductDisplacedConcreteInCompressionSteel,
                            asBaseM2: (0.85 * fcPa * bEff * aMax) / fyPa,
                            trace);
                    }
                }
            }
            else
            {
                // True T-beam: compression block extends into web (a > hf)
                isWebTBeam = true;
                double cf = 0.85 * fcPa * (bf - bw) * hf;
                double asf = cf / fyPa;
                double mnf = cf * (d - (0.5 * hf));
                double mnwReq = Math.Max(0.0, mnReqNm - mnf);
                double mnwMax = 0.85 * fcPa * bw * aMax * (d - (0.5 * aMax));

                trace.Add(
                    "ACI 318-19 Section 22.2",
                    "T-beam flange overhang contribution (a > h_f)",
                    "C_f = 0.85*f'c*(b_f - b_w)*h_f; A_sf = C_f / f_y; M_nf = C_f * (d - h_f/2)",
                    $"b_f = {Aci318Format.Fmt(Length.FromMeters(bf).ToInches(), "F2")} in, b_w = {Aci318Format.Fmt(Length.FromMeters(bw).ToInches(), "F2")} in, h_f = {Aci318Format.Fmt(Length.FromMeters(hf).ToInches(), "F2")} in",
                    $"A_sf = {Aci318Format.Fmt(Area.FromSquareMeters(asf).ToSquareInches(), "F3")} in^2, M_nf = {Aci318Format.Fmt(Moment.FromNewtonMeters(mnf).ToKipFeet(), "F2")} kip-ft",
                    asf);

                if (mnwReq <= mnwMax + 1e-6)
                {
                    double disc = 1.0 - ((2.0 * mnwReq) / (0.85 * fcPa * bw * d * d));
                    double a = d * (1.0 - Math.Sqrt(Math.Max(0.0, disc)));
                    double asw = (0.85 * fcPa * bw * a) / fyPa;
                    asStrengthM2 = asf + asw;

                    trace.Add(
                        "ACI 318-19 Section 22.2",
                        "Singly reinforced T-beam web contribution",
                        "a = d * (1 - sqrt(1 - 2*M_nw,req / (0.85*f'c*b_w*d^2))); A_s,req = A_sf + 0.85*f'c*b_w*a / f_y",
                        $"M_nw,req = {Aci318Format.Fmt(Moment.FromNewtonMeters(mnwReq).ToKipFeet(), "F2")} kip-ft, a = {Aci318Format.Fmt(Length.FromMeters(a).ToInches(), "F3")} in",
                        $"A_s,req(strength) = {Aci318Format.Fmt(Area.FromSquareMeters(asStrengthM2).ToSquareInches(), "F3")} in^2",
                        asStrengthM2);
                }
                else
                {
                    isDoublyReinforced = true;
                    if (!input.AllowDoublyReinforced)
                    {
                        geometryFeasible = false;
                        infeasibilityReason = "Factored moment exceeds singly reinforced T-beam tension-controlled capacity (Section 9.3.3.1) and doubly reinforced design is disabled.";
                    }
                    else
                    {
                        double aswMax = (0.85 * fcPa * bw * aMax) / fyPa;
                        (geometryFeasible, infeasibilityReason, asStrengthM2, asPrimeReqM2) = SolveDoublyReinforcedCouple(
                            fcPa, fyPa, esPa, bw, d, dPrime, cMax, aMax, mnwReq, mnwMax,
                            input.DeductDisplacedConcreteInCompressionSteel,
                            asBaseM2: asf + aswMax,
                            trace);
                    }
                }
            }
        }

        // ACI 318-19 Section 9.6.1.2: Minimum flexural reinforcement
        Area asMin = ComputeMinimumFlexuralSteel(fc, input.SteelYieldStrength, input.WebWidth, Length.FromMeters(d));
        Area asStrength = Area.FromSquareMeters(asStrengthM2);
        Area asReq = Area.FromSquareMeters(Math.Max(asStrengthM2, asMin.SquareMeters));
        Area asPrimeReq = Area.FromSquareMeters(asPrimeReqM2);

        trace.Add(
            "ACI 318-19 Section 9.6.1.2",
            "Minimum flexural reinforcement governing check",
            "A_s,min = max(3*sqrt(f'c)/f_y, 200/f_y) * b_w * d; A_s,req = max(A_s,strength, A_s,min)",
            $"A_s,strength = {Aci318Format.Fmt(asStrength.ToSquareInches(), "F3")} in^2, A_s,min = {Aci318Format.Fmt(asMin.ToSquareInches(), "F3")} in^2",
            $"A_s,req = {Aci318Format.Fmt(asReq.ToSquareInches(), "F3")} in^2",
            asReq.SquareMeters);

        // ACI 318-19 Section 24.3.2: Crack-control maximum spacing s_max
        Stress fsService = input.ServiceSteelStress ?? (input.SteelYieldStrength * (2.0 / 3.0));
        Length ccLeast = Length.FromMeters(cover + dStirrup);
        Length sMaxCrack = ComputeMaxCrackControlSpacing(fsService, ccLeast);

        trace.Add(
            "ACI 318-19 Section 24.3.2",
            "Maximum crack-control bar spacing s_max",
            "s_max = min(15*(40000/f_s) - 2.5*c_c, 12*(40000/f_s))",
            $"f_s = {Aci318Format.Fmt(fsService.ToKsi(), "F2")} ksi, c_c = {Aci318Format.Fmt(ccLeast.ToInches(), "F3")} in",
            $"s_max = {Aci318Format.Fmt(sMaxCrack.ToInches(), "F3")} in",
            sMaxCrack.Meters);

        if (!geometryFeasible)
        {
            return new Aci318BeamSizingResult(
                RequiredMoment: Moment.FromNewtonMeters(muNm),
                StrengthRequiredTensionSteelArea: asStrength,
                MinimumTensionSteelArea: asMin,
                RequiredTensionSteelArea: asReq,
                RequiredCompressionSteelArea: asPrimeReq,
                IsDoublyReinforced: isDoublyReinforced,
                IsWebTBeam: isWebTBeam,
                Beta1: beta1,
                MinimumNetTensileStrainLimit: epsTMin,
                MaxTensionControlledNeutralAxisDepth: Length.FromMeters(cMax),
                MaxTensionControlledBlockDepth: Length.FromMeters(aMax),
                MaxCrackControlSpacing: sMaxCrack,
                SelectedTensionLayout: null,
                SelectedCompressionLayout: null,
                CandidateTensionLayouts: [],
                VerifiedFlexureResult: null,
                IsDesignValid: false,
                StatusMessage: infeasibilityReason,
                Trace: trace.Build());
        }

        // Enumerate and verify practical bar layouts
        IReadOnlyList<Aci318RebarSize> barCandidates = input.CandidateBarSizes ?? Aci318RebarCatalog.CommonBeamBars;

        Aci318RebarLayout? baseCompression = null;
        if (asPrimeReq.SquareMeters > 0.0)
        {
            baseCompression = SelectCompressionLayout(input, asPrimeReq, barCandidates);
            if (baseCompression is null)
            {
                return new Aci318BeamSizingResult(
                    RequiredMoment: Moment.FromNewtonMeters(muNm),
                    StrengthRequiredTensionSteelArea: asStrength,
                    MinimumTensionSteelArea: asMin,
                    RequiredTensionSteelArea: asReq,
                    RequiredCompressionSteelArea: asPrimeReq,
                    IsDoublyReinforced: isDoublyReinforced,
                    IsWebTBeam: isWebTBeam,
                    Beta1: beta1,
                    MinimumNetTensileStrainLimit: epsTMin,
                    MaxTensionControlledNeutralAxisDepth: Length.FromMeters(cMax),
                    MaxTensionControlledBlockDepth: Length.FromMeters(aMax),
                    MaxCrackControlSpacing: sMaxCrack,
                    SelectedTensionLayout: null,
                    SelectedCompressionLayout: null,
                    CandidateTensionLayouts: [],
                    VerifiedFlexureResult: null,
                    IsDesignValid: false,
                    StatusMessage: "No practical compression bar layout fits within the web width while satisfying ACI 318-19 Section 25.2.1 clear spacing.",
                    Trace: trace.Build());
            }
        }

        var validCandidates = new List<(Aci318RebarLayout TensionLayout, Aci318RebarLayout? CompressionLayout, Aci318BeamFlexureResult Flexure)>();

        foreach (Aci318RebarSize bar in barCandidates)
        {
            Aci318RebarLayout? layout = TryBuildTensionLayout(
                concreteMaterial,
                fcPa,
                fyPa,
                esPa,
                beta1,
                input,
                bar,
                asReq,
                asPrimeReq,
                sMaxCrack,
                epsTMin,
                baseCompression,
                barCandidates,
                dPrime,
                muNm,
                out Aci318RebarLayout? effectiveCompression,
                out Aci318BeamFlexureResult? flexureResult);

            if (layout is not null && flexureResult is not null)
            {
                validCandidates.Add((layout, effectiveCompression, flexureResult));
            }
        }

        // Order candidates: prefer 1 layer over 2 layers, then minimum total steel area, then fewest bars
        validCandidates.Sort((left, right) =>
        {
            int layerCmp = left.TensionLayout.LayerCount.CompareTo(right.TensionLayout.LayerCount);
            if (layerCmp != 0)
            {
                return layerCmp;
            }

            double leftArea = left.TensionLayout.TotalArea.SquareMeters + (left.CompressionLayout?.TotalArea.SquareMeters ?? 0.0);
            double rightArea = right.TensionLayout.TotalArea.SquareMeters + (right.CompressionLayout?.TotalArea.SquareMeters ?? 0.0);
            int areaCmp = leftArea.CompareTo(rightArea);
            if (areaCmp != 0)
            {
                return areaCmp;
            }

            return left.TensionLayout.BarCount.CompareTo(right.TensionLayout.BarCount);
        });

        if (validCandidates.Count == 0)
        {
            return new Aci318BeamSizingResult(
                RequiredMoment: Moment.FromNewtonMeters(muNm),
                StrengthRequiredTensionSteelArea: asStrength,
                MinimumTensionSteelArea: asMin,
                RequiredTensionSteelArea: asReq,
                RequiredCompressionSteelArea: asPrimeReq,
                IsDoublyReinforced: isDoublyReinforced,
                IsWebTBeam: isWebTBeam,
                Beta1: beta1,
                MinimumNetTensileStrainLimit: epsTMin,
                MaxTensionControlledNeutralAxisDepth: Length.FromMeters(cMax),
                MaxTensionControlledBlockDepth: Length.FromMeters(aMax),
                MaxCrackControlSpacing: sMaxCrack,
                SelectedTensionLayout: null,
                SelectedCompressionLayout: baseCompression,
                CandidateTensionLayouts: [],
                VerifiedFlexureResult: null,
                IsDesignValid: false,
                StatusMessage: "No practical tension bar layout satisfies ACI 318-19 strength, net tensile strain (§9.3.3.1), crack control (§24.3.2), and clear spacing (§25.2.1).",
                Trace: trace.Build());
        }

        (Aci318RebarLayout bestLayout, Aci318RebarLayout? selectedCompression, Aci318BeamFlexureResult verifiedFlexure) = validCandidates[0];
        var candidateList = validCandidates.Select(c => c.TensionLayout).ToList();

        trace.Add(
            "ACI 318-19 Section 25.2.1 & 24.3.2",
            "Selected practical tension reinforcement layout",
            "s_clear >= max(1.0 in, d_b, 4/3*d_agg); s_cc <= s_max",
            $"Layout = {bestLayout.Callout}, A_s,prov = {Aci318Format.Fmt(bestLayout.TotalArea.ToSquareInches(), "F2")} in^2, s_clear = {Aci318Format.Fmt(bestLayout.ActualClearSpacing.ToInches(), "F3")} in >= {Aci318Format.Fmt(bestLayout.MinClearSpacingRequired.ToInches(), "F3")} in, s_cc = {Aci318Format.Fmt(bestLayout.ActualCenterToCenterSpacing.ToInches(), "F3")} in <= {Aci318Format.Fmt(bestLayout.MaxCrackControlSpacingAllowed.ToInches(), "F3")} in",
            $"{bestLayout.Callout} (phi*M_n = {Aci318Format.Fmt(verifiedFlexure.DesignMoment.ToKipFeet(), "F2")} kip-ft, DCR = {Aci318Format.Fmt(verifiedFlexure.DemandCapacityRatio, "F3")}, eps_t = {Aci318Format.Fmt(verifiedFlexure.NetTensileStrain, "F5")})",
            bestLayout.TotalArea.SquareMeters);

        if (selectedCompression is not null)
        {
            trace.Add(
                "ACI 318-19 Section 25.2.1",
                "Selected practical compression reinforcement layout",
                "A'_s,prov >= A'_s,req; s_clear >= s_clear,min",
                $"Layout = {selectedCompression.Callout}, A'_s,prov = {Aci318Format.Fmt(selectedCompression.TotalArea.ToSquareInches(), "F2")} in^2 >= {Aci318Format.Fmt(asPrimeReq.ToSquareInches(), "F3")} in^2",
                $"{selectedCompression.Callout} (s_clear = {Aci318Format.Fmt(selectedCompression.ActualClearSpacing.ToInches(), "F3")} in)",
                selectedCompression.TotalArea.SquareMeters);
        }

        string status = selectedCompression is not null
            ? $"OK — {bestLayout.Callout} tension + {selectedCompression.Callout} compression (DCR = {Aci318Format.Fmt(verifiedFlexure.DemandCapacityRatio, "F3")})."
            : $"OK — {bestLayout.Callout} tension (DCR = {Aci318Format.Fmt(verifiedFlexure.DemandCapacityRatio, "F3")}).";

        return new Aci318BeamSizingResult(
            RequiredMoment: Moment.FromNewtonMeters(muNm),
            StrengthRequiredTensionSteelArea: asStrength,
            MinimumTensionSteelArea: asMin,
            RequiredTensionSteelArea: asReq,
            RequiredCompressionSteelArea: asPrimeReq,
            IsDoublyReinforced: isDoublyReinforced,
            IsWebTBeam: isWebTBeam,
            Beta1: beta1,
            MinimumNetTensileStrainLimit: epsTMin,
            MaxTensionControlledNeutralAxisDepth: Length.FromMeters(cMax),
            MaxTensionControlledBlockDepth: Length.FromMeters(aMax),
            MaxCrackControlSpacing: sMaxCrack,
            SelectedTensionLayout: bestLayout,
            SelectedCompressionLayout: selectedCompression,
            CandidateTensionLayouts: candidateList,
            VerifiedFlexureResult: verifiedFlexure,
            IsDesignValid: true,
            StatusMessage: status,
            Trace: trace.Build());
    }

    private static (bool Feasible, string Reason, double AsReqM2, double AsPrimeReqM2) SolveDoublyReinforcedCouple(
        double fcPa,
        double fyPa,
        double esPa,
        double bWidth,
        double d,
        double dPrime,
        double cMax,
        double aMax,
        double mnReqNm,
        double mnMaxSinglyNm,
        bool deductDisplacedConcrete,
        double asBaseM2,
        CalculationTraceBuilder trace)
    {
        if (dPrime >= cMax)
        {
            return (false, "Compression steel depth d' equals or exceeds c_max; section depth must be increased.", 0.0, 0.0);
        }

        double mn2 = mnReqNm - mnMaxSinglyNm;
        double epsPrime = Aci318CodeParameters.UltimateConcreteStrain * ((cMax - dPrime) / cMax);
        double fsPrime = Math.Min(esPa * epsPrime, fyPa);
        double concreteDeduct = (deductDisplacedConcrete && dPrime < aMax) ? 0.85 * fcPa : 0.0;
        double fsPrimeNet = fsPrime - concreteDeduct;

        if (fsPrimeNet <= 0.0)
        {
            return (false, "Net compression steel stress is non-positive; section depth must be increased.", 0.0, 0.0);
        }

        double csForce = mn2 / (d - dPrime);
        double asPrimeReq = csForce / fsPrimeNet;
        double as2 = csForce / fyPa;
        double asTotal = asBaseM2 + as2;

        trace.Add(
            "ACI 318-19 Section 22.2 & 9.3.3.1",
            "Doubly reinforced beam compression and additional tension steel",
            "M_n2 = M_n,req - M_n,max; A'_s = M_n2 / ((f'_s - 0.85*f'c)*(d - d')); A_s2 = M_n2 / (f_y*(d - d'))",
            $"M_n2 = {Aci318Format.Fmt(Moment.FromNewtonMeters(mn2).ToKipFeet(), "F2")} kip-ft, b = {Aci318Format.Fmt(Length.FromMeters(bWidth).ToInches(), "F2")} in, eps'_s = {Aci318Format.Fmt(epsPrime, "F5")}, f'_s = {Aci318Format.Fmt(Stress.FromPascals(fsPrime).ToKsi(), "F2")} ksi",
            $"A'_s,req = {Aci318Format.Fmt(Area.FromSquareMeters(asPrimeReq).ToSquareInches(), "F3")} in^2, A_s,req(strength) = {Aci318Format.Fmt(Area.FromSquareMeters(asTotal).ToSquareInches(), "F3")} in^2",
            asPrimeReq);

        return (true, string.Empty, asTotal, asPrimeReq);
    }

    private static Aci318RebarLayout? TryBuildTensionLayout(
        Material concreteMaterial,
        double fcPa,
        double fyPa,
        double esPa,
        double beta1,
        Aci318BeamSizingInput input,
        Aci318RebarSize bar,
        Area asReq,
        Area asPrimeReq,
        Length sMaxCrack,
        double epsTMin,
        Aci318RebarLayout? baseCompressionLayout,
        IReadOnlyList<Aci318RebarSize> barCandidates,
        double dPrimeFallback,
        double muNm,
        out Aci318RebarLayout? effectiveCompressionLayout,
        out Aci318BeamFlexureResult? verifiedFlexure)
    {
        effectiveCompressionLayout = baseCompressionLayout;
        verifiedFlexure = null;

        double bw = input.WebWidth.Meters;
        double bf = (input.EffectiveFlangeWidth ?? input.WebWidth).Meters;
        double hf = input.FlangeThickness?.Meters ?? 0.0;
        bool isTBeam = bf > bw + 1e-12 && hf > 0.0;
        double cover = input.ClearCover.Meters;
        double dStirrup = input.StirrupBar.Diameter.Meters;
        double db = bar.Diameter.Meters;
        Length sClearMin = ComputeMinimumClearBarSpacing(bar.Diameter, input.MaxAggregateSize);
        double availableCoreWidth = bw - (2.0 * cover) - (2.0 * dStirrup);

        if (availableCoreWidth <= db)
        {
            return null;
        }

        int maxBarsPerLayer = (int)Math.Floor((availableCoreWidth + sClearMin.Meters) / (db + sClearMin.Meters));
        if (maxBarsPerLayer < 2)
        {
            return null;
        }

        int maxTotalBars = maxBarsPerLayer * input.MaxTensionLayers;
        int minBarsForArea = Math.Max(2, (int)Math.Ceiling((asReq.SquareMeters - 1e-12) / bar.Area.SquareMeters));
        if (minBarsForArea > maxTotalBars)
        {
            return null;
        }

        // Single-layer extreme tension depth d_t
        double dt = input.EffectiveDepth?.Meters ?? (input.OverallDepth.Meters - cover - dStirrup - (0.5 * db));
        double verticalCenterSpacing = Math.Max(input.VerticalLayerClearSpacing.Meters, db) + db;

        for (int n = minBarsForArea; n <= maxTotalBars; n++)
        {
            int layers;
            int nBottom;
            int nSecond;
            IReadOnlyList<int> barsPerLayer;

            if (n <= maxBarsPerLayer)
            {
                layers = 1;
                nBottom = n;
                nSecond = 0;
                barsPerLayer = [nBottom];
            }
            else if (input.MaxTensionLayers >= 2)
            {
                layers = 2;
                nBottom = maxBarsPerLayer;
                nSecond = n - nBottom;
                // Keep bottom layer >= second layer and ensure at least 2 bars in second layer for symmetric tie-in
                if (nSecond == 1 && nBottom > 2)
                {
                    nBottom--;
                    nSecond++;
                }

                if (nSecond > nBottom || nBottom < 2)
                {
                    continue;
                }

                barsPerLayer = [nBottom, nSecond];
            }
            else
            {
                continue;
            }

            // Compute actual clear spacing and center-to-center spacing in the extreme tension (bottom) layer
            double actualClearSpacingM = (availableCoreWidth - (nBottom * db)) / (nBottom - 1);
            double actualCcSpacingM = actualClearSpacingM + db;
            bool meetsClear = actualClearSpacingM + 1e-9 >= sClearMin.Meters;
            bool meetsCrack = actualCcSpacingM <= sMaxCrack.Meters + 1e-9;

            if (!meetsClear || !meetsCrack)
            {
                continue;
            }

            // Compute actual effective depth to centroid of tension bars
            double dActual = layers == 1
                ? dt
                : ((nBottom * dt) + (nSecond * (dt - verticalCenterSpacing))) / n;

            if (dActual <= 0.0)
            {
                continue;
            }

            Area totalAs = bar.TotalArea(n);
            Aci318RebarLayout? compLayout = baseCompressionLayout;

            // Evaluate with current compression steel
            Aci318BeamFlexureResult? check = EvaluateCandidateLayout(
                concreteMaterial, input, totalAs, dActual, dt, compLayout, dPrimeFallback, muNm);
            if (check is null)
            {
                continue;
            }

            bool meetsStrain = check.NetTensileStrain + 1e-6 >= epsTMin;

            // If a 2-layer or rounded-up tension layout needs additional compression steel to maintain eps_t >= eps_t,min,
            // compute the exact compression steel area needed at c_max(d_t) and re-verify.
            if (!meetsStrain && input.AllowDoublyReinforced)
            {
                double cMaxDt = (Aci318CodeParameters.UltimateConcreteStrain / (Aci318CodeParameters.UltimateConcreteStrain + epsTMin)) * dt;
                double aMaxDt = Math.Min(beta1 * cMaxDt, input.OverallDepth.Meters);
                double ccMax = (isTBeam && aMaxDt > hf)
                    ? 0.85 * fcPa * ((bf * hf) + (bw * (aMaxDt - hf)))
                    : 0.85 * fcPa * (isTBeam ? bf : bw) * aMaxDt;
                double dPrimeUse = input.CompressionSteelDepth?.Meters ?? dPrimeFallback;

                if (dPrimeUse < cMaxDt)
                {
                    double epsPrime = Aci318CodeParameters.UltimateConcreteStrain * ((cMaxDt - dPrimeUse) / cMaxDt);
                    double fsPrime = Math.Min(esPa * epsPrime, fyPa);
                    double concreteDeduct = (input.DeductDisplacedConcreteInCompressionSteel && dPrimeUse < aMaxDt) ? 0.85 * fcPa : 0.0;
                    double fsPrimeNet = fsPrime - concreteDeduct;

                    if (fsPrimeNet > 0.0)
                    {
                        double csNeed = Math.Max(0.0, (totalAs.SquareMeters * fyPa) - ccMax);
                        double asPrimeNeed = Math.Max(asPrimeReq.SquareMeters, csNeed / fsPrimeNet);
                        Aci318RebarLayout? upgradedComp = SelectCompressionLayout(input, Area.FromSquareMeters(asPrimeNeed), barCandidates);
                        if (upgradedComp is not null)
                        {
                            Aci318BeamFlexureResult? recheck = EvaluateCandidateLayout(
                                concreteMaterial, input, totalAs, dActual, dt, upgradedComp, dPrimeFallback, muNm);
                            if (recheck is not null && recheck.NetTensileStrain + 1e-6 >= epsTMin)
                            {
                                compLayout = upgradedComp;
                                check = recheck;
                                meetsStrain = true;
                            }
                        }
                    }
                }
            }

            if (check.IsPassing && check.MeetsMinimumSteel && meetsStrain)
            {
                effectiveCompressionLayout = compLayout;
                verifiedFlexure = check;
                return new Aci318RebarLayout(
                    BarSize: bar,
                    BarCount: n,
                    LayerCount: layers,
                    BarsPerLayer: barsPerLayer,
                    TotalArea: totalAs,
                    EffectiveDepth: Length.FromMeters(dActual),
                    ExtremeLayerDepth: Length.FromMeters(dt),
                    ActualClearSpacing: Length.FromMeters(actualClearSpacingM),
                    MinClearSpacingRequired: sClearMin,
                    ActualCenterToCenterSpacing: Length.FromMeters(actualCcSpacingM),
                    MaxCrackControlSpacingAllowed: sMaxCrack,
                    MeetsClearSpacing: meetsClear,
                    MeetsCrackControlSpacing: meetsCrack,
                    TotalWeightPerFootLb: bar.TotalWeightPerFootLb(n));
            }
        }

        return null;
    }

    private static Aci318BeamFlexureResult? EvaluateCandidateLayout(
        Material concreteMaterial,
        Aci318BeamSizingInput input,
        Area totalAs,
        double dActual,
        double dt,
        Aci318RebarLayout? compressionLayout,
        double dPrimeFallback,
        double muNm)
    {
        Area compArea = compressionLayout?.TotalArea ?? Area.Zero;
        double cover = input.ClearCover.Meters;
        double dStirrup = input.StirrupBar.Diameter.Meters;
        Length compDepth = compressionLayout is not null
            ? Length.FromMeters(input.CompressionSteelDepth?.Meters ?? (cover + dStirrup + (0.5 * compressionLayout.BarSize.Diameter.Meters)))
            : Length.FromMeters(dPrimeFallback);

        if (compArea.SquareMeters > 0.0 && compDepth.Meters >= dActual)
        {
            return null;
        }

        var checkParams = new Aci318BeamParameters
        {
            WebWidth = input.WebWidth,
            EffectiveFlangeWidth = input.EffectiveFlangeWidth,
            FlangeThickness = input.FlangeThickness,
            OverallDepth = input.OverallDepth,
            EffectiveDepth = Length.FromMeters(dActual),
            ExtremeTensionDepth = Length.FromMeters(dt),
            TensionSteelArea = totalAs,
            CompressionSteelArea = compArea,
            CompressionSteelDepth = compArea.SquareMeters > 0.0 ? compDepth : Length.Zero,
            SteelYieldStrength = input.SteelYieldStrength,
            SteelElasticModulus = input.SteelElasticModulus,
            DeductDisplacedConcreteInCompressionSteel = input.DeductDisplacedConcreteInCompressionSteel,
        };

        return Aci318BeamFlexure.Evaluate(concreteMaterial, checkParams, Moment.FromNewtonMeters(muNm));
    }

    private static Aci318RebarLayout? SelectCompressionLayout(
        Aci318BeamSizingInput input,
        Area asPrimeReq,
        IReadOnlyList<Aci318RebarSize> barCandidates)
    {
        double bw = input.WebWidth.Meters;
        double cover = input.ClearCover.Meters;
        double dStirrup = input.StirrupBar.Diameter.Meters;
        double availableCoreWidth = bw - (2.0 * cover) - (2.0 * dStirrup);

        Aci318RebarLayout? best = null;

        foreach (Aci318RebarSize bar in barCandidates)
        {
            double db = bar.Diameter.Meters;
            if (availableCoreWidth <= db)
            {
                continue;
            }

            Length sClearMin = ComputeMinimumClearBarSpacing(bar.Diameter, input.MaxAggregateSize);
            int maxBarsPerLayer = (int)Math.Floor((availableCoreWidth + sClearMin.Meters) / (db + sClearMin.Meters));
            if (maxBarsPerLayer < 2)
            {
                continue;
            }

            int n = Math.Max(2, (int)Math.Ceiling((asPrimeReq.SquareMeters - 1e-12) / bar.Area.SquareMeters));
            if (n > maxBarsPerLayer)
            {
                continue;
            }

            double actualClearSpacingM = (availableCoreWidth - (n * db)) / (n - 1);
            double actualCcSpacingM = actualClearSpacingM + db;
            if (actualClearSpacingM + 1e-9 < sClearMin.Meters)
            {
                continue;
            }

            double dPrimeActual = input.CompressionSteelDepth?.Meters ?? (cover + dStirrup + (0.5 * db));
            var candidate = new Aci318RebarLayout(
                BarSize: bar,
                BarCount: n,
                LayerCount: 1,
                BarsPerLayer: [n],
                TotalArea: bar.TotalArea(n),
                EffectiveDepth: Length.FromMeters(dPrimeActual),
                ExtremeLayerDepth: Length.FromMeters(dPrimeActual),
                ActualClearSpacing: Length.FromMeters(actualClearSpacingM),
                MinClearSpacingRequired: sClearMin,
                ActualCenterToCenterSpacing: Length.FromMeters(actualCcSpacingM),
                MaxCrackControlSpacingAllowed: Length.Zero,
                MeetsClearSpacing: true,
                MeetsCrackControlSpacing: true,
                TotalWeightPerFootLb: bar.TotalWeightPerFootLb(n));

            if (best is null
                || candidate.TotalArea.SquareMeters < best.TotalArea.SquareMeters - 1e-12
                || (Math.Abs(candidate.TotalArea.SquareMeters - best.TotalArea.SquareMeters) <= 1e-12 && candidate.BarCount < best.BarCount))
            {
                best = candidate;
            }
        }

        return best;
    }
}
