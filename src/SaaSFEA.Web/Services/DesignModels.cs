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

    /// <summary>Gets the default longitudinal tension steel ratio (<c>rho = A_s / (b*d)</c>) for concrete beams.</summary>
    public double ConcreteBeamSteelRatio { get; init; } = 0.010;

    /// <summary>Gets the default total longitudinal steel ratio (<c>rho_g = A_st / (b*h)</c>) for concrete columns.</summary>
    public double ConcreteColumnSteelRatio { get; init; } = 0.020;

    /// <summary>Gets the concrete cover to centroid of outermost bar (<c>d'</c>) in meters (default 2.5 in).</summary>
    public double ConcreteCoverMeters { get; init; } = 0.0635;

    /// <summary>Gets the transverse stirrup area (<c>A_v</c>) in square meters (default 0.22 in² for #3 U-stirrup).</summary>
    public double StirrupAreaSquareMeters { get; init; } = 0.0001419352;

    /// <summary>Gets the transverse stirrup spacing (<c>s</c>) in meters (default 8.0 in).</summary>
    public double StirrupSpacingMeters { get; init; } = 0.2032;

    /// <summary>Gets the reinforcing steel yield strength (<c>f_y</c>) in Pascals (default 60 ksi).</summary>
    public double RebarYieldStrengthPa { get; init; } = 413_685_437.59;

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
    CalculationTrace Trace);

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
}
