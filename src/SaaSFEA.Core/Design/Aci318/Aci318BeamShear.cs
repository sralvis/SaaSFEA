using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aci318;

/// <summary>
/// Results of an ACI 318-19 one-way shear strength check (Section 22.5).
/// </summary>
public sealed record Aci318BeamShearResult(
    Force RequiredShear,
    Force ConcreteShearStrength,
    Force SteelShearStrength,
    Force NominalShearStrength,
    Force DesignShearStrength,
    Force MaxSteelShearStrength,
    double SizeEffectFactorLambdaS,
    bool MeetsMinimumShearReinforcement,
    bool ExceedsMaxShearLimit,
    double DemandCapacityRatio,
    bool IsPassing,
    CalculationTrace Trace);

/// <summary>
/// Evaluates ACI 318-19 one-way shear strength (<c>phi * V_n = phi * (V_c + V_s)</c>) per Section 22.5 and Table 22.5.5.1.
/// </summary>
public static class Aci318BeamShear
{
    /// <summary>
    /// Evaluates one-way beam shear strength per ACI 318-19 Table 22.5.5.1 and Section 22.5.10.5.
    /// </summary>
    public static Aci318BeamShearResult Evaluate(
        Material concreteMaterial,
        Aci318BeamParameters parameters,
        Force requiredShear,
        Force? factoredAxialForce = null)
    {
        ArgumentNullException.ThrowIfNull(concreteMaterial);
        ArgumentNullException.ThrowIfNull(parameters);
        parameters.Validate();

        Stress fc = Aci318CodeParameters.ExtractConcreteStrength(concreteMaterial);
        double fcPsi = fc.ToPsi();
        // ACI 318-19 Section 22.5.3.1 limits sqrt(f'c) <= 100 psi for general shear calculations
        double sqrtFcPsi = Math.Min(Math.Sqrt(fcPsi), 100.0);

        double bwIn = parameters.WebWidth.ToInches();
        double dIn = parameters.EffectiveDepth.ToInches();
        double hIn = parameters.OverallDepth.ToInches();
        double agIn2 = bwIn * hIn;
        double lambda = parameters.LightweightFactorLambda;

        double fytPsi = (parameters.StirrupYieldStrength ?? parameters.SteelYieldStrength).ToPsi();
        double avIn2 = parameters.StirrupArea.ToSquareInches();
        double sIn = parameters.StirrupSpacing.ToInches();

        double avOverS = (avIn2 > 0.0 && sIn > 0.0) ? avIn2 / sIn : 0.0;
        double avMinOverS = Math.Max(0.75 * sqrtFcPsi * bwIn / fytPsi, 50.0 * bwIn / fytPsi);
        bool meetsAvMin = avOverS + 1e-12 >= avMinOverS;

        // Size effect factor lambda_s per ACI 318-19 Section 22.5.5.1.3
        double lambdaS = Math.Min(Math.Sqrt(2.0 / (1.0 + (dIn / 10.0))), 1.0);

        // Axial load stress term Nu / (6 * Ag), capped at 0.05 * f'c in compression
        double nuLbs = (factoredAxialForce ?? Force.Zero).ToPounds();
        double axialTermPsi = Math.Min(nuLbs / (6.0 * agIn2), 0.05 * fcPsi);

        var trace = new CalculationTraceBuilder();
        trace.Add(
            "ACI 318-19 Table 9.6.3.4",
            "Minimum shear reinforcement check",
            "A_v,min/s = max(0.75*sqrt(f'c)*b_w/f_yt, 50*b_w/f_yt)",
            $"A_v/s = {Aci318Format.Fmt(avOverS, "F5")} in^2/in vs A_v,min/s = {Aci318Format.Fmt(avMinOverS, "F5")} in^2/in",
            meetsAvMin ? "A_v >= A_v,min (Use Table 22.5.5.1(a))" : "A_v < A_v,min (Use Table 22.5.5.1(c) with size effect)",
            avOverS);

        double vcStressPsi;
        string vcRef;
        string vcFormula;

        if (meetsAvMin)
        {
            vcRef = "ACI 318-19 Table 22.5.5.1(a)";
            vcFormula = "V_c = [2*lambda*sqrt(f'c) + N_u/(6*A_g)] * b_w * d <= 5*lambda*sqrt(f'c)*b_w*d";
            vcStressPsi = (2.0 * lambda * sqrtFcPsi) + axialTermPsi;
        }
        else
        {
            vcRef = "ACI 318-19 Table 22.5.5.1(c)";
            vcFormula = "V_c = [8*lambda_s*lambda*(rho_w)^(1/3)*sqrt(f'c) + N_u/(6*A_g)] * b_w * d <= 5*lambda*sqrt(f'c)*b_w*d";
            double rhoW = parameters.TensionSteelArea.ToSquareInches() / (bwIn * dIn);
            double baseTerm = rhoW > 0.0
                ? 8.0 * lambdaS * lambda * Math.Cbrt(rhoW) * sqrtFcPsi
                : 2.0 * lambdaS * lambda * sqrtFcPsi;
            vcStressPsi = baseTerm + axialTermPsi;
        }

        double vcMaxStressPsi = 5.0 * lambda * sqrtFcPsi;
        vcStressPsi = Math.Clamp(vcStressPsi, 0.0, vcMaxStressPsi);
        Force vc = Force.FromPounds(vcStressPsi * bwIn * dIn);

        trace.Add(
            vcRef,
            "Concrete shear strength V_c",
            vcFormula,
            $"sqrt(f'c) = {Aci318Format.Fmt(sqrtFcPsi, "F2")} psi, lambda = {Aci318Format.Fmt(lambda, "F2")}, lambda_s = {Aci318Format.Fmt(lambdaS, "F3")}, b_w = {Aci318Format.Fmt(bwIn, "F2")} in, d = {Aci318Format.Fmt(dIn, "F2")} in",
            $"V_c = {Aci318Format.Fmt(vc.ToKips(), "F2")} kips ({Aci318Format.Fmt(vc.ToKilonewtons(), "F2")} kN)",
            vc.Newtons);

        // Steel shear contribution V_s = A_v * f_yt * d / s (Section 22.5.10.5.3)
        Force vsMax = Force.FromPounds(8.0 * sqrtFcPsi * bwIn * dIn);
        double vsRawLbs = avOverS > 0.0 ? avOverS * fytPsi * dIn : 0.0;
        bool exceedsMaxShear = vsRawLbs > vsMax.ToPounds() + 1e-6;
        Force vs = Force.FromPounds(Math.Min(vsRawLbs, vsMax.ToPounds()));

        trace.Add(
            "ACI 318-19 Section 22.5.10.5.3",
            "Shear reinforcement strength V_s",
            "V_s = A_v * f_yt * d / s <= 8*sqrt(f'c)*b_w*d",
            $"A_v/s = {Aci318Format.Fmt(avOverS, "F5")} in^2/in, f_yt = {Aci318Format.Fmt(fytPsi / 1000.0, "F1")} ksi, d = {Aci318Format.Fmt(dIn, "F2")} in, V_s,max = {Aci318Format.Fmt(vsMax.ToKips(), "F2")} kips",
            $"V_s = {Aci318Format.Fmt(vs.ToKips(), "F2")} kips ({Aci318Format.Fmt(vs.ToKilonewtons(), "F2")} kN)",
            vs.Newtons);

        Force vn = vc + vs;
        Force phiVn = vn * Aci318CodeParameters.PhiShear;
        double vuN = Math.Abs(GeometryGuard.EnsureFinite(requiredShear.Newtons, nameof(requiredShear)));
        Force vu = Force.FromNewtons(vuN);

        if (vu.Newtons > (vc + vsMax).Newtons * Aci318CodeParameters.PhiShear + 1e-6)
        {
            exceedsMaxShear = true;
        }

        double dcr = phiVn.Newtons > 0.0
            ? vu.Newtons / phiVn.Newtons
            : (vu.Newtons > 0.0 ? double.PositiveInfinity : 0.0);

        trace.Add(
            "ACI 318-19 Section 22.5.1.1",
            "Design shear strength phi*V_n",
            "phi * V_n = 0.75 * (V_c + V_s) >= V_u",
            $"V_n = {Aci318Format.Fmt(vn.ToKips(), "F2")} kips, V_u = {Aci318Format.Fmt(vu.ToKips(), "F2")} kips",
            $"phi*V_n = {Aci318Format.Fmt(phiVn.ToKips(), "F2")} kips ({Aci318Format.Fmt(phiVn.ToKilonewtons(), "F2")} kN), DCR = {Aci318Format.Fmt(dcr, "F3")}",
            phiVn.Newtons,
            exceedsMaxShear ? "Section exceeds ACI 318-19 Section 22.5.1.2 maximum shear limit (V_s,max = 8*sqrt(f'c)*b_w*d)." : null);

        return new Aci318BeamShearResult(
            RequiredShear: vu,
            ConcreteShearStrength: vc,
            SteelShearStrength: vs,
            NominalShearStrength: vn,
            DesignShearStrength: phiVn,
            MaxSteelShearStrength: vsMax,
            SizeEffectFactorLambdaS: lambdaS,
            MeetsMinimumShearReinforcement: meetsAvMin,
            ExceedsMaxShearLimit: exceedsMaxShear,
            DemandCapacityRatio: dcr,
            IsPassing: dcr <= 1.0 && !exceedsMaxShear,
            Trace: trace.Build());
    }
}
