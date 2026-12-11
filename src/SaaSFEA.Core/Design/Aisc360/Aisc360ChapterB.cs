using System.Globalization;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aisc360;

/// <summary>
/// Result of ANSI/AISC 360-22 Chapter B (Section B4.1) width-to-thickness compactness and slenderness classification.
/// </summary>
public sealed record ChapterBResult(
    double FlangeSlendernessRatio,
    double FlangeCompressionLimitLr,
    CompressionSlendernessClass FlangeCompressionClass,
    double FlangeFlexuralLimitLp,
    double FlangeFlexuralLimitLr,
    FlexuralSlendernessClass FlangeFlexuralClass,
    double WebSlendernessRatio,
    double WebCompressionLimitLr,
    CompressionSlendernessClass WebCompressionClass,
    double WebFlexuralLimitLp,
    double WebFlexuralLimitLr,
    FlexuralSlendernessClass WebFlexuralClass,
    double ClearWebDepthMeters,
    CalculationTrace Trace)
{
    /// <summary>Gets whether the section has any slender element under uniform axial compression (Table B4.1a).</summary>
    public bool HasSlenderCompressionElement =>
        FlangeCompressionClass == CompressionSlendernessClass.Slender ||
        WebCompressionClass == CompressionSlendernessClass.Slender;

    /// <summary>Gets whether the section is fully compact for flexure (both flange and web compact per Table B4.1b).</summary>
    public bool IsFlexurallyCompact =>
        FlangeFlexuralClass == FlexuralSlendernessClass.Compact &&
        WebFlexuralClass == FlexuralSlendernessClass.Compact;
}

/// <summary>
/// Evaluates ANSI/AISC 360-22 Chapter B (Section B4.1, Tables B4.1a and B4.1b) local buckling classifications.
/// </summary>
public static class Aisc360ChapterB
{
    /// <summary>
    /// Classifies the compression elements of <paramref name="section"/> for axial compression (Table B4.1a)
    /// and flexure (Table B4.1b).
    /// </summary>
    public static ChapterBResult Evaluate(
        CrossSection section,
        Material material,
        Aisc360MemberParameters? parameters = null)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(material);

        Aisc360MemberParameters p = parameters ?? Aisc360MemberParameters.DefaultLrfd;
        (double ePa, _, double fyPa, _) = Aisc360MaterialHelper.ExtractSteelProperties(material);
        double sqrtEFy = Math.Sqrt(ePa / fyPa);
        double eOverFy = ePa / fyPa;

        var trace = new CalculationTraceBuilder();
        trace.Add(
            "AISC 360-22 Table B4.1",
            "Material Slenderness Factor",
            "sqrt(E / Fy)",
            string.Format(CultureInfo.InvariantCulture, "sqrt({0:F1} ksi / {1:F1} ksi)", Stress.FromPascals(ePa).ToKsi(), Stress.FromPascals(fyPa).ToKsi()),
            string.Format(CultureInfo.InvariantCulture, "{0:F4}", sqrtEFy),
            sqrtEFy);

        CrossSectionDimensions? dims = section.Dimensions;

        switch (section.ShapeType)
        {
            case CrossSectionShapeType.IShape:
            case CrossSectionShapeType.Channel:
                return EvaluateIOrChannel(section, dims, p, sqrtEFy, trace);

            case CrossSectionShapeType.Tube:
                return EvaluateRectangularHss(dims, sqrtEFy, trace);

            case CrossSectionShapeType.Pipe:
                return EvaluateRoundHss(dims, eOverFy, trace);

            case CrossSectionShapeType.Tee:
                return EvaluateTee(dims, p, sqrtEFy, trace);

            case CrossSectionShapeType.Angle:
                return EvaluateAngle(dims, sqrtEFy, trace);

            case CrossSectionShapeType.Rectangular:
            case CrossSectionShapeType.General:
            default:
                double dFallback = dims?.Depth?.Meters ?? 0.0;
                trace.Add(
                    "AISC 360-22 Section B4.1",
                    "Solid / General Section Classification",
                    "Compact / Nonslender by geometry",
                    section.ShapeType.ToString(),
                    "Compact (Flexure), Nonslender (Compression)");
                return new ChapterBResult(
                    FlangeSlendernessRatio: 0.0,
                    FlangeCompressionLimitLr: double.PositiveInfinity,
                    FlangeCompressionClass: CompressionSlendernessClass.Nonslender,
                    FlangeFlexuralLimitLp: double.PositiveInfinity,
                    FlangeFlexuralLimitLr: double.PositiveInfinity,
                    FlangeFlexuralClass: FlexuralSlendernessClass.Compact,
                    WebSlendernessRatio: 0.0,
                    WebCompressionLimitLr: double.PositiveInfinity,
                    WebCompressionClass: CompressionSlendernessClass.Nonslender,
                    WebFlexuralLimitLp: double.PositiveInfinity,
                    WebFlexuralLimitLr: double.PositiveInfinity,
                    WebFlexuralClass: FlexuralSlendernessClass.Compact,
                    ClearWebDepthMeters: dFallback,
                    Trace: trace.Build());
        }
    }

    private static ChapterBResult EvaluateIOrChannel(
        CrossSection section,
        CrossSectionDimensions? dims,
        Aisc360MemberParameters p,
        double sqrtEFy,
        CalculationTraceBuilder trace)
    {
        bool isChannel = section.ShapeType == CrossSectionShapeType.Channel;
        double d = RequireDim(dims?.Depth, "Depth", section.Name);
        double bf = RequireDim(dims?.Width, "Width (bf)", section.Name);
        double tf = RequireDim(dims?.FlangeThickness, "FlangeThickness (tf)", section.Name);
        double tw = RequireDim(dims?.WebThickness, "WebThickness (tw)", section.Name);

        double h = p.FilletDepthKdes.HasValue && (2.0 * p.FilletDepthKdes.Value.Meters < d)
            ? d - (2.0 * p.FilletDepthKdes.Value.Meters)
            : d - (2.0 * tf);

        double lambdaF = isChannel ? bf / tf : bf / (2.0 * tf);
        double lambdaW = h / tw;

        // Table B4.1a: Case 1 (rolled I/channel flange) & Case 5 (web)
        double lambdaRfComp = 0.56 * sqrtEFy;
        double lambdaRwComp = 1.49 * sqrtEFy;
        CompressionSlendernessClass flangeCompClass = lambdaF <= lambdaRfComp
            ? CompressionSlendernessClass.Nonslender
            : CompressionSlendernessClass.Slender;
        CompressionSlendernessClass webCompClass = lambdaW <= lambdaRwComp
            ? CompressionSlendernessClass.Nonslender
            : CompressionSlendernessClass.Slender;

        // Table B4.1b: Case 10 (rolled I/channel flange) & Case 15 (web)
        double lambdaPfFlex = 0.38 * sqrtEFy;
        double lambdaRfFlex = 1.00 * sqrtEFy;
        double lambdaPwFlex = 3.76 * sqrtEFy;
        double lambdaRwFlex = 5.70 * sqrtEFy;

        FlexuralSlendernessClass flangeFlexClass = ClassifyFlexure(lambdaF, lambdaPfFlex, lambdaRfFlex);
        FlexuralSlendernessClass webFlexClass = ClassifyFlexure(lambdaW, lambdaPwFlex, lambdaRwFlex);

        string flangeFormula = isChannel ? "lambda_f = b_f / t_f" : "lambda_f = b_f / (2 * t_f)";
        trace.Add(
            "AISC 360-22 Table B4.1a Case 1",
            "Flange Compression Slenderness",
            flangeFormula + "; lambda_r = 0.56 * sqrt(E / Fy)",
            string.Format(CultureInfo.InvariantCulture, "lambda_f = {0:F3}, lambda_r = {1:F3}", lambdaF, lambdaRfComp),
            flangeCompClass.ToString(),
            lambdaF);

        trace.Add(
            "AISC 360-22 Table B4.1a Case 5",
            "Web Compression Slenderness",
            "lambda_w = h / t_w; lambda_r = 1.49 * sqrt(E / Fy)",
            string.Format(CultureInfo.InvariantCulture, "lambda_w = {0:F3}, lambda_r = {1:F3}", lambdaW, lambdaRwComp),
            webCompClass.ToString(),
            lambdaW);

        trace.Add(
            "AISC 360-22 Table B4.1b Case 10",
            "Flange Flexural Compactness",
            "lambda_p = 0.38 * sqrt(E / Fy); lambda_r = 1.00 * sqrt(E / Fy)",
            string.Format(CultureInfo.InvariantCulture, "lambda_f = {0:F3}, lambda_p = {1:F3}, lambda_r = {2:F3}", lambdaF, lambdaPfFlex, lambdaRfFlex),
            flangeFlexClass.ToString(),
            lambdaF);

        trace.Add(
            "AISC 360-22 Table B4.1b Case 15",
            "Web Flexural Compactness",
            "lambda_p = 3.76 * sqrt(E / Fy); lambda_r = 5.70 * sqrt(E / Fy)",
            string.Format(CultureInfo.InvariantCulture, "lambda_w = {0:F3}, lambda_p = {1:F3}, lambda_r = {2:F3}", lambdaW, lambdaPwFlex, lambdaRwFlex),
            webFlexClass.ToString(),
            lambdaW);

        return new ChapterBResult(
            lambdaF, lambdaRfComp, flangeCompClass,
            lambdaPfFlex, lambdaRfFlex, flangeFlexClass,
            lambdaW, lambdaRwComp, webCompClass,
            lambdaPwFlex, lambdaRwFlex, webFlexClass,
            h,
            trace.Build());
    }

    private static ChapterBResult EvaluateRectangularHss(
        CrossSectionDimensions? dims,
        double sqrtEFy,
        CalculationTraceBuilder trace)
    {
        double hOuter = RequireDim(dims?.Depth, "Depth (H)", "HSS");
        double bOuter = RequireDim(dims?.Width, "Width (B)", "HSS");
        double t = RequireDim(dims?.WallThickness, "WallThickness (t)", "HSS");

        // Per Section B4.1b(d): flat width b = B - 3t, h = H - 3t when corner radius is not known.
        double bFlat = Math.Max(0.0, bOuter - (3.0 * t));
        double hFlat = Math.Max(0.0, hOuter - (3.0 * t));
        double lambdaF = bFlat / t;
        double lambdaW = hFlat / t;

        // Table B4.1a Case 6: walls of rectangular HSS
        double lambdaRComp = 1.40 * sqrtEFy;
        CompressionSlendernessClass flangeCompClass = lambdaF <= lambdaRComp
            ? CompressionSlendernessClass.Nonslender
            : CompressionSlendernessClass.Slender;
        CompressionSlendernessClass webCompClass = lambdaW <= lambdaRComp
            ? CompressionSlendernessClass.Nonslender
            : CompressionSlendernessClass.Slender;

        // Table B4.1b Case 17 (flange) & Case 19 (web)
        double lambdaPf = 1.12 * sqrtEFy;
        double lambdaRf = 1.40 * sqrtEFy;
        double lambdaPw = 2.42 * sqrtEFy;
        double lambdaRw = 5.70 * sqrtEFy;

        FlexuralSlendernessClass flangeFlexClass = ClassifyFlexure(lambdaF, lambdaPf, lambdaRf);
        FlexuralSlendernessClass webFlexClass = ClassifyFlexure(lambdaW, lambdaPw, lambdaRw);

        trace.Add(
            "AISC 360-22 Table B4.1a Case 6",
            "Rectangular HSS Wall Compression Slenderness",
            "b/t = (B - 3t)/t; h/t = (H - 3t)/t; lambda_r = 1.40 * sqrt(E / Fy)",
            string.Format(CultureInfo.InvariantCulture, "b/t = {0:F3}, h/t = {1:F3}, lambda_r = {2:F3}", lambdaF, lambdaW, lambdaRComp),
            $"Flange: {flangeCompClass}, Web: {webCompClass}",
            Math.Max(lambdaF, lambdaW));

        trace.Add(
            "AISC 360-22 Table B4.1b Cases 17 & 19",
            "Rectangular HSS Flexural Compactness",
            "Flange: lambda_p = 1.12*sqrt(E/Fy), lambda_r = 1.40*sqrt(E/Fy); Web: lambda_p = 2.42*sqrt(E/Fy), lambda_r = 5.70*sqrt(E/Fy)",
            string.Format(CultureInfo.InvariantCulture, "b/t = {0:F3} ({1}), h/t = {2:F3} ({3})", lambdaF, flangeFlexClass, lambdaW, webFlexClass),
            $"Flange: {flangeFlexClass}, Web: {webFlexClass}");

        return new ChapterBResult(
            lambdaF, lambdaRComp, flangeCompClass,
            lambdaPf, lambdaRf, flangeFlexClass,
            lambdaW, lambdaRComp, webCompClass,
            lambdaPw, lambdaRw, webFlexClass,
            hFlat,
            trace.Build());
    }

    private static ChapterBResult EvaluateRoundHss(
        CrossSectionDimensions? dims,
        double eOverFy,
        CalculationTraceBuilder trace)
    {
        double d = RequireDim(dims?.Depth ?? dims?.Width, "Diameter (D)", "Pipe/Round HSS");
        double t = RequireDim(dims?.WallThickness, "WallThickness (t)", "Pipe/Round HSS");
        double lambda = d / t;

        // Table B4.1a Case 9 & Table B4.1b Case 20
        double lambdaRComp = 0.11 * eOverFy;
        double lambdaPFlex = 0.07 * eOverFy;
        double lambdaRFlex = 0.31 * eOverFy;

        CompressionSlendernessClass compClass = lambda <= lambdaRComp
            ? CompressionSlendernessClass.Nonslender
            : CompressionSlendernessClass.Slender;
        FlexuralSlendernessClass flexClass = ClassifyFlexure(lambda, lambdaPFlex, lambdaRFlex);

        trace.Add(
            "AISC 360-22 Table B4.1a Case 9 & B4.1b Case 20",
            "Round HSS / Pipe Slenderness",
            "D/t; Comp: lambda_r = 0.11*(E/Fy); Flex: lambda_p = 0.07*(E/Fy), lambda_r = 0.31*(E/Fy)",
            string.Format(CultureInfo.InvariantCulture, "D/t = {0:F3}, lambda_r,c = {1:F3}, lambda_p,f = {2:F3}, lambda_r,f = {3:F3}", lambda, lambdaRComp, lambdaPFlex, lambdaRFlex),
            $"Compression: {compClass}, Flexure: {flexClass}",
            lambda);

        return new ChapterBResult(
            lambda, lambdaRComp, compClass,
            lambdaPFlex, lambdaRFlex, flexClass,
            lambda, lambdaRComp, compClass,
            lambdaPFlex, lambdaRFlex, flexClass,
            d - (2.0 * t),
            trace.Build());
    }

    private static ChapterBResult EvaluateTee(
        CrossSectionDimensions? dims,
        Aisc360MemberParameters p,
        double sqrtEFy,
        CalculationTraceBuilder trace)
    {
        double d = RequireDim(dims?.Depth, "Depth (d)", "Tee");
        double bf = RequireDim(dims?.Width, "Width (bf)", "Tee");
        double tf = RequireDim(dims?.FlangeThickness, "FlangeThickness (tf)", "Tee");
        double tw = RequireDim(dims?.WebThickness, "WebThickness (tw)", "Tee");

        double lambdaF = bf / (2.0 * tf);
        double lambdaW = d / tw;

        double lambdaRfComp = 0.56 * sqrtEFy;
        double lambdaRwComp = 0.75 * sqrtEFy;
        CompressionSlendernessClass flangeComp = lambdaF <= lambdaRfComp
            ? CompressionSlendernessClass.Nonslender
            : CompressionSlendernessClass.Slender;
        CompressionSlendernessClass stemComp = lambdaW <= lambdaRwComp
            ? CompressionSlendernessClass.Nonslender
            : CompressionSlendernessClass.Slender;

        double lambdaPf = 0.38 * sqrtEFy;
        double lambdaRf = 1.00 * sqrtEFy;
        double lambdaPw = 0.84 * sqrtEFy;
        double lambdaRw = 1.52 * sqrtEFy;
        FlexuralSlendernessClass flangeFlex = ClassifyFlexure(lambdaF, lambdaPf, lambdaRf);
        FlexuralSlendernessClass stemFlex = ClassifyFlexure(lambdaW, lambdaPw, lambdaRw);

        trace.Add(
            "AISC 360-22 Table B4.1a Cases 1 & 4",
            "Tee Compression Slenderness",
            "Flange: b_f/(2*t_f) <= 0.56*sqrt(E/Fy); Stem: d/t_w <= 0.75*sqrt(E/Fy)",
            string.Format(CultureInfo.InvariantCulture, "lambda_f = {0:F3} ({1}), lambda_w = {2:F3} ({3})", lambdaF, flangeComp, lambdaW, stemComp),
            $"Flange: {flangeComp}, Stem: {stemComp}");

        double hClear = p.FilletDepthKdes.HasValue && p.FilletDepthKdes.Value.Meters < d
            ? d - p.FilletDepthKdes.Value.Meters
            : d - tf;

        return new ChapterBResult(
            lambdaF, lambdaRfComp, flangeComp,
            lambdaPf, lambdaRf, flangeFlex,
            lambdaW, lambdaRwComp, stemComp,
            lambdaPw, lambdaRw, stemFlex,
            hClear,
            trace.Build());
    }

    private static ChapterBResult EvaluateAngle(
        CrossSectionDimensions? dims,
        double sqrtEFy,
        CalculationTraceBuilder trace)
    {
        double d = RequireDim(dims?.Depth, "VerticalLeg", "Angle");
        double b = RequireDim(dims?.Width, "HorizontalLeg", "Angle");
        double t = RequireDim(dims?.WallThickness, "WallThickness", "Angle");
        double maxLeg = Math.Max(d, b);
        double lambda = maxLeg / t;

        double lambdaRComp = 0.45 * sqrtEFy;
        double lambdaPFlex = 0.54 * sqrtEFy;
        double lambdaRFlex = 0.91 * sqrtEFy;

        CompressionSlendernessClass compClass = lambda <= lambdaRComp
            ? CompressionSlendernessClass.Nonslender
            : CompressionSlendernessClass.Slender;
        FlexuralSlendernessClass flexClass = ClassifyFlexure(lambda, lambdaPFlex, lambdaRFlex);

        trace.Add(
            "AISC 360-22 Table B4.1a Case 3 & B4.1b Case 12",
            "Single Angle Leg Slenderness",
            "b/t; Comp: lambda_r = 0.45*sqrt(E/Fy); Flex: lambda_p = 0.54*sqrt(E/Fy), lambda_r = 0.91*sqrt(E/Fy)",
            string.Format(CultureInfo.InvariantCulture, "b/t = {0:F3}, lambda_r,c = {1:F3}", lambda, lambdaRComp),
            $"Compression: {compClass}, Flexure: {flexClass}",
            lambda);

        return new ChapterBResult(
            lambda, lambdaRComp, compClass,
            lambdaPFlex, lambdaRFlex, flexClass,
            lambda, lambdaRComp, compClass,
            lambdaPFlex, lambdaRFlex, flexClass,
            d,
            trace.Build());
    }

    private static FlexuralSlendernessClass ClassifyFlexure(double lambda, double lambdaP, double lambdaR)
    {
        if (lambda <= lambdaP)
        {
            return FlexuralSlendernessClass.Compact;
        }

        if (lambda <= lambdaR)
        {
            return FlexuralSlendernessClass.Noncompact;
        }

        return FlexuralSlendernessClass.Slender;
    }

    private static double RequireDim(Length? value, string dimName, string sectionName)
    {
        if (!value.HasValue || value.Value.Meters <= 0.0)
        {
            throw new ArgumentException(
                $"Section '{sectionName}' requires positive CrossSectionDimensions.{dimName} for AISC 360-22 local buckling checks.");
        }

        return value.Value.Meters;
    }
}
