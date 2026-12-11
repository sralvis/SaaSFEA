using System.Globalization;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Nds;

/// <summary>
/// Specifies the AWC NDS wood design methodology.
/// </summary>
public enum NdsDesignMethod
{
    /// <summary>Allowable Stress Design (ASD).</summary>
    Asd = 0,

    /// <summary>Load and Resistance Factor Design (LRFD).</summary>
    Lrfd = 1,
}

/// <summary>
/// Identifies the structural wood product family for AWC NDS stability and adjustment rules.
/// </summary>
public enum NdsWoodProductType
{
    /// <summary>Visually graded or machine-graded sawn lumber (<c>c = 0.8</c> for column stability <c>C_P</c>).</summary>
    SawnLumber = 0,

    /// <summary>Structural glued laminated timber (<c>c = 0.9</c> for column stability <c>C_P</c>).</summary>
    Glulam = 1,

    /// <summary>Round timber poles and piles (<c>c = 0.85</c> for column stability <c>C_P</c>).</summary>
    RoundTimber = 2,
}

/// <summary>
/// Specifies standard beam loading and support conditions for computing effective beam length <c>l_e</c>
/// per AWC NDS Table 3.3.3.
/// </summary>
public enum NdsBeamLoadingCondition
{
    /// <summary>Single-span beam with uniformly distributed load (default conservative Table 3.3.3 rule).</summary>
    SingleSpanUniformLoad = 0,

    /// <summary>Single-span beam with concentrated load at center, no lateral support at center.</summary>
    SingleSpanCenterPointLoad = 1,

    /// <summary>Single-span beam with equal end moments (constant moment).</summary>
    SingleSpanEqualEndMoments = 2,

    /// <summary>Cantilever beam with uniformly distributed load.</summary>
    CantileverUniformLoad = 3,

    /// <summary>Cantilever beam with concentrated load at free end.</summary>
    CantileverEndPointLoad = 4,
}

/// <summary>
/// Reference design values for a wood species and grade per AWC NDS Supplement.
/// </summary>
public sealed record NdsReferenceValues
{
    /// <summary>Gets the reference bending design value (<c>F_b</c>).</summary>
    public required Stress Fb { get; init; }

    /// <summary>Gets the reference tension parallel to grain design value (<c>F_t</c>).</summary>
    public required Stress Ft { get; init; }

    /// <summary>Gets the reference shear parallel to grain design value (<c>F_v</c>).</summary>
    public required Stress Fv { get; init; }

    /// <summary>Gets the reference compression parallel to grain design value (<c>F_c</c>).</summary>
    public required Stress Fc { get; init; }

    /// <summary>Gets the optional reference compression perpendicular to grain design value (<c>F_c_perp</c>).</summary>
    public Stress FcPerp { get; init; } = Stress.Zero;

    /// <summary>Gets the reference modulus of elasticity (<c>E</c>).</summary>
    public required Stress E { get; init; }

    /// <summary>Gets the reference modulus of elasticity for beam and column stability (<c>E_min</c>).</summary>
    public required Stress EMin { get; init; }

    /// <summary>Validates that all reference stresses are finite and non-negative (with <c>E_min &gt; 0</c>).</summary>
    public void Validate()
    {
        GeometryGuard.EnsurePositive(Fb.Pascals, nameof(Fb));
        GeometryGuard.EnsurePositive(Ft.Pascals, nameof(Ft));
        GeometryGuard.EnsurePositive(Fv.Pascals, nameof(Fv));
        GeometryGuard.EnsurePositive(Fc.Pascals, nameof(Fc));
        GeometryGuard.EnsureNonNegative(FcPerp.Pascals, nameof(FcPerp));
        GeometryGuard.EnsurePositive(E.Pascals, nameof(E));
        GeometryGuard.EnsurePositive(EMin.Pascals, nameof(EMin));
    }
}

/// <summary>
/// Wet service factors (<c>C_M</c>) for wood design values per AWC NDS Supplement.
/// </summary>
public sealed record NdsWetServiceFactors(
    double Fb = 1.0,
    double Ft = 1.0,
    double Fv = 1.0,
    double Fc = 1.0,
    double E = 1.0)
{
    /// <summary>Dry service condition (moisture content &lt;= 19% for sawn lumber, &lt; 16% for glulam): all <c>C_M = 1.0</c>.</summary>
    public static NdsWetServiceFactors Dry { get; } = new();

    /// <summary>Standard NDS Supplement wet service factors for dimension lumber.</summary>
    public static NdsWetServiceFactors WetDimensionLumber { get; } = new(Fb: 0.85, Ft: 1.0, Fv: 0.97, Fc: 0.80, E: 0.90);

    /// <summary>Validates all wet service factors are strictly positive.</summary>
    public void Validate()
    {
        GeometryGuard.EnsurePositive(Fb, nameof(Fb));
        GeometryGuard.EnsurePositive(Ft, nameof(Ft));
        GeometryGuard.EnsurePositive(Fv, nameof(Fv));
        GeometryGuard.EnsurePositive(Fc, nameof(Fc));
        GeometryGuard.EnsurePositive(E, nameof(E));
    }
}

/// <summary>
/// Temperature factors (<c>C_t</c>) per AWC NDS Table 2.3.3.
/// </summary>
public sealed record NdsTemperatureFactors(
    double Fb = 1.0,
    double Ft = 1.0,
    double Fv = 1.0,
    double Fc = 1.0,
    double E = 1.0)
{
    /// <summary>Normal service temperature (&lt;= 100 deg F / 38 deg C): all <c>C_t = 1.0</c>.</summary>
    public static NdsTemperatureFactors Normal { get; } = new();

    /// <summary>Validates all temperature factors are strictly positive.</summary>
    public void Validate()
    {
        GeometryGuard.EnsurePositive(Fb, nameof(Fb));
        GeometryGuard.EnsurePositive(Ft, nameof(Ft));
        GeometryGuard.EnsurePositive(Fv, nameof(Fv));
        GeometryGuard.EnsurePositive(Fc, nameof(Fc));
        GeometryGuard.EnsurePositive(E, nameof(E));
    }
}

/// <summary>
/// Size factors (<c>C_F</c>) per AWC NDS Supplement Table 4A/4B/4D.
/// </summary>
public sealed record NdsSizeFactors(
    double Fb = 1.0,
    double Ft = 1.0,
    double Fc = 1.0)
{
    /// <summary>Unit size factors (<c>C_F = 1.0</c>).</summary>
    public static NdsSizeFactors Unity { get; } = new();

    /// <summary>
    /// Computes the NDS Section 4.3.6.2 size factor for sawn timber beams with depth exceeding 12 in:
    /// <c>C_F = min(1.0, (12 / d)^(1/9))</c>.
    /// </summary>
    public static double ForDeepSawnTimberBending(Length depth)
    {
        double dIn = GeometryGuard.EnsurePositive(depth.ToInches(), nameof(depth));
        return dIn > 12.0 ? Math.Pow(12.0 / dIn, 1.0 / 9.0) : 1.0;
    }

    /// <summary>Validates all size factors are strictly positive.</summary>
    public void Validate()
    {
        GeometryGuard.EnsurePositive(Fb, nameof(Fb));
        GeometryGuard.EnsurePositive(Ft, nameof(Ft));
        GeometryGuard.EnsurePositive(Fc, nameof(Fc));
    }
}

/// <summary>
/// Specifies design parameters and adjustment factor inputs for an AWC NDS wood member check.
/// </summary>
public sealed record NdsMemberParameters
{
    /// <summary>Gets the design method (ASD or LRFD; default ASD).</summary>
    public NdsDesignMethod DesignMethod { get; init; } = NdsDesignMethod.Asd;

    /// <summary>Gets the wood product type (SawnLumber, Glulam, or RoundTimber).</summary>
    public NdsWoodProductType ProductType { get; init; } = NdsWoodProductType.SawnLumber;

    /// <summary>Gets the load duration factor (<c>C_D</c>, ASD only; default 1.0 for normal 10-year load).</summary>
    public double LoadDurationFactorCd { get; init; } = 1.0;

    /// <summary>Gets the time effect factor (<c>lambda</c>, LRFD only; default 0.8).</summary>
    public double TimeEffectFactorLambda { get; init; } = 0.80;

    /// <summary>Gets the wet service factors (<c>C_M</c>).</summary>
    public NdsWetServiceFactors WetService { get; init; } = NdsWetServiceFactors.Dry;

    /// <summary>Gets the temperature factors (<c>C_t</c>).</summary>
    public NdsTemperatureFactors Temperature { get; init; } = NdsTemperatureFactors.Normal;

    /// <summary>Gets the size factors (<c>C_F</c>).</summary>
    public NdsSizeFactors Size { get; init; } = NdsSizeFactors.Unity;

    /// <summary>Gets the flat use factor (<c>C_fu</c>, default 1.0).</summary>
    public double FlatUseFactorCfu { get; init; } = 1.0;

    /// <summary>Gets the incising factor (<c>C_i</c>, default 1.0; 0.80 for incised F_b/F_t/F_v/F_c, 0.95 for E).</summary>
    public double IncisingFactorCi { get; init; } = 1.0;

    /// <summary>Gets the incising factor for modulus of elasticity (<c>C_i,E</c>, default 1.0).</summary>
    public double IncisingFactorE { get; init; } = 1.0;

    /// <summary>Gets the repetitive member factor (<c>C_r</c>, default 1.0; 1.15 for qualifying dimension lumber framing).</summary>
    public double RepetitiveMemberFactorCr { get; init; } = 1.0;

    /// <summary>Gets the glulam volume factor (<c>C_V</c>, default 1.0; only applies to glulam bending).</summary>
    public double VolumeFactorCv { get; init; } = 1.0;

    /// <summary>Gets the buckling stiffness factor (<c>C_T</c>, default 1.0).</summary>
    public double BucklingStiffnessFactorCt { get; init; } = 1.0;

    /// <summary>Gets the effective length factor for column buckling about the major axis (<c>K_e1</c>, default 1.0).</summary>
    public double EffectiveLengthFactorMajor { get; init; } = 1.0;

    /// <summary>Gets the effective length factor for column buckling about the minor axis (<c>K_e2</c>, default 1.0).</summary>
    public double EffectiveLengthFactorMinor { get; init; } = 1.0;

    /// <summary>Gets the optional unbraced column length for buckling in the plane of major-axis bending (<c>l_1</c>); defaults to member length.</summary>
    public Length? UnbracedLengthMajor { get; init; }

    /// <summary>Gets the optional unbraced column length for buckling in the plane of minor-axis bending (<c>l_2</c>); defaults to member length.</summary>
    public Length? UnbracedLengthMinor { get; init; }

    /// <summary>
    /// Gets the unbraced length of the compression edge for beam lateral-torsional stability (<c>l_u</c>).
    /// Set to <see cref="Length.Zero"/> for a continuously braced compression edge (<c>C_L = 1.0</c>).
    /// When null, defaults to the full member length.
    /// </summary>
    public Length? CompressionEdgeUnbracedLength { get; init; }

    /// <summary>Gets an optional explicit effective beam length (<c>l_e</c>) overriding NDS Table 3.3.3 calculation.</summary>
    public Length? ExplicitEffectiveBeamLength { get; init; }

    /// <summary>Gets the loading condition used to determine <c>l_e</c> per NDS Table 3.3.3 when <see cref="ExplicitEffectiveBeamLength"/> is null.</summary>
    public NdsBeamLoadingCondition BeamLoadingCondition { get; init; } = NdsBeamLoadingCondition.SingleSpanUniformLoad;

    /// <summary>Validates all NDS member parameters.</summary>
    public void Validate()
    {
        GeometryGuard.EnsurePositive(LoadDurationFactorCd);
        GeometryGuard.EnsurePositive(TimeEffectFactorLambda);
        WetService.Validate();
        Temperature.Validate();
        Size.Validate();
        GeometryGuard.EnsurePositive(FlatUseFactorCfu);
        GeometryGuard.EnsurePositive(IncisingFactorCi);
        GeometryGuard.EnsurePositive(IncisingFactorE);
        GeometryGuard.EnsurePositive(RepetitiveMemberFactorCr);
        GeometryGuard.EnsurePositive(VolumeFactorCv);
        GeometryGuard.EnsurePositive(BucklingStiffnessFactorCt);
        GeometryGuard.EnsurePositive(EffectiveLengthFactorMajor);
        GeometryGuard.EnsurePositive(EffectiveLengthFactorMinor);

        if (UnbracedLengthMajor.HasValue)
        {
            GeometryGuard.EnsureNonNegative(UnbracedLengthMajor.Value, nameof(UnbracedLengthMajor));
        }

        if (UnbracedLengthMinor.HasValue)
        {
            GeometryGuard.EnsureNonNegative(UnbracedLengthMinor.Value, nameof(UnbracedLengthMinor));
        }

        if (CompressionEdgeUnbracedLength.HasValue)
        {
            GeometryGuard.EnsureNonNegative(CompressionEdgeUnbracedLength.Value, nameof(CompressionEdgeUnbracedLength));
        }

        if (ExplicitEffectiveBeamLength.HasValue)
        {
            GeometryGuard.EnsureNonNegative(ExplicitEffectiveBeamLength.Value, nameof(ExplicitEffectiveBeamLength));
        }
    }
}

/// <summary>
/// Represents applied member demands for an AWC NDS wood member check.
/// Positive <see cref="AxialForce"/> denotes tension; negative denotes compression.
/// </summary>
public sealed record NdsMemberDemands
{
    /// <summary>Gets the axial force (positive = tension, negative = compression).</summary>
    public Force AxialForce { get; init; } = Force.Zero;

    /// <summary>Gets the major-axis bending moment magnitude (<c>M_1</c>, about local Z / strong axis).</summary>
    public Moment MajorAxisMoment { get; init; } = Moment.Zero;

    /// <summary>Gets the minor-axis bending moment magnitude (<c>M_2</c>, about local Y / weak axis).</summary>
    public Moment MinorAxisMoment { get; init; } = Moment.Zero;

    /// <summary>Gets the major-axis shear force magnitude (<c>V_1</c>, along local Y / parallel to depth <c>d</c>).</summary>
    public Force MajorAxisShear { get; init; } = Force.Zero;

    /// <summary>Gets the minor-axis shear force magnitude (<c>V_2</c>, along local Z / parallel to width <c>b</c>).</summary>
    public Force MinorAxisShear { get; init; } = Force.Zero;

    /// <summary>Gets an optional load combination identifier for trace reporting.</summary>
    public string? LoadCombinationId { get; init; }

    /// <summary>Extracts governing demands from a solved <see cref="MemberResult"/>.</summary>
    public static NdsMemberDemands FromMemberResult(MemberResult memberResult, string? loadCombinationId = null)
    {
        ArgumentNullException.ThrowIfNull(memberResult);

        double maxTens = memberResult.MaxAxialForce.Newtons;
        double minComp = memberResult.MinAxialForce.Newtons;
        double governingAxial = Math.Abs(minComp) >= Math.Abs(maxTens) ? minComp : maxTens;

        return new NdsMemberDemands
        {
            AxialForce = Force.FromNewtons(governingAxial),
            MajorAxisMoment = memberResult.MaxAbsMomentZ,
            MinorAxisMoment = memberResult.MaxAbsMomentY,
            MajorAxisShear = memberResult.MaxAbsShearY,
            MinorAxisShear = memberResult.MaxAbsShearZ,
            LoadCombinationId = loadCombinationId,
        };
    }
}

internal static class NdsFormat
{
    public static string Fmt(double value, string format = "F3") =>
        value.ToString(format, CultureInfo.InvariantCulture);
}
