using System.Globalization;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aisc360;

/// <summary>
/// Result of ANSI/AISC 360-22 Chapter E compression member checks (Sections E3, E4, and E7).
/// </summary>
public sealed record ChapterEResult(
    double SlendernessX,
    double SlendernessY,
    Stress ElasticBucklingStressX,
    Stress ElasticBucklingStressY,
    Stress ElasticTorsionalOrFlexuralTorsionalStress,
    Stress GoverningElasticBucklingStress,
    Stress CriticalBucklingStress,
    Area EffectiveArea,
    Force NominalStrength,
    Force AvailableStrength,
    string GoverningBucklingMode,
    double DemandCapacityRatio,
    CalculationTrace Trace);

/// <summary>
/// Evaluates ANSI/AISC 360-22 Chapter E compression member strength (flexural buckling E3,
/// torsional/flexural-torsional buckling E4, and effective area for slender elements E7).
/// </summary>
public static class Aisc360ChapterE
{
    /// <summary>
    /// Computes available compressive strength per ANSI/AISC 360-22 Sections E3, E4, and E7.
    /// </summary>
    public static ChapterEResult Evaluate(
        CrossSection section,
        Material material,
        Length memberLength,
        Force requiredCompressionMagnitude,
        ChapterBResult chapterB,
        Aisc360MemberParameters? parameters = null)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(chapterB);
        GeometryGuard.EnsureNonNegative(memberLength);

        Aisc360MemberParameters p = parameters ?? Aisc360MemberParameters.DefaultLrfd;
        p.Validate();

        (double ePa, double gPa, double fyPa, _) = Aisc360MaterialHelper.ExtractSteelProperties(material);
        double ag = section.Area.SquareMeters;
        double ix = section.InertiaZ.MetersToFourth; // Major axis (AISC x) = local Z
        double iy = section.InertiaY.MetersToFourth; // Minor axis (AISC y) = local Y
        double j = section.TorsionalConstant.MetersToFourth;
        double cw = ResolveWarpingConstant(section);

        double rx = Math.Sqrt(ix / ag);
        double ry = Math.Sqrt(iy / ag);

        double lcx = p.Kx * (p.Lx ?? memberLength).Meters;
        double lcy = p.Ky * (p.Ly ?? memberLength).Meters;
        double lcz = p.Kz * (p.Lz ?? memberLength).Meters;

        double klRx = lcx > 0.0 ? lcx / rx : 0.0;
        double klRy = lcy > 0.0 ? lcy / ry : 0.0;

        var trace = new CalculationTraceBuilder();

        // Section E3: Flexural Buckling Elastic Stress (Eq. E3-4)
        double feX = klRx > 0.0 ? (Math.PI * Math.PI * ePa) / (klRx * klRx) : double.PositiveInfinity;
        double feY = klRy > 0.0 ? (Math.PI * Math.PI * ePa) / (klRy * klRy) : double.PositiveInfinity;

        trace.Add(
            "AISC 360-22 Eq. E3-4",
            "Flexural Elastic Buckling Stresses (Major & Minor Axes)",
            "Fe = pi^2 * E / (Lc / r)^2",
            string.Format(
                CultureInfo.InvariantCulture,
                "Lcx/rx = {0:F2} -> Fex = {1:F2} ksi; Lcy/ry = {2:F2} -> Fey = {3:F2} ksi",
                klRx,
                FormatKsiOrInf(feX),
                klRy,
                FormatKsiOrInf(feY)),
            string.Format(CultureInfo.InvariantCulture, "Fe,flex = {0:F2} ksi", FormatKsiOrInf(Math.Min(feX, feY))),
            Math.Min(feX, feY));

        // Section E4: Torsional / Flexural-Torsional Elastic Buckling Stress
        (double feTorsional, string torsionalModeLabel) = ComputeTorsionalElasticBucklingStress(
            section, ePa, gPa, ag, ix, iy, j, cw, lcz, feX, feY, trace);

        // Determine governing elastic buckling stress Fe and mode
        double fe = feX;
        string mode = "Major-Axis Flexural Buckling (Section E3)";
        if (feY < fe)
        {
            fe = feY;
            mode = "Minor-Axis Flexural Buckling (Section E3)";
        }

        if (feTorsional < fe)
        {
            fe = feTorsional;
            mode = torsionalModeLabel;
        }

        // Critical buckling stress Fcr (Eq. E3-2 / E3-3)
        double fcrPa;
        if (double.IsPositiveInfinity(fe))
        {
            fcrPa = fyPa;
            trace.Add(
                "AISC 360-22 Section E3",
                "Critical Buckling Stress (Zero Unbraced Length)",
                "Fcr = Fy",
                string.Format(CultureInfo.InvariantCulture, "Lc = 0 -> Fcr = {0:F2} ksi", Stress.FromPascals(fyPa).ToKsi()),
                string.Format(CultureInfo.InvariantCulture, "Fcr = {0:F2} ksi", Stress.FromPascals(fcrPa).ToKsi()),
                fcrPa);
        }
        else
        {
            double fyOverFe = fyPa / fe;
            if (fyOverFe <= 2.25)
            {
                // Eq. E3-2: Inelastic buckling
                fcrPa = Math.Pow(0.658, fyOverFe) * fyPa;
                trace.Add(
                    "AISC 360-22 Eq. E3-2",
                    "Inelastic Critical Buckling Stress",
                    "Fcr = (0.658^(Fy / Fe)) * Fy  [Fy / Fe <= 2.25]",
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Fy/Fe = {0:F4} <= 2.25 -> (0.658^{0:F4}) * {1:F2} ksi",
                        fyOverFe,
                        Stress.FromPascals(fyPa).ToKsi()),
                    string.Format(CultureInfo.InvariantCulture, "Fcr = {0:F2} ksi ({1:F2} MPa)", Stress.FromPascals(fcrPa).ToKsi(), Stress.FromPascals(fcrPa).ToMegapascals()),
                    fcrPa,
                    mode);
            }
            else
            {
                // Eq. E3-3: Elastic buckling
                fcrPa = 0.877 * fe;
                trace.Add(
                    "AISC 360-22 Eq. E3-3",
                    "Elastic Critical Buckling Stress",
                    "Fcr = 0.877 * Fe  [Fy / Fe > 2.25]",
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Fy/Fe = {0:F4} > 2.25 -> 0.877 * {1:F2} ksi",
                        fyOverFe,
                        Stress.FromPascals(fe).ToKsi()),
                    string.Format(CultureInfo.InvariantCulture, "Fcr = {0:F2} ksi ({1:F2} MPa)", Stress.FromPascals(fcrPa).ToKsi(), Stress.FromPascals(fcrPa).ToMegapascals()),
                    fcrPa,
                    mode);
            }
        }

        // Section E7: Effective Area Ae for Slender Elements (AISC 360-22 Eq. E7-1 through E7-7)
        double ae = ag;
        if (chapterB.HasSlenderCompressionElement)
        {
            ae = ComputeEffectiveAreaE7(section, chapterB, ePa, fyPa, fcrPa, trace);
            mode += " + Slender-Element Local Buckling (Section E7)";
        }

        Force pn = Force.FromNewtons(fcrPa * ae);
        Force pc = Aisc360Factors.AvailableStrength(
            pn, Aisc360Factors.PhiCompression, Aisc360Factors.OmegaCompression, p.DesignMethod);

        double prMag = Math.Max(0.0, Math.Abs(requiredCompressionMagnitude.Newtons));
        double dcr = pc.Newtons > 0.0 ? prMag / pc.Newtons : double.PositiveInfinity;

        trace.Add(
            chapterB.HasSlenderCompressionElement ? "AISC 360-22 Eq. E7-1" : "AISC 360-22 Eq. E3-1",
            "Nominal & Available Compressive Strength",
            chapterB.HasSlenderCompressionElement ? "Pn = Fcr * Ae" : "Pn = Fcr * Ag",
            string.Format(
                CultureInfo.InvariantCulture,
                "{0:F2} ksi * {1:F3} in^2 = {2:F2} kips ({3})",
                Stress.FromPascals(fcrPa).ToKsi(),
                Area.FromSquareMeters(ae).ToSquareInches(),
                pn.ToKips(),
                Aisc360Factors.FactorLabel(Aisc360Factors.PhiCompression, Aisc360Factors.OmegaCompression, p.DesignMethod)),
            string.Format(CultureInfo.InvariantCulture, "Pc = {0:F2} kips ({1:F2} kN), DCR = {2:F4}", pc.ToKips(), pc.ToKilonewtons(), dcr),
            pc.Newtons,
            mode);

        return new ChapterEResult(
            klRx,
            klRy,
            Stress.FromPascals(feX),
            Stress.FromPascals(feY),
            Stress.FromPascals(feTorsional),
            Stress.FromPascals(fe),
            Stress.FromPascals(fcrPa),
            Area.FromSquareMeters(ae),
            pn,
            pc,
            mode,
            dcr,
            trace.Build());
    }

    private static (double Fe, string Label) ComputeTorsionalElasticBucklingStress(
        CrossSection section,
        double ePa,
        double gPa,
        double ag,
        double ix,
        double iy,
        double j,
        double cw,
        double lcz,
        double feX,
        double feY,
        CalculationTraceBuilder trace)
    {
        if (lcz <= 0.0 || section.ShapeType is CrossSectionShapeType.Pipe or CrossSectionShapeType.Tube or CrossSectionShapeType.Rectangular or CrossSectionShapeType.General)
        {
            // Closed tubular sections and solid rectangles are not governed by torsional buckling.
            return (double.PositiveInfinity, "Torsional Buckling N/A");
        }

        double warpingTerm = cw > 0.0 ? (Math.PI * Math.PI * ePa * cw) / (lcz * lcz) : 0.0;
        double stVenantTerm = gPa * j;

        if (section.ShapeType == CrossSectionShapeType.IShape)
        {
            // Doubly symmetric section: Eq. E4-2
            double fez = (warpingTerm + stVenantTerm) / (ix + iy);
            trace.Add(
                "AISC 360-22 Eq. E4-2",
                "Elastic Torsional Buckling Stress (Doubly Symmetric)",
                "Fez = [(pi^2 * E * Cw / Lcz^2) + G * J] / (Ix + Iy)",
                string.Format(CultureInfo.InvariantCulture, "Lcz = {0:F2} in, Fez = {1:F2} ksi", Length.FromMeters(lcz).ToInches(), Stress.FromPascals(fez).ToKsi()),
                string.Format(CultureInfo.InvariantCulture, "Fez = {0:F2} ksi", Stress.FromPascals(fez).ToKsi()),
                fez);
            return (fez, "Torsional Buckling (Section E4)");
        }

        if (section.ShapeType == CrossSectionShapeType.Tee && section.Dimensions is { Depth: not null, Width: not null, FlangeThickness: not null, WebThickness: not null } tDims)
        {
            // Singly symmetric about y-axis (AISC y): Eq. E4-3 with y0
            double d = tDims.Depth.Value.Meters;
            double bf = tDims.Width.Value.Meters;
            double tf = tDims.FlangeThickness.Value.Meters;
            double tw = tDims.WebThickness.Value.Meters;
            double hStem = d - tf;
            double yBar = ((bf * tf * (tf * 0.5)) + (hStem * tw * (tf + (hStem * 0.5)))) / ag;
            double y0 = yBar - (tf * 0.5); // Shear center at flange-web intersection (tf/2 from top)
            double r0Sq = (y0 * y0) + ((ix + iy) / ag);
            double hFactor = Math.Max(1e-6, 1.0 - ((y0 * y0) / r0Sq));
            double fez = (warpingTerm + stVenantTerm) / (ag * r0Sq);
            double feFt = ComputeSinglySymmetricFlexuralTorsionalFe(feY, fez, hFactor);

            trace.Add(
                "AISC 360-22 Eq. E4-3",
                "Flexural-Torsional Elastic Buckling Stress (Tee)",
                "Fe = [(Fey + Fez) / (2H)] * [1 - sqrt(1 - 4*Fey*Fez*H / (Fey + Fez)^2)]",
                string.Format(
                    CultureInfo.InvariantCulture,
                    "r0 = {0:F3} in, H = {1:F4}, Fez = {2:F2} ksi",
                    Length.FromMeters(Math.Sqrt(r0Sq)).ToInches(),
                    hFactor,
                    Stress.FromPascals(fez).ToKsi()),
                string.Format(CultureInfo.InvariantCulture, "Fe,ft = {0:F2} ksi", Stress.FromPascals(feFt).ToKsi()),
                feFt);
            return (feFt, "Flexural-Torsional Buckling (Section E4)");
        }

        if (section.ShapeType == CrossSectionShapeType.Channel && section.Dimensions is { Depth: not null, Width: not null, FlangeThickness: not null, WebThickness: not null } cDims)
        {
            // Singly symmetric about x-axis (major axis): Eq. E4-3 pairing Fe_x with Fe_z
            double d = cDims.Depth.Value.Meters;
            double bf = cDims.Width.Value.Meters;
            double tf = cDims.FlangeThickness.Value.Meters;
            double tw = cDims.WebThickness.Value.Meters;
            double aWeb = d * tw;
            double aFlange = (bf - tw) * tf;
            double xBar = ((aWeb * (tw * 0.5)) + (2.0 * aFlange * (tw + ((bf - tw) * 0.5)))) / ag;
            double bPrime = bf - (tw * 0.5);
            double h0 = d - tf;
            // Shear center eccentricity e_0 behind web centerline for channel:
            double e0 = (3.0 * bPrime * bPrime * tf) / ((6.0 * bPrime * tf) + (h0 * tw));
            double x0 = xBar - (tw * 0.5) + e0;
            double r0Sq = (x0 * x0) + ((ix + iy) / ag);
            double hFactor = Math.Max(1e-6, 1.0 - ((x0 * x0) / r0Sq));
            double fez = (warpingTerm + stVenantTerm) / (ag * r0Sq);
            double feFt = ComputeSinglySymmetricFlexuralTorsionalFe(feX, fez, hFactor);

            trace.Add(
                "AISC 360-22 Eq. E4-3",
                "Flexural-Torsional Elastic Buckling Stress (Channel)",
                "Fe = [(Fex + Fez) / (2H)] * [1 - sqrt(1 - 4*Fex*Fez*H / (Fex + Fez)^2)]",
                string.Format(
                    CultureInfo.InvariantCulture,
                    "r0 = {0:F3} in, H = {1:F4}, Fez = {2:F2} ksi",
                    Length.FromMeters(Math.Sqrt(r0Sq)).ToInches(),
                    hFactor,
                    Stress.FromPascals(fez).ToKsi()),
                string.Format(CultureInfo.InvariantCulture, "Fe,ft = {0:F2} ksi", Stress.FromPascals(feFt).ToKsi()),
                feFt);
            return (feFt, "Flexural-Torsional Buckling (Section E4)");
        }

        // Single angle or fallback doubly symmetric torsional formula
        double fezFallback = (warpingTerm + stVenantTerm) / (ix + iy);
        return (fezFallback, "Torsional Buckling (Section E4)");
    }

    private static double ComputeSinglySymmetricFlexuralTorsionalFe(double feAxis, double fez, double hFactor)
    {
        if (double.IsPositiveInfinity(feAxis))
        {
            return fez;
        }

        double sum = feAxis + fez;
        double disc = Math.Max(0.0, 1.0 - ((4.0 * feAxis * fez * hFactor) / (sum * sum)));
        return (sum / (2.0 * hFactor)) * (1.0 - Math.Sqrt(disc));
    }

    private static double ComputeEffectiveAreaE7(
        CrossSection section,
        ChapterBResult chapterB,
        double ePa,
        double fyPa,
        double fcrPa,
        CalculationTraceBuilder trace)
    {
        double ag = section.Area.SquareMeters;
        CrossSectionDimensions? dims = section.Dimensions;
        if (dims is null)
        {
            return ag;
        }

        if (section.ShapeType == CrossSectionShapeType.Pipe)
        {
            // Section E7.2: Round HSS
            double dOverT = chapterB.FlangeSlendernessRatio;
            double eOverFy = ePa / fyPa;
            if (dOverT <= 0.11 * eOverFy)
            {
                return ag;
            }

            double factor = Math.Min(1.0, ((0.038 * ePa) / (fyPa * dOverT)) + (2.0 / 3.0));
            double aePipe = Math.Max(0.0, factor * ag);
            trace.Add(
                "AISC 360-22 Eq. E7-6",
                "Effective Area for Slender Round HSS",
                "Ae = [0.038 * E / (Fy * (D/t)) + 2/3] * Ag",
                string.Format(CultureInfo.InvariantCulture, "D/t = {0:F2} -> Ae/Ag = {1:F4}", dOverT, factor),
                string.Format(CultureInfo.InvariantCulture, "Ae = {0:F3} in^2", Area.FromSquareMeters(aePipe).ToSquareInches()),
                aePipe);
            return aePipe;
        }

        double areaReduction = 0.0;

        if (section.ShapeType == CrossSectionShapeType.IShape && dims is { Width: not null, FlangeThickness: not null, WebThickness: not null })
        {
            double bf = dims.Width.Value.Meters;
            double tf = dims.FlangeThickness.Value.Meters;
            double tw = dims.WebThickness.Value.Meters;
            double h = chapterB.ClearWebDepthMeters;

            // 4 unstiffened flange half-elements (c1 = 0.22, c2 = 1.49)
            double bHalf = bf * 0.5;
            double beFlange = ComputeEffectiveWidthE7(bHalf, chapterB.FlangeSlendernessRatio, chapterB.FlangeCompressionLimitLr, 0.22, 1.49, fyPa, fcrPa);
            areaReduction += 4.0 * (bHalf - beFlange) * tf;

            // 1 stiffened web element (c1 = 0.18, c2 = 1.31)
            double beWeb = ComputeEffectiveWidthE7(h, chapterB.WebSlendernessRatio, chapterB.WebCompressionLimitLr, 0.18, 1.31, fyPa, fcrPa);
            areaReduction += (h - beWeb) * tw;
        }
        else if (section.ShapeType == CrossSectionShapeType.Channel && dims is { Width: not null, FlangeThickness: not null, WebThickness: not null })
        {
            double bf = dims.Width.Value.Meters;
            double tf = dims.FlangeThickness.Value.Meters;
            double tw = dims.WebThickness.Value.Meters;
            double h = chapterB.ClearWebDepthMeters;

            double beFlange = ComputeEffectiveWidthE7(bf, chapterB.FlangeSlendernessRatio, chapterB.FlangeCompressionLimitLr, 0.22, 1.49, fyPa, fcrPa);
            areaReduction += 2.0 * (bf - beFlange) * tf;

            double beWeb = ComputeEffectiveWidthE7(h, chapterB.WebSlendernessRatio, chapterB.WebCompressionLimitLr, 0.18, 1.31, fyPa, fcrPa);
            areaReduction += (h - beWeb) * tw;
        }
        else if (section.ShapeType == CrossSectionShapeType.Tube && dims is { Width: not null, Depth: not null, WallThickness: not null })
        {
            // Table E7.1 Case (b): Walls of square and rectangular HSS (c1 = 0.20, c2 = 1.38)
            double t = dims.WallThickness.Value.Meters;
            double bFlat = Math.Max(0.0, dims.Width.Value.Meters - (3.0 * t));
            double hFlat = Math.Max(0.0, dims.Depth.Value.Meters - (3.0 * t));

            double beB = ComputeEffectiveWidthE7(bFlat, chapterB.FlangeSlendernessRatio, chapterB.FlangeCompressionLimitLr, 0.20, 1.38, fyPa, fcrPa);
            double beH = ComputeEffectiveWidthE7(hFlat, chapterB.WebSlendernessRatio, chapterB.WebCompressionLimitLr, 0.20, 1.38, fyPa, fcrPa);
            areaReduction += (2.0 * (bFlat - beB) * t) + (2.0 * (hFlat - beH) * t);
        }
        else if (section.ShapeType == CrossSectionShapeType.Tee && dims is { Width: not null, Depth: not null, FlangeThickness: not null, WebThickness: not null })
        {
            double bHalf = dims.Width.Value.Meters * 0.5;
            double tf = dims.FlangeThickness.Value.Meters;
            double d = dims.Depth.Value.Meters;
            double tw = dims.WebThickness.Value.Meters;

            double beF = ComputeEffectiveWidthE7(bHalf, chapterB.FlangeSlendernessRatio, chapterB.FlangeCompressionLimitLr, 0.22, 1.49, fyPa, fcrPa);
            double beW = ComputeEffectiveWidthE7(d, chapterB.WebSlendernessRatio, chapterB.WebCompressionLimitLr, 0.22, 1.49, fyPa, fcrPa);
            areaReduction += (2.0 * (bHalf - beF) * tf) + ((d - beW) * tw);
        }
        else if (section.ShapeType == CrossSectionShapeType.Angle && dims is { Width: not null, Depth: not null, WallThickness: not null })
        {
            double t = dims.WallThickness.Value.Meters;
            double b1 = dims.Depth.Value.Meters;
            double b2 = dims.Width.Value.Meters;

            double be1 = ComputeEffectiveWidthE7(b1, b1 / t, chapterB.FlangeCompressionLimitLr, 0.22, 1.49, fyPa, fcrPa);
            double be2 = ComputeEffectiveWidthE7(b2, b2 / t, chapterB.FlangeCompressionLimitLr, 0.22, 1.49, fyPa, fcrPa);
            areaReduction += ((b1 - be1) + (b2 - be2)) * t;
        }

        double ae = Math.Max(0.0, ag - areaReduction);
        trace.Add(
            "AISC 360-22 Eq. E7-2 to E7-5",
            "Effective Area for Slender Compression Elements",
            "Ae = Ag - sum((b - be) * t)",
            string.Format(
                CultureInfo.InvariantCulture,
                "Ag = {0:F3} in^2, reduction = {1:F3} in^2",
                Area.FromSquareMeters(ag).ToSquareInches(),
                Area.FromSquareMeters(areaReduction).ToSquareInches()),
            string.Format(CultureInfo.InvariantCulture, "Ae = {0:F3} in^2 ({1:F1}% of Ag)", Area.FromSquareMeters(ae).ToSquareInches(), (ae / ag) * 100.0),
            ae);

        return ae;
    }

    private static double ComputeEffectiveWidthE7(
        double b,
        double lambda,
        double lambdaR,
        double c1,
        double c2,
        double fyPa,
        double fcrPa)
    {
        if (b <= 0.0 || lambda <= lambdaR * Math.Sqrt(fyPa / fcrPa))
        {
            return b; // Eq. E7-2
        }

        // Eq. E7-5 & E7-3
        double fel = Math.Pow(c2 * lambdaR / lambda, 2) * fyPa;
        double ratio = Math.Sqrt(fel / fcrPa);
        double be = b * (1.0 - (c1 * ratio)) * ratio;
        return Math.Clamp(be, 0.0, b);
    }

    internal static double ResolveWarpingConstant(CrossSection section)
    {
        if (section.WarpingConstantM6 > 0.0)
        {
            return section.WarpingConstantM6;
        }

        if (section.ShapeType == CrossSectionShapeType.IShape &&
            section.Dimensions is { Depth: not null, FlangeThickness: not null } dims)
        {
            double h0 = dims.Depth.Value.Meters - dims.FlangeThickness.Value.Meters;
            return section.InertiaY.MetersToFourth * h0 * h0 * 0.25;
        }

        if (section.ShapeType == CrossSectionShapeType.Channel &&
            section.Dimensions is { Depth: not null, Width: not null, FlangeThickness: not null, WebThickness: not null } cDims)
        {
            double h0 = cDims.Depth.Value.Meters - cDims.FlangeThickness.Value.Meters;
            double b = cDims.Width.Value.Meters - (cDims.WebThickness.Value.Meters * 0.5);
            double tf = cDims.FlangeThickness.Value.Meters;
            double tw = cDims.WebThickness.Value.Meters;
            return (tf * b * b * b * h0 * h0 / 12.0) * (((3.0 * b * tf) + (2.0 * h0 * tw)) / ((6.0 * b * tf) + (h0 * tw)));
        }

        return 0.0;
    }

    private static string FormatKsiOrInf(double pascals) =>
        double.IsPositiveInfinity(pascals)
            ? "inf"
            : Stress.FromPascals(pascals).ToKsi().ToString("F2", CultureInfo.InvariantCulture);
}
