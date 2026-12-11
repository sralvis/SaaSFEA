using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.AisiS100;

/// <summary>
/// Aggregates the complete AISI S100 cold-formed steel basic strength check across
/// Chapters D (tension), E (compression), F (flexure), G (web shear), and H (combined actions).
/// </summary>
public sealed record AisiS100DesignResult(
    string SectionName,
    string MaterialName,
    AisiS100DesignMethod DesignMethod,
    Length MemberLength,
    AisiS100MemberDemands Demands,
    Force NominalTensionStrength,
    Force AvailableTensionStrength,
    Force NominalCompressionStrength,
    Force AvailableCompressionStrength,
    string CompressionLimitState,
    Moment NominalMajorMomentStrength,
    Moment AvailableMajorMomentStrength,
    string MajorFlexureLimitState,
    Moment NominalMinorMomentStrength,
    Moment AvailableMinorMomentStrength,
    Force NominalShearStrength,
    Force AvailableShearStrength,
    double AxialMomentInteractionRatio,
    double BendingShearInteractionRatio,
    double ShearDcr,
    double GoverningDcr,
    string GoverningLimitState,
    bool IsPassing,
    CalculationTrace FullTrace);

/// <summary>
/// Entry point for performing AISI S100-16/20 cold-formed steel basic strength checks (Chapters D, E, F, G, H)
/// with structured step-by-step calculation traces.
/// </summary>
public static class AisiS100MemberChecker
{
    /// <summary>
    /// Evaluates a cold-formed steel member against AISI S100 Chapters D, E, F, G, and H.
    /// </summary>
    public static AisiS100DesignResult Evaluate(
        CrossSection section,
        Material material,
        Length memberLength,
        AisiS100MemberDemands demands,
        AisiS100MemberParameters? parameters = null)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(demands);
        GeometryGuard.EnsureNonNegative(memberLength);

        AisiS100MemberParameters p = parameters ?? AisiS100MemberParameters.DefaultLrfd;
        p.Validate();

        (double ePa, double gPa, double fyPa, _) = Aisc360MaterialHelper.ExtractSteelProperties(material);
        var trace = new CalculationTraceBuilder();

        double ag = section.Area.SquareMeters;
        double ae = p.EffectiveAreaAe?.SquareMeters ?? ag;
        double szGross = section.SectionModulusZ.CubicMeters;
        double syGross = section.SectionModulusY.CubicMeters;
        double szEff = p.EffectiveMajorSectionModulus?.CubicMeters ?? szGross;
        double syEff = p.EffectiveMinorSectionModulus?.CubicMeters ?? syGross;

        // 1. Chapter D: Tension (Section D2 - Yielding of Gross Section)
        Force tn = Force.FromNewtons(ag * fyPa);
        Force ta = AisiS100Factors.AvailableStrength(tn, AisiS100Factors.PhiTension, AisiS100Factors.OmegaTension, p.DesignMethod);

        trace.Add(
            "AISI S100 Section D2",
            "Tension yielding strength",
            "T_n = A_g * F_y",
            $"A_g = {AisiS100Format.Fmt(section.Area.ToSquareInches(), "F3")} in^2, F_y = {AisiS100Format.Fmt(Stress.FromPascals(fyPa).ToKsi(), "F1")} ksi",
            $"T_n = {AisiS100Format.Fmt(tn.ToKips(), "F2")} kips, T_a = {AisiS100Format.Fmt(ta.ToKips(), "F2")} kips",
            ta.Newtons);

        // 2. Chapter E: Compression (Section E2 Global + DSM E3.2.1 Local + DSM E4.1 Distortional)
        double rx = Math.Sqrt(section.InertiaZ.MetersToFourth / ag);
        double ry = Math.Sqrt(section.InertiaY.MetersToFourth / ag);
        double lx = (p.UnbracedLengthX ?? memberLength).Meters;
        double ly = (p.UnbracedLengthY ?? memberLength).Meters;
        double klrx = rx > 1e-12 ? (p.EffectiveLengthFactorX * lx) / rx : 0.0;
        double klry = ry > 1e-12 ? (p.EffectiveLengthFactorY * ly) / ry : 0.0;
        double klrMax = Math.Max(klrx, klry);

        double fcreCompPa;
        if (p.ElasticGlobalBucklingLoadPcre.HasValue)
        {
            fcreCompPa = p.ElasticGlobalBucklingLoadPcre.Value.Newtons / ag;
        }
        else if (klrMax > 1e-12)
        {
            fcreCompPa = (Math.PI * Math.PI * ePa) / (klrMax * klrMax);
        }
        else
        {
            fcreCompPa = double.PositiveInfinity;
        }

        double lambdaC = double.IsFinite(fcreCompPa) ? Math.Sqrt(fyPa / fcreCompPa) : 0.0;
        double fnCompPa = lambdaC <= 1.5
            ? Math.Pow(0.658, lambdaC * lambdaC) * fyPa
            : (0.877 / (lambdaC * lambdaC)) * fyPa;

        double pyN = ag * fyPa;
        // If DSM local buckling is supplied, Pne uses Ag * Fn per Section E2; otherwise EWM uses Ae * Fn.
        bool useDsmComp = p.ElasticLocalBucklingLoadPcrl.HasValue || p.ElasticDistortionalBucklingLoadPcrd.HasValue;
        double pneN = (useDsmComp ? ag : ae) * fnCompPa;

        double pnN = pneN;
        string compLimitState = "AISI S100 Section E2 (Global Buckling)";

        trace.Add(
            "AISI S100 Section E2 (Eq. E2-2 / E2-3)",
            "Global compression buckling strength P_ne",
            "lambda_c = sqrt(F_y/F_cre); F_n = (0.658^(lambda_c^2))*F_y if lambda_c <= 1.5 else (0.877/lambda_c^2)*F_y",
            $"KL/r = {AisiS100Format.Fmt(klrMax, "F2")}, F_cre = {(double.IsFinite(fcreCompPa) ? AisiS100Format.Fmt(Stress.FromPascals(fcreCompPa).ToKsi(), "F2") + " ksi" : "inf")}, lambda_c = {AisiS100Format.Fmt(lambdaC, "F3")}",
            $"F_n = {AisiS100Format.Fmt(Stress.FromPascals(fnCompPa).ToKsi(), "F2")} ksi, P_ne = {AisiS100Format.Fmt(Force.FromNewtons(pneN).ToKips(), "F2")} kips",
            pneN);

        if (p.ElasticLocalBucklingLoadPcrl.HasValue)
        {
            double pcrlN = p.ElasticLocalBucklingLoadPcrl.Value.Newtons;
            double lambdaL = Math.Sqrt(pneN / pcrlN);
            double pnlN = lambdaL <= 0.776
                ? pneN
                : (1.0 - (0.15 * Math.Pow(pcrlN / pneN, 0.4))) * Math.Pow(pcrlN / pneN, 0.4) * pneN;

            trace.Add(
                "AISI S100 Section E3.2.1 (DSM Local Buckling)",
                "Local compression buckling strength P_nl",
                "lambda_l = sqrt(P_ne/P_crl); P_nl = [1 - 0.15*(P_crl/P_ne)^0.4]*(P_crl/P_ne)^0.4*P_ne for lambda_l > 0.776",
                $"P_crl = {AisiS100Format.Fmt(p.ElasticLocalBucklingLoadPcrl.Value.ToKips(), "F2")} kips, lambda_l = {AisiS100Format.Fmt(lambdaL, "F3")}",
                $"P_nl = {AisiS100Format.Fmt(Force.FromNewtons(pnlN).ToKips(), "F2")} kips",
                pnlN);

            if (pnlN < pnN)
            {
                pnN = pnlN;
                compLimitState = "AISI S100 Section E3.2.1 (DSM Local Compression Buckling)";
            }
        }

        if (p.ElasticDistortionalBucklingLoadPcrd.HasValue)
        {
            double pcrdN = p.ElasticDistortionalBucklingLoadPcrd.Value.Newtons;
            double lambdaD = Math.Sqrt(pyN / pcrdN);
            double pndN = lambdaD <= 0.561
                ? pyN
                : (1.0 - (0.25 * Math.Pow(pcrdN / pyN, 0.6))) * Math.Pow(pcrdN / pyN, 0.6) * pyN;

            trace.Add(
                "AISI S100 Section E4.1 (DSM Distortional Buckling)",
                "Distortional compression buckling strength P_nd",
                "lambda_d = sqrt(P_y/P_crd); P_nd = [1 - 0.25*(P_crd/P_y)^0.6]*(P_crd/P_y)^0.6*P_y for lambda_d > 0.561",
                $"P_crd = {AisiS100Format.Fmt(p.ElasticDistortionalBucklingLoadPcrd.Value.ToKips(), "F2")} kips, lambda_d = {AisiS100Format.Fmt(lambdaD, "F3")}",
                $"P_nd = {AisiS100Format.Fmt(Force.FromNewtons(pndN).ToKips(), "F2")} kips",
                pndN);

            if (pndN < pnN)
            {
                pnN = pndN;
                compLimitState = "AISI S100 Section E4.1 (DSM Distortional Compression Buckling)";
            }
        }

        Force pn = Force.FromNewtons(pnN);
        Force pa = AisiS100Factors.AvailableStrength(pn, AisiS100Factors.PhiCompression, AisiS100Factors.OmegaCompression, p.DesignMethod);

        // 3. Chapter F: Flexure (Section F2.1 Global LTB + DSM F3.2.1 Local + DSM F4.1 Distortional)
        double myMajorNm = szGross * fyPa;
        double lb = (p.UnbracedLengthLb ?? memberLength).Meters;
        double fcreFlexPa;
        if (p.ElasticGlobalBucklingMomentMcre.HasValue && szGross > 1e-12)
        {
            fcreFlexPa = p.ElasticGlobalBucklingMomentMcre.Value.NewtonMeters / szGross;
        }
        else if (lb > 1e-12 && szGross > 1e-12)
        {
            // Standard elastic LTB moment for doubly/singly symmetric sections
            double iy = section.InertiaY.MetersToFourth;
            double j = section.TorsionalConstant.MetersToFourth;
            double cw = section.WarpingConstantM6;
            double mcreNm = (p.BendingCoefficientCb * Math.PI / lb)
                * Math.Sqrt((ePa * iy * gPa * j) + (Math.Pow(Math.PI * ePa / lb, 2.0) * iy * cw));
            fcreFlexPa = mcreNm / szGross;
        }
        else
        {
            fcreFlexPa = double.PositiveInfinity;
        }

        double fnFlexPa;
        if (fcreFlexPa >= 2.78 * fyPa)
        {
            fnFlexPa = fyPa;
        }
        else if (fcreFlexPa > 0.56 * fyPa)
        {
            fnFlexPa = (10.0 / 9.0) * fyPa * (1.0 - ((10.0 * fyPa) / (36.0 * fcreFlexPa)));
        }
        else
        {
            fnFlexPa = fcreFlexPa;
        }

        bool useDsmFlex = p.ElasticLocalBucklingMomentMcrl.HasValue || p.ElasticDistortionalBucklingMomentMcrd.HasValue;
        double mneNm = Math.Min((useDsmFlex ? szGross : szEff) * fnFlexPa, myMajorNm);
        double mnMajorNm = mneNm;
        string majorFlexLimitState = fcreFlexPa >= 2.78 * fyPa
            ? "AISI S100 Section F2.1 (Flexural Yielding)"
            : "AISI S100 Section F2.1 (Lateral-Torsional Buckling)";

        trace.Add(
            "AISI S100 Section F2.1",
            "Global flexural strength M_ne",
            "F_n = F_y (F_cre >= 2.78*F_y), (10/9)*F_y*(1 - 10*F_y/(36*F_cre)) (0.56*F_y < F_cre < 2.78*F_y), else F_cre",
            $"F_cre = {(double.IsFinite(fcreFlexPa) ? AisiS100Format.Fmt(Stress.FromPascals(fcreFlexPa).ToKsi(), "F2") + " ksi" : "inf")}, F_n = {AisiS100Format.Fmt(Stress.FromPascals(fnFlexPa).ToKsi(), "F2")} ksi",
            $"M_ne = {AisiS100Format.Fmt(Moment.FromNewtonMeters(mneNm).ToKipFeet(), "F2")} kip-ft",
            mneNm);

        if (p.ElasticLocalBucklingMomentMcrl.HasValue)
        {
            double mcrlNm = p.ElasticLocalBucklingMomentMcrl.Value.NewtonMeters;
            double lambdaL = Math.Sqrt(mneNm / mcrlNm);
            double mnlNm = lambdaL <= 0.776
                ? mneNm
                : (1.0 - (0.15 * Math.Pow(mcrlNm / mneNm, 0.4))) * Math.Pow(mcrlNm / mneNm, 0.4) * mneNm;

            trace.Add(
                "AISI S100 Section F3.2.1 (DSM Local Buckling)",
                "Local flexural buckling strength M_nl",
                "lambda_l = sqrt(M_ne/M_crl); M_nl = [1 - 0.15*(M_crl/M_ne)^0.4]*(M_crl/M_ne)^0.4*M_ne for lambda_l > 0.776",
                $"M_crl = {AisiS100Format.Fmt(p.ElasticLocalBucklingMomentMcrl.Value.ToKipFeet(), "F2")} kip-ft, lambda_l = {AisiS100Format.Fmt(lambdaL, "F3")}",
                $"M_nl = {AisiS100Format.Fmt(Moment.FromNewtonMeters(mnlNm).ToKipFeet(), "F2")} kip-ft",
                mnlNm);

            if (mnlNm < mnMajorNm)
            {
                mnMajorNm = mnlNm;
                majorFlexLimitState = "AISI S100 Section F3.2.1 (DSM Local Flexural Buckling)";
            }
        }

        if (p.ElasticDistortionalBucklingMomentMcrd.HasValue)
        {
            double mcrdNm = p.ElasticDistortionalBucklingMomentMcrd.Value.NewtonMeters;
            double lambdaD = Math.Sqrt(myMajorNm / mcrdNm);
            double mndNm = lambdaD <= 0.673
                ? myMajorNm
                : (1.0 - (0.22 * Math.Pow(mcrdNm / myMajorNm, 0.5))) * Math.Pow(mcrdNm / myMajorNm, 0.5) * myMajorNm;

            trace.Add(
                "AISI S100 Section F4.1 (DSM Distortional Buckling)",
                "Distortional flexural buckling strength M_nd",
                "lambda_d = sqrt(M_y/M_crd); M_nd = [1 - 0.22*(M_crd/M_y)^0.5]*(M_crd/M_y)^0.5*M_y for lambda_d > 0.673",
                $"M_crd = {AisiS100Format.Fmt(p.ElasticDistortionalBucklingMomentMcrd.Value.ToKipFeet(), "F2")} kip-ft, lambda_d = {AisiS100Format.Fmt(lambdaD, "F3")}",
                $"M_nd = {AisiS100Format.Fmt(Moment.FromNewtonMeters(mndNm).ToKipFeet(), "F2")} kip-ft",
                mndNm);

            if (mndNm < mnMajorNm)
            {
                mnMajorNm = mndNm;
                majorFlexLimitState = "AISI S100 Section F4.1 (DSM Distortional Flexural Buckling)";
            }
        }

        Moment mnMajor = Moment.FromNewtonMeters(mnMajorNm);
        Moment maMajor = AisiS100Factors.AvailableStrength(mnMajor, AisiS100Factors.PhiFlexure, AisiS100Factors.OmegaFlexure, p.DesignMethod);

        Moment mnMinor = Moment.FromNewtonMeters(syEff * fyPa);
        Moment maMinor = AisiS100Factors.AvailableStrength(mnMinor, AisiS100Factors.PhiFlexure, AisiS100Factors.OmegaFlexure, p.DesignMethod);

        // 4. Chapter G: Shear Strength of Webs Without Holes (Section G2.1)
        double hWeb = p.WebFlatDepth?.Meters
            ?? section.Dimensions?.Depth?.Meters
            ?? Math.Sqrt(section.ShearAreaZ.SquareMeters);
        double tWeb = p.WebThickness?.Meters
            ?? section.Dimensions?.WebThickness?.Meters
            ?? (hWeb > 1e-12 ? section.ShearAreaZ.SquareMeters / hWeb : 0.0);

        double aw = hWeb * tWeb;
        double vyN = 0.6 * aw * fyPa;
        double hOverT = tWeb > 1e-12 ? hWeb / tWeb : 0.0;
        double fcrShearPa = hOverT > 1e-12
            ? (Math.PI * Math.PI * ePa * p.ShearBucklingCoefficientKv) / (12.0 * (1.0 - (p.PoissonsRatio * p.PoissonsRatio)) * hOverT * hOverT)
            : double.PositiveInfinity;
        double vcrN = aw * fcrShearPa;
        double lambdaV = (vcrN > 0.0 && double.IsFinite(vcrN)) ? Math.Sqrt(vyN / vcrN) : 0.0;

        double vnN;
        if (lambdaV <= 0.815)
        {
            vnN = vyN;
        }
        else if (lambdaV <= 1.227)
        {
            vnN = 0.815 * Math.Sqrt(vcrN * vyN);
        }
        else
        {
            vnN = vcrN;
        }

        Force vn = Force.FromNewtons(vnN);
        Force va = AisiS100Factors.AvailableStrength(vn, AisiS100Factors.PhiShear, AisiS100Factors.OmegaShear, p.DesignMethod);

        trace.Add(
            "AISI S100 Section G2.1",
            "Web shear strength without holes V_n",
            "V_y = 0.6*A_w*F_y; lambda_v = sqrt(V_y/V_cr); V_n = V_y (<=0.815), 0.815*sqrt(V_cr*V_y) (<=1.227), else V_cr",
            $"h/t = {AisiS100Format.Fmt(hOverT, "F2")}, k_v = {AisiS100Format.Fmt(p.ShearBucklingCoefficientKv, "F2")}, V_y = {AisiS100Format.Fmt(Force.FromNewtons(vyN).ToKips(), "F2")} kips, lambda_v = {AisiS100Format.Fmt(lambdaV, "F3")}",
            $"V_n = {AisiS100Format.Fmt(vn.ToKips(), "F2")} kips, V_a = {AisiS100Format.Fmt(va.ToKips(), "F2")} kips",
            va.Newtons);

        // 5. Chapter H: Combined Axial + Bending (Section H1) and Combined Bending + Shear (Section H2)
        double axialN = GeometryGuard.EnsureFinite(demands.AxialForce.Newtons, nameof(demands.AxialForce));
        double mxReq = Math.Abs(GeometryGuard.EnsureFinite(demands.MajorAxisMoment.NewtonMeters, nameof(demands.MajorAxisMoment)));
        double myReq = Math.Abs(GeometryGuard.EnsureFinite(demands.MinorAxisMoment.NewtonMeters, nameof(demands.MinorAxisMoment)));
        double vReq = Math.Abs(GeometryGuard.EnsureFinite(demands.MajorAxisShear.Newtons, nameof(demands.MajorAxisShear)));

        double axialRatio = axialN >= 0.0
            ? (ta.Newtons > 0.0 ? axialN / ta.Newtons : (axialN > 0.0 ? double.PositiveInfinity : 0.0))
            : (pa.Newtons > 0.0 ? (-axialN) / pa.Newtons : double.PositiveInfinity);
        double mxRatio = maMajor.NewtonMeters > 0.0 ? mxReq / maMajor.NewtonMeters : (mxReq > 0.0 ? double.PositiveInfinity : 0.0);
        double myRatio = maMinor.NewtonMeters > 0.0 ? myReq / maMinor.NewtonMeters : (myReq > 0.0 ? double.PositiveInfinity : 0.0);
        double vRatio = va.Newtons > 0.0 ? vReq / va.Newtons : (vReq > 0.0 ? double.PositiveInfinity : 0.0);

        double axialMomentInteraction = axialRatio + mxRatio + myRatio;
        double bendingShearInteraction = Math.Sqrt((mxRatio * mxRatio) + (vRatio * vRatio));

        trace.Add(
            "AISI S100 Section H1 & H2",
            "Combined axial-bending and bending-shear interaction",
            "H1: P_bar/P_a + M_x/M_ax + M_y/M_ay <= 1.0; H2: sqrt((M_x/M_ax)^2 + (V/V_a)^2) <= 1.0",
            $"Axial ratio = {AisiS100Format.Fmt(axialRatio, "F3")}, M_x ratio = {AisiS100Format.Fmt(mxRatio, "F3")}, M_y ratio = {AisiS100Format.Fmt(myRatio, "F3")}, V ratio = {AisiS100Format.Fmt(vRatio, "F3")}",
            $"H1 = {AisiS100Format.Fmt(axialMomentInteraction, "F3")}, H2 = {AisiS100Format.Fmt(bendingShearInteraction, "F3")}",
            Math.Max(axialMomentInteraction, bendingShearInteraction));

        double governingDcr = axialMomentInteraction;
        string governingLimitState = axialN < 0.0
            ? "AISI S100 Section H1.2 (Combined Compression and Bending)"
            : axialN > 0.0
                ? "AISI S100 Section H1.1 (Combined Tension and Bending)"
                : majorFlexLimitState;

        if (bendingShearInteraction > governingDcr)
        {
            governingDcr = bendingShearInteraction;
            governingLimitState = "AISI S100 Section H2 (Combined Bending and Shear)";
        }

        if (vRatio > governingDcr)
        {
            governingDcr = vRatio;
            governingLimitState = "AISI S100 Section G2 (Web Shear)";
        }

        return new AisiS100DesignResult(
            SectionName: section.Name,
            MaterialName: material.Name,
            DesignMethod: p.DesignMethod,
            MemberLength: memberLength,
            Demands: demands,
            NominalTensionStrength: tn,
            AvailableTensionStrength: ta,
            NominalCompressionStrength: pn,
            AvailableCompressionStrength: pa,
            CompressionLimitState: compLimitState,
            NominalMajorMomentStrength: mnMajor,
            AvailableMajorMomentStrength: maMajor,
            MajorFlexureLimitState: majorFlexLimitState,
            NominalMinorMomentStrength: mnMinor,
            AvailableMinorMomentStrength: maMinor,
            NominalShearStrength: vn,
            AvailableShearStrength: va,
            AxialMomentInteractionRatio: axialMomentInteraction,
            BendingShearInteractionRatio: bendingShearInteraction,
            ShearDcr: vRatio,
            GoverningDcr: governingDcr,
            GoverningLimitState: governingLimitState,
            IsPassing: governingDcr <= 1.0,
            FullTrace: trace.Build());
    }

    /// <summary>
    /// Evaluates a solved <see cref="FrameMember"/> against AISI S100.
    /// </summary>
    public static AisiS100DesignResult EvaluateMember(
        StructuralModel model,
        FrameMember member,
        MemberResult memberResult,
        AisiS100MemberParameters? parameters = null,
        string? loadCombinationId = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(memberResult);

        if (!model.CrossSections.TryGetValue(member.CrossSectionId, out CrossSection? section))
        {
            throw new KeyNotFoundException($"Cross-section '{member.CrossSectionId}' was not found in the model.");
        }

        if (!model.Materials.TryGetValue(member.MaterialId, out Material? material))
        {
            throw new KeyNotFoundException($"Material '{member.MaterialId}' was not found in the model.");
        }

        AisiS100MemberDemands demands = AisiS100MemberDemands.FromMemberResult(memberResult, loadCombinationId);
        return Evaluate(section, material, memberResult.Length, demands, parameters);
    }
}
