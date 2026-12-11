using System.Globalization;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aisc360;

/// <summary>
/// Result of ANSI/AISC 360-22 Chapter F flexural strength checks (major and minor axes, LTB, <c>C_b</c>, and local buckling).
/// </summary>
public sealed record ChapterFResult(
    double Cb,
    Length Lp,
    Length Lr,
    Length Rts,
    Moment MajorPlasticMoment,
    Moment MajorNominalStrength,
    Moment MajorAvailableStrength,
    string MajorGoverningLimitState,
    double MajorDemandCapacityRatio,
    Moment MinorPlasticMoment,
    Moment MinorNominalStrength,
    Moment MinorAvailableStrength,
    string MinorGoverningLimitState,
    double MinorDemandCapacityRatio,
    CalculationTrace Trace);

/// <summary>
/// Evaluates ANSI/AISC 360-22 Chapter F flexural member strength (Sections F1–F11).
/// </summary>
public static class Aisc360ChapterF
{
    /// <summary>
    /// Computes the lateral-torsional buckling modification factor <c>C_b</c> per ANSI/AISC 360-22 Eq. F1-1.
    /// </summary>
    public static double ComputeCb(Aisc360MomentProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        double mMax = profile.MaxMoment.NewtonMeters;
        if (mMax <= 0.0)
        {
            return 1.0;
        }

        double mA = profile.QuarterPointMomentA.NewtonMeters;
        double mB = profile.CenterlineMomentB.NewtonMeters;
        double mC = profile.ThreeQuarterPointMomentC.NewtonMeters;
        double denom = (2.5 * mMax) + (3.0 * mA) + (4.0 * mB) + (3.0 * mC);
        return denom > 0.0 ? (12.5 * mMax) / denom : 1.0;
    }

    /// <summary>
    /// Evaluates major- and minor-axis flexural strengths per ANSI/AISC 360-22 Chapter F.
    /// </summary>
    public static ChapterFResult Evaluate(
        CrossSection section,
        Material material,
        Length memberLength,
        Moment requiredMajorMoment,
        Moment requiredMinorMoment,
        ChapterBResult chapterB,
        Aisc360MemberParameters? parameters = null,
        Aisc360MomentProfile? majorMomentProfile = null)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(chapterB);
        GeometryGuard.EnsureNonNegative(memberLength);

        Aisc360MemberParameters p = parameters ?? Aisc360MemberParameters.DefaultLrfd;
        p.Validate();

        (double ePa, double gPa, double fyPa, _) = Aisc360MaterialHelper.ExtractSteelProperties(material);
        double lb = (p.Lb ?? memberLength).Meters;

        var trace = new CalculationTraceBuilder();

        // Compute Cb (Eq. F1-1)
        double cb;
        if (p.CbOverride.HasValue)
        {
            cb = p.CbOverride.Value;
            trace.Add(
                "AISC 360-22 Section F1",
                "LTB Modification Factor (User Override)",
                "Cb = Cb_override",
                string.Format(CultureInfo.InvariantCulture, "Cb = {0:F4}", cb),
                string.Format(CultureInfo.InvariantCulture, "Cb = {0:F4}", cb),
                cb);
        }
        else if (majorMomentProfile is not null && majorMomentProfile.MaxMoment.NewtonMeters > 0.0)
        {
            cb = ComputeCb(majorMomentProfile);
            trace.Add(
                "AISC 360-22 Eq. F1-1",
                "LTB Modification Factor (Cb)",
                "Cb = 12.5 * Mmax / (2.5 * Mmax + 3 * MA + 4 * MB + 3 * MC)",
                string.Format(
                    CultureInfo.InvariantCulture,
                    "Mmax={0:F2}, MA={1:F2}, MB={2:F2}, MC={3:F2} kip-ft",
                    majorMomentProfile.MaxMoment.ToKipFeet(),
                    majorMomentProfile.QuarterPointMomentA.ToKipFeet(),
                    majorMomentProfile.CenterlineMomentB.ToKipFeet(),
                    majorMomentProfile.ThreeQuarterPointMomentC.ToKipFeet()),
                string.Format(CultureInfo.InvariantCulture, "Cb = {0:F4}", cb),
                cb);
        }
        else
        {
            cb = 1.0;
            trace.Add(
                "AISC 360-22 Section F1",
                "LTB Modification Factor (Default Conservative)",
                "Cb = 1.0",
                "No moment profile supplied",
                "Cb = 1.0000",
                1.0);
        }

        double lpM = 0.0;
        double lrM = 0.0;
        double rtsM = 0.0;
        double mpxNm;
        double mnxNm;
        string majorMode;
        double mpyNm;
        double mnyNm;
        string minorMode;

        switch (section.ShapeType)
        {
            case CrossSectionShapeType.IShape:
            case CrossSectionShapeType.Channel:
                (lpM, lrM, rtsM, mpxNm, mnxNm, majorMode) = EvaluateIShapeOrChannelMajor(
                    section, ePa, fyPa, lb, cb, chapterB, trace);
                (mpyNm, mnyNm, minorMode) = EvaluateIShapeOrChannelMinor(
                    section, ePa, fyPa, chapterB, trace);
                break;

            case CrossSectionShapeType.Tube:
                (mpxNm, mnxNm, majorMode) = EvaluateRectangularHssAxis(
                    section, ePa, fyPa, isMajor: true, chapterB, trace);
                (mpyNm, mnyNm, minorMode) = EvaluateRectangularHssAxis(
                    section, ePa, fyPa, isMajor: false, chapterB, trace);
                break;

            case CrossSectionShapeType.Pipe:
                (mpxNm, mnxNm, majorMode) = EvaluateRoundHss(section, ePa, fyPa, chapterB, trace);
                mpyNm = mpxNm;
                mnyNm = mnxNm;
                minorMode = majorMode;
                break;

            case CrossSectionShapeType.Tee:
                (mpxNm, mnxNm, majorMode) = EvaluateTeeMajor(section, ePa, gPa, fyPa, lb, cb, chapterB, trace);
                (mpyNm, mnyNm, minorMode) = EvaluateIShapeOrChannelMinor(section, ePa, fyPa, chapterB, trace);
                break;

            case CrossSectionShapeType.Angle:
                (mpxNm, mnxNm, majorMode) = EvaluateSingleAngleAxis(section, ePa, fyPa, isMajor: true, chapterB, trace);
                (mpyNm, mnyNm, minorMode) = EvaluateSingleAngleAxis(section, ePa, fyPa, isMajor: false, chapterB, trace);
                break;

            case CrossSectionShapeType.Rectangular:
            case CrossSectionShapeType.General:
            default:
                (mpxNm, mnxNm, majorMode) = EvaluateGeneralYielding(section, fyPa, isMajor: true, trace);
                (mpyNm, mnyNm, minorMode) = EvaluateGeneralYielding(section, fyPa, isMajor: false, trace);
                break;
        }

        Moment mnx = Moment.FromNewtonMeters(mnxNm);
        Moment mcx = Aisc360Factors.AvailableStrength(
            mnx, Aisc360Factors.PhiFlexure, Aisc360Factors.OmegaFlexure, p.DesignMethod);
        Moment mny = Moment.FromNewtonMeters(mnyNm);
        Moment mcy = Aisc360Factors.AvailableStrength(
            mny, Aisc360Factors.PhiFlexure, Aisc360Factors.OmegaFlexure, p.DesignMethod);

        double mrxMag = Math.Abs(requiredMajorMoment.NewtonMeters);
        double mryMag = Math.Abs(requiredMinorMoment.NewtonMeters);
        double dcrX = mcx.NewtonMeters > 0.0 ? mrxMag / mcx.NewtonMeters : double.PositiveInfinity;
        double dcrY = mcy.NewtonMeters > 0.0 ? mryMag / mcy.NewtonMeters : double.PositiveInfinity;

        trace.Add(
            "AISC 360-22 Section F1",
            "Available Flexural Strengths (Major & Minor Axes)",
            "Mc = phi_b * Mn (LRFD) or Mn / Omega_b (ASD)",
            string.Format(
                CultureInfo.InvariantCulture,
                "{0}: Mnx = {1:F2} kip-ft -> Mcx = {2:F2} kip-ft; Mny = {3:F2} kip-ft -> Mcy = {4:F2} kip-ft",
                Aisc360Factors.FactorLabel(Aisc360Factors.PhiFlexure, Aisc360Factors.OmegaFlexure, p.DesignMethod),
                mnx.ToKipFeet(),
                mcx.ToKipFeet(),
                mny.ToKipFeet(),
                mcy.ToKipFeet()),
            string.Format(CultureInfo.InvariantCulture, "DCR_x = {0:F4} ({1}); DCR_y = {2:F4} ({3})", dcrX, majorMode, dcrY, minorMode),
            mcx.NewtonMeters);

        return new ChapterFResult(
            cb,
            Length.FromMeters(lpM),
            Length.FromMeters(lrM),
            Length.FromMeters(rtsM),
            Moment.FromNewtonMeters(mpxNm),
            mnx,
            mcx,
            majorMode,
            dcrX,
            Moment.FromNewtonMeters(mpyNm),
            mny,
            mcy,
            minorMode,
            dcrY,
            trace.Build());
    }

    private static (double Lp, double Lr, double Rts, double Mp, double Mn, string Mode) EvaluateIShapeOrChannelMajor(
        CrossSection section,
        double ePa,
        double fyPa,
        double lb,
        double cb,
        ChapterBResult chapterB,
        CalculationTraceBuilder trace)
    {
        double sx = section.SectionModulusZ.CubicMeters;
        double zx = section.PlasticModulusZ.CubicMeters > 0.0 ? section.PlasticModulusZ.CubicMeters : sx;
        double iy = section.InertiaY.MetersToFourth;
        double ag = section.Area.SquareMeters;
        double j = section.TorsionalConstant.MetersToFourth;
        double cw = Aisc360ChapterE.ResolveWarpingConstant(section);
        double ry = Math.Sqrt(iy / ag);

        double d = section.Dimensions?.Depth?.Meters ?? 0.0;
        double tf = section.Dimensions?.FlangeThickness?.Meters ?? 0.0;
        double h0 = Math.Max(1e-9, d - tf);

        // Yielding (Eq. F2-1)
        double mp = fyPa * zx;
        double mn = mp;
        string mode = "Yielding (Eq. F2-1)";

        trace.Add(
            "AISC 360-22 Eq. F2-1",
            "Major-Axis Plastic Moment (Mp)",
            "Mp = Fy * Zx",
            string.Format(
                CultureInfo.InvariantCulture,
                "{0:F2} ksi * {1:F2} in^3",
                Stress.FromPascals(fyPa).ToKsi(),
                SectionModulus.FromCubicMeters(zx).ToCubicInches()),
            string.Format(CultureInfo.InvariantCulture, "Mp = {0:F2} kip-ft ({1:F2} kN-m)", Moment.FromNewtonMeters(mp).ToKipFeet(), Moment.FromNewtonMeters(mp).ToKilonewtonMeters()),
            mp);

        // Limiting unbraced lengths Lp (Eq. F2-5) and Lr (Eq. F2-6)
        double lp = 1.76 * ry * Math.Sqrt(ePa / fyPa);
        double rtsSq = sx > 0.0 && cw > 0.0 ? Math.Sqrt(iy * cw) / sx : (ry * ry);
        double rts = Math.Sqrt(Math.Max(1e-12, rtsSq));
        double c = section.ShapeType == CrossSectionShapeType.Channel && cw > 0.0
            ? (h0 * 0.5) * Math.Sqrt(iy / cw) // Eq. F2-8b
            : 1.0;                             // Eq. F2-8a

        double jcOverSxH0 = (sx > 0.0 && h0 > 0.0) ? (j * c) / (sx * h0) : 0.0;
        double term = 0.7 * fyPa / ePa;
        double lr = 1.95 * rts * (ePa / (0.7 * fyPa))
            * Math.Sqrt(jcOverSxH0 + Math.Sqrt((jcOverSxH0 * jcOverSxH0) + (6.76 * term * term)));

        trace.Add(
            "AISC 360-22 Eq. F2-5, F2-6, F2-7",
            "LTB Limiting Unbraced Lengths (Lp, Lr) & rts",
            "Lp = 1.76 * ry * sqrt(E/Fy); rts^2 = sqrt(Iy*Cw)/Sx; Lr per Eq. F2-6",
            string.Format(
                CultureInfo.InvariantCulture,
                "Lb = {0:F2} ft, ry = {1:F3} in, rts = {2:F3} in, c = {3:F3}",
                Length.FromMeters(lb).ToFeet(),
                Length.FromMeters(ry).ToInches(),
                Length.FromMeters(rts).ToInches(),
                c),
            string.Format(
                CultureInfo.InvariantCulture,
                "Lp = {0:F2} ft, Lr = {1:F2} ft",
                Length.FromMeters(lp).ToFeet(),
                Length.FromMeters(lr).ToFeet()),
            lr);

        // Lateral-Torsional Buckling (Section F2.2)
        if (lb > lp)
        {
            double mnLtb;
            string ltbRef;
            string ltbLabel;
            if (lb <= lr)
            {
                // Eq. F2-2: Inelastic LTB
                double raw = cb * (mp - ((mp - (0.7 * fyPa * sx)) * ((lb - lp) / (lr - lp))));
                mnLtb = Math.Min(raw, mp);
                ltbRef = "AISC 360-22 Eq. F2-2";
                ltbLabel = "Inelastic Lateral-Torsional Buckling (Eq. F2-2)";
                trace.Add(
                    ltbRef,
                    "Inelastic Lateral-Torsional Buckling",
                    "Mn = Cb * [Mp - (Mp - 0.7*Fy*Sx) * ((Lb - Lp) / (Lr - Lp))] <= Mp",
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Cb = {0:F3}, (Lb - Lp)/(Lr - Lp) = {1:F4}, raw = {2:F2} kip-ft",
                        cb,
                        (lb - lp) / (lr - lp),
                        Moment.FromNewtonMeters(raw).ToKipFeet()),
                    string.Format(CultureInfo.InvariantCulture, "Mn,LTB = {0:F2} kip-ft", Moment.FromNewtonMeters(mnLtb).ToKipFeet()),
                    mnLtb);
            }
            else
            {
                // Eq. F2-3 & F2-4: Elastic LTB
                double lbOverRts = lb / rts;
                double fcr = (cb * Math.PI * Math.PI * ePa / (lbOverRts * lbOverRts))
                    * Math.Sqrt(1.0 + (0.078 * jcOverSxH0 * lbOverRts * lbOverRts));
                double raw = fcr * sx;
                mnLtb = Math.Min(raw, mp);
                ltbRef = "AISC 360-22 Eq. F2-3 & F2-4";
                ltbLabel = "Elastic Lateral-Torsional Buckling (Eq. F2-3)";
                trace.Add(
                    ltbRef,
                    "Elastic Lateral-Torsional Buckling",
                    "Fcr = [Cb*pi^2*E / (Lb/rts)^2] * sqrt(1 + 0.078*(Jc/(Sx*h0))*(Lb/rts)^2); Mn = Fcr * Sx <= Mp",
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Lb/rts = {0:F2}, Fcr = {1:F2} ksi, Fcr*Sx = {2:F2} kip-ft",
                        lbOverRts,
                        Stress.FromPascals(fcr).ToKsi(),
                        Moment.FromNewtonMeters(raw).ToKipFeet()),
                    string.Format(CultureInfo.InvariantCulture, "Mn,LTB = {0:F2} kip-ft", Moment.FromNewtonMeters(mnLtb).ToKipFeet()),
                    mnLtb);
            }

            if (mnLtb < mn)
            {
                mn = mnLtb;
                mode = ltbLabel;
            }
        }

        // Compression Flange Local Buckling (Section F3.2)
        if (chapterB.FlangeFlexuralClass == FlexuralSlendernessClass.Noncompact)
        {
            double ratio = (chapterB.FlangeSlendernessRatio - chapterB.FlangeFlexuralLimitLp)
                / (chapterB.FlangeFlexuralLimitLr - chapterB.FlangeFlexuralLimitLp);
            double mnFlb = mp - ((mp - (0.7 * fyPa * sx)) * ratio);
            trace.Add(
                "AISC 360-22 Eq. F3-1",
                "Noncompact Flange Local Buckling (FLB)",
                "Mn = Mp - (Mp - 0.7*Fy*Sx) * ((lambda - lambda_pf) / (lambda_rf - lambda_pf))",
                string.Format(CultureInfo.InvariantCulture, "ratio = {0:F4}", ratio),
                string.Format(CultureInfo.InvariantCulture, "Mn,FLB = {0:F2} kip-ft", Moment.FromNewtonMeters(mnFlb).ToKipFeet()),
                mnFlb);
            if (mnFlb < mn)
            {
                mn = mnFlb;
                mode = "Noncompact Flange Local Buckling (Eq. F3-1)";
            }
        }
        else if (chapterB.FlangeFlexuralClass == FlexuralSlendernessClass.Slender)
        {
            double kc = Math.Clamp(4.0 / Math.Sqrt(Math.Max(1e-6, chapterB.WebSlendernessRatio)), 0.35, 0.76);
            double mnFlb = (0.9 * ePa * kc * sx) / (chapterB.FlangeSlendernessRatio * chapterB.FlangeSlendernessRatio);
            trace.Add(
                "AISC 360-22 Eq. F3-2",
                "Slender Flange Local Buckling (FLB)",
                "Mn = 0.9 * E * kc * Sx / lambda^2",
                string.Format(CultureInfo.InvariantCulture, "kc = {0:F3}, lambda = {1:F3}", kc, chapterB.FlangeSlendernessRatio),
                string.Format(CultureInfo.InvariantCulture, "Mn,FLB = {0:F2} kip-ft", Moment.FromNewtonMeters(mnFlb).ToKipFeet()),
                mnFlb);
            if (mnFlb < mn)
            {
                mn = mnFlb;
                mode = "Slender Flange Local Buckling (Eq. F3-2)";
            }
        }

        // Section F4 / F5: Noncompact or slender web reduction (Rpc / Rpg conservative check)
        if (chapterB.WebFlexuralClass == FlexuralSlendernessClass.Noncompact)
        {
            double ratio = (chapterB.WebSlendernessRatio - chapterB.WebFlexuralLimitLp)
                / (chapterB.WebFlexuralLimitLr - chapterB.WebFlexuralLimitLp);
            double my = fyPa * sx;
            double rpc = Math.Min(mp / my, (mp / my) - (((mp / my) - 1.0) * ratio));
            double mnWeb = rpc * my;
            if (mnWeb < mn)
            {
                mn = mnWeb;
                mode = "Noncompact Web Plastification (Section F4)";
            }
        }
        else if (chapterB.WebFlexuralClass == FlexuralSlendernessClass.Slender)
        {
            double my = fyPa * sx;
            if (my < mn)
            {
                mn = my;
                mode = "Slender Web Compression Flange Yielding (Section F5)";
            }
        }

        return (lp, lr, rts, mp, mn, mode);
    }

    private static (double Mpy, double Mny, string Mode) EvaluateIShapeOrChannelMinor(
        CrossSection section,
        double ePa,
        double fyPa,
        ChapterBResult chapterB,
        CalculationTraceBuilder trace)
    {
        double sy = section.SectionModulusY.CubicMeters;
        double zy = section.PlasticModulusY.CubicMeters > 0.0 ? section.PlasticModulusY.CubicMeters : sy;

        // Eq. F6-1: Yielding about minor axis
        double mp = Math.Min(fyPa * zy, 1.6 * fyPa * sy);
        double mn = mp;
        string mode = "Minor-Axis Yielding (Eq. F6-1)";

        if (chapterB.FlangeFlexuralClass == FlexuralSlendernessClass.Noncompact)
        {
            double ratio = (chapterB.FlangeSlendernessRatio - chapterB.FlangeFlexuralLimitLp)
                / (chapterB.FlangeFlexuralLimitLr - chapterB.FlangeFlexuralLimitLp);
            double mnFlb = mp - ((mp - (0.7 * fyPa * sy)) * ratio);
            if (mnFlb < mn)
            {
                mn = mnFlb;
                mode = "Minor-Axis Flange Local Buckling (Eq. F6-2)";
            }
        }
        else if (chapterB.FlangeFlexuralClass == FlexuralSlendernessClass.Slender)
        {
            double fcr = (0.70 * ePa) / (chapterB.FlangeSlendernessRatio * chapterB.FlangeSlendernessRatio);
            double mnFlb = fcr * sy;
            if (mnFlb < mn)
            {
                mn = mnFlb;
                mode = "Minor-Axis Slender Flange Local Buckling (Eq. F6-3)";
            }
        }

        trace.Add(
            "AISC 360-22 Section F6",
            "Minor-Axis Flexural Strength (Mny)",
            "Mp = min(Fy * Zy, 1.6 * Fy * Sy); FLB per F6.2",
            string.Format(
                CultureInfo.InvariantCulture,
                "Fy = {0:F2} ksi, Sy = {1:F2} in^3, Zy = {2:F2} in^3",
                Stress.FromPascals(fyPa).ToKsi(),
                SectionModulus.FromCubicMeters(sy).ToCubicInches(),
                SectionModulus.FromCubicMeters(zy).ToCubicInches()),
            string.Format(CultureInfo.InvariantCulture, "Mny = {0:F2} kip-ft ({1})", Moment.FromNewtonMeters(mn).ToKipFeet(), mode),
            mn);

        return (mp, mn, mode);
    }

    private static (double Mp, double Mn, string Mode) EvaluateRectangularHssAxis(
        CrossSection section,
        double ePa,
        double fyPa,
        bool isMajor,
        ChapterBResult chapterB,
        CalculationTraceBuilder trace)
    {
        double s = isMajor ? section.SectionModulusZ.CubicMeters : section.SectionModulusY.CubicMeters;
        double z = isMajor ? section.PlasticModulusZ.CubicMeters : section.PlasticModulusY.CubicMeters;
        if (z <= 0.0)
        {
            z = s;
        }

        double mp = fyPa * z;
        double mn = mp;
        string axis = isMajor ? "Major" : "Minor";
        string mode = $"{axis}-Axis HSS Yielding (Eq. F7-1)";

        // Swap flange/web slenderness when checking minor axis
        double lambdaFlange = isMajor ? chapterB.FlangeSlendernessRatio : chapterB.WebSlendernessRatio;
        double lambdaWeb = isMajor ? chapterB.WebSlendernessRatio : chapterB.FlangeSlendernessRatio;

        double sqrtFyE = Math.Sqrt(fyPa / ePa);
        if (lambdaFlange > chapterB.FlangeFlexuralLimitLp && lambdaFlange <= chapterB.FlangeFlexuralLimitLr)
        {
            double mnFlb = Math.Min(mp, mp - ((mp - (fyPa * s)) * ((3.57 * lambdaFlange * sqrtFyE) - 4.0)));
            if (mnFlb < mn)
            {
                mn = mnFlb;
                mode = $"{axis}-Axis HSS Noncompact FLB (Eq. F7-2)";
            }
        }
        else if (lambdaFlange > chapterB.FlangeFlexuralLimitLr && section.Dimensions is { Width: not null, Depth: not null, WallThickness: not null } dims)
        {
            // Eq. F7-3 & F7-4: Effective width be of compression flange
            double t = dims.WallThickness.Value.Meters;
            double bOuter = isMajor ? dims.Width.Value.Meters : dims.Depth.Value.Meters;
            double hOuter = isMajor ? dims.Depth.Value.Meters : dims.Width.Value.Meters;
            double bFlat = Math.Max(0.0, bOuter - (3.0 * t));
            double sqrtEFy = Math.Sqrt(ePa / fyPa);
            double be = Math.Min(bFlat, 1.92 * t * sqrtEFy * (1.0 - ((0.38 / lambdaFlange) * sqrtEFy)));
            double bLost = Math.Max(0.0, bFlat - be);
            // Reduced elastic section modulus Se via lost strip on compression flange
            double inertia = isMajor ? section.InertiaZ.MetersToFourth : section.InertiaY.MetersToFourth;
            double aGross = section.Area.SquareMeters;
            double aLost = bLost * t;
            double yFlange = (hOuter - t) * 0.5;
            double yShift = (aLost * yFlange) / Math.Max(1e-12, aGross - aLost);
            double iEff = inertia - (aLost * yFlange * yFlange) - ((aGross - aLost) * yShift * yShift);
            double se = Math.Max(0.0, iEff / ((hOuter * 0.5) + yShift));
            double mnSlender = fyPa * se;
            if (mnSlender < mn)
            {
                mn = mnSlender;
                mode = $"{axis}-Axis HSS Slender FLB (Eq. F7-3)";
            }
        }

        if (lambdaWeb > chapterB.WebFlexuralLimitLp && lambdaWeb <= chapterB.WebFlexuralLimitLr)
        {
            double mnWlb = Math.Min(mp, mp - ((mp - (fyPa * s)) * ((0.305 * lambdaWeb * sqrtFyE) - 0.738)));
            if (mnWlb < mn)
            {
                mn = mnWlb;
                mode = $"{axis}-Axis HSS Noncompact WLB (Eq. F7-6)";
            }
        }

        trace.Add(
            "AISC 360-22 Section F7",
            $"{axis}-Axis Rectangular HSS Flexural Strength",
            "Mp = Fy * Z; FLB (F7-2/F7-3); WLB (F7-6)",
            string.Format(CultureInfo.InvariantCulture, "b/t = {0:F2}, h/t = {1:F2}, Mp = {2:F2} kip-ft", lambdaFlange, lambdaWeb, Moment.FromNewtonMeters(mp).ToKipFeet()),
            string.Format(CultureInfo.InvariantCulture, "Mn = {0:F2} kip-ft ({1})", Moment.FromNewtonMeters(mn).ToKipFeet(), mode),
            mn);

        return (mp, mn, mode);
    }

    private static (double Mp, double Mn, string Mode) EvaluateRoundHss(
        CrossSection section,
        double ePa,
        double fyPa,
        ChapterBResult chapterB,
        CalculationTraceBuilder trace)
    {
        double s = section.SectionModulusZ.CubicMeters;
        double z = section.PlasticModulusZ.CubicMeters > 0.0 ? section.PlasticModulusZ.CubicMeters : s;
        double mp = fyPa * z;
        double mn = mp;
        string mode = "Round HSS Yielding (Eq. F8-1)";
        double dOverT = chapterB.FlangeSlendernessRatio;

        if (chapterB.FlangeFlexuralClass == FlexuralSlendernessClass.Noncompact)
        {
            double mnLb = ((0.021 * ePa / dOverT) + fyPa) * s;
            if (mnLb < mn)
            {
                mn = mnLb;
                mode = "Round HSS Noncompact Local Buckling (Eq. F8-2)";
            }
        }
        else if (chapterB.FlangeFlexuralClass == FlexuralSlendernessClass.Slender)
        {
            double fcr = (0.33 * ePa) / dOverT;
            double mnLb = fcr * s;
            if (mnLb < mn)
            {
                mn = mnLb;
                mode = "Round HSS Slender Local Buckling (Eq. F8-3)";
            }
        }

        trace.Add(
            "AISC 360-22 Section F8",
            "Round HSS / Pipe Flexural Strength",
            "Mp = Fy * Z; Local Buckling per Eq. F8-2 / F8-3",
            string.Format(CultureInfo.InvariantCulture, "D/t = {0:F2}, Mp = {1:F2} kip-ft", dOverT, Moment.FromNewtonMeters(mp).ToKipFeet()),
            string.Format(CultureInfo.InvariantCulture, "Mn = {0:F2} kip-ft ({1})", Moment.FromNewtonMeters(mn).ToKipFeet(), mode),
            mn);

        return (mp, mn, mode);
    }

    private static (double Mp, double Mn, string Mode) EvaluateTeeMajor(
        CrossSection section,
        double ePa,
        double gPa,
        double fyPa,
        double lb,
        double cb,
        ChapterBResult chapterB,
        CalculationTraceBuilder trace)
    {
        double sx = section.SectionModulusZ.CubicMeters;
        double zx = section.PlasticModulusZ.CubicMeters > 0.0 ? section.PlasticModulusZ.CubicMeters : sx;
        double my = fyPa * sx;
        double mp = Math.Min(fyPa * zx, 1.6 * my);
        double mn = mp;
        string mode = "Tee Yielding (Eq. F9-1)";

        // LTB for Tees (Eq. F9-10 with conservative B = 0 or positive flange-in-compression check)
        if (lb > 0.0)
        {
            double iy = section.InertiaY.MetersToFourth;
            double j = section.TorsionalConstant.MetersToFourth;
            double mnLtb = (1.95 * ePa / lb) * Math.Sqrt(iy * j) * cb;
            if (mnLtb < mn)
            {
                mn = mnLtb;
                mode = "Tee Lateral-Torsional Buckling (Section F9.2)";
            }
        }

        if (chapterB.FlangeFlexuralClass == FlexuralSlendernessClass.Noncompact)
        {
            double ratio = (chapterB.FlangeSlendernessRatio - chapterB.FlangeFlexuralLimitLp)
                / (chapterB.FlangeFlexuralLimitLr - chapterB.FlangeFlexuralLimitLp);
            double mnFlb = mp - ((mp - (0.7 * my)) * ratio);
            if (mnFlb < mn)
            {
                mn = mnFlb;
                mode = "Tee Flange Local Buckling (Eq. F9-14)";
            }
        }

        _ = gPa;
        trace.Add(
            "AISC 360-22 Section F9",
            "Tee Major-Axis Flexural Strength",
            "Mp = min(Fy*Zx, 1.6*My); LTB & FLB per Section F9",
            string.Format(CultureInfo.InvariantCulture, "Lb = {0:F2} ft, Mp = {1:F2} kip-ft", Length.FromMeters(lb).ToFeet(), Moment.FromNewtonMeters(mp).ToKipFeet()),
            string.Format(CultureInfo.InvariantCulture, "Mn = {0:F2} kip-ft ({1})", Moment.FromNewtonMeters(mn).ToKipFeet(), mode),
            mn);

        return (mp, mn, mode);
    }

    private static (double Mp, double Mn, string Mode) EvaluateSingleAngleAxis(
        CrossSection section,
        double ePa,
        double fyPa,
        bool isMajor,
        ChapterBResult chapterB,
        CalculationTraceBuilder trace)
    {
        double s = isMajor ? section.SectionModulusZ.CubicMeters : section.SectionModulusY.CubicMeters;
        double my = fyPa * s;
        double mp = 1.5 * my; // Eq. F10-1
        double mn = mp;
        string axis = isMajor ? "Major" : "Minor";
        string mode = $"{axis}-Axis Single Angle Yielding (Eq. F10-1)";

        if (chapterB.FlangeFlexuralClass == FlexuralSlendernessClass.Noncompact)
        {
            double bOverT = chapterB.FlangeSlendernessRatio;
            double mnLlb = fyPa * s * (2.43 - (1.72 * bOverT * Math.Sqrt(fyPa / ePa)));
            if (mnLlb < mn)
            {
                mn = mnLlb;
                mode = $"{axis}-Axis Single Angle Noncompact LLB (Eq. F10-6)";
            }
        }
        else if (chapterB.FlangeFlexuralClass == FlexuralSlendernessClass.Slender)
        {
            double bOverT = chapterB.FlangeSlendernessRatio;
            double mnLlb = (0.71 * ePa / (bOverT * bOverT)) * s;
            if (mnLlb < mn)
            {
                mn = mnLlb;
                mode = $"{axis}-Axis Single Angle Slender LLB (Eq. F10-7)";
            }
        }

        trace.Add(
            "AISC 360-22 Section F10",
            $"{axis}-Axis Single Angle Flexural Strength",
            "Mn = 1.5 * My (Yielding) or Leg Local Buckling (F10-6/F10-7)",
            string.Format(CultureInfo.InvariantCulture, "My = {0:F2} kip-ft", Moment.FromNewtonMeters(my).ToKipFeet()),
            string.Format(CultureInfo.InvariantCulture, "Mn = {0:F2} kip-ft ({1})", Moment.FromNewtonMeters(mn).ToKipFeet(), mode),
            mn);

        return (mp, mn, mode);
    }

    private static (double Mp, double Mn, string Mode) EvaluateGeneralYielding(
        CrossSection section,
        double fyPa,
        bool isMajor,
        CalculationTraceBuilder trace)
    {
        double s = isMajor ? section.SectionModulusZ.CubicMeters : section.SectionModulusY.CubicMeters;
        double z = isMajor ? section.PlasticModulusZ.CubicMeters : section.PlasticModulusY.CubicMeters;
        if (z <= 0.0)
        {
            z = s;
        }

        double mp = Math.Min(fyPa * z, 1.6 * fyPa * s);
        string axis = isMajor ? "Major" : "Minor";
        string mode = $"{axis}-Axis Yielding (Eq. F11-1)";

        trace.Add(
            "AISC 360-22 Section F11",
            $"{axis}-Axis Flexural Yielding",
            "Mn = min(Fy * Z, 1.6 * Fy * S)",
            string.Format(CultureInfo.InvariantCulture, "Fy = {0:F2} ksi", Stress.FromPascals(fyPa).ToKsi()),
            string.Format(CultureInfo.InvariantCulture, "Mn = {0:F2} kip-ft", Moment.FromNewtonMeters(mp).ToKipFeet()),
            mp);

        return (mp, mp, mode);
    }
}
