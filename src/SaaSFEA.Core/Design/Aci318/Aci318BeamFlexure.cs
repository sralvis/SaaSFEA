using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aci318;

/// <summary>
/// Results of an ACI 318-19 reinforced concrete beam flexural strength check (Chapter 9 and Section 22.2).
/// </summary>
public sealed record Aci318BeamFlexureResult(
    Moment RequiredMoment,
    Moment NominalMoment,
    Moment DesignMoment,
    double Phi,
    double Beta1,
    Length NeutralAxisDepth,
    Length CompressionBlockDepth,
    double NetTensileStrain,
    Aci318SectionClassification Classification,
    Area MinimumSteelArea,
    bool MeetsMinimumSteel,
    double DemandCapacityRatio,
    bool IsPassing,
    CalculationTrace Trace);

/// <summary>
/// Evaluates ACI 318-19 flexural strength (<c>phi * M_n</c>) and minimum reinforcement limits for
/// singly reinforced, doubly reinforced, and T-section concrete beams.
/// </summary>
public static class Aci318BeamFlexure
{
    /// <summary>
    /// Evaluates flexural strength and demand-to-capacity ratio per ACI 318-19 Sections 9.6.1.2, 21.2.2, and 22.2.
    /// </summary>
    public static Aci318BeamFlexureResult Evaluate(
        Material concreteMaterial,
        Aci318BeamParameters parameters,
        Moment requiredMoment)
    {
        ArgumentNullException.ThrowIfNull(concreteMaterial);
        ArgumentNullException.ThrowIfNull(parameters);
        parameters.Validate();

        Stress fc = Aci318CodeParameters.ExtractConcreteStrength(concreteMaterial);
        double fcPa = fc.Pascals;
        double fcPsi = fc.ToPsi();
        double fyPa = parameters.SteelYieldStrength.Pascals;
        double fyPsi = parameters.SteelYieldStrength.ToPsi();
        double esPa = parameters.SteelElasticModulus.Pascals;
        double epsTy = fyPa / esPa;
        double beta1 = Aci318CodeParameters.ComputeBeta1(fc);

        double bw = parameters.WebWidth.Meters;
        double bf = (parameters.EffectiveFlangeWidth ?? parameters.WebWidth).Meters;
        double hf = parameters.FlangeThickness?.Meters ?? 0.0;
        bool isTBeam = bf > bw + 1e-12 && hf > 0.0;
        double d = parameters.EffectiveDepth.Meters;
        double dt = (parameters.ExtremeTensionDepth ?? parameters.EffectiveDepth).Meters;
        double areaAs = parameters.TensionSteelArea.SquareMeters;
        double areaAsPrime = parameters.CompressionSteelArea.SquareMeters;
        double dPrime = parameters.CompressionSteelDepth.Meters;
        double muNm = Math.Abs(GeometryGuard.EnsureFinite(requiredMoment.NewtonMeters, nameof(requiredMoment)));

        var trace = new CalculationTraceBuilder();
        trace.Add(
            "ACI 318-19 Table 22.2.2.4.3",
            "Stress block factor beta_1",
            "beta_1 = clamp(0.85 - 0.05*(f'c - 4000)/1000, 0.65, 0.85)",
            $"f'c = {Aci318Format.Fmt(fcPsi, "F0")} psi ({Aci318Format.Fmt(fc.ToMegapascals(), "F2")} MPa)",
            $"beta_1 = {Aci318Format.Fmt(beta1, "F4")}",
            beta1);

        // Minimum flexural reinforcement per ACI 318-19 Section 9.6.1.2 (psi / in)
        double bwIn = parameters.WebWidth.ToInches();
        double dIn = parameters.EffectiveDepth.ToInches();
        double asMin1In2 = (3.0 * Math.Sqrt(fcPsi) / fyPsi) * bwIn * dIn;
        double asMin2In2 = (200.0 / fyPsi) * bwIn * dIn;
        Area asMin = Area.FromSquareInches(Math.Max(asMin1In2, asMin2In2));
        bool meetsAsMin = areaAs + 1e-12 >= asMin.SquareMeters;

        trace.Add(
            "ACI 318-19 Section 9.6.1.2",
            "Minimum flexural reinforcement",
            "A_s,min = max(3*sqrt(f'c)/f_y, 200/f_y) * b_w * d",
            $"max({Aci318Format.Fmt(asMin1In2, "F3")}, {Aci318Format.Fmt(asMin2In2, "F3")}) in^2; A_s = {Aci318Format.Fmt(parameters.TensionSteelArea.ToSquareInches(), "F3")} in^2",
            $"A_s,min = {Aci318Format.Fmt(asMin.ToSquareInches(), "F3")} in^2 ({(meetsAsMin ? "OK" : "NG")})",
            asMin.SquareMeters);

        double c;
        double a;
        double mnNm;

        if (areaAs <= 0.0)
        {
            c = 0.0;
            a = 0.0;
            mnNm = 0.0;
        }
        else if (areaAsPrime <= 0.0 && !isTBeam)
        {
            // Closed-form singly reinforced rectangular beam (first check if tension steel yields)
            double aTrial = (areaAs * fyPa) / (0.85 * fcPa * bf);
            double cTrial = aTrial / beta1;
            double epsSTrial = Aci318CodeParameters.UltimateConcreteStrain * ((d - cTrial) / cTrial);

            if (epsSTrial >= epsTy && aTrial <= parameters.OverallDepth.Meters)
            {
                a = aTrial;
                c = cTrial;
                mnNm = areaAs * fyPa * (d - (0.5 * a));
            }
            else
            {
                (c, a, mnNm) = SolveEquilibriumBisection(
                    fcPa, fyPa, esPa, beta1, bw, bf, hf, isTBeam,
                    parameters.OverallDepth.Meters, d, areaAs, areaAsPrime, dPrime,
                    parameters.DeductDisplacedConcreteInCompressionSteel);
            }
        }
        else
        {
            (c, a, mnNm) = SolveEquilibriumBisection(
                fcPa, fyPa, esPa, beta1, bw, bf, hf, isTBeam,
                parameters.OverallDepth.Meters, d, areaAs, areaAsPrime, dPrime,
                parameters.DeductDisplacedConcreteInCompressionSteel);
        }

        double epsT = c > 1e-12
            ? Aci318CodeParameters.UltimateConcreteStrain * ((dt - c) / c)
            : 0.0;
        (double phi, Aci318SectionClassification classification) =
            Aci318CodeParameters.ComputePhi(epsT, epsTy, Aci318ConfinementType.Tied);

        Moment nominalMoment = Moment.FromNewtonMeters(Math.Max(0.0, mnNm));
        Moment designMoment = nominalMoment * phi;

        trace.Add(
            "ACI 318-19 Section 22.2.2",
            "Neutral axis and compression block depth",
            "C_c + C_s = T_s; a = beta_1 * c",
            $"c = {Aci318Format.Fmt(Length.FromMeters(c).ToInches(), "F3")} in, beta_1 = {Aci318Format.Fmt(beta1, "F4")}",
            $"a = {Aci318Format.Fmt(Length.FromMeters(a).ToInches(), "F3")} in ({Aci318Format.Fmt(a * 1000.0, "F2")} mm)",
            a);

        trace.Add(
            "ACI 318-19 Table 21.2.2",
            "Net tensile strain and strength reduction factor phi",
            "epsilon_t = 0.003 * (d_t - c) / c",
            $"d_t = {Aci318Format.Fmt(Length.FromMeters(dt).ToInches(), "F3")} in, c = {Aci318Format.Fmt(Length.FromMeters(c).ToInches(), "F3")} in, epsilon_ty = {Aci318Format.Fmt(epsTy, "F5")}",
            $"epsilon_t = {Aci318Format.Fmt(epsT, "F5")} -> {classification}, phi = {Aci318Format.Fmt(phi, "F4")}",
            phi);

        double dcr = designMoment.NewtonMeters > 0.0
            ? muNm / designMoment.NewtonMeters
            : (muNm > 0.0 ? double.PositiveInfinity : 0.0);

        trace.Add(
            "ACI 318-19 Section 22.2",
            "Nominal and design flexural strength",
            "phi * M_n >= M_u",
            $"M_n = {Aci318Format.Fmt(nominalMoment.ToKipFeet(), "F2")} kip-ft, phi = {Aci318Format.Fmt(phi, "F3")}, M_u = {Aci318Format.Fmt(Moment.FromNewtonMeters(muNm).ToKipFeet(), "F2")} kip-ft",
            $"phi*M_n = {Aci318Format.Fmt(designMoment.ToKipFeet(), "F2")} kip-ft ({Aci318Format.Fmt(designMoment.ToKilonewtonMeters(), "F2")} kN-m), DCR = {Aci318Format.Fmt(dcr, "F3")}",
            designMoment.NewtonMeters);

        return new Aci318BeamFlexureResult(
            RequiredMoment: Moment.FromNewtonMeters(muNm),
            NominalMoment: nominalMoment,
            DesignMoment: designMoment,
            Phi: phi,
            Beta1: beta1,
            NeutralAxisDepth: Length.FromMeters(c),
            CompressionBlockDepth: Length.FromMeters(a),
            NetTensileStrain: epsT,
            Classification: classification,
            MinimumSteelArea: asMin,
            MeetsMinimumSteel: meetsAsMin,
            DemandCapacityRatio: dcr,
            IsPassing: dcr <= 1.0,
            Trace: trace.Build());
    }

    private static (double C, double A, double MnNm) SolveEquilibriumBisection(
        double fcPa,
        double fyPa,
        double esPa,
        double beta1,
        double bw,
        double bf,
        double hf,
        bool isTBeam,
        double h,
        double d,
        double areaAs,
        double areaAsPrime,
        double dPrime,
        bool deductDisplacedConcrete)
    {
        double Residual(double cTrial)
        {
            double aTrial = Math.Min(beta1 * cTrial, h);
            double cc;
            if (isTBeam && aTrial > hf)
            {
                cc = 0.85 * fcPa * ((bf * hf) + (bw * (aTrial - hf)));
            }
            else
            {
                cc = 0.85 * fcPa * bf * aTrial;
            }

            double cs = 0.0;
            if (areaAsPrime > 0.0)
            {
                double epsPrime = Aci318CodeParameters.UltimateConcreteStrain * ((cTrial - dPrime) / cTrial);
                double fsPrime = Math.Clamp(esPa * epsPrime, -fyPa, fyPa);
                double concreteDeduct = (deductDisplacedConcrete && dPrime < aTrial) ? 0.85 * fcPa : 0.0;
                cs = areaAsPrime * (fsPrime - concreteDeduct);
            }

            double epsS = Aci318CodeParameters.UltimateConcreteStrain * ((d - cTrial) / cTrial);
            double fs = Math.Clamp(esPa * epsS, -fyPa, fyPa);
            double ts = areaAs * fs;

            return cc + cs - ts;
        }

        double lo = 1e-9;
        double hi = h;
        for (int iter = 0; iter < 100; iter++)
        {
            double mid = 0.5 * (lo + hi);
            double r = Residual(mid);
            if (Math.Abs(r) < 1e-6 || (hi - lo) < 1e-12)
            {
                lo = hi = mid;
                break;
            }

            if (r > 0.0)
            {
                hi = mid;
            }
            else
            {
                lo = mid;
            }
        }

        double c = 0.5 * (lo + hi);
        double a = Math.Min(beta1 * c, h);

        // Compute moment about tension steel centroid (d)
        double mn;
        if (isTBeam && a > hf)
        {
            double cf = 0.85 * fcPa * (bf - bw) * hf;
            double cw = 0.85 * fcPa * bw * a;
            mn = (cf * (d - (0.5 * hf))) + (cw * (d - (0.5 * a)));
        }
        else
        {
            double cc = 0.85 * fcPa * bf * a;
            mn = cc * (d - (0.5 * a));
        }

        if (areaAsPrime > 0.0)
        {
            double epsPrime = Aci318CodeParameters.UltimateConcreteStrain * ((c - dPrime) / c);
            double fsPrime = Math.Clamp(esPa * epsPrime, -fyPa, fyPa);
            double concreteDeduct = (deductDisplacedConcrete && dPrime < a) ? 0.85 * fcPa : 0.0;
            double cs = areaAsPrime * (fsPrime - concreteDeduct);
            mn += cs * (d - dPrime);
        }

        return (c, a, mn);
    }
}
