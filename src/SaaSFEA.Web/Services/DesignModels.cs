using System.Collections.Immutable;
using SaaSFEA.Core.Design.Aci318;
using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Design.AisiS100;
using SaaSFEA.Core.Design.Nds;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Web.Services;

/// <summary>
/// Identifies which structural design code specification evaluated a member.
/// </summary>
public enum DesignCodeFamily
{
    /// <summary>Member could not be evaluated (missing strength properties or unsupported material).</summary>
    Unsupported = 0,

    /// <summary>ANSI/AISC 360-22 hot-rolled structural steel.</summary>
    Aisc360 = 1,

    /// <summary>ACI 318-19 reinforced concrete beam (flexure and one-way shear).</summary>
    Aci318Beam = 2,

    /// <summary>ACI 318-19 reinforced concrete column (P-M interaction).</summary>
    Aci318Column = 3,

    /// <summary>AWC NDS structural timber / glulam.</summary>
    AwcNds = 4,

    /// <summary>AISI S100 cold-formed steel.</summary>
    AisiS100 = 5,
}

/// <summary>
/// Controls how concrete members are classified for ACI 318-19 checks.
/// </summary>
public enum ConcreteMemberRole
{
    /// <summary>Automatically classify vertical members or high-axial members as columns, others as beams.</summary>
    Auto = 0,

    /// <summary>Force evaluation as an ACI 318-19 reinforced concrete beam (flexure + shear).</summary>
    Beam = 1,

    /// <summary>Force evaluation as an ACI 318-19 reinforced concrete column (P-M interaction).</summary>
    Column = 2,
}

/// <summary>
/// Per-member ACI 318-19 reinforcement, confinement, slenderness, torsion, and serviceability overrides
/// stored in canonical SI units (all properties nullable so only overridden fields apply).
/// </summary>
public sealed record ConcreteMemberRebarOverride
{
    /// <summary>Gets an optional member role override (<c>Auto</c>, <c>Beam</c>, or <c>Column</c>).</summary>
    public ConcreteMemberRole? RoleOverride { get; init; }

    /// <summary>Gets whether automated flexural rebar sizing is enabled for this beam (<c>null</c> inherits global setting).</summary>
    public bool? AutoSizeRebar { get; init; }

    /// <summary>Gets the manual ASTM tension bar number (3–11, 14, or 18) for beams when auto-sizing is disabled or overridden.</summary>
    public int? TensionBarNumber { get; init; }

    /// <summary>Gets the manual number of tension bars for beams.</summary>
    public int? TensionBarCount { get; init; }

    /// <summary>Gets the manual ASTM compression bar number (3–11, 14, or 18) for doubly reinforced beams.</summary>
    public int? CompressionBarNumber { get; init; }

    /// <summary>Gets the manual number of compression bars for beams.</summary>
    public int? CompressionBarCount { get; init; }

    /// <summary>Gets the ASTM transverse stirrup or column tie bar number (e.g., 3, 4, or 5).</summary>
    public int? StirrupBarNumber { get; init; }

    /// <summary>Gets the center-to-center transverse stirrup/tie spacing (<c>s</c>) in meters.</summary>
    public double? StirrupSpacingMeters { get; init; }

    /// <summary>Gets the clear concrete cover (<c>c_c</c>) to outer stirrup/tie in meters.</summary>
    public double? ClearCoverMeters { get; init; }

    /// <summary>Gets the nominal maximum coarse aggregate size (<c>d_agg</c>) in meters for ACI 318-19 §25.2.1 clear spacing.</summary>
    public double? MaxAggregateSizeMeters { get; init; }

    /// <summary>Gets the number of column perimeter bars along top/bottom faces (parallel to X-axis, &gt;= 2).</summary>
    public int? ColumnBarsAlongX { get; init; }

    /// <summary>Gets the number of column perimeter bars along left/right faces (parallel to Y-axis, &gt;= 2).</summary>
    public int? ColumnBarsAlongY { get; init; }

    /// <summary>Gets the ASTM longitudinal bar number (3–11, 14, or 18) for column perimeter bars.</summary>
    public int? ColumnBarNumber { get; init; }

    /// <summary>Gets the optional column confinement override (Tied or Spiral).</summary>
    public Aci318ConfinementType? ConfinementOverride { get; init; }

    /// <summary>Gets whether ACI 318-19 §6.6.4 nonsway slenderness moment magnification is evaluated for this column.</summary>
    public bool? EnableSlenderness { get; init; }

    /// <summary>Gets the column effective length factor about the X-axis (<c>k_x</c>) for §6.6.4 slenderness.</summary>
    public double? EffectiveLengthFactorKx { get; init; }

    /// <summary>Gets the column effective length factor about the Y-axis (<c>k_y</c>) for §6.6.4 slenderness.</summary>
    public double? EffectiveLengthFactorKy { get; init; }

    /// <summary>Gets the column sustained axial load ratio (<c>beta_dns</c> in [0, 1]) for §6.6.4.4.4.</summary>
    public double? SustainedLoadRatioBetaDns { get; init; }

    /// <summary>Gets the beam torsion classification override (Equilibrium vs Compatibility per §22.7.3).</summary>
    public Aci318TorsionType? TorsionType { get; init; }

    /// <summary>Gets the beam serviceability deflection support condition override for §24.2.</summary>
    public Aci318DeflectionSupportCondition? DeflectionSupportCondition { get; init; }

    /// <summary>Gets the allowable immediate live-load deflection span ratio denominator (e.g., 360 for <c>L/360</c>).</summary>
    public double? LiveDeflectionLimitRatio { get; init; }

    /// <summary>Gets the allowable post-attachment total deflection span ratio denominator (e.g., 240 for <c>L/240</c>).</summary>
    public double? TotalDeflectionLimitRatio { get; init; }

    /// <summary>Gets whether any override field is populated.</summary>
    public bool HasAnyOverride =>
        RoleOverride.HasValue ||
        AutoSizeRebar.HasValue ||
        TensionBarNumber.HasValue ||
        TensionBarCount.HasValue ||
        CompressionBarNumber.HasValue ||
        CompressionBarCount.HasValue ||
        StirrupBarNumber.HasValue ||
        StirrupSpacingMeters.HasValue ||
        ClearCoverMeters.HasValue ||
        MaxAggregateSizeMeters.HasValue ||
        ColumnBarsAlongX.HasValue ||
        ColumnBarsAlongY.HasValue ||
        ColumnBarNumber.HasValue ||
        ConfinementOverride.HasValue ||
        EnableSlenderness.HasValue ||
        EffectiveLengthFactorKx.HasValue ||
        EffectiveLengthFactorKy.HasValue ||
        SustainedLoadRatioBetaDns.HasValue ||
        TorsionType.HasValue ||
        DeflectionSupportCondition.HasValue ||
        LiveDeflectionLimitRatio.HasValue ||
        TotalDeflectionLimitRatio.HasValue;
}

/// <summary>
/// Engineering parameters controlling automated multi-code member design checks in Step 10.
/// All dimensional and strength values are stored in canonical SI units.
/// </summary>
public sealed record DesignCheckSettings
{
    /// <summary>Gets the default design check configuration.</summary>
    public static DesignCheckSettings Default { get; } = new();

    /// <summary>Gets the ANSI/AISC 360-22 design methodology (LRFD or ASD).</summary>
    public Aisc360DesignMethod SteelMethod { get; init; } = Aisc360DesignMethod.Lrfd;

    /// <summary>Gets the AWC NDS wood design methodology (ASD or LRFD).</summary>
    public NdsDesignMethod WoodMethod { get; init; } = NdsDesignMethod.Asd;

    /// <summary>Gets the AISI S100 cold-formed steel design methodology (LRFD or ASD).</summary>
    public AisiS100DesignMethod ColdFormedMethod { get; init; } = AisiS100DesignMethod.Lrfd;

    /// <summary>Gets the effective length factor for major-axis buckling (<c>K_x</c>, &gt; 0).</summary>
    public double Kx { get; init; } = 1.0;

    /// <summary>Gets the effective length factor for minor-axis buckling (<c>K_y</c>, &gt; 0).</summary>
    public double Ky { get; init; } = 1.0;

    /// <summary>Gets the effective length factor for torsional buckling (<c>K_z</c>, &gt; 0).</summary>
    public double Kz { get; init; } = 1.0;

    /// <summary>
    /// Gets whether compression flanges are continuously braced laterally (<c>L_b = 0</c>).
    /// When <c>false</c>, <c>L_b</c> defaults to full member length.
    /// </summary>
    public bool ContinuouslyBracedCompressionFlange { get; init; }

    /// <summary>
    /// Gets whether load combinations are filtered by the active design method (<c>LRFD</c> vs <c>ASD</c>)
    /// when matching combinations exist in the model.
    /// </summary>
    public bool FilterCombinationsByMethod { get; init; } = true;

    /// <summary>Gets whether <c>Service</c> load combinations are included in strength unity checks.</summary>
    public bool IncludeServiceCombinations { get; init; }

    /// <summary>Gets the classification rule for ACI 318-19 concrete members.</summary>
    public ConcreteMemberRole ConcreteRole { get; init; } = ConcreteMemberRole.Auto;

    /// <summary>Gets the ACI 318-19 column confinement type (Tied or Spiral).</summary>
    public Aci318ConfinementType ConcreteConfinement { get; init; } = Aci318ConfinementType.Tied;

    /// <summary>Gets whether ACI 318-19 concrete beams automatically size practical ASTM rebar layouts.</summary>
    public bool AutoSizeConcreteBeamRebar { get; init; } = true;

    /// <summary>Gets the default longitudinal tension steel ratio (<c>rho = A_s / (b*d)</c>) for concrete beams when auto-sizing is disabled or infeasible.</summary>
    public double ConcreteBeamSteelRatio { get; init; } = 0.010;

    /// <summary>Gets the default total longitudinal steel ratio (<c>rho_g = A_st / (b*h)</c>) for concrete columns.</summary>
    public double ConcreteColumnSteelRatio { get; init; } = 0.020;

    /// <summary>Gets the concrete cover to centroid of outermost bar (<c>d'</c>) in meters (default 2.5 in).</summary>
    public double ConcreteCoverMeters { get; init; } = 0.0635;

    /// <summary>Gets the clear concrete cover to outer transverse stirrups/ties in meters (default 1.5 in per ACI 318-19 Table 20.5.1.3.1).</summary>
    public double ConcreteClearCoverMeters { get; init; } = 0.0381;

    /// <summary>Gets the default ASTM stirrup/tie bar number for concrete beams and columns (default #3).</summary>
    public int DefaultBeamStirrupBarNumber { get; init; } = 3;

    /// <summary>Gets the default ASTM longitudinal bar number for concrete columns (default #8).</summary>
    public int DefaultColumnBarNumber { get; init; } = 8;

    /// <summary>Gets the transverse stirrup area (<c>A_v</c>) in square meters (default 0.22 in² for #3 U-stirrup).</summary>
    public double StirrupAreaSquareMeters { get; init; } = 0.0001419352;

    /// <summary>Gets the transverse stirrup spacing (<c>s</c>) in meters (default 8.0 in).</summary>
    public double StirrupSpacingMeters { get; init; } = 0.2032;

    /// <summary>Gets the reinforcing steel yield strength (<c>f_y</c>) in Pascals (default 60 ksi).</summary>
    public double RebarYieldStrengthPa { get; init; } = 413_685_437.59;

    /// <summary>Gets whether ACI 318-19 §6.6.4 nonsway slenderness magnification is evaluated for concrete columns.</summary>
    public bool EnableColumnSlenderness { get; init; } = true;

    /// <summary>Gets the default sustained axial load ratio (<c>beta_dns</c>) for §6.6.4 column slenderness (default 0.60).</summary>
    public double ColumnSustainedBetaDns { get; init; } = 0.60;

    /// <summary>Gets the default beam torsion classification (§22.7.3 Equilibrium vs Compatibility).</summary>
    public Aci318TorsionType DefaultTorsionType { get; init; } = Aci318TorsionType.Equilibrium;

    /// <summary>Gets the clear concrete cover for two-way slabs in meters (default 0.75 in per Table 20.5.1.3.1).</summary>
    public double SlabClearCoverMeters { get; init; } = 0.01905;

    /// <summary>Gets the ASTM bar number for two-way slab X-direction reinforcement (default #5).</summary>
    public int SlabBarNumberX { get; init; } = 5;

    /// <summary>Gets the ASTM bar number for two-way slab Y-direction reinforcement (default #5).</summary>
    public int SlabBarNumberY { get; init; } = 5;

    /// <summary>Gets the default equivalent column dimension <c>c_1</c> in meters for point-supported slab punching shear (default 16 in).</summary>
    public double PunchingColumnC1Meters { get; init; } = 0.4064;

    /// <summary>Gets the default equivalent column dimension <c>c_2</c> in meters for point-supported slab punching shear (default 16 in).</summary>
    public double PunchingColumnC2Meters { get; init; } = 0.4064;

    /// <summary>Gets whether the ACI 318-19 §22.5.5.1.3 size effect factor <c>lambda_s</c> is applied in punching shear checks.</summary>
    public bool PunchingApplySizeEffectFactor { get; init; } = true;

    /// <summary>Gets per-member ACI 318-19 concrete reinforcement and parameter overrides keyed by member ID.</summary>
    public ImmutableDictionary<string, ConcreteMemberRebarOverride> ConcreteMemberOverrides { get; init; } =
        ImmutableDictionary<string, ConcreteMemberRebarOverride>.Empty;

    /// <summary>Gets the AWC NDS wood product family.</summary>
    public NdsWoodProductType WoodProductType { get; init; } = NdsWoodProductType.SawnLumber;

    /// <summary>Gets the AWC NDS load duration factor (<c>C_D</c>, ASD only).</summary>
    public double WoodLoadDurationCd { get; init; } = 1.0;

    /// <summary>Gets whether wet service factors (<c>C_M</c>) apply to wood members.</summary>
    public bool WoodWetService { get; init; }

    /// <summary>Gets the AWC NDS repetitive member factor (<c>C_r</c>).</summary>
    public double WoodRepetitiveFactorCr { get; init; } = 1.0;

    /// <summary>Gets the default NDS reference bending value (<c>F_b</c>) in Pascals (default 900 psi).</summary>
    public double WoodReferenceFbPa { get; init; } = 6_205_281.56;

    /// <summary>Gets the default NDS reference tension value (<c>F_t</c>) in Pascals (default 575 psi).</summary>
    public double WoodReferenceFtPa { get; init; } = 3_964_485.44;

    /// <summary>Gets the default NDS reference shear value (<c>F_v</c>) in Pascals (default 180 psi).</summary>
    public double WoodReferenceFvPa { get; init; } = 1_241_056.31;

    /// <summary>Gets the default NDS reference compression parallel to grain (<c>F_c</c>) in Pascals (default 1,350 psi).</summary>
    public double WoodReferenceFcPa { get; init; } = 9_307_922.34;

    /// <summary>Gets the default NDS stability modulus (<c>E_min</c>) in Pascals (default 580,000 psi).</summary>
    public double WoodReferenceEMinPa { get; init; } = 3_998_959_230.0;
}

/// <summary>
/// Captures Phase 7 ACI 318-19 reinforced concrete beam detailing, auto-rebar sizing, torsion/shear,
/// and cracked deflection results for visualization and reporting.
/// </summary>
public sealed record ConcreteBeamComboDetail(
    Aci318BeamParameters Parameters,
    Aci318BeamDesignResult BeamResult,
    Aci318BeamSizingResult? SizingResult,
    Aci318RebarLayout? EffectiveTensionLayout,
    Aci318RebarLayout? EffectiveCompressionLayout,
    Aci318TorsionShearResult? TorsionResult,
    Aci318DeflectionResult? DeflectionResult,
    Length ClearCover,
    Aci318RebarSize StirrupBar,
    Length StirrupSpacing);

/// <summary>
/// Captures Phase 7 ACI 318-19 reinforced concrete biaxial column detailing, slenderness magnification,
/// and <c>(phi*P_n, phi*M_n)</c> interaction curve exports for visualization and reporting.
/// </summary>
public sealed record ConcreteColumnComboDetail(
    Aci318BiaxialColumnParameters Parameters,
    Aci318BiaxialColumnResult BiaxialResult,
    Length ClearCover,
    Aci318RebarSize LongitudinalBar,
    int BarsAlongX,
    int BarsAlongY,
    Aci318RebarSize TieBar,
    Length TieSpacing);

/// <summary>
/// Captures the code check outcome for a single member under a specific load case or combination.
/// </summary>
public sealed record MemberComboCheckResult(
    string CombinationId,
    string CombinationName,
    bool IsCombination,
    double Dcr,
    string GoverningLimitState,
    bool IsPassing,
    Force AxialForce,
    Moment MajorMoment,
    Moment MinorMoment,
    Force MajorShear,
    Force MinorShear,
    CalculationTrace Trace,
    ConcreteBeamComboDetail? ConcreteBeamDetail = null,
    ConcreteColumnComboDetail? ConcreteColumnDetail = null);

/// <summary>
/// Aggregates Wood-Armer two-way slab flexural design results for a concrete <see cref="SaaSFEA.Core.Model.ShellElement"/>.
/// </summary>
public sealed record SlabElementDesignSummary(
    string ShellId,
    Length Thickness,
    string MaterialName,
    string GoverningComboId,
    string GoverningComboName,
    Aci318SlabFlexureResult Result,
    bool IsPassing);

/// <summary>
/// Aggregates ACI 318-19 §22.6 two-way punching shear evaluation results at a column-slab joint or point support.
/// </summary>
public sealed record PunchingShearDesignSummary(
    string JointNodeId,
    string Description,
    string GoverningComboId,
    string GoverningComboName,
    Aci318PunchingShearParameters Parameters,
    Aci318PunchingShearDemands Demands,
    Aci318PunchingShearResult Result,
    bool IsPassing);

/// <summary>
/// Aggregates the governing unity check (DCR), governing load combination, and all evaluated combinations
/// for a single frame/truss member.
/// </summary>
public sealed record MemberDesignSummary
{
    /// <summary>Gets the structural member identifier.</summary>
    public required string MemberId { get; init; }

    /// <summary>Gets the optional user member label.</summary>
    public string? MemberLabel { get; init; }

    /// <summary>Gets the assigned cross-section designation.</summary>
    public required string SectionName { get; init; }

    /// <summary>Gets the assigned material name.</summary>
    public required string MaterialName { get; init; }

    /// <summary>Gets the governing design code family.</summary>
    public required DesignCodeFamily CodeFamily { get; init; }

    /// <summary>Gets the human-readable design code specification label.</summary>
    public required string CodeLabel { get; init; }

    /// <summary>Gets the design method label (e.g., <c>LRFD</c>, <c>ASD</c>, <c>Strength</c>).</summary>
    public required string MethodLabel { get; init; }

    /// <summary>Gets the member length.</summary>
    public required Length MemberLength { get; init; }

    /// <summary>Gets whether code checks completed for this member.</summary>
    public required bool IsEvaluated { get; init; }

    /// <summary>Gets an explanatory diagnostic if the member could not be evaluated.</summary>
    public string? DiagnosticNote { get; init; }

    /// <summary>Gets the governing load combination or case identifier.</summary>
    public string GoverningComboId { get; init; } = "—";

    /// <summary>Gets the governing load combination or case display name.</summary>
    public string GoverningComboName { get; init; } = "—";

    /// <summary>Gets the governing Demand-to-Capacity Ratio (Unity Check).</summary>
    public double GoverningDcr { get; init; }

    /// <summary>Gets the governing code limit state equation/section.</summary>
    public string GoverningLimitState { get; init; } = "—";

    /// <summary>Gets whether the member satisfies all code checks (<c>DCR &lt;= 1.0</c> and slenderness limits).</summary>
    public bool IsPassing { get; init; }

    /// <summary>Gets the axial demand (+ tension, - compression) for the governing combination.</summary>
    public Force GoverningAxial { get; init; } = Force.Zero;

    /// <summary>Gets the major-axis bending moment magnitude for the governing combination.</summary>
    public Moment GoverningMajorMoment { get; init; } = Moment.Zero;

    /// <summary>Gets the minor-axis bending moment magnitude for the governing combination.</summary>
    public Moment GoverningMinorMoment { get; init; } = Moment.Zero;

    /// <summary>Gets the major-axis shear magnitude for the governing combination.</summary>
    public Force GoverningMajorShear { get; init; } = Force.Zero;

    /// <summary>Gets the minor-axis shear magnitude for the governing combination.</summary>
    public Force GoverningMinorShear { get; init; } = Force.Zero;

    /// <summary>Gets the structured step-by-step calculation trace for the governing combination.</summary>
    public CalculationTrace GoverningTrace { get; init; } = CalculationTrace.Empty;

    /// <summary>Gets all evaluated load combination/case results ordered by DCR descending.</summary>
    public IReadOnlyList<MemberComboCheckResult> AllComboChecks { get; init; } = [];

    /// <summary>Gets the governing concrete beam Phase 7 detail record when evaluated under ACI 318-19 Beam design.</summary>
    public ConcreteBeamComboDetail? GoverningConcreteBeamDetail { get; init; }

    /// <summary>Gets the governing concrete column Phase 7 detail record when evaluated under ACI 318-19 Column design.</summary>
    public ConcreteColumnComboDetail? GoverningConcreteColumnDetail { get; init; }

    /// <summary>Gets whether per-member concrete reinforcement overrides were applied to this member.</summary>
    public bool HasConcreteOverride { get; init; }
}

/// <summary>
/// Aggregates design unity check results across all members of a solved <see cref="SaaSFEA.Core.Model.StructuralModel"/>.
/// </summary>
public sealed record ModelDesignReport
{
    /// <summary>Gets the UTC timestamp when this design report was generated.</summary>
    public required DateTimeOffset EvaluatedAtUtc { get; init; }

    /// <summary>Gets the design settings used to produce this report.</summary>
    public required DesignCheckSettings Settings { get; init; }

    /// <summary>Gets member design summaries keyed by member ID.</summary>
    public required IReadOnlyDictionary<string, MemberDesignSummary> MemberResults { get; init; }

    /// <summary>Gets all member summaries ordered by member ID.</summary>
    public required IReadOnlyList<MemberDesignSummary> OrderedSummaries { get; init; }

    /// <summary>Gets the count of successfully evaluated members.</summary>
    public int EvaluatedCount { get; init; }

    /// <summary>Gets the count of evaluated members passing code checks.</summary>
    public int PassingCount { get; init; }

    /// <summary>Gets the count of evaluated members failing code checks (<c>DCR &gt; 1.0</c> or slenderness violation).</summary>
    public int FailingCount { get; init; }

    /// <summary>Gets the maximum finite governing DCR across all evaluated members.</summary>
    public double MaxDcr { get; init; }

    /// <summary>Gets the member ID with the highest governing DCR, if any.</summary>
    public string? PeakMemberId { get; init; }

    /// <summary>Gets Wood-Armer two-way slab flexural design results for concrete shell elements.</summary>
    public IReadOnlyList<SlabElementDesignSummary> SlabResults { get; init; } = [];

    /// <summary>Gets ACI 318-19 §22.6 two-way punching shear results for detected column-slab joints.</summary>
    public IReadOnlyList<PunchingShearDesignSummary> PunchingShearResults { get; init; } = [];

    /// <summary>Gets the count of evaluated concrete slab shell elements.</summary>
    public int SlabEvaluatedCount => SlabResults.Count;

    /// <summary>Gets the count of passing concrete slab shell elements.</summary>
    public int SlabPassingCount => SlabResults.Count(s => s.IsPassing);

    /// <summary>Gets the count of evaluated punching shear joints.</summary>
    public int PunchingEvaluatedCount => PunchingShearResults.Count;

    /// <summary>Gets the count of passing punching shear joints.</summary>
    public int PunchingPassingCount => PunchingShearResults.Count(p => p.IsPassing);
}
