using System.Globalization;
using System.Text;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aisc360;

/// <summary>
/// Specifies the ANSI/AISC 360-22 design methodology.
/// </summary>
public enum Aisc360DesignMethod
{
    /// <summary>Load and Resistance Factor Design (LRFD): <c>R_u &lt;= phi * R_n</c>.</summary>
    Lrfd = 0,

    /// <summary>Allowable Strength Design (ASD): <c>R_a &lt;= R_n / Omega</c>.</summary>
    Asd = 1,
}

/// <summary>
/// Classifies a compression element of a flexural member per ANSI/AISC 360-22 Table B4.1b.
/// </summary>
public enum FlexuralSlendernessClass
{
    /// <summary>Compact element (<c>lambda &lt;= lambda_p</c>).</summary>
    Compact = 0,

    /// <summary>Noncompact element (<c>lambda_p &lt; lambda &lt;= lambda_r</c>).</summary>
    Noncompact = 1,

    /// <summary>Slender element (<c>lambda &gt; lambda_r</c>).</summary>
    Slender = 2,
}

/// <summary>
/// Classifies a compression element of an axially loaded member per ANSI/AISC 360-22 Table B4.1a.
/// </summary>
public enum CompressionSlendernessClass
{
    /// <summary>Nonslender element (<c>lambda &lt;= lambda_r</c>).</summary>
    Nonslender = 0,

    /// <summary>Slender element (<c>lambda &gt; lambda_r</c>).</summary>
    Slender = 1,
}

/// <summary>
/// Provides ANSI/AISC 360-22 resistance factors (<c>phi</c>) and safety factors (<c>Omega</c>).
/// </summary>
public static class Aisc360Factors
{
    /// <summary>LRFD resistance factor for tensile yielding (<c>phi_t = 0.90</c>, Section D2).</summary>
    public const double PhiTensionYield = 0.90;

    /// <summary>ASD safety factor for tensile yielding (<c>Omega_t = 1.67</c>, Section D2).</summary>
    public const double OmegaTensionYield = 1.67;

    /// <summary>LRFD resistance factor for tensile rupture (<c>phi_t = 0.75</c>, Section D2).</summary>
    public const double PhiTensionRupture = 0.75;

    /// <summary>ASD safety factor for tensile rupture (<c>Omega_t = 2.00</c>, Section D2).</summary>
    public const double OmegaTensionRupture = 2.00;

    /// <summary>LRFD resistance factor for compression (<c>phi_c = 0.90</c>, Section E1).</summary>
    public const double PhiCompression = 0.90;

    /// <summary>ASD safety factor for compression (<c>Omega_c = 1.67</c>, Section E1).</summary>
    public const double OmegaCompression = 1.67;

    /// <summary>LRFD resistance factor for flexure (<c>phi_b = 0.90</c>, Section F1).</summary>
    public const double PhiFlexure = 0.90;

    /// <summary>ASD safety factor for flexure (<c>Omega_b = 1.67</c>, Section F1).</summary>
    public const double OmegaFlexure = 1.67;

    /// <summary>LRFD resistance factor for rolled I-shape webs satisfying Section G2.1(a) (<c>phi_v = 1.00</c>).</summary>
    public const double PhiShearRolledIWeb = 1.00;

    /// <summary>ASD safety factor for rolled I-shape webs satisfying Section G2.1(a) (<c>Omega_v = 1.50</c>).</summary>
    public const double OmegaShearRolledIWeb = 1.50;

    /// <summary>LRFD resistance factor for general shear (<c>phi_v = 0.90</c>, Section G1).</summary>
    public const double PhiShearDefault = 0.90;

    /// <summary>ASD safety factor for general shear (<c>Omega_v = 1.67</c>, Section G1).</summary>
    public const double OmegaShearDefault = 1.67;

    /// <summary>
    /// Converts a nominal force strength to an available force strength for the requested design method.
    /// </summary>
    public static Force AvailableStrength(Force nominal, double phi, double omega, Aisc360DesignMethod method) =>
        method == Aisc360DesignMethod.Lrfd ? nominal * phi : nominal / omega;

    /// <summary>
    /// Converts a nominal moment strength to an available moment strength for the requested design method.
    /// </summary>
    public static Moment AvailableStrength(Moment nominal, double phi, double omega, Aisc360DesignMethod method) =>
        method == Aisc360DesignMethod.Lrfd ? nominal * phi : nominal / omega;

    /// <summary>
    /// Formats the factor label (e.g., <c>phi = 0.90</c> or <c>Omega = 1.67</c>).
    /// </summary>
    public static string FactorLabel(double phi, double omega, Aisc360DesignMethod method) =>
        method == Aisc360DesignMethod.Lrfd
            ? string.Format(CultureInfo.InvariantCulture, "phi = {0:F2}", phi)
            : string.Format(CultureInfo.InvariantCulture, "Omega = {0:F2}", omega);
}

/// <summary>
/// Represents a single verifiable step in a structured engineering calculation trace.
/// </summary>
/// <param name="SectionReference">Code section or equation reference (e.g., <c>AISC 360-22 Eq. E3-2</c>).</param>
/// <param name="Title">Short descriptive title of the step.</param>
/// <param name="Formula">Symbolic formula evaluated in this step.</param>
/// <param name="Substitution">Numeric substitution showing input values and units.</param>
/// <param name="Result">Formatted resulting quantity or classification.</param>
/// <param name="NumericValueSi">Optional canonical SI numeric value for programmatic verification.</param>
/// <param name="Notes">Optional engineering commentary or governing-state annotation.</param>
public sealed record CalculationTraceStep(
    string SectionReference,
    string Title,
    string Formula,
    string Substitution,
    string Result,
    double? NumericValueSi = null,
    string? Notes = null);

/// <summary>
/// Immutable ordered sequence of <see cref="CalculationTraceStep"/> items produced by a code check.
/// </summary>
public sealed record CalculationTrace(IReadOnlyList<CalculationTraceStep> Steps)
{
    /// <summary>An empty calculation trace.</summary>
    public static CalculationTrace Empty { get; } = new(Array.Empty<CalculationTraceStep>());

    /// <summary>
    /// Formats the trace as a readable multi-line plain-text calculation report block.
    /// </summary>
    public string FormatPlainText()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < Steps.Count; i++)
        {
            CalculationTraceStep s = Steps[i];
            sb.Append(CultureInfo.InvariantCulture, $"[{i + 1}] {s.SectionReference} - {s.Title}")
              .AppendLine();
            sb.Append(CultureInfo.InvariantCulture, $"    Formula:      {s.Formula}")
              .AppendLine();
            sb.Append(CultureInfo.InvariantCulture, $"    Substitution: {s.Substitution}")
              .AppendLine();
            sb.Append(CultureInfo.InvariantCulture, $"    Result:       {s.Result}")
              .AppendLine();
            if (!string.IsNullOrWhiteSpace(s.Notes))
            {
                sb.Append(CultureInfo.InvariantCulture, $"    Notes:        {s.Notes}")
                  .AppendLine();
            }
        }

        return sb.ToString();
    }
}

/// <summary>
/// Mutable builder for assembling <see cref="CalculationTrace"/> instances.
/// </summary>
internal sealed class CalculationTraceBuilder
{
    private readonly List<CalculationTraceStep> _steps = [];

    public void Add(
        string sectionReference,
        string title,
        string formula,
        string substitution,
        string result,
        double? numericValueSi = null,
        string? notes = null)
    {
        _steps.Add(new CalculationTraceStep(
            sectionReference,
            title,
            formula,
            substitution,
            result,
            numericValueSi,
            notes));
    }

    public void AddRange(CalculationTrace trace)
    {
        if (trace.Steps.Count > 0)
        {
            _steps.AddRange(trace.Steps);
        }
    }

    public CalculationTrace Build() => new(_steps.ToArray());
}

/// <summary>
/// Represents the absolute bending moment magnitudes at the quarter points of an unbraced flexural segment
/// for computing the lateral-torsional buckling modification factor <c>C_b</c> per AISC 360-22 Eq. F1-1.
/// </summary>
public sealed record Aisc360MomentProfile
{
    /// <summary>Gets the absolute value of the maximum moment in the unbraced segment (<c>M_max</c>).</summary>
    public Moment MaxMoment { get; }

    /// <summary>Gets the absolute value of the moment at the quarter point (<c>M_A</c>).</summary>
    public Moment QuarterPointMomentA { get; }

    /// <summary>Gets the absolute value of the moment at the centerline (<c>M_B</c>).</summary>
    public Moment CenterlineMomentB { get; }

    /// <summary>Gets the absolute value of the moment at the three-quarter point (<c>M_C</c>).</summary>
    public Moment ThreeQuarterPointMomentC { get; }

    /// <summary>
    /// Initializes a new <see cref="Aisc360MomentProfile"/> with absolute moment magnitudes.
    /// </summary>
    public Aisc360MomentProfile(
        Moment maxMoment,
        Moment quarterPointMomentA,
        Moment centerlineMomentB,
        Moment threeQuarterPointMomentC)
    {
        MaxMoment = Moment.FromNewtonMeters(Math.Abs(GeometryGuard.EnsureFinite(maxMoment.NewtonMeters, nameof(maxMoment))));
        QuarterPointMomentA = Moment.FromNewtonMeters(Math.Abs(GeometryGuard.EnsureFinite(quarterPointMomentA.NewtonMeters, nameof(quarterPointMomentA))));
        CenterlineMomentB = Moment.FromNewtonMeters(Math.Abs(GeometryGuard.EnsureFinite(centerlineMomentB.NewtonMeters, nameof(centerlineMomentB))));
        ThreeQuarterPointMomentC = Moment.FromNewtonMeters(Math.Abs(GeometryGuard.EnsureFinite(threeQuarterPointMomentC.NewtonMeters, nameof(threeQuarterPointMomentC))));
    }
}

/// <summary>
/// Specifies design parameters for an ANSI/AISC 360-22 hot-rolled steel member check.
/// Any omitted unbraced lengths default to the full member length; effective length factors default to <c>1.0</c>.
/// </summary>
public sealed record Aisc360MemberParameters
{
    /// <summary>Gets the default LRFD parameters (<c>K_x = K_y = K_z = 1.0</c>, <c>U = 1.0</c>).</summary>
    public static Aisc360MemberParameters DefaultLrfd { get; } = new() { DesignMethod = Aisc360DesignMethod.Lrfd };

    /// <summary>Gets the default ASD parameters (<c>K_x = K_y = K_z = 1.0</c>, <c>U = 1.0</c>).</summary>
    public static Aisc360MemberParameters DefaultAsd { get; } = new() { DesignMethod = Aisc360DesignMethod.Asd };

    /// <summary>Gets the design method (LRFD or ASD).</summary>
    public Aisc360DesignMethod DesignMethod { get; init; } = Aisc360DesignMethod.Lrfd;

    /// <summary>Gets the effective length factor for major-axis flexural buckling (<c>K_x</c>, &gt; 0).</summary>
    public double Kx { get; init; } = 1.0;

    /// <summary>Gets the effective length factor for minor-axis flexural buckling (<c>K_y</c>, &gt; 0).</summary>
    public double Ky { get; init; } = 1.0;

    /// <summary>Gets the effective length factor for torsional buckling (<c>K_z</c>, &gt; 0).</summary>
    public double Kz { get; init; } = 1.0;

    /// <summary>Gets the unbraced length for major-axis buckling (<c>L_x</c>). Defaults to member length if null.</summary>
    public Length? Lx { get; init; }

    /// <summary>Gets the unbraced length for minor-axis buckling (<c>L_y</c>). Defaults to member length if null.</summary>
    public Length? Ly { get; init; }

    /// <summary>Gets the unbraced length for torsional buckling (<c>L_z</c>). Defaults to member length if null.</summary>
    public Length? Lz { get; init; }

    /// <summary>Gets the unbraced length for lateral-torsional buckling (<c>L_b</c>). Defaults to member length if null.</summary>
    public Length? Lb { get; init; }

    /// <summary>
    /// Gets an optional explicit lateral-torsional buckling modification factor (<c>C_b</c>).
    /// When null, <c>C_b</c> is calculated from <see cref="Aisc360MemberDemands.MajorMomentProfile"/> per Eq. F1-1,
    /// or defaults to <c>1.0</c>.
    /// </summary>
    public double? CbOverride { get; init; }

    /// <summary>Gets the optional net cross-sectional area (<c>A_n</c>) for Chapter D tensile rupture. Defaults to <c>A_g</c>.</summary>
    public Area? NetArea { get; init; }

    /// <summary>Gets the shear lag factor (<c>U</c>, in <c>(0, 1]</c>) for Chapter D tensile rupture.</summary>
    public double ShearLagFactorU { get; init; } = 1.0;

    /// <summary>
    /// Gets whether an <see cref="CrossSectionShapeType.IShape"/> is a hot-rolled W/M/S/HP shape (default <c>true</c>).
    /// Rolled I-shapes qualify for Section G2.1(a) (<c>phi_v = 1.00</c>, <c>Omega_v = 1.50</c>) when <c>h/t_w &lt;= 2.24 * sqrt(E/F_y)</c>.
    /// </summary>
    public bool IsRolledIShape { get; init; } = true;

    /// <summary>
    /// Gets the optional design fillet distance (<c>k_des</c>) for rolled I-shapes and channels so that
    /// the clear web depth between fillets is computed as <c>h = d - 2 * k_des</c>. When null, <c>h = d - 2 * t_f</c>.
    /// </summary>
    public Length? FilletDepthKdes { get; init; }

    /// <summary>
    /// Gets the optional clear distance between transverse web stiffeners (<c>a</c>) for Chapter G shear buckling (<c>k_v</c>).
    /// When null, the web is treated as unstiffened (<c>k_v = 5.34</c> for I-shapes/channels).
    /// </summary>
    public Length? WebStiffenerSpacingA { get; init; }

    /// <summary>
    /// Gets the optional distance from maximum to zero shear (<c>L_v</c>) for Round HSS / Pipe shear per Section G5.
    /// Defaults to half the member length if null.
    /// </summary>
    public Length? ShearSpanLv { get; init; }

    /// <summary>
    /// Validates all parameter bounds and throws if any value is invalid.
    /// </summary>
    public void Validate()
    {
        GeometryGuard.EnsurePositive(Kx, nameof(Kx));
        GeometryGuard.EnsurePositive(Ky, nameof(Ky));
        GeometryGuard.EnsurePositive(Kz, nameof(Kz));
        if (Lx.HasValue)
        {
            GeometryGuard.EnsureNonNegative(Lx.Value, nameof(Lx));
        }

        if (Ly.HasValue)
        {
            GeometryGuard.EnsureNonNegative(Ly.Value, nameof(Ly));
        }

        if (Lz.HasValue)
        {
            GeometryGuard.EnsureNonNegative(Lz.Value, nameof(Lz));
        }

        if (Lb.HasValue)
        {
            GeometryGuard.EnsureNonNegative(Lb.Value, nameof(Lb));
        }

        if (CbOverride.HasValue)
        {
            GeometryGuard.EnsurePositive(CbOverride.Value, nameof(CbOverride));
        }

        if (NetArea.HasValue)
        {
            GeometryGuard.EnsurePositive(NetArea.Value, nameof(NetArea));
        }

        GeometryGuard.EnsureFinite(ShearLagFactorU, nameof(ShearLagFactorU));
        if (ShearLagFactorU <= 0.0 || ShearLagFactorU > 1.0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(ShearLagFactorU),
                ShearLagFactorU,
                "Shear lag factor U must lie in (0, 1].");
        }

        if (FilletDepthKdes.HasValue)
        {
            GeometryGuard.EnsureNonNegative(FilletDepthKdes.Value, nameof(FilletDepthKdes));
        }

        if (WebStiffenerSpacingA.HasValue)
        {
            GeometryGuard.EnsurePositive(WebStiffenerSpacingA.Value, nameof(WebStiffenerSpacingA));
        }

        if (ShearSpanLv.HasValue)
        {
            GeometryGuard.EnsurePositive(ShearSpanLv.Value, nameof(ShearSpanLv));
        }
    }
}

/// <summary>
/// Represents the required member strengths (<c>P_r, M_rx, M_ry, V_ry, V_rx</c>) in canonical SI units
/// for an ANSI/AISC 360-22 member check.
/// </summary>
public sealed record Aisc360MemberDemands
{
    /// <summary>
    /// Gets the required axial force (<c>P_r</c>). Positive values indicate axial tension; negative values indicate axial compression.
    /// </summary>
    public Force AxialForce { get; init; } = Force.Zero;

    /// <summary>Gets the required major-axis bending moment (<c>M_rx</c>, about local Z).</summary>
    public Moment MajorAxisMoment { get; init; } = Moment.Zero;

    /// <summary>Gets the required minor-axis bending moment (<c>M_ry</c>, about local Y).</summary>
    public Moment MinorAxisMoment { get; init; } = Moment.Zero;

    /// <summary>Gets the required major-axis shear force (<c>V_ry</c>, web shear in major bending plane).</summary>
    public Force MajorAxisShear { get; init; } = Force.Zero;

    /// <summary>Gets the required minor-axis shear force (<c>V_rx</c>, flange shear in minor bending plane).</summary>
    public Force MinorAxisShear { get; init; } = Force.Zero;

    /// <summary>Optional quarter-point moment profile for computing <c>C_b</c> per Eq. F1-1.</summary>
    public Aisc360MomentProfile? MajorMomentProfile { get; init; }

    /// <summary>Optional load combination identifier associated with these demands.</summary>
    public string? LoadCombinationId { get; init; }

    /// <summary>
    /// Extracts governing required strengths and a quarter-point major-axis moment profile from a solved <see cref="MemberResult"/>.
    /// </summary>
    /// <param name="memberResult">Recovered multi-station member results from the FEA solver.</param>
    /// <param name="loadCombinationId">Optional load combination identifier for reporting.</param>
    public static Aisc360MemberDemands FromMemberResult(MemberResult memberResult, string? loadCombinationId = null)
    {
        ArgumentNullException.ThrowIfNull(memberResult);

        if (memberResult.Stations.Count == 0)
        {
            return new Aisc360MemberDemands { LoadCombinationId = loadCombinationId };
        }

        // Select the axial force with largest magnitude (preferring compression on ties as conservative).
        double maxTens = memberResult.MaxAxialForce.Newtons;
        double minComp = memberResult.MinAxialForce.Newtons;
        double governingAxial = Math.Abs(minComp) >= Math.Abs(maxTens) ? minComp : maxTens;

        double maxMz = memberResult.MaxAbsMomentZ.NewtonMeters;
        double maxMy = memberResult.MaxAbsMomentY.NewtonMeters;
        double maxVy = memberResult.MaxAbsShearY.Newtons;
        double maxVz = memberResult.MaxAbsShearZ.Newtons;

        double mA = InterpolateAbsMomentZ(memberResult.Stations, 0.25);
        double mB = InterpolateAbsMomentZ(memberResult.Stations, 0.50);
        double mC = InterpolateAbsMomentZ(memberResult.Stations, 0.75);

        Aisc360MomentProfile? profile = maxMz > 0.0
            ? new Aisc360MomentProfile(
                Moment.FromNewtonMeters(maxMz),
                Moment.FromNewtonMeters(mA),
                Moment.FromNewtonMeters(mB),
                Moment.FromNewtonMeters(mC))
            : null;

        return new Aisc360MemberDemands
        {
            AxialForce = Force.FromNewtons(governingAxial),
            MajorAxisMoment = Moment.FromNewtonMeters(maxMz),
            MinorAxisMoment = Moment.FromNewtonMeters(maxMy),
            MajorAxisShear = Force.FromNewtons(maxVy),
            MinorAxisShear = Force.FromNewtons(maxVz),
            MajorMomentProfile = profile,
            LoadCombinationId = loadCombinationId,
        };
    }

    private static double InterpolateAbsMomentZ(IReadOnlyList<MemberStationResult> stations, double targetRel)
    {
        if (stations.Count == 1)
        {
            return Math.Abs(stations[0].MomentZ.NewtonMeters);
        }

        for (int i = 0; i < stations.Count - 1; i++)
        {
            double r0 = stations[i].RelativePosition;
            double r1 = stations[i + 1].RelativePosition;
            if (targetRel >= r0 && targetRel <= r1)
            {
                double t = r1 > r0 ? (targetRel - r0) / (r1 - r0) : 0.0;
                double m = stations[i].MomentZ.NewtonMeters
                    + (t * (stations[i + 1].MomentZ.NewtonMeters - stations[i].MomentZ.NewtonMeters));
                return Math.Abs(m);
            }
        }

        return Math.Abs(stations[^1].MomentZ.NewtonMeters);
    }
}

/// <summary>
/// Helper for resolving steel material properties required by ANSI/AISC 360-22.
/// </summary>
internal static class Aisc360MaterialHelper
{
    public static (double EPa, double GPa, double FyPa, double FuPa) ExtractSteelProperties(Material material)
    {
        ArgumentNullException.ThrowIfNull(material);

        double e = material.LongitudinalElasticModulus.Pascals;
        double g = material.EffectiveShearModulus.Pascals;
        GeometryGuard.EnsurePositive(e, nameof(material.LongitudinalElasticModulus));
        GeometryGuard.EnsurePositive(g, nameof(material.EffectiveShearModulus));

        if (!material.YieldStrength.HasValue || material.YieldStrength.Value.Pascals <= 0.0)
        {
            throw new ArgumentException(
                $"Material '{material.Name}' must specify a positive YieldStrength (Fy) for AISC 360-22 design.",
                nameof(material));
        }

        double fy = material.YieldStrength.Value.Pascals;
        double fu = material.UltimateStrength.HasValue && material.UltimateStrength.Value.Pascals > 0.0
            ? material.UltimateStrength.Value.Pascals
            : fy;

        return (e, g, fy, fu);
    }
}
