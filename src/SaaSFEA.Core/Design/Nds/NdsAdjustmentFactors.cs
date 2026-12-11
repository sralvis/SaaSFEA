using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Nds;

/// <summary>
/// Adjusted AWC NDS design values and computed stability factors (<c>C_L</c>, <c>C_P</c>).
/// </summary>
public sealed record NdsAdjustedValues(
    Stress FbStar,
    Stress FbPrimeMajor,
    Stress FbPrimeMinor,
    Stress FtPrime,
    Stress FvPrime,
    Stress FcStar,
    Stress FcPrime,
    Stress EPrime,
    Stress EMinPrime,
    double BeamStabilityFactorCl,
    double BeamSlendernessRatioRb,
    Stress CriticalBucklingBendingFbe,
    double ColumnStabilityFactorCp,
    double ColumnSlendernessMajor,
    double ColumnSlendernessMinor,
    double GoverningColumnSlenderness,
    Stress CriticalBucklingCompressionFce1,
    Stress CriticalBucklingCompressionFce2,
    Stress GoverningFce,
    bool ExceedsBeamSlendernessLimit,
    bool ExceedsColumnSlendernessLimit,
    CalculationTrace Trace);

/// <summary>
/// Computes AWC NDS adjusted design values including <c>C_D</c>, <c>C_M</c>, <c>C_t</c>, <c>C_F</c>,
/// <c>C_r</c>, beam stability factor <c>C_L</c> (Section 3.3.3), and column stability factor <c>C_P</c> (Section 3.7.1).
/// </summary>
public static class NdsAdjustmentFactors
{
    // AWC NDS Table 4.3.1 / Table N1 LRFD format conversion factors (K_F) and resistance factors (phi)
    private const double KfBending = 2.54;
    private const double PhiBending = 0.85;
    private const double KfTension = 2.70;
    private const double PhiTension = 0.80;
    private const double KfShear = 2.88;
    private const double PhiShear = 0.75;
    private const double KfCompression = 2.40;
    private const double PhiCompression = 0.90;
    private const double KfStability = 1.76;
    private const double PhiStability = 0.85;

    /// <summary>
    /// Computes the effective beam length <c>l_e</c> from unbraced compression-edge length <c>l_u</c>
    /// and member depth <c>d</c> per AWC NDS Table 3.3.3.
    /// </summary>
    public static Length ComputeEffectiveBeamLength(Length lu, Length depth, NdsBeamLoadingCondition condition)
    {
        double luM = GeometryGuard.EnsureNonNegative(lu.Meters, nameof(lu));
        double dM = GeometryGuard.EnsurePositive(depth.Meters, nameof(depth));

        if (luM <= 0.0)
        {
            return Length.Zero;
        }

        double ratio = luM / dM;
        double leM = condition switch
        {
            NdsBeamLoadingCondition.SingleSpanUniformLoad =>
                ratio < 7.0 ? 2.06 * luM
                : ratio <= 14.3 ? (1.63 * luM) + (3.0 * dM)
                : 1.84 * luM,

            NdsBeamLoadingCondition.SingleSpanCenterPointLoad =>
                ratio < 7.0 ? 1.80 * luM
                : ratio <= 14.3 ? (1.37 * luM) + (3.0 * dM)
                : 1.84 * luM,

            NdsBeamLoadingCondition.SingleSpanEqualEndMoments => 1.84 * luM,

            NdsBeamLoadingCondition.CantileverUniformLoad =>
                ratio < 7.0 ? 1.33 * luM
                : ratio <= 14.3 ? (0.90 * luM) + (3.0 * dM)
                : 1.84 * luM,

            NdsBeamLoadingCondition.CantileverEndPointLoad =>
                ratio < 7.0 ? 1.87 * luM
                : ratio <= 14.3 ? (1.44 * luM) + (3.0 * dM)
                : 1.84 * luM,

            _ => (1.63 * luM) + (3.0 * dM),
        };

        return Length.FromMeters(leM);
    }

    /// <summary>
    /// Computes all AWC NDS adjusted design values and stability factors for a rectangular wood member.
    /// </summary>
    /// <param name="width">Section width (<c>b</c>, minor dimension perpendicular to major-axis bending).</param>
    /// <param name="depth">Section depth (<c>d</c>, major dimension in the plane of major-axis bending).</param>
    /// <param name="memberLength">Full member length (<c>L</c>).</param>
    /// <param name="referenceValues">Reference wood design values (<c>F_b, F_t, F_v, F_c, E, E_min</c>).</param>
    /// <param name="parameters">Adjustment factor inputs and unbraced lengths.</param>
    public static NdsAdjustedValues Compute(
        Length width,
        Length depth,
        Length memberLength,
        NdsReferenceValues referenceValues,
        NdsMemberParameters parameters)
    {
        GeometryGuard.EnsurePositive(width);
        GeometryGuard.EnsurePositive(depth);
        GeometryGuard.EnsureNonNegative(memberLength);
        ArgumentNullException.ThrowIfNull(referenceValues);
        ArgumentNullException.ThrowIfNull(parameters);
        referenceValues.Validate();
        parameters.Validate();

        bool isLrfd = parameters.DesignMethod == NdsDesignMethod.Lrfd;
        double cdOrLamB = isLrfd ? KfBending * PhiBending * parameters.TimeEffectFactorLambda : parameters.LoadDurationFactorCd;
        double cdOrLamT = isLrfd ? KfTension * PhiTension * parameters.TimeEffectFactorLambda : parameters.LoadDurationFactorCd;
        double cdOrLamV = isLrfd ? KfShear * PhiShear * parameters.TimeEffectFactorLambda : parameters.LoadDurationFactorCd;
        double cdOrLamC = isLrfd ? KfCompression * PhiCompression * parameters.TimeEffectFactorLambda : parameters.LoadDurationFactorCd;
        double lrfdStab = isLrfd ? KfStability * PhiStability : 1.0;

        var trace = new CalculationTraceBuilder();

        // E' and E_min'
        double ePrimePa = referenceValues.E.Pascals
            * parameters.WetService.E
            * parameters.Temperature.E
            * parameters.IncisingFactorE;
        double eMinPrimePa = referenceValues.EMin.Pascals
            * parameters.WetService.E
            * parameters.Temperature.E
            * parameters.IncisingFactorE
            * parameters.BucklingStiffnessFactorCt
            * lrfdStab;

        trace.Add(
            "AWC NDS Table 4.3.1",
            "Adjusted stability modulus E'_min",
            isLrfd ? "E'_min = E_min * C_M * C_t * C_i * C_T * K_F * phi_s" : "E'_min = E_min * C_M * C_t * C_i * C_T",
            $"E_min = {NdsFormat.Fmt(referenceValues.EMin.ToPsi(), "F0")} psi, C_M = {NdsFormat.Fmt(parameters.WetService.E, "F2")}, C_t = {NdsFormat.Fmt(parameters.Temperature.E, "F2")}, C_T = {NdsFormat.Fmt(parameters.BucklingStiffnessFactorCt, "F2")}",
            $"E'_min = {NdsFormat.Fmt(Stress.FromPascals(eMinPrimePa).ToPsi(), "F0")} psi",
            eMinPrimePa);

        // Base adjusted stresses before stability factors
        double fbStarPa = referenceValues.Fb.Pascals
            * cdOrLamB
            * parameters.WetService.Fb
            * parameters.Temperature.Fb
            * parameters.Size.Fb
            * parameters.FlatUseFactorCfu
            * parameters.IncisingFactorCi
            * parameters.RepetitiveMemberFactorCr;

        double ftPrimePa = referenceValues.Ft.Pascals
            * cdOrLamT
            * parameters.WetService.Ft
            * parameters.Temperature.Ft
            * parameters.Size.Ft
            * parameters.IncisingFactorCi;

        double fvPrimePa = referenceValues.Fv.Pascals
            * cdOrLamV
            * parameters.WetService.Fv
            * parameters.Temperature.Fv
            * parameters.IncisingFactorCi;

        double fcStarPa = referenceValues.Fc.Pascals
            * cdOrLamC
            * parameters.WetService.Fc
            * parameters.Temperature.Fc
            * parameters.Size.Fc
            * parameters.IncisingFactorCi;

        // Beam stability factor C_L (NDS Section 3.3.3)
        Length lu = parameters.CompressionEdgeUnbracedLength ?? memberLength;
        Length le = parameters.ExplicitEffectiveBeamLength
            ?? ComputeEffectiveBeamLength(lu, depth, parameters.BeamLoadingCondition);

        double bM = width.Meters;
        double dM = depth.Meters;
        double rb = (le.Meters > 0.0 && dM > bM)
            ? Math.Sqrt((le.Meters * dM) / (bM * bM))
            : 0.0;
        bool exceedsRb = rb > 50.0;

        double fbePa;
        double cL;
        if (rb <= 1e-12)
        {
            fbePa = double.PositiveInfinity;
            cL = 1.0;
        }
        else
        {
            fbePa = (1.20 * eMinPrimePa) / (rb * rb);
            double ratioB = fbePa / fbStarPa;
            double termB = (1.0 + ratioB) / 1.9;
            double discB = Math.Max(0.0, (termB * termB) - (ratioB / 0.95));
            cL = termB - Math.Sqrt(discB);
            cL = Math.Clamp(cL, 0.0, 1.0);
        }

        double bendingModifier = parameters.ProductType == NdsWoodProductType.Glulam
            ? Math.Min(cL, parameters.VolumeFactorCv)
            : cL;
        double fbPrimeMajorPa = fbStarPa * bendingModifier;
        double fbPrimeMinorPa = fbStarPa; // Minor-axis bending is not subject to lateral-torsional buckling

        trace.Add(
            "AWC NDS Section 3.3.3 (Eq. 3.3-6)",
            "Beam stability factor C_L and adjusted bending value F'_b",
            "R_B = sqrt(l_e * d / b^2); F_bE = 1.20*E'_min / R_B^2; C_L = (1+F_bE/F_b*)/1.9 - sqrt(((1+F_bE/F_b*)/1.9)^2 - (F_bE/F_b*)/0.95)",
            $"l_e = {NdsFormat.Fmt(le.ToInches(), "F2")} in, R_B = {NdsFormat.Fmt(rb, "F3")}, F_b* = {NdsFormat.Fmt(Stress.FromPascals(fbStarPa).ToPsi(), "F1")} psi, F_bE = {(double.IsFinite(fbePa) ? NdsFormat.Fmt(Stress.FromPascals(fbePa).ToPsi(), "F1") + " psi" : "inf")}",
            $"C_L = {NdsFormat.Fmt(cL, "F4")}, F'_b = {NdsFormat.Fmt(Stress.FromPascals(fbPrimeMajorPa).ToPsi(), "F1")} psi",
            cL,
            exceedsRb ? "Beam slenderness R_B exceeds NDS Section 3.3.3.7 maximum limit of 50." : null);

        // Column stability factor C_P (NDS Section 3.7.1)
        Length l1 = parameters.UnbracedLengthMajor ?? memberLength;
        Length l2 = parameters.UnbracedLengthMinor ?? memberLength;
        double le1 = parameters.EffectiveLengthFactorMajor * l1.Meters;
        double le2 = parameters.EffectiveLengthFactorMinor * l2.Meters;

        double slend1 = le1 / dM;
        double slend2 = le2 / bM;
        double govSlend = Math.Max(slend1, slend2);
        bool exceedsColSlend = govSlend > 50.0;

        double fce1Pa = slend1 > 1e-12 ? (0.822 * eMinPrimePa) / (slend1 * slend1) : double.PositiveInfinity;
        double fce2Pa = slend2 > 1e-12 ? (0.822 * eMinPrimePa) / (slend2 * slend2) : double.PositiveInfinity;
        double fceGovPa = Math.Min(fce1Pa, fce2Pa);

        double cFactor = parameters.ProductType switch
        {
            NdsWoodProductType.Glulam => 0.90,
            NdsWoodProductType.RoundTimber => 0.85,
            _ => 0.80,
        };

        double cP;
        if (!double.IsFinite(fceGovPa))
        {
            cP = 1.0;
        }
        else
        {
            double ratioC = fceGovPa / fcStarPa;
            double termC = (1.0 + ratioC) / (2.0 * cFactor);
            double discC = Math.Max(0.0, (termC * termC) - (ratioC / cFactor));
            cP = termC - Math.Sqrt(discC);
            cP = Math.Clamp(cP, 0.0, 1.0);
        }

        double fcPrimePa = fcStarPa * cP;

        trace.Add(
            "AWC NDS Section 3.7.1 (Eq. 3.7-1)",
            "Column stability factor C_P and adjusted compression value F'_c",
            "F_cE = 0.822*E'_min / (l_e/d)^2; C_P = (1+F_cE/F_c*)/(2c) - sqrt(((1+F_cE/F_c*)/(2c))^2 - (F_cE/F_c*)/c)",
            $"l_e1/d_1 = {NdsFormat.Fmt(slend1, "F2")}, l_e2/d_2 = {NdsFormat.Fmt(slend2, "F2")}, c = {NdsFormat.Fmt(cFactor, "F2")}, F_c* = {NdsFormat.Fmt(Stress.FromPascals(fcStarPa).ToPsi(), "F1")} psi, F_cE = {(double.IsFinite(fceGovPa) ? NdsFormat.Fmt(Stress.FromPascals(fceGovPa).ToPsi(), "F1") + " psi" : "inf")}",
            $"C_P = {NdsFormat.Fmt(cP, "F4")}, F'_c = {NdsFormat.Fmt(Stress.FromPascals(fcPrimePa).ToPsi(), "F1")} psi",
            cP,
            exceedsColSlend ? "Column slenderness l_e/d exceeds NDS Section 3.7.1.4 maximum limit of 50." : null);

        trace.Add(
            "AWC NDS Table 4.3.1",
            "Adjusted tension and shear design values (F'_t, F'_v)",
            "F'_t = F_t*C_D*C_M*C_t*C_F*C_i; F'_v = F_v*C_D*C_M*C_t*C_i",
            $"F_t = {NdsFormat.Fmt(referenceValues.Ft.ToPsi(), "F1")} psi, F_v = {NdsFormat.Fmt(referenceValues.Fv.ToPsi(), "F1")} psi",
            $"F'_t = {NdsFormat.Fmt(Stress.FromPascals(ftPrimePa).ToPsi(), "F1")} psi, F'_v = {NdsFormat.Fmt(Stress.FromPascals(fvPrimePa).ToPsi(), "F1")} psi",
            fvPrimePa);

        return new NdsAdjustedValues(
            FbStar: Stress.FromPascals(fbStarPa),
            FbPrimeMajor: Stress.FromPascals(fbPrimeMajorPa),
            FbPrimeMinor: Stress.FromPascals(fbPrimeMinorPa),
            FtPrime: Stress.FromPascals(ftPrimePa),
            FvPrime: Stress.FromPascals(fvPrimePa),
            FcStar: Stress.FromPascals(fcStarPa),
            FcPrime: Stress.FromPascals(fcPrimePa),
            EPrime: Stress.FromPascals(ePrimePa),
            EMinPrime: Stress.FromPascals(eMinPrimePa),
            BeamStabilityFactorCl: cL,
            BeamSlendernessRatioRb: rb,
            CriticalBucklingBendingFbe: double.IsFinite(fbePa) ? Stress.FromPascals(fbePa) : Stress.FromPascals(double.PositiveInfinity),
            ColumnStabilityFactorCp: cP,
            ColumnSlendernessMajor: slend1,
            ColumnSlendernessMinor: slend2,
            GoverningColumnSlenderness: govSlend,
            CriticalBucklingCompressionFce1: double.IsFinite(fce1Pa) ? Stress.FromPascals(fce1Pa) : Stress.FromPascals(double.PositiveInfinity),
            CriticalBucklingCompressionFce2: double.IsFinite(fce2Pa) ? Stress.FromPascals(fce2Pa) : Stress.FromPascals(double.PositiveInfinity),
            GoverningFce: double.IsFinite(fceGovPa) ? Stress.FromPascals(fceGovPa) : Stress.FromPascals(double.PositiveInfinity),
            ExceedsBeamSlendernessLimit: exceedsRb,
            ExceedsColumnSlendernessLimit: exceedsColSlend,
            Trace: trace.Build());
    }
}
