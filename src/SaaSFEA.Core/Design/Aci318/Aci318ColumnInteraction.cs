using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aci318;

/// <summary>
/// Represents a single point on an ACI 318-19 column P-M interaction diagram.
/// </summary>
public sealed record Aci318InteractionPoint(
    string Label,
    Length? NeutralAxisDepth,
    double NetTensileStrain,
    double Phi,
    Aci318SectionClassification Classification,
    Force NominalAxial,
    Moment NominalMoment,
    Force DesignAxial,
    Moment DesignMoment);

/// <summary>
/// Results of an ACI 318-19 reinforced concrete column P-M interaction check (Chapter 10 and Section 22.4).
/// </summary>
public sealed record Aci318ColumnResult(
    Aci318ColumnDemands Demands,
    double Beta1,
    Force PureCompressionNominal,
    Force MaxNominalAxialStrength,
    Force MaxDesignAxialStrength,
    Force PureTensionDesignStrength,
    Aci318InteractionPoint BalancedPoint,
    Aci318InteractionPoint PureBendingPoint,
    IReadOnlyList<Aci318InteractionPoint> InteractionDiagram,
    Force DesignAxialAtEccentricity,
    Moment DesignMomentAtEccentricity,
    double DemandCapacityRatio,
    bool IsPassing,
    CalculationTrace Trace);

/// <summary>
/// Generates ACI 318-19 strain-compatibility P-M interaction diagrams and evaluates factored
/// axial-flexural column demands per Sections 21.2.2, 22.2, and 22.4.
/// </summary>
public static class Aci318ColumnInteraction
{
    /// <summary>
    /// Evaluates a rectangular reinforced concrete column under combined axial force and uniaxial bending
    /// per ACI 318-19 Chapter 22.
    /// </summary>
    public static Aci318ColumnResult Evaluate(
        Material concreteMaterial,
        Aci318ColumnParameters parameters,
        Aci318ColumnDemands demands)
    {
        ArgumentNullException.ThrowIfNull(concreteMaterial);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(demands);
        parameters.Validate();

        Stress fc = Aci318CodeParameters.ExtractConcreteStrength(concreteMaterial);
        double fcPa = fc.Pascals;
        double fyPa = parameters.SteelYieldStrength.Pascals;
        double esPa = parameters.SteelElasticModulus.Pascals;
        double epsTy = fyPa / esPa;
        double beta1 = Aci318CodeParameters.ComputeBeta1(fc);

        double b = parameters.Width.Meters;
        double h = parameters.Depth.Meters;
        double ag = b * h;
        double ast = 0.0;
        double dt = 0.0;

        foreach (Aci318ColumnReinforcementLayer layer in parameters.ReinforcementLayers)
        {
            ast += layer.SteelArea.SquareMeters;
            if (layer.DepthFromCompressionFace.Meters > dt)
            {
                dt = layer.DepthFromCompressionFace.Meters;
            }
        }

        // Plastic centroid measured from extreme compression face
        double concreteForceFull = 0.85 * fcPa * (ag - ast);
        double numeratorYpc = (0.85 * fcPa * ag * (0.5 * h));
        double denominatorYpc = 0.85 * fcPa * ag;
        foreach (Aci318ColumnReinforcementLayer layer in parameters.ReinforcementLayers)
        {
            double netSteelForce = layer.SteelArea.SquareMeters * (fyPa - (0.85 * fcPa));
            numeratorYpc += netSteelForce * layer.DepthFromCompressionFace.Meters;
            denominatorYpc += netSteelForce;
        }

        double ypc = numeratorYpc / denominatorYpc;

        // Pure axial compression P0 and Pn,max per ACI 318-19 Section 22.4.2.2 & Table 22.4.2.1
        double p0N = concreteForceFull + (fyPa * ast);
        double maxAxialFactor = parameters.ConfinementType == Aci318ConfinementType.Spiral
            ? Aci318CodeParameters.MaxAxialFactorSpiral
            : Aci318CodeParameters.MaxAxialFactorTied;
        double phiComp = parameters.ConfinementType == Aci318ConfinementType.Spiral
            ? Aci318CodeParameters.PhiCompressionSpiral
            : Aci318CodeParameters.PhiCompressionTied;

        double pnMaxN = maxAxialFactor * p0N;
        double phiPnMaxN = phiComp * pnMaxN;

        // Pure axial tension Pnt per ACI 318-19 Section 22.4.3.1
        double pntN = -fyPa * ast;
        double phiPntN = Aci318CodeParameters.PhiTensionControlled * pntN;

        // Key neutral axis depths
        double cBalanced = (Aci318CodeParameters.UltimateConcreteStrain / (Aci318CodeParameters.UltimateConcreteStrain + epsTy)) * dt;
        double cTensionControlled = (Aci318CodeParameters.UltimateConcreteStrain / (Aci318CodeParameters.UltimateConcreteStrain + epsTy + 0.003)) * dt;

        // Evaluate helper at neutral axis depth c
        Aci318InteractionPoint EvalAtC(string label, double c)
        {
            double a = Math.Min(beta1 * c, h);
            double cc = 0.85 * fcPa * a * b;
            double pn = cc;
            double mn = cc * (ypc - (0.5 * a));

            foreach (Aci318ColumnReinforcementLayer layer in parameters.ReinforcementLayers)
            {
                double di = layer.DepthFromCompressionFace.Meters;
                double asi = layer.SteelArea.SquareMeters;
                double epsi = Aci318CodeParameters.UltimateConcreteStrain * ((c - di) / c);
                double fsi = Math.Clamp(esPa * epsi, -fyPa, fyPa);
                double displacedConcrete = di < a ? 0.85 * fcPa : 0.0;
                double fBar = asi * (fsi - displacedConcrete);
                pn += fBar;
                mn += fBar * (ypc - di);
            }

            double epsT = Aci318CodeParameters.UltimateConcreteStrain * ((dt - c) / c);
            (double phi, Aci318SectionClassification cls) =
                Aci318CodeParameters.ComputePhi(epsT, epsTy, parameters.ConfinementType);

            double mnClamped = Math.Max(0.0, mn);
            double phiPn = Math.Min(phi * pn, phiPnMaxN);
            double phiMn = phi * mnClamped;

            return new Aci318InteractionPoint(
                Label: label,
                NeutralAxisDepth: Length.FromMeters(c),
                NetTensileStrain: epsT,
                Phi: phi,
                Classification: cls,
                NominalAxial: Force.FromNewtons(pn),
                NominalMoment: Moment.FromNewtonMeters(mnClamped),
                DesignAxial: Force.FromNewtons(phiPn),
                DesignMoment: Moment.FromNewtonMeters(phiMn));
        }

        // Solve for pure bending neutral axis (Pn = 0) via bisection
        double cPureBending = SolvePureBendingC(fcPa, fyPa, esPa, beta1, b, h, parameters.ReinforcementLayers);
        Aci318InteractionPoint balancedPoint = EvalAtC("Balanced", cBalanced);
        Aci318InteractionPoint pureBendingPoint = EvalAtC("Pure Bending", cPureBending);

        // Assemble ordered interaction curve from pure compression to pure tension
        var diagram = new List<Aci318InteractionPoint>();
        diagram.Add(new Aci318InteractionPoint(
            Label: "Pure Compression",
            NeutralAxisDepth: null,
            NetTensileStrain: -Aci318CodeParameters.UltimateConcreteStrain,
            Phi: phiComp,
            Classification: Aci318SectionClassification.CompressionControlled,
            NominalAxial: Force.FromNewtons(p0N),
            NominalMoment: Moment.Zero,
            DesignAxial: Force.FromNewtons(phiPnMaxN),
            DesignMoment: Moment.Zero));

        // Sample neutral axis depths from high c (near pure compression) down to small c (near pure tension)
        var cSamples = new SortedSet<double>(Comparer<double>.Create((x, y) => y.CompareTo(x)));
        double[] multipliers = [3.0, 2.0, 1.5, 1.25, 1.1, 1.0, 0.9, 0.8, 0.7, 0.6, 0.5, 0.4, 0.3, 0.25, 0.2, 0.15, 0.12, 0.10, 0.08, 0.06, 0.04, 0.025, 0.015];
        foreach (double m in multipliers)
        {
            cSamples.Add(m * h);
        }

        cSamples.Add(cBalanced);
        cSamples.Add(cTensionControlled);
        cSamples.Add(cPureBending);

        // Add intermediate transition points between cBalanced and cTensionControlled
        for (int k = 1; k <= 5; k++)
        {
            double frac = k / 6.0;
            cSamples.Add(cBalanced + (frac * (cTensionControlled - cBalanced)));
        }

        foreach (double cVal in cSamples)
        {
            if (cVal <= 1e-6)
            {
                continue;
            }

            string lbl = Math.Abs(cVal - cBalanced) < 1e-9 ? "Balanced"
                : Math.Abs(cVal - cTensionControlled) < 1e-9 ? "Tension-Controlled Limit"
                : Math.Abs(cVal - cPureBending) < 1e-9 ? "Pure Bending"
                : $"c = {Aci318Format.Fmt(Length.FromMeters(cVal).ToInches(), "F2")} in";

            diagram.Add(EvalAtC(lbl, cVal));
        }

        diagram.Add(new Aci318InteractionPoint(
            Label: "Pure Tension",
            NeutralAxisDepth: null,
            NetTensileStrain: double.PositiveInfinity,
            Phi: Aci318CodeParameters.PhiTensionControlled,
            Classification: Aci318SectionClassification.TensionControlled,
            NominalAxial: Force.FromNewtons(pntN),
            NominalMoment: Moment.Zero,
            DesignAxial: Force.FromNewtons(phiPntN),
            DesignMoment: Moment.Zero));

        // Compute radial demand-to-capacity ratio from origin (0, 0) through (|Mu|, Pu)
        double puN = GeometryGuard.EnsureFinite(demands.FactoredAxialForce.Newtons, nameof(demands.FactoredAxialForce));
        double muNm = Math.Abs(GeometryGuard.EnsureFinite(demands.FactoredMoment.NewtonMeters, nameof(demands.FactoredMoment)));

        (double dcr, double capPN, double capMNm) = ComputeRadialDcr(diagram, puN, muNm, phiPnMaxN, phiPntN);

        var trace = new CalculationTraceBuilder();
        trace.Add(
            "ACI 318-19 Table 22.4.2.1",
            "Pure axial compression and maximum design axial strength",
            "P_0 = 0.85*f'c*(A_g - A_st) + f_y*A_st; phi*P_n,max = phi_c * alpha * P_0",
            $"A_g = {Aci318Format.Fmt(Area.FromSquareMeters(ag).ToSquareInches(), "F2")} in^2, A_st = {Aci318Format.Fmt(Area.FromSquareMeters(ast).ToSquareInches(), "F2")} in^2, phi_c = {Aci318Format.Fmt(phiComp, "F2")}, alpha = {Aci318Format.Fmt(maxAxialFactor, "F2")}",
            $"P_0 = {Aci318Format.Fmt(Force.FromNewtons(p0N).ToKips(), "F2")} kips, phi*P_n,max = {Aci318Format.Fmt(Force.FromNewtons(phiPnMaxN).ToKips(), "F2")} kips",
            phiPnMaxN);

        trace.Add(
            "ACI 318-19 Section 22.2",
            "Balanced strain condition",
            "c_b = (0.003 / (0.003 + f_y/E_s)) * d_t",
            $"c_b = {Aci318Format.Fmt(Length.FromMeters(cBalanced).ToInches(), "F3")} in, P_nb = {Aci318Format.Fmt(balancedPoint.NominalAxial.ToKips(), "F2")} kips, M_nb = {Aci318Format.Fmt(balancedPoint.NominalMoment.ToKipFeet(), "F2")} kip-ft",
            $"phi*P_nb = {Aci318Format.Fmt(balancedPoint.DesignAxial.ToKips(), "F2")} kips, phi*M_nb = {Aci318Format.Fmt(balancedPoint.DesignMoment.ToKipFeet(), "F2")} kip-ft",
            balancedPoint.DesignMoment.NewtonMeters);

        trace.Add(
            "ACI 318-19 Section 22.2",
            "Pure bending point (P_n = 0)",
            "Sum(F_x) = 0 -> M_n0, phi*M_n0",
            $"c_0 = {Aci318Format.Fmt(Length.FromMeters(cPureBending).ToInches(), "F3")} in, phi = {Aci318Format.Fmt(pureBendingPoint.Phi, "F3")}",
            $"phi*M_n0 = {Aci318Format.Fmt(pureBendingPoint.DesignMoment.ToKipFeet(), "F2")} kip-ft",
            pureBendingPoint.DesignMoment.NewtonMeters);

        trace.Add(
            "ACI 318-19 Section 22.4",
            "Radial P-M interaction demand-to-capacity check",
            "DCR = |(M_u, P_u)| / |(phi*M_n, phi*P_n)| along constant eccentricity ray",
            $"P_u = {Aci318Format.Fmt(Force.FromNewtons(puN).ToKips(), "F2")} kips, M_u = {Aci318Format.Fmt(Moment.FromNewtonMeters(muNm).ToKipFeet(), "F2")} kip-ft -> Capacity: phi*P_n = {Aci318Format.Fmt(Force.FromNewtons(capPN).ToKips(), "F2")} kips, phi*M_n = {Aci318Format.Fmt(Moment.FromNewtonMeters(capMNm).ToKipFeet(), "F2")} kip-ft",
            $"DCR = {Aci318Format.Fmt(dcr, "F3")} ({(dcr <= 1.0 ? "OK" : "NG")})",
            dcr);

        return new Aci318ColumnResult(
            Demands: demands,
            Beta1: beta1,
            PureCompressionNominal: Force.FromNewtons(p0N),
            MaxNominalAxialStrength: Force.FromNewtons(pnMaxN),
            MaxDesignAxialStrength: Force.FromNewtons(phiPnMaxN),
            PureTensionDesignStrength: Force.FromNewtons(phiPntN),
            BalancedPoint: balancedPoint,
            PureBendingPoint: pureBendingPoint,
            InteractionDiagram: diagram,
            DesignAxialAtEccentricity: Force.FromNewtons(capPN),
            DesignMomentAtEccentricity: Moment.FromNewtonMeters(capMNm),
            DemandCapacityRatio: dcr,
            IsPassing: dcr <= 1.0,
            Trace: trace.Build());
    }

    private static double SolvePureBendingC(
        double fcPa,
        double fyPa,
        double esPa,
        double beta1,
        double b,
        double h,
        IReadOnlyList<Aci318ColumnReinforcementLayer> layers)
    {
        double AxialAtC(double c)
        {
            double a = Math.Min(beta1 * c, h);
            double pn = 0.85 * fcPa * a * b;
            foreach (Aci318ColumnReinforcementLayer layer in layers)
            {
                double di = layer.DepthFromCompressionFace.Meters;
                double epsi = Aci318CodeParameters.UltimateConcreteStrain * ((c - di) / c);
                double fsi = Math.Clamp(esPa * epsi, -fyPa, fyPa);
                double displaced = di < a ? 0.85 * fcPa : 0.0;
                pn += layer.SteelArea.SquareMeters * (fsi - displaced);
            }

            return pn;
        }

        double lo = 1e-6;
        double hi = h;
        for (int iter = 0; iter < 100; iter++)
        {
            double mid = 0.5 * (lo + hi);
            double p = AxialAtC(mid);
            if (Math.Abs(p) < 1e-3 || (hi - lo) < 1e-12)
            {
                return mid;
            }

            if (p > 0.0)
            {
                hi = mid;
            }
            else
            {
                lo = mid;
            }
        }

        return 0.5 * (lo + hi);
    }

    private static (double Dcr, double CapPN, double CapMNm) ComputeRadialDcr(
        IReadOnlyList<Aci318InteractionPoint> diagram,
        double puN,
        double muNm,
        double phiPnMaxN,
        double phiPntN)
    {
        if (Math.Abs(puN) <= 1e-9 && muNm <= 1e-9)
        {
            return (0.0, phiPnMaxN, 0.0);
        }

        // Pure axial compression or tension (Mu = 0)
        if (muNm <= 1e-9)
        {
            if (puN >= 0.0)
            {
                return (puN / phiPnMaxN, phiPnMaxN, 0.0);
            }

            return (Math.Abs(puN) / Math.Abs(phiPntN), phiPntN, 0.0);
        }

        // Ray from (0, 0) in direction (muNm, puN): R(t) = (t * muNm, t * puN), t > 0.
        // Capacity is at intersection t_cap; DCR = 1 / t_cap.
        // Normalize coordinates so M and P are O(1) for numerical robustness.
        double mScale = Math.Max(1.0, diagram.Max(p => p.DesignMoment.NewtonMeters));
        double pScale = Math.Max(1.0, Math.Abs(phiPnMaxN));
        double dx = muNm / mScale;
        double dy = puN / pScale;

        double bestT = 0.0;
        for (int i = 0; i < diagram.Count - 1; i++)
        {
            double x1 = diagram[i].DesignMoment.NewtonMeters / mScale;
            double y1 = diagram[i].DesignAxial.Newtons / pScale;
            double x2 = diagram[i + 1].DesignMoment.NewtonMeters / mScale;
            double y2 = diagram[i + 1].DesignAxial.Newtons / pScale;

            double sx = x2 - x1;
            double sy = y2 - y1;

            // Solve t * (dx, dy) = (x1, y1) + u * (sx, sy) for t >= 0 and u in [0, 1]
            double det = (dx * (-sy)) - (dy * (-sx)); // = dy * sx - dx * sy
            if (Math.Abs(det) < 1e-15)
            {
                continue;
            }

            double t = ((x1 * (-sy)) - (y1 * (-sx))) / det;
            double u = ((dx * y1) - (dy * x1)) / det;

            if (t > 0.0 && u >= -1e-9 && u <= 1.0 + 1e-9)
            {
                if (t > bestT)
                {
                    bestT = t;
                }
            }
        }

        if (bestT <= 1e-12)
        {
            return (double.PositiveInfinity, 0.0, 0.0);
        }

        double dcr = 1.0 / bestT;
        return (dcr, bestT * puN, bestT * muNm);
    }
}
