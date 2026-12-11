using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Nds;

/// <summary>
/// Aggregates the complete AWC NDS wood member check across flexure, shear, axial tension/compression,
/// and combined bending + axial interaction (NDS Section 3.9).
/// </summary>
public sealed record NdsDesignResult(
    string SectionName,
    NdsDesignMethod DesignMethod,
    Length Width,
    Length Depth,
    Length MemberLength,
    NdsMemberDemands Demands,
    NdsAdjustedValues AdjustedValues,
    Stress ActualTensionStress,
    Stress ActualCompressionStress,
    Stress ActualMajorBendingStress,
    Stress ActualMinorBendingStress,
    Stress ActualMajorShearStress,
    Stress ActualMinorShearStress,
    double AxialBendingInteractionRatio,
    string AxialBendingEquation,
    double MajorShearDcr,
    double MinorShearDcr,
    double GoverningDcr,
    string GoverningLimitState,
    bool IsPassing,
    CalculationTrace FullTrace);

/// <summary>
/// Entry point for performing AWC NDS wood member design checks (flexure, shear, axial, and combined bending/axial).
/// </summary>
public static class NdsMemberChecker
{
    /// <summary>
    /// Evaluates a rectangular wood member against AWC NDS bending, shear, axial, and Section 3.9 combined loading equations.
    /// </summary>
    public static NdsDesignResult Evaluate(
        Length width,
        Length depth,
        Length memberLength,
        NdsReferenceValues referenceValues,
        NdsMemberDemands demands,
        NdsMemberParameters? parameters = null,
        string sectionName = "Rectangular Wood")
    {
        GeometryGuard.EnsurePositive(width);
        GeometryGuard.EnsurePositive(depth);
        GeometryGuard.EnsureNonNegative(memberLength);
        ArgumentNullException.ThrowIfNull(referenceValues);
        ArgumentNullException.ThrowIfNull(demands);

        NdsMemberParameters p = parameters ?? new NdsMemberParameters();
        NdsAdjustedValues adj = NdsAdjustmentFactors.Compute(width, depth, memberLength, referenceValues, p);

        double b = width.Meters;
        double d = depth.Meters;
        double area = b * d;
        double s1 = b * d * d / 6.0; // Major-axis section modulus
        double s2 = d * b * b / 6.0; // Minor-axis section modulus

        double axialN = GeometryGuard.EnsureFinite(demands.AxialForce.Newtons, nameof(demands.AxialForce));
        double ftPa = axialN > 0.0 ? axialN / area : 0.0;
        double fcPa = axialN < 0.0 ? (-axialN) / area : 0.0;

        double m1Nm = Math.Abs(GeometryGuard.EnsureFinite(demands.MajorAxisMoment.NewtonMeters, nameof(demands.MajorAxisMoment)));
        double m2Nm = Math.Abs(GeometryGuard.EnsureFinite(demands.MinorAxisMoment.NewtonMeters, nameof(demands.MinorAxisMoment)));
        double fb1Pa = m1Nm / s1;
        double fb2Pa = m2Nm / s2;

        double v1N = Math.Abs(GeometryGuard.EnsureFinite(demands.MajorAxisShear.Newtons, nameof(demands.MajorAxisShear)));
        double v2N = Math.Abs(GeometryGuard.EnsureFinite(demands.MinorAxisShear.Newtons, nameof(demands.MinorAxisShear)));
        double fv1Pa = 1.5 * v1N / area; // NDS Eq. 3.4-2: f_v = 3V / (2bd)
        double fv2Pa = 1.5 * v2N / area;

        var trace = new CalculationTraceBuilder();
        trace.AddRange(adj.Trace);

        trace.Add(
            "AWC NDS Section 3.3 / 3.4 / 3.6 / 3.8",
            "Actual member stresses",
            "f_a = P/A; f_b1 = M_1/S_1; f_b2 = M_2/S_2; f_v = 3V/(2bd)",
            $"A = {NdsFormat.Fmt(Area.FromSquareMeters(area).ToSquareInches(), "F2")} in^2, S_1 = {NdsFormat.Fmt(SectionModulus.FromCubicMeters(s1).ToCubicInches(), "F2")} in^3, S_2 = {NdsFormat.Fmt(SectionModulus.FromCubicMeters(s2).ToCubicInches(), "F2")} in^3",
            $"f_t = {NdsFormat.Fmt(Stress.FromPascals(ftPa).ToPsi(), "F1")} psi, f_c = {NdsFormat.Fmt(Stress.FromPascals(fcPa).ToPsi(), "F1")} psi, f_b1 = {NdsFormat.Fmt(Stress.FromPascals(fb1Pa).ToPsi(), "F1")} psi, f_b2 = {NdsFormat.Fmt(Stress.FromPascals(fb2Pa).ToPsi(), "F1")} psi, f_v1 = {NdsFormat.Fmt(Stress.FromPascals(fv1Pa).ToPsi(), "F1")} psi",
            fb1Pa);

        // Combined bending and axial interaction per NDS Section 3.9
        double interactionRatio;
        string interactionEq;

        if (ftPa > 0.0)
        {
            // NDS Section 3.9.1: Combined Bending and Axial Tension
            // Eq. 3.9-1: f_t / F'_t + f_b1 / F_b* + f_b2 / F'_b2 <= 1.0
            double eq391 = (ftPa / adj.FtPrime.Pascals)
                + (fb1Pa / adj.FbStar.Pascals)
                + (fb2Pa / adj.FbPrimeMinor.Pascals);

            // Eq. 3.9-2: (f_b1 - f_t) / F_b** <= 1.0 (where F_b** = F_b* * C_L)
            double fbDoubleStarPa = adj.FbStar.Pascals * adj.BeamStabilityFactorCl;
            double eq392 = Math.Max(0.0, fb1Pa - ftPa) / fbDoubleStarPa;

            if (eq391 >= eq392)
            {
                interactionRatio = eq391;
                interactionEq = "AWC NDS Eq. 3.9-1 (Combined Tension and Bending)";
            }
            else
            {
                interactionRatio = eq392;
                interactionEq = "AWC NDS Eq. 3.9-2 (Bending Compression Edge with Axial Tension)";
            }

            trace.Add(
                "AWC NDS Section 3.9.1 (Eq. 3.9-1 & 3.9-2)",
                "Combined bending and axial tension check",
                "Eq. 3.9-1: f_t/F'_t + f_b1/F_b* + f_b2/F'_b2 <= 1.0; Eq. 3.9-2: (f_b1 - f_t)/F_b** <= 1.0",
                $"Eq. 3.9-1 = {NdsFormat.Fmt(eq391, "F4")}, Eq. 3.9-2 = {NdsFormat.Fmt(eq392, "F4")}",
                $"Governing interaction = {NdsFormat.Fmt(interactionRatio, "F4")} ({(interactionRatio <= 1.0 ? "OK" : "NG")})",
                interactionRatio);
        }
        else if (fcPa > 0.0)
        {
            // NDS Section 3.9.2: Combined Bending and Axial Compression (Eq. 3.9-3)
            double axialTerm = Math.Pow(fcPa / adj.FcPrime.Pascals, 2.0);
            double fce1 = adj.CriticalBucklingCompressionFce1.Pascals;
            double fce2 = adj.CriticalBucklingCompressionFce2.Pascals;
            double fbe = adj.CriticalBucklingBendingFbe.Pascals;

            double denom1 = double.IsFinite(fce1) ? 1.0 - (fcPa / fce1) : 1.0;
            double denom2 = (double.IsFinite(fce2) ? 1.0 - (fcPa / fce2) : 1.0)
                - (double.IsFinite(fbe) ? Math.Pow(fb1Pa / fbe, 2.0) : 0.0);

            bool unstable = (fb1Pa > 0.0 && denom1 <= 0.0) || (fb2Pa > 0.0 && denom2 <= 0.0)
                || (double.IsFinite(fce1) && fcPa >= fce1)
                || (double.IsFinite(fce2) && fcPa >= fce2);

            if (unstable)
            {
                interactionRatio = double.PositiveInfinity;
            }
            else
            {
                double bend1Term = fb1Pa > 0.0 ? fb1Pa / (adj.FbPrimeMajor.Pascals * denom1) : 0.0;
                double bend2Term = fb2Pa > 0.0 ? fb2Pa / (adj.FbPrimeMinor.Pascals * denom2) : 0.0;
                interactionRatio = axialTerm + bend1Term + bend2Term;
            }

            interactionEq = "AWC NDS Eq. 3.9-3 (Combined Compression and Bending)";

            trace.Add(
                "AWC NDS Section 3.9.2 (Eq. 3.9-3)",
                "Combined bending and axial compression check",
                "(f_c/F'_c)^2 + f_b1/(F'_b1*[1 - f_c/F_cE1]) + f_b2/(F'_b2*[1 - f_c/F_cE2 - (f_b1/F_bE)^2]) <= 1.0",
                $"(f_c/F'_c)^2 = {NdsFormat.Fmt(axialTerm, "F4")}, 1 - f_c/F_cE1 = {NdsFormat.Fmt(denom1, "F4")}, 1 - f_c/F_cE2 - (f_b1/F_bE)^2 = {NdsFormat.Fmt(denom2, "F4")}",
                $"Interaction = {NdsFormat.Fmt(interactionRatio, "F4")} ({(interactionRatio <= 1.0 ? "OK" : "NG")})",
                interactionRatio);
        }
        else
        {
            // Pure bending (uniaxial or biaxial)
            double b1 = fb1Pa / adj.FbPrimeMajor.Pascals;
            double b2 = fb2Pa / adj.FbPrimeMinor.Pascals;
            interactionRatio = b1 + b2;
            interactionEq = b2 > 0.0
                ? "AWC NDS Section 3.3 / 3.9 (Biaxial Bending)"
                : "AWC NDS Section 3.3 (Major-Axis Bending)";

            trace.Add(
                "AWC NDS Section 3.3",
                "Flexural stress check",
                "f_b1/F'_b1 + f_b2/F'_b2 <= 1.0",
                $"f_b1/F'_b1 = {NdsFormat.Fmt(b1, "F4")}, f_b2/F'_b2 = {NdsFormat.Fmt(b2, "F4")}",
                $"Flexure DCR = {NdsFormat.Fmt(interactionRatio, "F4")} ({(interactionRatio <= 1.0 ? "OK" : "NG")})",
                interactionRatio);
        }

        // Shear checks
        double shear1Dcr = fv1Pa / adj.FvPrime.Pascals;
        double shear2Dcr = fv2Pa / adj.FvPrime.Pascals;

        trace.Add(
            "AWC NDS Section 3.4 (Eq. 3.4-2)",
            "Horizontal shear stress check",
            "f_v = 3V / (2bd) <= F'_v",
            $"f_v1 = {NdsFormat.Fmt(Stress.FromPascals(fv1Pa).ToPsi(), "F1")} psi, f_v2 = {NdsFormat.Fmt(Stress.FromPascals(fv2Pa).ToPsi(), "F1")} psi, F'_v = {NdsFormat.Fmt(adj.FvPrime.ToPsi(), "F1")} psi",
            $"DCR_v1 = {NdsFormat.Fmt(shear1Dcr, "F4")}, DCR_v2 = {NdsFormat.Fmt(shear2Dcr, "F4")}",
            Math.Max(shear1Dcr, shear2Dcr));

        double governingDcr = interactionRatio;
        string governingLimitState = interactionEq;

        if (shear1Dcr > governingDcr)
        {
            governingDcr = shear1Dcr;
            governingLimitState = "AWC NDS Section 3.4 (Major-Axis Shear)";
        }

        if (shear2Dcr > governingDcr)
        {
            governingDcr = shear2Dcr;
            governingLimitState = "AWC NDS Section 3.4 (Minor-Axis Shear)";
        }

        bool isPassing = governingDcr <= 1.0
            && !(fb1Pa > 0.0 && adj.ExceedsBeamSlendernessLimit)
            && !(fcPa > 0.0 && adj.ExceedsColumnSlendernessLimit);

        return new NdsDesignResult(
            SectionName: sectionName,
            DesignMethod: p.DesignMethod,
            Width: width,
            Depth: depth,
            MemberLength: memberLength,
            Demands: demands,
            AdjustedValues: adj,
            ActualTensionStress: Stress.FromPascals(ftPa),
            ActualCompressionStress: Stress.FromPascals(fcPa),
            ActualMajorBendingStress: Stress.FromPascals(fb1Pa),
            ActualMinorBendingStress: Stress.FromPascals(fb2Pa),
            ActualMajorShearStress: Stress.FromPascals(fv1Pa),
            ActualMinorShearStress: Stress.FromPascals(fv2Pa),
            AxialBendingInteractionRatio: interactionRatio,
            AxialBendingEquation: interactionEq,
            MajorShearDcr: shear1Dcr,
            MinorShearDcr: shear2Dcr,
            GoverningDcr: governingDcr,
            GoverningLimitState: governingLimitState,
            IsPassing: isPassing,
            FullTrace: trace.Build());
    }

    /// <summary>
    /// Evaluates a solved <see cref="FrameMember"/> with a rectangular <see cref="CrossSection"/> against AWC NDS.
    /// </summary>
    public static NdsDesignResult EvaluateMember(
        StructuralModel model,
        FrameMember member,
        MemberResult memberResult,
        NdsReferenceValues referenceValues,
        NdsMemberParameters? parameters = null,
        string? loadCombinationId = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(memberResult);
        ArgumentNullException.ThrowIfNull(referenceValues);

        if (!model.CrossSections.TryGetValue(member.CrossSectionId, out CrossSection? section))
        {
            throw new KeyNotFoundException($"Cross-section '{member.CrossSectionId}' was not found in the model.");
        }

        if (section.Dimensions is null || !section.Dimensions.Width.HasValue || !section.Dimensions.Depth.HasValue)
        {
            throw new InvalidOperationException(
                $"Cross-section '{section.Name}' must define Width and Depth dimensions for AWC NDS wood design.");
        }

        NdsMemberDemands demands = NdsMemberDemands.FromMemberResult(memberResult, loadCombinationId);

        return Evaluate(
            section.Dimensions.Width.Value,
            section.Dimensions.Depth.Value,
            memberResult.Length,
            referenceValues,
            demands,
            parameters,
            section.Name);
    }
}
