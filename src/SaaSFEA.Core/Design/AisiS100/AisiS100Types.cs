using System.Globalization;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.AisiS100;

/// <summary>
/// Specifies the AISI S100 cold-formed steel design methodology.
/// </summary>
public enum AisiS100DesignMethod
{
    /// <summary>Load and Resistance Factor Design (LRFD): <c>R_u &lt;= phi * R_n</c>.</summary>
    Lrfd = 0,

    /// <summary>Allowable Strength Design (ASD): <c>R_a &lt;= R_n / Omega</c>.</summary>
    Asd = 1,
}

/// <summary>
/// Provides AISI S100-16/20 resistance factors (<c>phi</c>) and safety factors (<c>Omega</c>)
/// for cold-formed steel tension, compression, flexure, and web shear.
/// </summary>
public static class AisiS100Factors
{
    /// <summary>LRFD resistance factor for tensile yielding (<c>phi_t = 0.90</c>, Section D2).</summary>
    public const double PhiTension = 0.90;

    /// <summary>ASD safety factor for tensile yielding (<c>Omega_t = 1.67</c>, Section D2).</summary>
    public const double OmegaTension = 1.67;

    /// <summary>LRFD resistance factor for axial compression (<c>phi_c = 0.85</c>, Section E1).</summary>
    public const double PhiCompression = 0.85;

    /// <summary>ASD safety factor for axial compression (<c>Omega_c = 1.80</c>, Section E1).</summary>
    public const double OmegaCompression = 1.80;

    /// <summary>LRFD resistance factor for flexure (<c>phi_b = 0.90</c>, Section F1).</summary>
    public const double PhiFlexure = 0.90;

    /// <summary>ASD safety factor for flexure (<c>Omega_b = 1.67</c>, Section F1).</summary>
    public const double OmegaFlexure = 1.67;

    /// <summary>LRFD resistance factor for web shear without holes (<c>phi_v = 0.95</c>, Section G2).</summary>
    public const double PhiShear = 0.95;

    /// <summary>ASD safety factor for web shear without holes (<c>Omega_v = 1.60</c>, Section G2).</summary>
    public const double OmegaShear = 1.60;

    /// <summary>Converts a nominal force strength to an available force strength for the requested design method.</summary>
    public static Force AvailableStrength(Force nominal, double phi, double omega, AisiS100DesignMethod method) =>
        method == AisiS100DesignMethod.Lrfd ? nominal * phi : nominal / omega;

    /// <summary>Converts a nominal moment strength to an available moment strength for the requested design method.</summary>
    public static Moment AvailableStrength(Moment nominal, double phi, double omega, AisiS100DesignMethod method) =>
        method == AisiS100DesignMethod.Lrfd ? nominal * phi : nominal / omega;
}

/// <summary>
/// Specifies design parameters for an AISI S100 cold-formed steel member check.
/// Supports both Effective Width Method (EWM via optional <c>A_e</c> and <c>S_e</c>) and
/// Direct Strength Method (DSM via optional elastic buckling loads/moments <c>P_cre, P_crl, P_crd, M_cre, M_crl, M_crd</c>).
/// </summary>
public sealed record AisiS100MemberParameters
{
    /// <summary>Gets default LRFD parameters.</summary>
    public static AisiS100MemberParameters DefaultLrfd { get; } = new() { DesignMethod = AisiS100DesignMethod.Lrfd };

    /// <summary>Gets default ASD parameters.</summary>
    public static AisiS100MemberParameters DefaultAsd { get; } = new() { DesignMethod = AisiS100DesignMethod.Asd };

    /// <summary>Gets the design method (LRFD or ASD).</summary>
    public AisiS100DesignMethod DesignMethod { get; init; } = AisiS100DesignMethod.Lrfd;

    /// <summary>Gets the effective length factor for major-axis flexural buckling (<c>K_x</c>, default 1.0).</summary>
    public double EffectiveLengthFactorX { get; init; } = 1.0;

    /// <summary>Gets the effective length factor for minor-axis flexural buckling (<c>K_y</c>, default 1.0).</summary>
    public double EffectiveLengthFactorY { get; init; } = 1.0;

    /// <summary>Gets the optional unbraced length for major-axis buckling (<c>L_x</c>); defaults to member length.</summary>
    public Length? UnbracedLengthX { get; init; }

    /// <summary>Gets the optional unbraced length for minor-axis buckling (<c>L_y</c>); defaults to member length.</summary>
    public Length? UnbracedLengthY { get; init; }

    /// <summary>Gets the optional unbraced compression-flange length (<c>L_b</c>); defaults to member length.</summary>
    public Length? UnbracedLengthLb { get; init; }

    /// <summary>Gets the lateral-torsional buckling bending coefficient (<c>C_b</c>, default 1.0).</summary>
    public double BendingCoefficientCb { get; init; } = 1.0;

    /// <summary>Gets the optional effective net/compression area (<c>A_e</c>); defaults to gross area <c>A_g</c>.</summary>
    public Area? EffectiveAreaAe { get; init; }

    /// <summary>Gets the optional effective major-axis section modulus (<c>S_e,x</c>); defaults to gross <c>S_z</c>.</summary>
    public SectionModulus? EffectiveMajorSectionModulus { get; init; }

    /// <summary>Gets the optional effective minor-axis section modulus (<c>S_e,y</c>); defaults to gross <c>S_y</c>.</summary>
    public SectionModulus? EffectiveMinorSectionModulus { get; init; }

    /// <summary>Gets the optional flat web depth (<c>h</c>) for Section G2 web shear; defaults to <c>Dimensions.Depth</c>.</summary>
    public Length? WebFlatDepth { get; init; }

    /// <summary>Gets the optional web thickness (<c>t</c>) for Section G2 web shear; defaults to <c>Dimensions.WebThickness</c>.</summary>
    public Length? WebThickness { get; init; }

    /// <summary>Gets the shear buckling coefficient (<c>k_v</c>, default 5.34 for unreinforced webs per Section G2.3).</summary>
    public double ShearBucklingCoefficientKv { get; init; } = 5.34;

    /// <summary>Gets the optional Poisson's ratio (<c>mu</c>, default 0.30 for steel).</summary>
    public double PoissonsRatio { get; init; } = 0.30;

    /// <summary>Gets the optional elastic global buckling load (<c>P_cre</c>) for DSM / general buckling.</summary>
    public Force? ElasticGlobalBucklingLoadPcre { get; init; }

    /// <summary>Gets the optional elastic local buckling load (<c>P_crl</c>) for DSM Section E3.2.1.</summary>
    public Force? ElasticLocalBucklingLoadPcrl { get; init; }

    /// <summary>Gets the optional elastic distortional buckling load (<c>P_crd</c>) for DSM Section E4.1.</summary>
    public Force? ElasticDistortionalBucklingLoadPcrd { get; init; }

    /// <summary>Gets the optional elastic global LTB moment (<c>M_cre</c>) for Section F2.1.</summary>
    public Moment? ElasticGlobalBucklingMomentMcre { get; init; }

    /// <summary>Gets the optional elastic local buckling moment (<c>M_crl</c>) for DSM Section F3.2.1.</summary>
    public Moment? ElasticLocalBucklingMomentMcrl { get; init; }

    /// <summary>Gets the optional elastic distortional buckling moment (<c>M_crd</c>) for DSM Section F4.1.</summary>
    public Moment? ElasticDistortionalBucklingMomentMcrd { get; init; }

    /// <summary>Validates all AISI S100 parameters.</summary>
    public void Validate()
    {
        GeometryGuard.EnsurePositive(EffectiveLengthFactorX);
        GeometryGuard.EnsurePositive(EffectiveLengthFactorY);
        GeometryGuard.EnsurePositive(BendingCoefficientCb);
        GeometryGuard.EnsurePositive(ShearBucklingCoefficientKv);

        if (PoissonsRatio <= 0.0 || PoissonsRatio >= 0.5)
        {
            throw new ArgumentOutOfRangeException(nameof(PoissonsRatio), "Poisson's ratio must lie in (0, 0.5).");
        }

        if (UnbracedLengthX.HasValue) GeometryGuard.EnsureNonNegative(UnbracedLengthX.Value, nameof(UnbracedLengthX));
        if (UnbracedLengthY.HasValue) GeometryGuard.EnsureNonNegative(UnbracedLengthY.Value, nameof(UnbracedLengthY));
        if (UnbracedLengthLb.HasValue) GeometryGuard.EnsureNonNegative(UnbracedLengthLb.Value, nameof(UnbracedLengthLb));
        if (EffectiveAreaAe.HasValue) GeometryGuard.EnsurePositive(EffectiveAreaAe.Value, nameof(EffectiveAreaAe));
        if (EffectiveMajorSectionModulus.HasValue) GeometryGuard.EnsurePositive(EffectiveMajorSectionModulus.Value, nameof(EffectiveMajorSectionModulus));
        if (EffectiveMinorSectionModulus.HasValue) GeometryGuard.EnsurePositive(EffectiveMinorSectionModulus.Value, nameof(EffectiveMinorSectionModulus));
        if (WebFlatDepth.HasValue) GeometryGuard.EnsurePositive(WebFlatDepth.Value, nameof(WebFlatDepth));
        if (WebThickness.HasValue) GeometryGuard.EnsurePositive(WebThickness.Value, nameof(WebThickness));
        if (ElasticGlobalBucklingLoadPcre.HasValue) GeometryGuard.EnsurePositive(ElasticGlobalBucklingLoadPcre.Value.Newtons, nameof(ElasticGlobalBucklingLoadPcre));
        if (ElasticLocalBucklingLoadPcrl.HasValue) GeometryGuard.EnsurePositive(ElasticLocalBucklingLoadPcrl.Value.Newtons, nameof(ElasticLocalBucklingLoadPcrl));
        if (ElasticDistortionalBucklingLoadPcrd.HasValue) GeometryGuard.EnsurePositive(ElasticDistortionalBucklingLoadPcrd.Value.Newtons, nameof(ElasticDistortionalBucklingLoadPcrd));
        if (ElasticGlobalBucklingMomentMcre.HasValue) GeometryGuard.EnsurePositive(ElasticGlobalBucklingMomentMcre.Value.NewtonMeters, nameof(ElasticGlobalBucklingMomentMcre));
        if (ElasticLocalBucklingMomentMcrl.HasValue) GeometryGuard.EnsurePositive(ElasticLocalBucklingMomentMcrl.Value.NewtonMeters, nameof(ElasticLocalBucklingMomentMcrl));
        if (ElasticDistortionalBucklingMomentMcrd.HasValue) GeometryGuard.EnsurePositive(ElasticDistortionalBucklingMomentMcrd.Value.NewtonMeters, nameof(ElasticDistortionalBucklingMomentMcrd));
    }
}

/// <summary>
/// Represents required strengths for an AISI S100 cold-formed steel member check.
/// Positive <see cref="AxialForce"/> denotes tension; negative denotes compression.
/// </summary>
public sealed record AisiS100MemberDemands
{
    /// <summary>Gets the axial force (positive = tension, negative = compression).</summary>
    public Force AxialForce { get; init; } = Force.Zero;

    /// <summary>Gets the required major-axis bending moment magnitude (<c>M_x</c>).</summary>
    public Moment MajorAxisMoment { get; init; } = Moment.Zero;

    /// <summary>Gets the required minor-axis bending moment magnitude (<c>M_y</c>).</summary>
    public Moment MinorAxisMoment { get; init; } = Moment.Zero;

    /// <summary>Gets the required major-axis web shear magnitude (<c>V_y</c>).</summary>
    public Force MajorAxisShear { get; init; } = Force.Zero;

    /// <summary>Gets an optional load combination identifier for trace reporting.</summary>
    public string? LoadCombinationId { get; init; }

    /// <summary>Extracts governing demands from a solved <see cref="MemberResult"/>.</summary>
    public static AisiS100MemberDemands FromMemberResult(MemberResult memberResult, string? loadCombinationId = null)
    {
        ArgumentNullException.ThrowIfNull(memberResult);

        double maxTens = memberResult.MaxAxialForce.Newtons;
        double minComp = memberResult.MinAxialForce.Newtons;
        double governingAxial = Math.Abs(minComp) >= Math.Abs(maxTens) ? minComp : maxTens;

        return new AisiS100MemberDemands
        {
            AxialForce = Force.FromNewtons(governingAxial),
            MajorAxisMoment = memberResult.MaxAbsMomentZ,
            MinorAxisMoment = memberResult.MaxAbsMomentY,
            MajorAxisShear = memberResult.MaxAbsShearY,
            LoadCombinationId = loadCombinationId,
        };
    }
}

internal static class AisiS100Format
{
    public static string Fmt(double value, string format = "F3") =>
        value.ToString(format, CultureInfo.InvariantCulture);
}
