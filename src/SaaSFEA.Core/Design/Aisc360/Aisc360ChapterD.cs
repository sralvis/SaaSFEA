using System.Globalization;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aisc360;

/// <summary>
/// Result of ANSI/AISC 360-22 Chapter D axial tension checks (Sections D2 and D3).
/// </summary>
public sealed record ChapterDResult(
    Force NominalYieldingStrength,
    Force AvailableYieldingStrength,
    Force NominalRuptureStrength,
    Force AvailableRuptureStrength,
    Force AvailableStrength,
    string GoverningLimitState,
    double SlendernessRatio,
    bool ExceedsRecommendedSlenderness300,
    double DemandCapacityRatio,
    CalculationTrace Trace);

/// <summary>
/// Evaluates ANSI/AISC 360-22 Chapter D tension member strength (tensile yielding and tensile rupture).
/// </summary>
public static class Aisc360ChapterD
{
    /// <summary>
    /// Computes available tensile strength per AISC 360-22 Section D2 (Eq. D2-1 and D2-2) and D3 (Eq. D3-1).
    /// </summary>
    public static ChapterDResult Evaluate(
        CrossSection section,
        Material material,
        Length memberLength,
        Force requiredTension,
        Aisc360MemberParameters? parameters = null)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(material);
        GeometryGuard.EnsureNonNegative(memberLength);

        Aisc360MemberParameters p = parameters ?? Aisc360MemberParameters.DefaultLrfd;
        p.Validate();

        (_, _, double fyPa, double fuPa) = Aisc360MaterialHelper.ExtractSteelProperties(material);
        double agM2 = section.Area.SquareMeters;
        double anM2 = p.NetArea.HasValue ? Math.Min(p.NetArea.Value.SquareMeters, agM2) : agM2;
        double aeM2 = anM2 * p.ShearLagFactorU;

        var trace = new CalculationTraceBuilder();

        // Eq. D2-1: Tensile Yielding in the Gross Section
        Force pnYield = Force.FromNewtons(fyPa * agM2);
        Force pcYield = Aisc360Factors.AvailableStrength(
            pnYield, Aisc360Factors.PhiTensionYield, Aisc360Factors.OmegaTensionYield, p.DesignMethod);

        trace.Add(
            "AISC 360-22 Eq. D2-1",
            "Tensile Yielding in Gross Section",
            "Pn = Fy * Ag",
            string.Format(
                CultureInfo.InvariantCulture,
                "{0:F2} ksi * {1:F3} in^2 = {2:F2} kips ({3})",
                Stress.FromPascals(fyPa).ToKsi(),
                section.Area.ToSquareInches(),
                pnYield.ToKips(),
                Aisc360Factors.FactorLabel(Aisc360Factors.PhiTensionYield, Aisc360Factors.OmegaTensionYield, p.DesignMethod)),
            string.Format(CultureInfo.InvariantCulture, "Pc,y = {0:F2} kips ({1:F2} kN)", pcYield.ToKips(), pcYield.ToKilonewtons()),
            pcYield.Newtons);

        // Eq. D2-2 & D3-1: Tensile Rupture in the Net Section
        Force pnRupture = Force.FromNewtons(fuPa * aeM2);
        Force pcRupture = Aisc360Factors.AvailableStrength(
            pnRupture, Aisc360Factors.PhiTensionRupture, Aisc360Factors.OmegaTensionRupture, p.DesignMethod);

        trace.Add(
            "AISC 360-22 Eq. D2-2 & D3-1",
            "Tensile Rupture in Net Section",
            "Ae = An * U; Pn = Fu * Ae",
            string.Format(
                CultureInfo.InvariantCulture,
                "Ae = {0:F3} in^2 * {1:F3} = {2:F3} in^2; Pn = {3:F2} ksi * {2:F3} in^2 = {4:F2} kips ({5})",
                Area.FromSquareMeters(anM2).ToSquareInches(),
                p.ShearLagFactorU,
                Area.FromSquareMeters(aeM2).ToSquareInches(),
                Stress.FromPascals(fuPa).ToKsi(),
                pnRupture.ToKips(),
                Aisc360Factors.FactorLabel(Aisc360Factors.PhiTensionRupture, Aisc360Factors.OmegaTensionRupture, p.DesignMethod)),
            string.Format(CultureInfo.InvariantCulture, "Pc,u = {0:F2} kips ({1:F2} kN)", pcRupture.ToKips(), pcRupture.ToKilonewtons()),
            pcRupture.Newtons);

        bool yieldGoverns = pcYield.Newtons <= pcRupture.Newtons;
        Force pc = yieldGoverns ? pcYield : pcRupture;
        string governing = yieldGoverns
            ? "Tensile Yielding (Eq. D2-1)"
            : "Tensile Rupture (Eq. D2-2)";

        double rMin = Math.Sqrt(Math.Min(section.InertiaY.MetersToFourth, section.InertiaZ.MetersToFourth) / agM2);
        double slenderness = rMin > 0.0 ? memberLength.Meters / rMin : 0.0;
        bool exceeds300 = slenderness > 300.0;

        double prN = Math.Max(0.0, requiredTension.Newtons);
        double dcr = pc.Newtons > 0.0 ? prN / pc.Newtons : double.PositiveInfinity;

        trace.Add(
            "AISC 360-22 Section D1 & D2",
            "Governing Tensile Strength & Slenderness",
            "Pc = min(Pc,y, Pc,u); L/r <= 300 (advisory)",
            string.Format(
                CultureInfo.InvariantCulture,
                "Pr = {0:F2} kips, Pc = {1:F2} kips, L/r = {2:F1}",
                Force.FromNewtons(prN).ToKips(),
                pc.ToKips(),
                slenderness),
            string.Format(CultureInfo.InvariantCulture, "DCR = {0:F4} ({1})", dcr, governing),
            dcr,
            exceeds300 ? "Advisory: L/r exceeds 300 per Section D1 user note." : null);

        return new ChapterDResult(
            pnYield,
            pcYield,
            pnRupture,
            pcRupture,
            pc,
            governing,
            slenderness,
            exceeds300,
            dcr,
            trace.Build());
    }
}
