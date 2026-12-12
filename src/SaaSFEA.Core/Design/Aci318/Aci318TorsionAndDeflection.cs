using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aci318;

/// <summary>
/// Classifies the torsional loading mechanism per ACI 318-19 Section 22.7.3.
/// </summary>
public enum Aci318TorsionType
{
    /// <summary>
    /// Equilibrium torsion (ACI 318-19 Section 22.7.3.1): torsion is required to maintain equilibrium
    /// and cannot be reduced by redistribution (<c>T_u,design = T_u</c>).
    /// </summary>
    Equilibrium = 0,

    /// <summary>
    /// Compatibility torsion (ACI 318-19 Section 22.7.3.2): in a statically indeterminate structure where
    /// redistribution of internal forces can occur after cracking, design torsion may be reduced to
    /// <c>T_u,design = min(T_u, phi * T_cr)</c>.
    /// </summary>
    Compatibility = 1,
}

/// <summary>
/// Specifies the support and loading boundary condition used to compute elastic beam deflections
/// from service bending moments (<c>Delta = K * M * L^2 / (E_c * I_e)</c>).
/// </summary>
public enum Aci318DeflectionSupportCondition
{
    /// <summary>Simply supported span with uniform distributed load (<c>K = 5/48</c> using midspan <c>M = w*L^2/8</c>).</summary>
    SimplySupportedUniform = 0,

    /// <summary>Simply supported span with concentrated load at midspan (<c>K = 1/12</c> using midspan <c>M = P*L/4</c>).</summary>
    SimplySupportedMidspanPoint = 1,

    /// <summary>Cantilever span with uniform distributed load (<c>K = 1/4</c> using support <c>M = w*L^2/2</c>).</summary>
    CantileverUniform = 2,

    /// <summary>Cantilever span with concentrated load at free tip (<c>K = 1/3</c> using support <c>M = P*L</c>).</summary>
    CantileverTipPoint = 3,

    /// <summary>Fixed-fixed span with uniform distributed load (<c>K = 1/32</c> using fixed-end <c>M = w*L^2/12</c>).</summary>
    FixedFixedUniform = 4,

    /// <summary>Custom deflection factor <c>K</c> specified via <see cref="Aci318DeflectionInput.CustomDeflectionFactorK"/>.</summary>
    CustomFactor = 5,
}

/// <summary>
/// Specifies cross-section geometry, reinforcement details, and torsional parameters
/// for an ACI 318-19 Section 22.7 combined torsion and shear evaluation.
/// </summary>
public sealed record Aci318TorsionParameters
{
    /// <summary>Gets the web width (<c>b_w</c>) of the beam.</summary>
    public required Length WebWidth { get; init; }

    /// <summary>Gets the overall section depth (<c>h</c>).</summary>
    public required Length OverallDepth { get; init; }

    /// <summary>Gets the effective flexural/shear depth (<c>d</c>).</summary>
    public required Length EffectiveDepth { get; init; }

    /// <summary>Gets the clear concrete cover to the outer face of the closed stirrup (<c>c_c</c>, default 1.5 in).</summary>
    public Length ClearCover { get; init; } = Length.FromInches(1.5);

    /// <summary>Gets the closed stirrup bar diameter (<c>d_bt</c>, default 0.50 in for #4 stirrup).</summary>
    public Length StirrupBarDiameter { get; init; } = Length.FromInches(0.50);

    /// <summary>
    /// Gets an optional explicit horizontal center-to-center dimension of the closed stirrup (<c>x_1</c>).
    /// When omitted, computed as <c>b_w - 2 * c_c - d_bt</c>.
    /// </summary>
    public Length? ClosedStirrupWidthX1 { get; init; }

    /// <summary>
    /// Gets an optional explicit vertical center-to-center dimension of the closed stirrup (<c>y_1</c>).
    /// When omitted, computed as <c>h - 2 * c_c - d_bt</c>.
    /// </summary>
    public Length? ClosedStirrupHeightY1 { get; init; }

    /// <summary>
    /// Gets the number of overhanging flanges contributing to <c>A_cp</c> and <c>p_cp</c>
    /// (0 = rectangular, 1 = L-beam / spandrel, 2 = T-beam; default 0).
    /// </summary>
    public int OverhangingFlangeCount { get; init; }

    /// <summary>
    /// Gets the overhanging flange width on each side (<c>b_ov</c>, capped per ACI 318-19 Section 9.2.4.4
    /// at <c>min(h - h_f, 4 * h_f)</c> when <see cref="OverhangingFlangeCount"/> &gt; 0).
    /// </summary>
    public Length OverhangingFlangeWidth { get; init; } = Length.Zero;

    /// <summary>Gets the flange thickness (<c>h_f</c>) when <see cref="OverhangingFlangeCount"/> &gt; 0.</summary>
    public Length FlangeThickness { get; init; } = Length.Zero;

    /// <summary>Gets an optional override for the gross area enclosed by outside perimeter (<c>A_cp</c>).</summary>
    public Area? AreaEnclosedByOutsidePerimeterOverride { get; init; }

    /// <summary>Gets an optional override for the outside perimeter of the concrete cross section (<c>p_cp</c>).</summary>
    public Length? OutsidePerimeterOverride { get; init; }

    /// <summary>Gets whether the section is a hollow box section (uses ACI 318-19 Eq. 22.7.7.1b instead of Eq. 22.7.7.1a).</summary>
    public bool IsHollowSection { get; init; }

    /// <summary>
    /// Gets the gross concrete wall area (<c>A_g</c>) for hollow sections (used in <c>T_th</c> and <c>T_cr</c>
    /// per Section 22.7.4.1 / 22.7.5.1). Ignored for solid sections where <c>A_g = A_cp</c>.
    /// </summary>
    public Area? HollowGrossConcreteArea { get; init; }

    /// <summary>Gets the specified yield strength of longitudinal torsional reinforcement (<c>f_y</c>, default 60 ksi).</summary>
    public Stress LongitudinalYieldStrength { get; init; } = Aci318CodeParameters.DefaultSteelYieldStrength;

    /// <summary>Gets the specified yield strength of closed transverse stirrups (<c>f_yt</c>, default 60 ksi).</summary>
    public Stress TransverseYieldStrength { get; init; } = Aci318CodeParameters.DefaultSteelYieldStrength;

    /// <summary>Gets the lightweight concrete modification factor (<c>lambda</c>, default 1.0).</summary>
    public double LightweightFactorLambda { get; init; } = 1.0;

    /// <summary>
    /// Gets the compression diagonal strut angle (<c>theta</c>) in degrees per ACI 318-19 Section 22.7.6.1.2
    /// (must be between 30 and 60 degrees; default 45 degrees for nonprestressed members).
    /// </summary>
    public double CompressionStrutAngleDegrees { get; init; } = 45.0;

    /// <summary>Gets the torsional loading classification (Equilibrium or Compatibility, default Equilibrium).</summary>
    public Aci318TorsionType TorsionType { get; init; } = Aci318TorsionType.Equilibrium;

    /// <summary>
    /// Gets the optional provided closed transverse stirrup area for a single leg (<c>A_t,prov</c>)
    /// at spacing <see cref="ProvidedStirrupSpacing"/>. Used for capacity verification when positive.
    /// </summary>
    public Area ProvidedSingleLegStirrupArea { get; init; } = Area.Zero;

    /// <summary>Gets the optional provided center-to-center spacing of closed stirrups (<c>s_prov</c>).</summary>
    public Length ProvidedStirrupSpacing { get; init; } = Length.Zero;

    /// <summary>Gets the optional provided total longitudinal torsional reinforcement area (<c>A_l,prov</c>).</summary>
    public Area ProvidedLongitudinalTorsionSteelArea { get; init; } = Area.Zero;

    /// <summary>Validates all torsional section geometry and material inputs.</summary>
    public void Validate()
    {
        GeometryGuard.EnsurePositive(WebWidth);
        GeometryGuard.EnsurePositive(OverallDepth);
        GeometryGuard.EnsurePositive(EffectiveDepth);
        GeometryGuard.EnsureNonNegative(ClearCover);
        GeometryGuard.EnsureNonNegative(StirrupBarDiameter);
        GeometryGuard.EnsurePositive(LongitudinalYieldStrength.Pascals, nameof(LongitudinalYieldStrength));
        GeometryGuard.EnsurePositive(TransverseYieldStrength.Pascals, nameof(TransverseYieldStrength));
        GeometryGuard.EnsurePositive(LightweightFactorLambda);
        GeometryGuard.EnsureNonNegative(ProvidedSingleLegStirrupArea);
        GeometryGuard.EnsureNonNegative(ProvidedStirrupSpacing);
        GeometryGuard.EnsureNonNegative(ProvidedLongitudinalTorsionSteelArea);

        if (EffectiveDepth.Meters > OverallDepth.Meters)
        {
            throw new ArgumentOutOfRangeException(nameof(EffectiveDepth), "Effective depth (d) cannot exceed overall depth (h).");
        }

        if (OverhangingFlangeCount is < 0 or > 2)
        {
            throw new ArgumentOutOfRangeException(nameof(OverhangingFlangeCount), "Overhanging flange count must be 0 (rectangular), 1 (L-beam), or 2 (T-beam).");
        }

        if (OverhangingFlangeCount > 0)
        {
            GeometryGuard.EnsurePositive(OverhangingFlangeWidth);
            GeometryGuard.EnsurePositive(FlangeThickness);
            if (FlangeThickness.Meters >= OverallDepth.Meters)
            {
                throw new ArgumentOutOfRangeException(nameof(FlangeThickness), "Flange thickness (h_f) must be less than overall depth (h).");
            }
        }

        if (ClosedStirrupWidthX1.HasValue)
        {
            GeometryGuard.EnsurePositive(ClosedStirrupWidthX1.Value, nameof(ClosedStirrupWidthX1));
        }

        if (ClosedStirrupHeightY1.HasValue)
        {
            GeometryGuard.EnsurePositive(ClosedStirrupHeightY1.Value, nameof(ClosedStirrupHeightY1));
        }

        if (AreaEnclosedByOutsidePerimeterOverride.HasValue)
        {
            GeometryGuard.EnsurePositive(AreaEnclosedByOutsidePerimeterOverride.Value, nameof(AreaEnclosedByOutsidePerimeterOverride));
        }

        if (OutsidePerimeterOverride.HasValue)
        {
            GeometryGuard.EnsurePositive(OutsidePerimeterOverride.Value, nameof(OutsidePerimeterOverride));
        }

        if (IsHollowSection && HollowGrossConcreteArea.HasValue)
        {
            GeometryGuard.EnsurePositive(HollowGrossConcreteArea.Value, nameof(HollowGrossConcreteArea));
        }

        if (double.IsNaN(CompressionStrutAngleDegrees) || CompressionStrutAngleDegrees < 30.0 || CompressionStrutAngleDegrees > 60.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(CompressionStrutAngleDegrees),
                "Compression strut angle theta must be between 30 and 60 degrees per ACI 318-19 Section 22.7.6.1.2.");
        }
    }
}

/// <summary>
/// Results of an ACI 318-19 Section 22.7 combined torsion and shear interaction check and reinforcement design.
/// </summary>
public sealed record Aci318TorsionShearResult(
    Moment FactoredTorsion,
    Moment DesignTorsion,
    Force FactoredShear,
    Area AreaEnclosedByOutsidePerimeterAcp,
    Length OutsidePerimeterPcp,
    Area ClosedStirrupAreaAoh,
    Area ShearFlowAreaAo,
    Length ClosedStirrupPerimeterPh,
    Moment ThresholdTorsionTth,
    Moment DesignThresholdTorsionPhiTth,
    Moment CrackingTorsionTcr,
    Moment DesignCrackingTorsionPhiTcr,
    bool IsTorsionRequired,
    bool WasReducedForCompatibility,
    Force ConcreteShearStrengthVc,
    Stress ShearStressVu,
    Stress TorsionalStressVtu,
    Stress CombinedShearTorsionStress,
    Stress MaxAllowableCombinedStress,
    double CrossSectionStressDcr,
    bool ExceedsCrossSectionLimit,
    double RequiredTorsionStirrupRatioAtOverSIn2PerIn,
    double RequiredShearStirrupRatioAvOverSIn2PerIn,
    double RequiredCombinedStirrupRatioIn2PerIn,
    double MinimumCombinedStirrupRatioIn2PerIn,
    double GoverningCombinedStirrupRatioIn2PerIn,
    Length MaxTorsionStirrupSpacing,
    Area RequiredLongitudinalTorsionSteelStrength,
    Area MinimumLongitudinalTorsionSteel,
    Area GoverningLongitudinalTorsionSteel,
    double? ProvidedStirrupDcr,
    double? ProvidedLongitudinalSteelDcr,
    double GoverningDcr,
    bool IsPassing,
    CalculationTrace Trace);

/// <summary>
/// Specifies beam geometry, reinforcement, span, and service load moments for an ACI 318-19 Section 24.2
/// cracked serviceability deflection evaluation.
/// </summary>
public sealed record Aci318DeflectionInput
{
    /// <summary>Gets the clear or center-to-center design span length (<c>L</c>).</summary>
    public required Length SpanLength { get; init; }

    /// <summary>Gets the web width (<c>b_w</c>) of the beam.</summary>
    public required Length WebWidth { get; init; }

    /// <summary>Gets the optional effective compression flange width (<c>b_f</c>) for T-beams; defaults to <see cref="WebWidth"/>.</summary>
    public Length? EffectiveFlangeWidth { get; init; }

    /// <summary>Gets the optional flange thickness (<c>h_f</c>) for T-beams.</summary>
    public Length? FlangeThickness { get; init; }

    /// <summary>Gets the overall section depth (<c>h</c>).</summary>
    public required Length OverallDepth { get; init; }

    /// <summary>Gets the effective depth from extreme compression fiber to tension steel centroid (<c>d</c>).</summary>
    public required Length EffectiveDepth { get; init; }

    /// <summary>Gets the area of longitudinal tension reinforcement (<c>A_s</c>).</summary>
    public required Area TensionSteelArea { get; init; }

    /// <summary>Gets the optional area of longitudinal compression reinforcement (<c>A'_s</c>, default 0).</summary>
    public Area CompressionSteelArea { get; init; } = Area.Zero;

    /// <summary>Gets the depth from extreme compression fiber to compression steel centroid (<c>d'</c>, default 0).</summary>
    public Length CompressionSteelDepth { get; init; } = Length.Zero;

    /// <summary>Gets the modulus of elasticity of reinforcing steel (<c>E_s</c>, default 29,000 ksi).</summary>
    public Stress SteelElasticModulus { get; init; } = Aci318CodeParameters.DefaultSteelElasticModulus;

    /// <summary>
    /// Gets an optional override for the concrete modulus of elasticity (<c>E_c</c>).
    /// When omitted, computed per ACI 318-19 Section 19.2.2.1(b) as <c>57,000 * sqrt(f'c)</c> psi.
    /// </summary>
    public Stress? ConcreteElasticModulus { get; init; }

    /// <summary>Gets the lightweight concrete modification factor (<c>lambda</c>, default 1.0).</summary>
    public double LightweightFactorLambda { get; init; } = 1.0;

    /// <summary>Gets the unfactored service dead-load bending moment (<c>M_D</c>).</summary>
    public required Moment ServiceDeadMoment { get; init; }

    /// <summary>Gets the unfactored service live-load bending moment (<c>M_L</c>, default 0).</summary>
    public Moment ServiceLiveMoment { get; init; } = Moment.Zero;

    /// <summary>
    /// Gets the fraction of service live load that is sustained over time (<c>0.0 &lt;= alpha_L &lt;= 1.0</c>, default 0.0).
    /// Sustained moment is <c>M_sus = M_D + alpha_L * M_L</c>.
    /// </summary>
    public double SustainedLiveLoadFraction { get; init; }

    /// <summary>
    /// Gets the sustained load duration in months for ACI 318-19 Table 24.2.4.1.3 time-dependent factor <c>xi</c>
    /// (3 mo = 1.0, 6 mo = 1.2, 12 mo = 1.4, &gt;= 60 mo = 2.0; default 60 months).
    /// </summary>
    public double SustainedDurationMonths { get; init; } = 60.0;

    /// <summary>Gets an optional direct override for the ACI 318-19 Table 24.2.4.1.3 time-dependent factor <c>xi</c>.</summary>
    public double? TimeDependentFactorXiOverride { get; init; }

    /// <summary>Gets the support/loading condition used to compute elastic deflections (default <see cref="Aci318DeflectionSupportCondition.SimplySupportedUniform"/>).</summary>
    public Aci318DeflectionSupportCondition SupportCondition { get; init; } = Aci318DeflectionSupportCondition.SimplySupportedUniform;

    /// <summary>
    /// Gets the custom dimensionless deflection factor <c>K</c> in <c>Delta = K * M * L^2 / (E_c * I_e)</c>
    /// when <see cref="SupportCondition"/> is <see cref="Aci318DeflectionSupportCondition.CustomFactor"/>.
    /// </summary>
    public double CustomDeflectionFactorK { get; init; } = 5.0 / 48.0;

    /// <summary>Gets the allowable immediate live-load deflection span ratio denominator (e.g., 360 for <c>L/360</c> per Table 24.2.2).</summary>
    public double LiveLoadDeflectionLimitRatio { get; init; } = 360.0;

    /// <summary>Gets the allowable post-attachment total deflection span ratio denominator (e.g., 240 for <c>L/240</c> or 480 for <c>L/480</c> per Table 24.2.2).</summary>
    public double TotalDeflectionLimitRatio { get; init; } = 240.0;

    /// <summary>Validates all deflection section and service-load inputs.</summary>
    public void Validate()
    {
        GeometryGuard.EnsurePositive(SpanLength);
        GeometryGuard.EnsurePositive(WebWidth);
        GeometryGuard.EnsurePositive(OverallDepth);
        GeometryGuard.EnsurePositive(EffectiveDepth);
        GeometryGuard.EnsurePositive(TensionSteelArea);
        GeometryGuard.EnsureNonNegative(CompressionSteelArea);
        GeometryGuard.EnsureNonNegative(CompressionSteelDepth);
        GeometryGuard.EnsurePositive(SteelElasticModulus.Pascals, nameof(SteelElasticModulus));
        GeometryGuard.EnsurePositive(LightweightFactorLambda);
        GeometryGuard.EnsureNonNegative(SustainedDurationMonths);
        GeometryGuard.EnsurePositive(LiveLoadDeflectionLimitRatio);
        GeometryGuard.EnsurePositive(TotalDeflectionLimitRatio);

        if (EffectiveDepth.Meters > OverallDepth.Meters)
        {
            throw new ArgumentOutOfRangeException(nameof(EffectiveDepth), "Effective depth (d) cannot exceed overall depth (h).");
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

        if (CompressionSteelArea.SquareMeters > 0.0 && CompressionSteelDepth.Meters >= EffectiveDepth.Meters)
        {
            throw new ArgumentOutOfRangeException(nameof(CompressionSteelDepth), "Compression steel depth (d') must be less than effective depth (d).");
        }

        if (ConcreteElasticModulus.HasValue)
        {
            GeometryGuard.EnsurePositive(ConcreteElasticModulus.Value.Pascals, nameof(ConcreteElasticModulus));
        }

        if (double.IsNaN(SustainedLiveLoadFraction) || SustainedLiveLoadFraction < 0.0 || SustainedLiveLoadFraction > 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(SustainedLiveLoadFraction), "Sustained live load fraction must be in [0, 1].");
        }

        if (TimeDependentFactorXiOverride.HasValue)
        {
            GeometryGuard.EnsureNonNegative(TimeDependentFactorXiOverride.Value, nameof(TimeDependentFactorXiOverride));
        }

        if (SupportCondition == Aci318DeflectionSupportCondition.CustomFactor)
        {
            GeometryGuard.EnsurePositive(CustomDeflectionFactorK, nameof(CustomDeflectionFactorK));
        }
    }
}

/// <summary>
/// Results of an ACI 318-19 Section 24.2 cracked serviceability deflection evaluation using
/// Bischoff's effective moment of inertia (Eq. 24.2.3.5a) and long-term multiplier <c>lambda_delta</c> (Section 24.2.4).
/// </summary>
public sealed record Aci318DeflectionResult(
    Stress ConcreteElasticModulusEc,
    double ModularRatioN,
    Stress ModulusOfRuptureFr,
    Inertia GrossMomentOfInertiaIg,
    Length TensionFiberDistanceYt,
    Moment CrackingMomentMcr,
    Length CrackedNeutralAxisDepth,
    Inertia CrackedMomentOfInertiaIcr,
    Inertia EffectiveMomentOfInertiaDead,
    Inertia EffectiveMomentOfInertiaDeadPlusLive,
    Inertia EffectiveMomentOfInertiaSustained,
    bool IsCrackedUnderDeadLoad,
    bool IsCrackedUnderDeadPlusLive,
    double DeflectionFactorK,
    Length ImmediateDeadDeflection,
    Length ImmediateDeadPlusLiveDeflection,
    Length ImmediateLiveDeflection,
    Length ImmediateSustainedDeflection,
    double CompressionSteelRatioRhoPrime,
    double TimeDependentFactorXi,
    double LongTermMultiplierLambdaDelta,
    Length AdditionalLongTermDeflection,
    Length TotalPostAttachmentDeflection,
    Length TotalDeflection,
    Length AllowableLiveLoadDeflection,
    Length AllowableTotalDeflection,
    double LiveLoadDcr,
    double TotalPostAttachmentDcr,
    double GoverningDcr,
    bool IsPassing,
    CalculationTrace Trace);

/// <summary>
/// Evaluates ACI 318-19 Section 22.7 combined torsion and shear interaction and
/// Section 24.2 serviceability cracked beam deflections (Bischoff <c>I_e</c> and <c>lambda_delta</c>)
/// with structured step-by-step <see cref="CalculationTrace"/> citations.
/// </summary>
public static class Aci318TorsionAndDeflection
{
    /// <summary>Maximum <c>sqrt(f'c)</c> allowed by ACI 318-19 Section 22.7.2.1 and Section 22.5.3.1 (100 psi).</summary>
    private const double MaxSqrtFcPsi = 100.0;

    /// <summary>Maximum yield strength for torsional reinforcement per ACI 318-19 Table 20.2.2.4a (60,000 psi).</summary>
    private const double MaxTorsionSteelYieldPsi = 60_000.0;

    /// <summary>
    /// Evaluates ACI 318-19 Section 22.7 combined torsion and shear interaction for a reinforced concrete beam,
    /// including threshold torsion <c>T_th</c>, cracking torsion <c>T_cr</c>, Eq. 22.7.7.1a/b cross-section stress
    /// adequacy, required closed stirrup reinforcement <c>A_t/s</c>, combined <c>(A_v + 2*A_t)/s</c>, and
    /// longitudinal torsional reinforcement <c>A_l</c>.
    /// </summary>
    /// <param name="concreteMaterial">Concrete material defining <c>f'c</c>.</param>
    /// <param name="parameters">Cross-section geometry, stirrup core, and torsion reinforcement parameters.</param>
    /// <param name="factoredTorsion">Factored torsional moment demand (<c>T_u</c>).</param>
    /// <param name="factoredShear">Factored one-way shear demand (<c>V_u</c>).</param>
    /// <param name="factoredAxialForce">Optional factored axial force (<c>N_u</c>, positive in compression).</param>
    public static Aci318TorsionShearResult EvaluateTorsionAndShear(
        Material concreteMaterial,
        Aci318TorsionParameters parameters,
        Moment factoredTorsion,
        Force factoredShear,
        Force? factoredAxialForce = null)
    {
        ArgumentNullException.ThrowIfNull(concreteMaterial);
        ArgumentNullException.ThrowIfNull(parameters);
        parameters.Validate();

        Stress fc = Aci318CodeParameters.ExtractConcreteStrength(concreteMaterial);
        double fcPsi = fc.ToPsi();
        double sqrtFcPsi = Math.Min(Math.Sqrt(fcPsi), MaxSqrtFcPsi);
        double lambda = parameters.LightweightFactorLambda;

        double bwIn = parameters.WebWidth.ToInches();
        double hIn = parameters.OverallDepth.ToInches();
        double dIn = parameters.EffectiveDepth.ToInches();

        // 1. Gross section torsion properties A_cp and p_cp (Section 9.2.4.4 for flanged beams)
        double acpIn2;
        double pcpIn;
        if (parameters.AreaEnclosedByOutsidePerimeterOverride.HasValue && parameters.OutsidePerimeterOverride.HasValue)
        {
            acpIn2 = parameters.AreaEnclosedByOutsidePerimeterOverride.Value.ToSquareInches();
            pcpIn = parameters.OutsidePerimeterOverride.Value.ToInches();
        }
        else if (parameters.OverhangingFlangeCount > 0)
        {
            double hfIn = parameters.FlangeThickness.ToInches();
            double maxOverhangIn = Math.Min(hIn - hfIn, 4.0 * hfIn);
            double effOverhangIn = Math.Min(parameters.OverhangingFlangeWidth.ToInches(), maxOverhangIn);
            acpIn2 = (bwIn * hIn) + (parameters.OverhangingFlangeCount * effOverhangIn * hfIn);
            pcpIn = (2.0 * (bwIn + hIn)) + (2.0 * parameters.OverhangingFlangeCount * effOverhangIn);
        }
        else
        {
            acpIn2 = parameters.AreaEnclosedByOutsidePerimeterOverride?.ToSquareInches() ?? (bwIn * hIn);
            pcpIn = parameters.OutsidePerimeterOverride?.ToInches() ?? (2.0 * (bwIn + hIn));
        }

        double agIn2 = parameters.IsHollowSection && parameters.HollowGrossConcreteArea.HasValue
            ? parameters.HollowGrossConcreteArea.Value.ToSquareInches()
            : acpIn2;

        // 2. Closed stirrup core geometry x_1, y_1, A_oh, p_h, A_o (Section 22.7.6.1.1)
        double ccIn = parameters.ClearCover.ToInches();
        double dbtIn = parameters.StirrupBarDiameter.ToInches();
        double x1In = parameters.ClosedStirrupWidthX1?.ToInches() ?? (bwIn - (2.0 * ccIn) - dbtIn);
        double y1In = parameters.ClosedStirrupHeightY1?.ToInches() ?? (hIn - (2.0 * ccIn) - dbtIn);
        if (x1In <= 0.0 || y1In <= 0.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(parameters),
                $"Closed stirrup centerline dimensions must be positive (computed x_1 = {Aci318Format.Fmt(x1In, "F2")} in, y_1 = {Aci318Format.Fmt(y1In, "F2")} in).");
        }

        double aohIn2 = x1In * y1In;
        double phIn = 2.0 * (x1In + y1In);
        double aoIn2 = 0.85 * aohIn2;

        var trace = new CalculationTraceBuilder();
        trace.Add(
            "ACI 318-19 Section 22.7.6.1.1",
            "Torsional section and closed-stirrup core geometry",
            "A_cp, p_cp, A_oh = x_1 * y_1, p_h = 2*(x_1 + y_1), A_o = 0.85 * A_oh",
            $"b_w = {Aci318Format.Fmt(bwIn, "F2")} in, h = {Aci318Format.Fmt(hIn, "F2")} in, x_1 = {Aci318Format.Fmt(x1In, "F2")} in, y_1 = {Aci318Format.Fmt(y1In, "F2")} in",
            $"A_cp = {Aci318Format.Fmt(acpIn2, "F2")} in^2, p_cp = {Aci318Format.Fmt(pcpIn, "F2")} in, A_oh = {Aci318Format.Fmt(aohIn2, "F2")} in^2, A_o = {Aci318Format.Fmt(aoIn2, "F2")} in^2, p_h = {Aci318Format.Fmt(phIn, "F2")} in",
            aohIn2);

        // 3. Axial load factor for T_th and T_cr
        double nuLbs = (factoredAxialForce ?? Force.Zero).ToPounds();
        double axialRadicand = 1.0 + (nuLbs / (4.0 * agIn2 * lambda * sqrtFcPsi));
        double axialFactor = axialRadicand > 0.0 ? Math.Sqrt(axialRadicand) : 0.0;

        // For hollow sections, A_cp is replaced by A_g in T_th and T_cr per Sections 22.7.4.1 and 22.7.5.1
        double torsionAreaFactorIn2 = parameters.IsHollowSection ? agIn2 : acpIn2;
        double baseSectionTerm = (torsionAreaFactorIn2 * torsionAreaFactorIn2) / pcpIn;

        double tthLbIn = lambda * sqrtFcPsi * baseSectionTerm * axialFactor;
        double phiTthLbIn = Aci318CodeParameters.PhiShear * tthLbIn;

        double tcrLbIn = 4.0 * lambda * sqrtFcPsi * baseSectionTerm * axialFactor;
        double phiTcrLbIn = Aci318CodeParameters.PhiShear * tcrLbIn;

        Moment tth = Moment.FromKipInches(tthLbIn / 1000.0);
        Moment phiTth = Moment.FromKipInches(phiTthLbIn / 1000.0);
        Moment tcr = Moment.FromKipInches(tcrLbIn / 1000.0);
        Moment phiTcr = Moment.FromKipInches(phiTcrLbIn / 1000.0);

        double tuRawLbIn = Math.Abs(GeometryGuard.EnsureFinite(factoredTorsion.ToKipInches(), nameof(factoredTorsion))) * 1000.0;
        Moment tu = Moment.FromKipInches(tuRawLbIn / 1000.0);

        bool isTorsionRequired = tuRawLbIn >= phiTthLbIn - 1e-6;
        bool wasReducedForCompatibility = false;
        double tuDesignLbIn = tuRawLbIn;

        if (isTorsionRequired && parameters.TorsionType == Aci318TorsionType.Compatibility && tuRawLbIn > phiTcrLbIn)
        {
            tuDesignLbIn = phiTcrLbIn;
            wasReducedForCompatibility = true;
        }

        Moment tuDesign = Moment.FromKipInches(tuDesignLbIn / 1000.0);

        trace.Add(
            "ACI 318-19 Table 22.7.4.1(a)",
            "Threshold torsion T_th and phi*T_th",
            "T_th = lambda * sqrt(f'c) * (A_cp^2 / p_cp) * sqrt(1 + N_u / (4*A_g*lambda*sqrt(f'c)))",
            $"lambda = {Aci318Format.Fmt(lambda, "F2")}, sqrt(f'c) = {Aci318Format.Fmt(sqrtFcPsi, "F2")} psi, A_cp^2/p_cp = {Aci318Format.Fmt(baseSectionTerm, "F2")} in^3, axial factor = {Aci318Format.Fmt(axialFactor, "F3")}",
            $"T_th = {Aci318Format.Fmt(tth.ToKipFeet(), "F2")} kip-ft, phi*T_th = {Aci318Format.Fmt(phiTth.ToKipFeet(), "F2")} kip-ft ({(isTorsionRequired ? "T_u >= phi*T_th: Torsion design required" : "T_u < phi*T_th: Torsion may be neglected")})",
            phiTth.NewtonMeters);

        trace.Add(
            "ACI 318-19 Table 22.7.5.1 & Section 22.7.3",
            "Cracking torsion T_cr and design torsion T_u,design",
            "T_cr = 4 * lambda * sqrt(f'c) * (A_cp^2 / p_cp) * sqrt(1 + N_u / (4*A_g*lambda*sqrt(f'c)))",
            $"T_u = {Aci318Format.Fmt(tu.ToKipFeet(), "F2")} kip-ft, Type = {parameters.TorsionType}, phi*T_cr = {Aci318Format.Fmt(phiTcr.ToKipFeet(), "F2")} kip-ft",
            $"T_cr = {Aci318Format.Fmt(tcr.ToKipFeet(), "F2")} kip-ft, T_u,design = {Aci318Format.Fmt(tuDesign.ToKipFeet(), "F2")} kip-ft" +
            (wasReducedForCompatibility ? " (reduced to phi*T_cr per Section 22.7.3.2 compatibility torsion)" : string.Empty),
            tuDesign.NewtonMeters);

        // 4. Concrete shear strength V_c (ACI 318-19 Table 22.5.5.1(a))
        double axialShearTermPsi = Math.Min(nuLbs / (6.0 * agIn2), 0.05 * fcPsi);
        double vcStressPsi = Math.Clamp((2.0 * lambda * sqrtFcPsi) + axialShearTermPsi, 0.0, 5.0 * lambda * sqrtFcPsi);
        double vcLbs = vcStressPsi * bwIn * dIn;
        Force vc = Force.FromPounds(vcLbs);

        double vuLbs = Math.Abs(GeometryGuard.EnsureFinite(factoredShear.ToPounds(), nameof(factoredShear)));
        Force vu = Force.FromPounds(vuLbs);

        trace.Add(
            "ACI 318-19 Table 22.5.5.1(a)",
            "Concrete one-way shear strength V_c",
            "V_c = [2 * lambda * sqrt(f'c) + N_u / (6 * A_g)] * b_w * d <= 5 * lambda * sqrt(f'c) * b_w * d",
            $"b_w = {Aci318Format.Fmt(bwIn, "F2")} in, d = {Aci318Format.Fmt(dIn, "F2")} in, v_c = {Aci318Format.Fmt(vcStressPsi, "F2")} psi",
            $"V_c = {Aci318Format.Fmt(vc.ToKips(), "F2")} kips ({Aci318Format.Fmt(vc.ToKilonewtons(), "F2")} kN)",
            vc.Newtons);

        // 5. Cross-sectional adequacy check (ACI 318-19 Section 22.7.7.1)
        double shearStressPsi = vuLbs / (bwIn * dIn);
        double torsionStressPsi = isTorsionRequired
            ? (tuDesignLbIn * phIn) / (1.7 * aohIn2 * aohIn2)
            : 0.0;

        double combinedStressPsi = parameters.IsHollowSection
            ? shearStressPsi + torsionStressPsi
            : Math.Sqrt((shearStressPsi * shearStressPsi) + (torsionStressPsi * torsionStressPsi));

        double maxAllowableStressPsi = Aci318CodeParameters.PhiShear * (vcStressPsi + (8.0 * sqrtFcPsi));
        double crossSectionDcr = maxAllowableStressPsi > 0.0
            ? combinedStressPsi / maxAllowableStressPsi
            : double.PositiveInfinity;
        bool exceedsCrossSectionLimit = combinedStressPsi > maxAllowableStressPsi + 1e-6;

        trace.Add(
            parameters.IsHollowSection ? "ACI 318-19 Eq. 22.7.7.1b" : "ACI 318-19 Eq. 22.7.7.1a",
            "Combined shear and torsion cross-section stress check",
            parameters.IsHollowSection
                ? "(V_u / (b_w * d)) + (T_u * p_h / (1.7 * A_oh^2)) <= phi * (V_c / (b_w * d) + 8 * sqrt(f'c))"
                : "sqrt((V_u / (b_w * d))^2 + (T_u * p_h / (1.7 * A_oh^2))^2) <= phi * (V_c / (b_w * d) + 8 * sqrt(f'c))",
            $"v_u = {Aci318Format.Fmt(shearStressPsi, "F2")} psi, v_tu = {Aci318Format.Fmt(torsionStressPsi, "F2")} psi",
            $"v_comb = {Aci318Format.Fmt(combinedStressPsi, "F2")} psi vs phi*(v_c + 8*sqrt(f'c)) = {Aci318Format.Fmt(maxAllowableStressPsi, "F2")} psi, DCR = {Aci318Format.Fmt(crossSectionDcr, "F3")}",
            combinedStressPsi,
            exceedsCrossSectionLimit ? "Cross-section dimensions are inadequate per ACI 318-19 Section 22.7.7.1; enlarge section or increase f'c." : null);

        // 6. Required closed transverse stirrup reinforcement A_t/s and combined (A_v + 2*A_t)/s
        double fyPsi = Math.Min(parameters.LongitudinalYieldStrength.ToPsi(), MaxTorsionSteelYieldPsi);
        double fytPsi = Math.Min(parameters.TransverseYieldStrength.ToPsi(), MaxTorsionSteelYieldPsi);
        double thetaRad = parameters.CompressionStrutAngleDegrees * Math.PI / 180.0;
        double cotTheta = 1.0 / Math.Tan(thetaRad);

        double atOverSReq = isTorsionRequired
            ? tuDesignLbIn / (Aci318CodeParameters.PhiShear * 2.0 * aoIn2 * fytPsi * cotTheta)
            : 0.0;

        double vsReqLbs = Math.Max(0.0, (vuLbs / Aci318CodeParameters.PhiShear) - vcLbs);
        double avOverSReq = vsReqLbs / (fytPsi * dIn);
        double combinedReq = avOverSReq + (2.0 * atOverSReq);

        double combinedMin = (isTorsionRequired || vuLbs > 0.5 * Aci318CodeParameters.PhiShear * vcLbs)
            ? Math.Max(0.75 * sqrtFcPsi * bwIn / fytPsi, 50.0 * bwIn / fytPsi)
            : 0.0;
        double governingCombinedRatio = Math.Max(combinedReq, combinedMin);

        // Maximum stirrup spacing (Section 9.7.6.3.3 for torsion, Table 9.7.6.2.2 for shear)
        double maxShearSpacingIn = vsReqLbs > (4.0 * sqrtFcPsi * bwIn * dIn)
            ? Math.Min(dIn / 4.0, 12.0)
            : Math.Min(dIn / 2.0, 24.0);
        double maxTorsionSpacingIn = isTorsionRequired
            ? Math.Min(Math.Min(phIn / 8.0, 12.0), maxShearSpacingIn)
            : maxShearSpacingIn;

        trace.Add(
            "ACI 318-19 Eq. 22.7.6.1a & Section 9.6.4.2",
            "Required closed stirrups A_t/s and combined (A_v + 2*A_t)/s",
            "A_t/s = T_u / (phi * 2 * A_o * f_yt * cot(theta)); (A_v + 2*A_t)/s >= max(0.75*sqrt(f'c)*b_w/f_yt, 50*b_w/f_yt)",
            $"theta = {Aci318Format.Fmt(parameters.CompressionStrutAngleDegrees, "F1")} deg (cot(theta) = {Aci318Format.Fmt(cotTheta, "F3")}), f_yt = {Aci318Format.Fmt(fytPsi / 1000.0, "F1")} ksi, V_s,req = {Aci318Format.Fmt(vsReqLbs / 1000.0, "F2")} kips",
            $"A_t/s = {Aci318Format.Fmt(atOverSReq, "F5")} in^2/in, A_v/s = {Aci318Format.Fmt(avOverSReq, "F5")} in^2/in, (A_v+2A_t)/s = {Aci318Format.Fmt(governingCombinedRatio, "F5")} in^2/in (min {Aci318Format.Fmt(combinedMin, "F5")}), s_max = {Aci318Format.Fmt(maxTorsionSpacingIn, "F2")} in",
            governingCombinedRatio);

        // 7. Required longitudinal torsional reinforcement A_l (Eq. 22.7.6.1b & Section 9.6.4.3)
        double alReqIn2 = 0.0;
        double alMinIn2 = 0.0;
        double alGovIn2 = 0.0;

        if (isTorsionRequired)
        {
            alReqIn2 = atOverSReq * phIn * (fytPsi / fyPsi) * (cotTheta * cotTheta);

            // ACI 318-19 Section 9.6.4.3: lesser of (a) using A_t/s and (b) using 25*b_w/f_yt
            double alMinA = ((5.0 * sqrtFcPsi * acpIn2) / fyPsi) - (atOverSReq * phIn * (fytPsi / fyPsi));
            double alMinB = ((5.0 * sqrtFcPsi * acpIn2) / fyPsi) - ((25.0 * bwIn / fytPsi) * phIn * (fytPsi / fyPsi));
            alMinIn2 = Math.Max(0.0, Math.Min(alMinA, alMinB));
            alGovIn2 = Math.Max(alReqIn2, alMinIn2);
        }

        trace.Add(
            "ACI 318-19 Eq. 22.7.6.1b & Section 9.6.4.3",
            "Required longitudinal torsional reinforcement A_l",
            "A_l = (A_t/s) * p_h * (f_yt/f_y) * cot^2(theta); A_l,min = (5*sqrt(f'c)*A_cp/f_y) - max(A_t/s, 25*b_w/f_yt)*p_h*(f_yt/f_y)",
            $"f_y = {Aci318Format.Fmt(fyPsi / 1000.0, "F1")} ksi, A_l,req = {Aci318Format.Fmt(alReqIn2, "F3")} in^2, A_l,min = {Aci318Format.Fmt(alMinIn2, "F3")} in^2",
            $"A_l,gov = {Aci318Format.Fmt(alGovIn2, "F3")} in^2 ({Aci318Format.Fmt(Area.FromSquareInches(alGovIn2).ToSquareMillimeters(), "F1")} mm^2)",
            alGovIn2);

        // 8. Optional verification against provided reinforcement
        double? providedStirrupDcr = null;
        double? providedLongitudinalDcr = null;
        double governingDcr = crossSectionDcr;

        double provAtIn2 = parameters.ProvidedSingleLegStirrupArea.ToSquareInches();
        double provSIn = parameters.ProvidedStirrupSpacing.ToInches();
        if (provAtIn2 > 0.0 && provSIn > 0.0)
        {
            // Two-leg closed stirrup provides 2 * A_t / s total transverse reinforcement
            double providedCombinedRatio = (2.0 * provAtIn2) / provSIn;
            providedStirrupDcr = governingCombinedRatio > 0.0
                ? governingCombinedRatio / providedCombinedRatio
                : 0.0;
            governingDcr = Math.Max(governingDcr, providedStirrupDcr.Value);

            bool exceedsMaxSpacing = provSIn > maxTorsionSpacingIn + 1e-6;
            trace.Add(
                "ACI 318-19 Section 9.7.6.3.3",
                "Provided closed stirrup verification",
                "(2 * A_t,prov) / s_prov >= (A_v + 2*A_t)/s and s_prov <= s_max",
                $"Provided (2*A_t)/s = {Aci318Format.Fmt(providedCombinedRatio, "F5")} in^2/in at s = {Aci318Format.Fmt(provSIn, "F2")} in",
                $"Stirrup DCR = {Aci318Format.Fmt(providedStirrupDcr.Value, "F3")}",
                providedStirrupDcr.Value,
                exceedsMaxSpacing ? $"Provided stirrup spacing ({Aci318Format.Fmt(provSIn, "F2")} in) exceeds s_max ({Aci318Format.Fmt(maxTorsionSpacingIn, "F2")} in)." : null);
        }

        double provAlIn2 = parameters.ProvidedLongitudinalTorsionSteelArea.ToSquareInches();
        if (provAlIn2 > 0.0)
        {
            providedLongitudinalDcr = alGovIn2 > 0.0 ? alGovIn2 / provAlIn2 : 0.0;
            governingDcr = Math.Max(governingDcr, providedLongitudinalDcr.Value);

            trace.Add(
                "ACI 318-19 Section 22.7.6.1",
                "Provided longitudinal torsion steel verification",
                "A_l,prov >= A_l,gov",
                $"Provided A_l = {Aci318Format.Fmt(provAlIn2, "F3")} in^2 vs Required A_l = {Aci318Format.Fmt(alGovIn2, "F3")} in^2",
                $"Longitudinal torsion DCR = {Aci318Format.Fmt(providedLongitudinalDcr.Value, "F3")}",
                providedLongitudinalDcr.Value);
        }

        bool isPassing = !exceedsCrossSectionLimit
            && (!providedStirrupDcr.HasValue || (providedStirrupDcr.Value <= 1.0 && provSIn <= maxTorsionSpacingIn + 1e-6))
            && (!providedLongitudinalDcr.HasValue || providedLongitudinalDcr.Value <= 1.0);

        return new Aci318TorsionShearResult(
            FactoredTorsion: tu,
            DesignTorsion: tuDesign,
            FactoredShear: vu,
            AreaEnclosedByOutsidePerimeterAcp: Area.FromSquareInches(acpIn2),
            OutsidePerimeterPcp: Length.FromInches(pcpIn),
            ClosedStirrupAreaAoh: Area.FromSquareInches(aohIn2),
            ShearFlowAreaAo: Area.FromSquareInches(aoIn2),
            ClosedStirrupPerimeterPh: Length.FromInches(phIn),
            ThresholdTorsionTth: tth,
            DesignThresholdTorsionPhiTth: phiTth,
            CrackingTorsionTcr: tcr,
            DesignCrackingTorsionPhiTcr: phiTcr,
            IsTorsionRequired: isTorsionRequired,
            WasReducedForCompatibility: wasReducedForCompatibility,
            ConcreteShearStrengthVc: vc,
            ShearStressVu: Stress.FromPsi(shearStressPsi),
            TorsionalStressVtu: Stress.FromPsi(torsionStressPsi),
            CombinedShearTorsionStress: Stress.FromPsi(combinedStressPsi),
            MaxAllowableCombinedStress: Stress.FromPsi(maxAllowableStressPsi),
            CrossSectionStressDcr: crossSectionDcr,
            ExceedsCrossSectionLimit: exceedsCrossSectionLimit,
            RequiredTorsionStirrupRatioAtOverSIn2PerIn: atOverSReq,
            RequiredShearStirrupRatioAvOverSIn2PerIn: avOverSReq,
            RequiredCombinedStirrupRatioIn2PerIn: combinedReq,
            MinimumCombinedStirrupRatioIn2PerIn: combinedMin,
            GoverningCombinedStirrupRatioIn2PerIn: governingCombinedRatio,
            MaxTorsionStirrupSpacing: Length.FromInches(maxTorsionSpacingIn),
            RequiredLongitudinalTorsionSteelStrength: Area.FromSquareInches(alReqIn2),
            MinimumLongitudinalTorsionSteel: Area.FromSquareInches(alMinIn2),
            GoverningLongitudinalTorsionSteel: Area.FromSquareInches(alGovIn2),
            ProvidedStirrupDcr: providedStirrupDcr,
            ProvidedLongitudinalSteelDcr: providedLongitudinalDcr,
            GoverningDcr: governingDcr,
            IsPassing: isPassing,
            Trace: trace.Build());
    }

    /// <summary>
    /// Evaluates ACI 318-19 Section 24.2 serviceability cracked beam deflections, including
    /// cracking moment <c>M_cr</c>, transformed cracked moment of inertia <c>I_cr</c>,
    /// Bischoff's effective moment of inertia <c>I_e</c> (Eq. 24.2.3.5a), immediate elastic deflections,
    /// and long-term creep/shrinkage multiplier <c>lambda_delta</c> (Section 24.2.4).
    /// </summary>
    /// <param name="concreteMaterial">Concrete material defining <c>f'c</c>.</param>
    /// <param name="input">Beam cross-section, reinforcement, span, and unfactored service moments.</param>
    public static Aci318DeflectionResult EvaluateCrackedDeflection(
        Material concreteMaterial,
        Aci318DeflectionInput input)
    {
        ArgumentNullException.ThrowIfNull(concreteMaterial);
        ArgumentNullException.ThrowIfNull(input);
        input.Validate();

        Stress fc = Aci318CodeParameters.ExtractConcreteStrength(concreteMaterial);
        double fcPsi = fc.ToPsi();
        double sqrtFcPsi = Math.Sqrt(fcPsi);
        double lambda = input.LightweightFactorLambda;

        double ecPsi = input.ConcreteElasticModulus?.ToPsi() ?? (57_000.0 * sqrtFcPsi);
        double esPsi = input.SteelElasticModulus.ToPsi();
        double n = esPsi / ecPsi;
        double frPsi = 7.5 * lambda * sqrtFcPsi;

        double bwIn = input.WebWidth.ToInches();
        double bfIn = input.EffectiveFlangeWidth?.ToInches() ?? bwIn;
        double hfIn = input.FlangeThickness?.ToInches() ?? 0.0;
        double hIn = input.OverallDepth.ToInches();
        double dIn = input.EffectiveDepth.ToInches();
        double asIn2 = input.TensionSteelArea.ToSquareInches();
        double asPrimeIn2 = input.CompressionSteelArea.ToSquareInches();
        double dPrimeIn = input.CompressionSteelDepth.ToInches();
        double spanIn = input.SpanLength.ToInches();

        bool isTBeam = bfIn > bwIn + 1e-9 && hfIn > 0.0;

        var trace = new CalculationTraceBuilder();

        // 1. Concrete modulus E_c, modular ratio n, and modulus of rupture f_r
        trace.Add(
            "ACI 318-19 Sections 19.2.2.1 & 19.2.3.1",
            "Concrete elastic modulus E_c, modular ratio n, and modulus of rupture f_r",
            "E_c = 57,000 * sqrt(f'c), n = E_s / E_c, f_r = 7.5 * lambda * sqrt(f'c)",
            $"f'c = {Aci318Format.Fmt(fcPsi, "F0")} psi, E_s = {Aci318Format.Fmt(esPsi / 1000.0, "F0")} ksi, lambda = {Aci318Format.Fmt(lambda, "F2")}",
            $"E_c = {Aci318Format.Fmt(ecPsi / 1000.0, "F2")} ksi, n = {Aci318Format.Fmt(n, "F3")}, f_r = {Aci318Format.Fmt(frPsi, "F2")} psi",
            ecPsi);

        // 2. Gross moment of inertia I_g, y_t, and cracking moment M_cr (Eq. 24.2.3.5b)
        double igIn4;
        double ytIn;
        if (isTBeam)
        {
            double aFlange = (bfIn - bwIn) * hfIn;
            double aWeb = bwIn * hIn;
            double yTopCentroid = ((aFlange * (hfIn / 2.0)) + (aWeb * (hIn / 2.0))) / (aFlange + aWeb);
            ytIn = hIn - yTopCentroid;

            double iFlange = ((bfIn - bwIn) * Math.Pow(hfIn, 3.0) / 12.0) + (aFlange * Math.Pow(yTopCentroid - (hfIn / 2.0), 2.0));
            double iWeb = (bwIn * Math.Pow(hIn, 3.0) / 12.0) + (aWeb * Math.Pow((hIn / 2.0) - yTopCentroid, 2.0));
            igIn4 = iFlange + iWeb;
        }
        else
        {
            igIn4 = bwIn * Math.Pow(hIn, 3.0) / 12.0;
            ytIn = hIn / 2.0;
        }

        double mcrLbIn = (frPsi * igIn4) / ytIn;
        Moment mcr = Moment.FromKipInches(mcrLbIn / 1000.0);

        trace.Add(
            "ACI 318-19 Eq. 24.2.3.5b",
            "Gross section I_g and cracking moment M_cr",
            "M_cr = f_r * I_g / y_t",
            $"I_g = {Aci318Format.Fmt(igIn4, "F1")} in^4, y_t = {Aci318Format.Fmt(ytIn, "F2")} in, f_r = {Aci318Format.Fmt(frPsi, "F2")} psi",
            $"M_cr = {Aci318Format.Fmt(mcr.ToKipFeet(), "F2")} kip-ft ({Aci318Format.Fmt(mcr.ToKipInches(), "F1")} kip-in)",
            mcr.NewtonMeters);

        // 3. Transformed cracked moment of inertia I_cr
        (double cCrIn, double icrIn4) = ComputeCrackedMomentOfInertia(
            bwIn,
            bfIn,
            hfIn,
            dIn,
            asIn2,
            asPrimeIn2,
            dPrimeIn,
            n,
            isTBeam);

        trace.Add(
            "ACI 318-19 Section 24.2.3.5",
            "Cracked transformed moment of inertia I_cr",
            "0.5*b*c^2 + (n-1)*A'_s*(c - d') - n*A_s*(d - c) = 0; I_cr = b*c^3/3 + n*A_s*(d-c)^2 + (n-1)*A'_s*(c-d')^2",
            $"n = {Aci318Format.Fmt(n, "F3")}, A_s = {Aci318Format.Fmt(asIn2, "F3")} in^2, A'_s = {Aci318Format.Fmt(asPrimeIn2, "F3")} in^2, d = {Aci318Format.Fmt(dIn, "F2")} in",
            $"c_cr = {Aci318Format.Fmt(cCrIn, "F3")} in, I_cr = {Aci318Format.Fmt(icrIn4, "F1")} in^4",
            icrIn4);

        // 4. Service moments and Bischoff effective moment of inertia I_e (ACI 318-19 Eq. 24.2.3.5a)
        double mDeadLbIn = Math.Abs(GeometryGuard.EnsureFinite(input.ServiceDeadMoment.ToKipInches(), nameof(input.ServiceDeadMoment))) * 1000.0;
        double mLiveLbIn = Math.Abs(GeometryGuard.EnsureFinite(input.ServiceLiveMoment.ToKipInches(), nameof(input.ServiceLiveMoment))) * 1000.0;
        double mDeadPlusLiveLbIn = mDeadLbIn + mLiveLbIn;
        double mSustainedLbIn = mDeadLbIn + (input.SustainedLiveLoadFraction * mLiveLbIn);

        double ieDeadIn4 = ComputeBischoffEffectiveInertia(igIn4, icrIn4, mcrLbIn, mDeadLbIn);
        double ieDeadPlusLiveIn4 = ComputeBischoffEffectiveInertia(igIn4, icrIn4, mcrLbIn, mDeadPlusLiveLbIn);
        double ieSustainedIn4 = ComputeBischoffEffectiveInertia(igIn4, icrIn4, mcrLbIn, mSustainedLbIn);

        double twoThirdsMcrLbIn = (2.0 / 3.0) * mcrLbIn;
        bool isCrackedDead = mDeadLbIn > twoThirdsMcrLbIn;
        bool isCrackedDeadPlusLive = mDeadPlusLiveLbIn > twoThirdsMcrLbIn;

        trace.Add(
            "ACI 318-19 Table 24.2.3.5 (Eq. 24.2.3.5a)",
            "Bischoff effective moment of inertia I_e",
            "I_e = I_cr / [1 - ((2/3)*M_cr / M_a)^2 * (1 - I_cr/I_g)] for M_a > (2/3)*M_cr; else I_e = I_g",
            $"2/3*M_cr = {Aci318Format.Fmt(twoThirdsMcrLbIn / 12000.0, "F2")} kip-ft, M_D = {Aci318Format.Fmt(mDeadLbIn / 12000.0, "F2")} kip-ft, M_D+L = {Aci318Format.Fmt(mDeadPlusLiveLbIn / 12000.0, "F2")} kip-ft",
            $"I_e,D = {Aci318Format.Fmt(ieDeadIn4, "F1")} in^4, I_e,D+L = {Aci318Format.Fmt(ieDeadPlusLiveIn4, "F1")} in^4, I_e,sus = {Aci318Format.Fmt(ieSustainedIn4, "F1")} in^4",
            ieDeadPlusLiveIn4);

        // 5. Immediate elastic deflections
        double kFactor = ResolveDeflectionFactorK(input.SupportCondition, input.CustomDeflectionFactorK);
        double deltaDeadIn = mDeadLbIn > 0.0
            ? (kFactor * mDeadLbIn * spanIn * spanIn) / (ecPsi * ieDeadIn4)
            : 0.0;
        double deltaDeadPlusLiveIn = mDeadPlusLiveLbIn > 0.0
            ? (kFactor * mDeadPlusLiveLbIn * spanIn * spanIn) / (ecPsi * ieDeadPlusLiveIn4)
            : 0.0;
        double deltaLiveIn = Math.Max(0.0, deltaDeadPlusLiveIn - deltaDeadIn);
        double deltaSustainedIn = mSustainedLbIn > 0.0
            ? (kFactor * mSustainedLbIn * spanIn * spanIn) / (ecPsi * ieSustainedIn4)
            : 0.0;

        trace.Add(
            "ACI 318-19 Section 24.2.3.1",
            "Immediate elastic deflections",
            "Delta_i = K * M_a * L^2 / (E_c * I_e); Delta_L = Delta_D+L - Delta_D",
            $"L = {Aci318Format.Fmt(spanIn / 12.0, "F2")} ft ({Aci318Format.Fmt(spanIn, "F1")} in), K = {Aci318Format.Fmt(kFactor, "F5")} ({input.SupportCondition})",
            $"Delta_i,D = {Aci318Format.Fmt(deltaDeadIn, "F4")} in, Delta_i,D+L = {Aci318Format.Fmt(deltaDeadPlusLiveIn, "F4")} in, Delta_i,L = {Aci318Format.Fmt(deltaLiveIn, "F4")} in",
            deltaLiveIn);

        // 6. Long-term creep & shrinkage deflection multiplier lambda_delta (Section 24.2.4.1)
        double compressionWidthIn = isTBeam ? bfIn : bwIn;
        double rhoPrime = asPrimeIn2 / (compressionWidthIn * dIn);
        double xi = input.TimeDependentFactorXiOverride ?? ComputeTimeDependentFactorXi(input.SustainedDurationMonths);
        double lambdaDelta = xi / (1.0 + (50.0 * rhoPrime));

        double deltaLongTermIn = lambdaDelta * deltaSustainedIn;
        double deltaTotalPostIn = deltaLongTermIn + deltaLiveIn;
        double deltaTotalIn = deltaDeadPlusLiveIn + deltaLongTermIn;

        trace.Add(
            "ACI 318-19 Section 24.2.4.1 (Eq. 24.2.4.1.1 & Table 24.2.4.1.3)",
            "Long-term deflection multiplier lambda_delta and total deflections",
            "lambda_delta = xi / (1 + 50 * rho'); Delta_lt = lambda_delta * Delta_i,sus; Delta_total,post = Delta_lt + Delta_i,L",
            $"Duration = {Aci318Format.Fmt(input.SustainedDurationMonths, "F1")} mo, xi = {Aci318Format.Fmt(xi, "F3")}, rho' = {Aci318Format.Fmt(rhoPrime, "F5")}",
            $"lambda_delta = {Aci318Format.Fmt(lambdaDelta, "F3")}, Delta_lt = {Aci318Format.Fmt(deltaLongTermIn, "F4")} in, Delta_total,post = {Aci318Format.Fmt(deltaTotalPostIn, "F4")} in, Delta_total = {Aci318Format.Fmt(deltaTotalIn, "F4")} in",
            lambdaDelta);

        // 7. Serviceability limit checks (ACI 318-19 Table 24.2.2)
        double allowableLiveIn = spanIn / input.LiveLoadDeflectionLimitRatio;
        double allowableTotalIn = spanIn / input.TotalDeflectionLimitRatio;
        double liveDcr = deltaLiveIn / allowableLiveIn;
        double totalPostDcr = deltaTotalPostIn / allowableTotalIn;
        double governingDcr = Math.Max(liveDcr, totalPostDcr);
        bool isPassing = governingDcr <= 1.0;

        trace.Add(
            "ACI 318-19 Table 24.2.2",
            "Maximum permissible calculated deflections",
            "Delta_i,L <= L / limit_L and Delta_total,post <= L / limit_total",
            $"L/{Aci318Format.Fmt(input.LiveLoadDeflectionLimitRatio, "F0")} = {Aci318Format.Fmt(allowableLiveIn, "F4")} in, L/{Aci318Format.Fmt(input.TotalDeflectionLimitRatio, "F0")} = {Aci318Format.Fmt(allowableTotalIn, "F4")} in",
            $"Live DCR = {Aci318Format.Fmt(liveDcr, "F3")}, Post-Attachment Total DCR = {Aci318Format.Fmt(totalPostDcr, "F3")}, Governing = {Aci318Format.Fmt(governingDcr, "F3")} ({(isPassing ? "PASS" : "FAIL")})",
            governingDcr,
            !isPassing ? "Calculated service deflection exceeds ACI 318-19 Table 24.2.2 permissible limit." : null);

        return new Aci318DeflectionResult(
            ConcreteElasticModulusEc: Stress.FromPsi(ecPsi),
            ModularRatioN: n,
            ModulusOfRuptureFr: Stress.FromPsi(frPsi),
            GrossMomentOfInertiaIg: Inertia.FromInchesToFourth(igIn4),
            TensionFiberDistanceYt: Length.FromInches(ytIn),
            CrackingMomentMcr: mcr,
            CrackedNeutralAxisDepth: Length.FromInches(cCrIn),
            CrackedMomentOfInertiaIcr: Inertia.FromInchesToFourth(icrIn4),
            EffectiveMomentOfInertiaDead: Inertia.FromInchesToFourth(ieDeadIn4),
            EffectiveMomentOfInertiaDeadPlusLive: Inertia.FromInchesToFourth(ieDeadPlusLiveIn4),
            EffectiveMomentOfInertiaSustained: Inertia.FromInchesToFourth(ieSustainedIn4),
            IsCrackedUnderDeadLoad: isCrackedDead,
            IsCrackedUnderDeadPlusLive: isCrackedDeadPlusLive,
            DeflectionFactorK: kFactor,
            ImmediateDeadDeflection: Length.FromInches(deltaDeadIn),
            ImmediateDeadPlusLiveDeflection: Length.FromInches(deltaDeadPlusLiveIn),
            ImmediateLiveDeflection: Length.FromInches(deltaLiveIn),
            ImmediateSustainedDeflection: Length.FromInches(deltaSustainedIn),
            CompressionSteelRatioRhoPrime: rhoPrime,
            TimeDependentFactorXi: xi,
            LongTermMultiplierLambdaDelta: lambdaDelta,
            AdditionalLongTermDeflection: Length.FromInches(deltaLongTermIn),
            TotalPostAttachmentDeflection: Length.FromInches(deltaTotalPostIn),
            TotalDeflection: Length.FromInches(deltaTotalIn),
            AllowableLiveLoadDeflection: Length.FromInches(allowableLiveIn),
            AllowableTotalDeflection: Length.FromInches(allowableTotalIn),
            LiveLoadDcr: liveDcr,
            TotalPostAttachmentDcr: totalPostDcr,
            GoverningDcr: governingDcr,
            IsPassing: isPassing,
            Trace: trace.Build());
    }

    /// <summary>
    /// Computes Bischoff's effective moment of inertia <c>I_e</c> per ACI 318-19 Table 24.2.3.5 (Eq. 24.2.3.5a).
    /// </summary>
    /// <param name="ig">Gross moment of inertia (<c>I_g</c>).</param>
    /// <param name="icr">Cracked transformed moment of inertia (<c>I_cr</c>).</param>
    /// <param name="mcr">Cracking moment (<c>M_cr</c>).</param>
    /// <param name="ma">Applied unfactored service moment (<c>M_a</c>).</param>
    public static double ComputeBischoffEffectiveInertia(double ig, double icr, double mcr, double ma)
    {
        GeometryGuard.EnsurePositive(ig);
        GeometryGuard.EnsurePositive(icr);
        GeometryGuard.EnsurePositive(mcr);
        GeometryGuard.EnsureNonNegative(ma);

        if (icr >= ig)
        {
            return ig;
        }

        double threshold = (2.0 / 3.0) * mcr;
        if (ma <= threshold)
        {
            return ig;
        }

        double ratio = threshold / ma;
        double denominator = 1.0 - ((ratio * ratio) * (1.0 - (icr / ig)));
        double ie = icr / denominator;
        return Math.Min(ie, ig);
    }

    /// <summary>
    /// Computes the ACI 318-19 Table 24.2.4.1.3 time-dependent factor <c>xi</c> for sustained loads
    /// by piecewise linear interpolation across published durations (3, 6, 12, and 60+ months).
    /// </summary>
    /// <param name="durationMonths">Sustained loading duration in months.</param>
    public static double ComputeTimeDependentFactorXi(double durationMonths)
    {
        GeometryGuard.EnsureNonNegative(durationMonths);

        if (durationMonths <= 0.0)
        {
            return 0.0;
        }

        if (durationMonths <= 3.0)
        {
            return durationMonths / 3.0;
        }

        if (durationMonths <= 6.0)
        {
            return 1.0 + (0.2 * ((durationMonths - 3.0) / 3.0));
        }

        if (durationMonths <= 12.0)
        {
            return 1.2 + (0.2 * ((durationMonths - 6.0) / 6.0));
        }

        if (durationMonths < 60.0)
        {
            return 1.4 + (0.6 * ((durationMonths - 12.0) / 48.0));
        }

        return 2.0;
    }

    private static (double NeutralAxisDepthIn, double CrackedInertiaIn4) ComputeCrackedMomentOfInertia(
        double bwIn,
        double bfIn,
        double hfIn,
        double dIn,
        double asIn2,
        double asPrimeIn2,
        double dPrimeIn,
        double n,
        bool isTBeam)
    {
        double compWidth = isTBeam ? bfIn : bwIn;

        // First solve assuming rectangular compression zone of width compWidth
        double cRect = SolveRectangularCrackedNeutralAxis(compWidth, dIn, asIn2, asPrimeIn2, dPrimeIn, n);

        if (!isTBeam || cRect <= hfIn)
        {
            double compSteelEffN = cRect > dPrimeIn ? (n - 1.0) : n;
            double icrRect = (compWidth * Math.Pow(cRect, 3.0) / 3.0)
                + (n * asIn2 * Math.Pow(dIn - cRect, 2.0))
                + (compSteelEffN * asPrimeIn2 * Math.Pow(cRect - dPrimeIn, 2.0));
            return (cRect, icrRect);
        }

        // True T-beam cracked section (neutral axis lies in the web, c > h_f):
        // (b_f - b_w)*h_f*(c - h_f/2) + 0.5*b_w*c^2 + (n-1)*A'_s*(c - d') - n*A_s*(d - c) = 0
        double flangeOverhangArea = (bfIn - bwIn) * hfIn;
        double compSteelFactor = (n - 1.0) * asPrimeIn2;

        double a = 0.5 * bwIn;
        double b = flangeOverhangArea + (n * asIn2) + compSteelFactor;
        double cConst = -((flangeOverhangArea * (hfIn / 2.0)) + (n * asIn2 * dIn) + (compSteelFactor * dPrimeIn));
        double cWeb = (-b + Math.Sqrt((b * b) - (4.0 * a * cConst))) / (2.0 * a);

        double iFlangeOverhang = ((bfIn - bwIn) * Math.Pow(hfIn, 3.0) / 12.0)
            + (flangeOverhangArea * Math.Pow(cWeb - (hfIn / 2.0), 2.0));
        double iWebComp = bwIn * Math.Pow(cWeb, 3.0) / 3.0;
        double iTensionSteel = n * asIn2 * Math.Pow(dIn - cWeb, 2.0);
        double iCompSteel = compSteelFactor * Math.Pow(cWeb - dPrimeIn, 2.0);

        return (cWeb, iFlangeOverhang + iWebComp + iTensionSteel + iCompSteel);
    }

    private static double SolveRectangularCrackedNeutralAxis(
        double widthIn,
        double dIn,
        double asIn2,
        double asPrimeIn2,
        double dPrimeIn,
        double n)
    {
        double a = 0.5 * widthIn;
        double compFactor = (n - 1.0) * asPrimeIn2;
        double b = (n * asIn2) + compFactor;
        double cConst = -((n * asIn2 * dIn) + (compFactor * dPrimeIn));
        double c = (-b + Math.Sqrt((b * b) - (4.0 * a * cConst))) / (2.0 * a);

        // If neutral axis is above compression steel (c < d'), compression steel is actually in tension (use n instead of n-1)
        if (asPrimeIn2 > 0.0 && c < dPrimeIn)
        {
            double compFactorTension = n * asPrimeIn2;
            double b2 = (n * asIn2) + compFactorTension;
            double cConst2 = -((n * asIn2 * dIn) + (compFactorTension * dPrimeIn));
            c = (-b2 + Math.Sqrt((b2 * b2) - (4.0 * a * cConst2))) / (2.0 * a);
        }

        return c;
    }

    private static double ResolveDeflectionFactorK(
        Aci318DeflectionSupportCondition condition,
        double customFactorK) => condition switch
    {
        Aci318DeflectionSupportCondition.SimplySupportedUniform => 5.0 / 48.0,
        Aci318DeflectionSupportCondition.SimplySupportedMidspanPoint => 1.0 / 12.0,
        Aci318DeflectionSupportCondition.CantileverUniform => 1.0 / 4.0,
        Aci318DeflectionSupportCondition.CantileverTipPoint => 1.0 / 3.0,
        Aci318DeflectionSupportCondition.FixedFixedUniform => 1.0 / 32.0,
        Aci318DeflectionSupportCondition.CustomFactor => customFactorK,
        _ => throw new ArgumentOutOfRangeException(nameof(condition), condition, "Unsupported deflection support condition."),
    };
}
