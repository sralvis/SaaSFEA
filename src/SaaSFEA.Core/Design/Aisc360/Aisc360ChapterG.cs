using System.Globalization;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aisc360;

/// <summary>
/// Result of ANSI/AISC 360-22 Chapter G shear strength checks (major-axis web shear and minor-axis flange/weak shear).
/// </summary>
public sealed record ChapterGResult(
    Area MajorShearAreaAw,
    double MajorKv,
    double MajorCv,
    double MajorPhiV,
    double MajorOmegaV,
    Force MajorNominalStrength,
    Force MajorAvailableStrength,
    double MajorDemandCapacityRatio,
    Area MinorShearAreaAw,
    double MinorCv,
    Force MinorNominalStrength,
    Force MinorAvailableStrength,
    double MinorDemandCapacityRatio,
    CalculationTrace Trace);

/// <summary>
/// Evaluates ANSI/AISC 360-22 Chapter G shear member strength (Sections G2, G3, G4, G5, and G6).
/// </summary>
public static class Aisc360ChapterG
{
    /// <summary>
    /// Computes major- and minor-axis shear strengths per ANSI/AISC 360-22 Chapter G.
    /// </summary>
    public static ChapterGResult Evaluate(
        CrossSection section,
        Material material,
        Length memberLength,
        Force requiredMajorShear,
        Force requiredMinorShear,
        ChapterBResult chapterB,
        Aisc360MemberParameters? parameters = null)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(chapterB);
        GeometryGuard.EnsureNonNegative(memberLength);

        Aisc360MemberParameters p = parameters ?? Aisc360MemberParameters.DefaultLrfd;
        p.Validate();

        (double ePa, _, double fyPa, _) = Aisc360MaterialHelper.ExtractSteelProperties(material);
        var trace = new CalculationTraceBuilder();

        double majorAw;
        double majorKv;
        double majorCv;
        double majorPhi;
        double majorOmega;
        double majorVnN;

        double minorAw;
        double minorCv;
        double minorVnN;

        switch (section.ShapeType)
        {
            case CrossSectionShapeType.IShape:
            case CrossSectionShapeType.Channel:
                (majorAw, majorKv, majorCv, majorPhi, majorOmega, majorVnN) = EvaluateIOrChannelWebShear(
                    section, ePa, fyPa, chapterB, p, trace);
                (minorAw, minorCv, minorVnN) = EvaluateIOrChannelFlangeShear(
                    section, ePa, fyPa, chapterB, trace);
                break;

            case CrossSectionShapeType.Tube:
                (majorAw, majorKv, majorCv, majorPhi, majorOmega, majorVnN) = EvaluateRectangularHssShear(
                    section, ePa, fyPa, isMajor: true, chapterB, trace);
                (minorAw, _, minorCv, _, _, minorVnN) = EvaluateRectangularHssShear(
                    section, ePa, fyPa, isMajor: false, chapterB, trace);
                break;

            case CrossSectionShapeType.Pipe:
                (majorAw, majorKv, majorCv, majorPhi, majorOmega, majorVnN) = EvaluateRoundHssShear(
                    section, ePa, fyPa, memberLength, chapterB, p, trace);
                minorAw = majorAw;
                minorCv = majorCv;
                minorVnN = majorVnN;
                break;

            case CrossSectionShapeType.Tee:
                (majorAw, majorKv, majorCv, majorPhi, majorOmega, majorVnN) = EvaluateTeeStemShear(
                    section, ePa, fyPa, chapterB, trace);
                (minorAw, minorCv, minorVnN) = EvaluateTeeFlangeShear(
                    section, ePa, fyPa, chapterB, trace);
                break;

            case CrossSectionShapeType.Angle:
                (majorAw, majorKv, majorCv, majorPhi, majorOmega, majorVnN) = EvaluateAngleShear(
                    section, ePa, fyPa, isMajor: true, trace);
                (minorAw, _, minorCv, _, _, minorVnN) = EvaluateAngleShear(
                    section, ePa, fyPa, isMajor: false, trace);
                break;

            case CrossSectionShapeType.Rectangular:
            case CrossSectionShapeType.General:
            default:
                majorAw = section.ShearAreaZ.SquareMeters > 0.0 ? section.ShearAreaZ.SquareMeters : section.Area.SquareMeters;
                minorAw = section.ShearAreaY.SquareMeters > 0.0 ? section.ShearAreaY.SquareMeters : section.Area.SquareMeters;
                majorKv = 5.34;
                majorCv = 1.0;
                minorCv = 1.0;
                majorPhi = Aisc360Factors.PhiShearDefault;
                majorOmega = Aisc360Factors.OmegaShearDefault;
                majorVnN = 0.6 * fyPa * majorAw;
                minorVnN = 0.6 * fyPa * minorAw;
                trace.Add(
                    "AISC 360-22 Section G6",
                    "General / Solid Section Shear Strength",
                    "Vn = 0.6 * Fy * Aw",
                    string.Format(CultureInfo.InvariantCulture, "Aw = {0:F3} in^2", Area.FromSquareMeters(majorAw).ToSquareInches()),
                    string.Format(CultureInfo.InvariantCulture, "Vn = {0:F2} kips", Force.FromNewtons(majorVnN).ToKips()),
                    majorVnN);
                break;
        }

        Force majorVn = Force.FromNewtons(majorVnN);
        Force majorVc = Aisc360Factors.AvailableStrength(majorVn, majorPhi, majorOmega, p.DesignMethod);
        Force minorVn = Force.FromNewtons(minorVnN);
        Force minorVc = Aisc360Factors.AvailableStrength(
            minorVn, Aisc360Factors.PhiShearDefault, Aisc360Factors.OmegaShearDefault, p.DesignMethod);

        double vrMaj = Math.Abs(requiredMajorShear.Newtons);
        double vrMin = Math.Abs(requiredMinorShear.Newtons);
        double dcrMaj = majorVc.Newtons > 0.0 ? vrMaj / majorVc.Newtons : double.PositiveInfinity;
        double dcrMin = minorVc.Newtons > 0.0 ? vrMin / minorVc.Newtons : double.PositiveInfinity;

        trace.Add(
            "AISC 360-22 Chapter G",
            "Available Shear Strengths & DCR",
            "Vc = phi_v * Vn (LRFD) or Vn / Omega_v (ASD)",
            string.Format(
                CultureInfo.InvariantCulture,
                "Major ({0}): Vc = {1:F2} kips, Vr = {2:F2} kips; Minor ({3}): Vc = {4:F2} kips, Vr = {5:F2} kips",
                Aisc360Factors.FactorLabel(majorPhi, majorOmega, p.DesignMethod),
                majorVc.ToKips(),
                Force.FromNewtons(vrMaj).ToKips(),
                Aisc360Factors.FactorLabel(Aisc360Factors.PhiShearDefault, Aisc360Factors.OmegaShearDefault, p.DesignMethod),
                minorVc.ToKips(),
                Force.FromNewtons(vrMin).ToKips()),
            string.Format(CultureInfo.InvariantCulture, "DCR_v,maj = {0:F4}; DCR_v,min = {1:F4}", dcrMaj, dcrMin),
            majorVc.Newtons);

        return new ChapterGResult(
            Area.FromSquareMeters(majorAw),
            majorKv,
            majorCv,
            majorPhi,
            majorOmega,
            majorVn,
            majorVc,
            dcrMaj,
            Area.FromSquareMeters(minorAw),
            minorCv,
            minorVn,
            minorVc,
            dcrMin,
            trace.Build());
    }

    private static (double Aw, double Kv, double Cv1, double Phi, double Omega, double Vn) EvaluateIOrChannelWebShear(
        CrossSection section,
        double ePa,
        double fyPa,
        ChapterBResult chapterB,
        Aisc360MemberParameters p,
        CalculationTraceBuilder trace)
    {
        double d = section.Dimensions?.Depth?.Meters ?? 0.0;
        double tw = section.Dimensions?.WebThickness?.Meters ?? 0.0;
        double aw = (d > 0.0 && tw > 0.0) ? d * tw : section.ShearAreaZ.SquareMeters;
        double hOverTw = chapterB.WebSlendernessRatio;
        double sqrtEFy = Math.Sqrt(ePa / fyPa);

        bool qualifiesG21a = section.ShapeType == CrossSectionShapeType.IShape
            && p.IsRolledIShape
            && hOverTw <= 2.24 * sqrtEFy;

        double phi;
        double omega;
        double kv;
        double cv1;

        if (qualifiesG21a)
        {
            // Section G2.1(a): Rolled I-shapes with h/tw <= 2.24 * sqrt(E/Fy)
            phi = Aisc360Factors.PhiShearRolledIWeb;
            omega = Aisc360Factors.OmegaShearRolledIWeb;
            kv = 5.34;
            cv1 = 1.0;

            double vn = 0.6 * fyPa * aw * cv1;
            trace.Add(
                "AISC 360-22 Section G2.1(a) & Eq. G2-1",
                "Rolled I-Shape Web Shear Strength",
                "h/tw <= 2.24 * sqrt(E/Fy) -> Cv1 = 1.0, phi_v = 1.00, Omega_v = 1.50; Vn = 0.6 * Fy * Aw * Cv1",
                string.Format(
                    CultureInfo.InvariantCulture,
                    "h/tw = {0:F2} <= {1:F2}; Aw = {2:F3} in^2; Vn = 0.6 * {3:F1} * {2:F3} * 1.0",
                    hOverTw,
                    2.24 * sqrtEFy,
                    Area.FromSquareMeters(aw).ToSquareInches(),
                    Stress.FromPascals(fyPa).ToKsi()),
                string.Format(CultureInfo.InvariantCulture, "Vn = {0:F2} kips ({1:F2} kN)", Force.FromNewtons(vn).ToKips(), Force.FromNewtons(vn).ToKilonewtons()),
                vn);

            return (aw, kv, cv1, phi, omega, vn);
        }

        // Section G2.1(b): All other doubly/singly symmetric shapes and channels
        phi = Aisc360Factors.PhiShearDefault;
        omega = Aisc360Factors.OmegaShearDefault;
        double h = chapterB.ClearWebDepthMeters;
        if (p.WebStiffenerSpacingA.HasValue && h > 0.0 && (p.WebStiffenerSpacingA.Value.Meters / h) <= 3.0)
        {
            double aOverH = p.WebStiffenerSpacingA.Value.Meters / h;
            kv = 5.0 + (5.0 / (aOverH * aOverH)); // Eq. G2-5
        }
        else
        {
            kv = 5.34; // AISC 360-22 Section G2.1(b)(2) unstiffened web
        }

        double limit = 1.10 * Math.Sqrt(kv * ePa / fyPa);
        cv1 = hOverTw <= limit ? 1.0 : limit / hOverTw; // Eq. G2-3 & G2-4
        double vnGeneral = 0.6 * fyPa * aw * cv1;

        trace.Add(
            "AISC 360-22 Section G2.1(b) & Eq. G2-1/G2-3/G2-4",
            "Web Shear Strength (General / Channel / Slender Web)",
            "Vn = 0.6 * Fy * Aw * Cv1; Cv1 = 1.0 if h/tw <= 1.10*sqrt(kv*E/Fy) else 1.10*sqrt(kv*E/Fy)/(h/tw)",
            string.Format(
                CultureInfo.InvariantCulture,
                "h/tw = {0:F2}, kv = {1:F2}, limit = {2:F2}, Cv1 = {3:F4}, Aw = {4:F3} in^2",
                hOverTw,
                kv,
                limit,
                cv1,
                Area.FromSquareMeters(aw).ToSquareInches()),
            string.Format(CultureInfo.InvariantCulture, "Vn = {0:F2} kips", Force.FromNewtons(vnGeneral).ToKips()),
            vnGeneral);

        return (aw, kv, cv1, phi, omega, vnGeneral);
    }

    private static (double Aw, double Cv2, double Vn) EvaluateIOrChannelFlangeShear(
        CrossSection section,
        double ePa,
        double fyPa,
        ChapterBResult chapterB,
        CalculationTraceBuilder trace)
    {
        double bf = section.Dimensions?.Width?.Meters ?? 0.0;
        double tf = section.Dimensions?.FlangeThickness?.Meters ?? 0.0;
        double aw = (bf > 0.0 && tf > 0.0) ? 2.0 * bf * tf : section.ShearAreaY.SquareMeters;
        double kv = 1.2;
        double cv2 = ComputeCv2(chapterB.FlangeSlendernessRatio, kv, ePa, fyPa);
        double vn = 0.6 * fyPa * aw * cv2;

        trace.Add(
            "AISC 360-22 Section G6",
            "Weak-Axis Flange Shear Strength",
            "Vn = 0.6 * Fy * (2 * bf * tf) * Cv2  [kv = 1.2]",
            string.Format(
                CultureInfo.InvariantCulture,
                "Aw = {0:F3} in^2, lambda_f = {1:F2}, Cv2 = {2:F4}",
                Area.FromSquareMeters(aw).ToSquareInches(),
                chapterB.FlangeSlendernessRatio,
                cv2),
            string.Format(CultureInfo.InvariantCulture, "Vn,minor = {0:F2} kips", Force.FromNewtons(vn).ToKips()),
            vn);

        return (aw, cv2, vn);
    }

    private static (double Aw, double Kv, double Cv2, double Phi, double Omega, double Vn) EvaluateRectangularHssShear(
        CrossSection section,
        double ePa,
        double fyPa,
        bool isMajor,
        ChapterBResult chapterB,
        CalculationTraceBuilder trace)
    {
        double t = section.Dimensions?.WallThickness?.Meters ?? 0.0;
        double outer = isMajor
            ? (section.Dimensions?.Depth?.Meters ?? 0.0)
            : (section.Dimensions?.Width?.Meters ?? 0.0);
        double hFlat = Math.Max(0.0, outer - (3.0 * t));
        double aw = 2.0 * hFlat * t;
        double hOverT = t > 0.0 ? hFlat / t : (isMajor ? chapterB.WebSlendernessRatio : chapterB.FlangeSlendernessRatio);
        double kv = 5.0; // Section G4
        double cv2 = ComputeCv2(hOverT, kv, ePa, fyPa);
        double vn = 0.6 * fyPa * aw * cv2;

        trace.Add(
            "AISC 360-22 Section G4",
            $"{(isMajor ? "Major" : "Minor")}-Axis Rectangular HSS Shear Strength",
            "Aw = 2 * h * t; kv = 5.0; Vn = 0.6 * Fy * Aw * Cv2",
            string.Format(
                CultureInfo.InvariantCulture,
                "h/t = {0:F2}, Aw = {1:F3} in^2, Cv2 = {2:F4}",
                hOverT,
                Area.FromSquareMeters(aw).ToSquareInches(),
                cv2),
            string.Format(CultureInfo.InvariantCulture, "Vn = {0:F2} kips", Force.FromNewtons(vn).ToKips()),
            vn);

        return (aw, kv, cv2, Aisc360Factors.PhiShearDefault, Aisc360Factors.OmegaShearDefault, vn);
    }

    private static (double Aw, double Kv, double Cv, double Phi, double Omega, double Vn) EvaluateRoundHssShear(
        CrossSection section,
        double ePa,
        double fyPa,
        Length memberLength,
        ChapterBResult chapterB,
        Aisc360MemberParameters p,
        CalculationTraceBuilder trace)
    {
        double ag = section.Area.SquareMeters;
        double d = section.Dimensions?.Depth?.Meters ?? section.Dimensions?.Width?.Meters ?? 1.0;
        double dOverT = chapterB.FlangeSlendernessRatio;
        double lv = (p.ShearSpanLv ?? (memberLength * 0.5)).Meters;
        double lvOverD = Math.Max(1e-6, lv / d);

        double fcr1 = (1.60 * ePa) / (Math.Sqrt(lvOverD) * Math.Pow(dOverT, 1.25)); // Eq. G5-2a
        double fcr2 = (0.78 * ePa) / Math.Pow(dOverT, 1.50);                       // Eq. G5-2b
        double fcr = Math.Min(0.6 * fyPa, Math.Max(fcr1, fcr2));
        double vn = fcr * ag * 0.5; // Eq. G5-1

        trace.Add(
            "AISC 360-22 Section G5 & Eq. G5-1/G5-2",
            "Round HSS / Pipe Shear Strength",
            "Vn = Fcr * Ag / 2; Fcr = min(0.6*Fy, max(G5-2a, G5-2b))",
            string.Format(
                CultureInfo.InvariantCulture,
                "D/t = {0:F2}, Lv/D = {1:F2}, Fcr = {2:F2} ksi",
                dOverT,
                lvOverD,
                Stress.FromPascals(fcr).ToKsi()),
            string.Format(CultureInfo.InvariantCulture, "Vn = {0:F2} kips", Force.FromNewtons(vn).ToKips()),
            vn);

        return (ag * 0.5, 0.0, fcr / (0.6 * fyPa), Aisc360Factors.PhiShearDefault, Aisc360Factors.OmegaShearDefault, vn);
    }

    private static (double Aw, double Kv, double Cv2, double Phi, double Omega, double Vn) EvaluateTeeStemShear(
        CrossSection section,
        double ePa,
        double fyPa,
        ChapterBResult chapterB,
        CalculationTraceBuilder trace)
    {
        double d = section.Dimensions?.Depth?.Meters ?? 0.0;
        double tw = section.Dimensions?.WebThickness?.Meters ?? 0.0;
        double aw = (d > 0.0 && tw > 0.0) ? d * tw : section.ShearAreaZ.SquareMeters;
        double kv = 1.2; // Section G3 / G6 unstiffened stem
        double cv2 = ComputeCv2(chapterB.WebSlendernessRatio, kv, ePa, fyPa);
        double vn = 0.6 * fyPa * aw * cv2;

        trace.Add(
            "AISC 360-22 Section G6",
            "Tee Stem Shear Strength",
            "Aw = d * tw; kv = 1.2; Vn = 0.6 * Fy * Aw * Cv2",
            string.Format(CultureInfo.InvariantCulture, "d/tw = {0:F2}, Cv2 = {1:F4}", chapterB.WebSlendernessRatio, cv2),
            string.Format(CultureInfo.InvariantCulture, "Vn = {0:F2} kips", Force.FromNewtons(vn).ToKips()),
            vn);

        return (aw, kv, cv2, Aisc360Factors.PhiShearDefault, Aisc360Factors.OmegaShearDefault, vn);
    }

    private static (double Aw, double Cv2, double Vn) EvaluateTeeFlangeShear(
        CrossSection section,
        double ePa,
        double fyPa,
        ChapterBResult chapterB,
        CalculationTraceBuilder trace)
    {
        double bf = section.Dimensions?.Width?.Meters ?? 0.0;
        double tf = section.Dimensions?.FlangeThickness?.Meters ?? 0.0;
        double aw = (bf > 0.0 && tf > 0.0) ? bf * tf : section.ShearAreaY.SquareMeters;
        double cv2 = ComputeCv2(chapterB.FlangeSlendernessRatio, 1.2, ePa, fyPa);
        double vn = 0.6 * fyPa * aw * cv2;
        trace.Add(
            "AISC 360-22 Section G6",
            "Tee Flange Shear Strength",
            "Aw = bf * tf; kv = 1.2; Vn = 0.6 * Fy * Aw * Cv2",
            string.Format(CultureInfo.InvariantCulture, "bf/(2*tf) = {0:F2}, Cv2 = {1:F4}", chapterB.FlangeSlendernessRatio, cv2),
            string.Format(CultureInfo.InvariantCulture, "Vn,minor = {0:F2} kips", Force.FromNewtons(vn).ToKips()),
            vn);
        return (aw, cv2, vn);
    }

    private static (double Aw, double Kv, double Cv2, double Phi, double Omega, double Vn) EvaluateAngleShear(
        CrossSection section,
        double ePa,
        double fyPa,
        bool isMajor,
        CalculationTraceBuilder trace)
    {
        double t = section.Dimensions?.WallThickness?.Meters ?? 0.0;
        double leg = isMajor
            ? (section.Dimensions?.Depth?.Meters ?? 0.0)
            : (section.Dimensions?.Width?.Meters ?? 0.0);
        double aw = leg * t;
        double bOverT = t > 0.0 ? leg / t : 0.0;
        double kv = 1.2; // Section G3
        double cv2 = ComputeCv2(bOverT, kv, ePa, fyPa);
        double vn = 0.6 * fyPa * aw * cv2;

        trace.Add(
            "AISC 360-22 Section G3",
            $"{(isMajor ? "Major" : "Minor")}-Axis Single Angle Shear Strength",
            "Aw = b * t; kv = 1.2; Vn = 0.6 * Fy * b * t * Cv2",
            string.Format(CultureInfo.InvariantCulture, "b/t = {0:F2}, Cv2 = {1:F4}", bOverT, cv2),
            string.Format(CultureInfo.InvariantCulture, "Vn = {0:F2} kips", Force.FromNewtons(vn).ToKips()),
            vn);

        return (aw, kv, cv2, Aisc360Factors.PhiShearDefault, Aisc360Factors.OmegaShearDefault, vn);
    }

    /// <summary>
    /// Computes the web/element shear buckling reduction coefficient <c>C_v2</c> per AISC 360-22 Eq. G2-9, G2-10, G2-11.
    /// </summary>
    internal static double ComputeCv2(double slenderness, double kv, double ePa, double fyPa)
    {
        double limit1 = 1.10 * Math.Sqrt(kv * ePa / fyPa);
        double limit2 = 1.37 * Math.Sqrt(kv * ePa / fyPa);

        if (slenderness <= limit1)
        {
            return 1.0; // Eq. G2-9
        }

        if (slenderness <= limit2)
        {
            return limit1 / slenderness; // Eq. G2-10
        }

        return (1.51 * kv * ePa) / (slenderness * slenderness * fyPa); // Eq. G2-11
    }
}
