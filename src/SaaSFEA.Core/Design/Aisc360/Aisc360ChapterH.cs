using System.Globalization;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aisc360;

/// <summary>
/// Result of ANSI/AISC 360-22 Chapter H combined axial and biaxial flexure interaction check (Section H1.1 / H1.2).
/// </summary>
public sealed record ChapterHResult(
    bool IsAxialTension,
    double AxialRatio,
    double MajorFlexureRatio,
    double MinorFlexureRatio,
    string GoverningEquation,
    double InteractionRatio,
    bool IsPassing,
    CalculationTrace Trace);

/// <summary>
/// Evaluates ANSI/AISC 360-22 Chapter H combined axial force and biaxial flexure interaction (Eq. H1-1a and H1-1b).
/// </summary>
public static class Aisc360ChapterH
{
    /// <summary>
    /// Computes the combined axial-flexural interaction ratio per ANSI/AISC 360-22 Equations H1-1a and H1-1b.
    /// </summary>
    /// <param name="axialForce">Required axial force (positive = tension, negative = compression).</param>
    /// <param name="majorMoment">Required major-axis bending moment (<c>M_rx</c>).</param>
    /// <param name="minorMoment">Required minor-axis bending moment (<c>M_ry</c>).</param>
    /// <param name="chapterD">Available tensile strength from Chapter D.</param>
    /// <param name="chapterE">Available compressive strength from Chapter E.</param>
    /// <param name="chapterF">Available major- and minor-axis flexural strengths from Chapter F.</param>
    public static ChapterHResult Evaluate(
        Force axialForce,
        Moment majorMoment,
        Moment minorMoment,
        ChapterDResult chapterD,
        ChapterEResult chapterE,
        ChapterFResult chapterF)
    {
        ArgumentNullException.ThrowIfNull(chapterD);
        ArgumentNullException.ThrowIfNull(chapterE);
        ArgumentNullException.ThrowIfNull(chapterF);

        bool isTension = axialForce.Newtons > 0.0;
        double prN = Math.Abs(axialForce.Newtons);
        Force pc = isTension ? chapterD.AvailableStrength : chapterE.AvailableStrength;

        double mrxNm = Math.Abs(majorMoment.NewtonMeters);
        double mryNm = Math.Abs(minorMoment.NewtonMeters);
        Moment mcx = chapterF.MajorAvailableStrength;
        Moment mcy = chapterF.MinorAvailableStrength;

        double axialRatio = prN == 0.0
            ? 0.0
            : (pc.Newtons > 0.0 ? prN / pc.Newtons : double.PositiveInfinity);
        double majorFlexRatio = mrxNm == 0.0
            ? 0.0
            : (mcx.NewtonMeters > 0.0 ? mrxNm / mcx.NewtonMeters : double.PositiveInfinity);
        double minorFlexRatio = mryNm == 0.0
            ? 0.0
            : (mcy.NewtonMeters > 0.0 ? mryNm / mcy.NewtonMeters : double.PositiveInfinity);

        var trace = new CalculationTraceBuilder();
        double interaction;
        string equation;

        if (axialRatio >= 0.2)
        {
            // Eq. H1-1a
            equation = "AISC 360-22 Eq. H1-1a";
            interaction = axialRatio + ((8.0 / 9.0) * (majorFlexRatio + minorFlexRatio));
            trace.Add(
                equation,
                "Combined Axial & Biaxial Flexure Interaction (Pr/Pc >= 0.2)",
                "Unity = (Pr / Pc) + (8/9) * (Mrx / Mcx + Mry / Mcy) <= 1.0",
                string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:F4} + (8/9) * ({1:F4} + {2:F4})  [Axial: {3}]",
                    axialRatio,
                    majorFlexRatio,
                    minorFlexRatio,
                    isTension ? "Tension" : "Compression"),
                string.Format(CultureInfo.InvariantCulture, "Interaction = {0:F4} ({1})", interaction, interaction <= 1.0 ? "PASS" : "FAIL"),
                interaction);
        }
        else
        {
            // Eq. H1-1b
            equation = "AISC 360-22 Eq. H1-1b";
            interaction = (axialRatio * 0.5) + majorFlexRatio + minorFlexRatio;
            trace.Add(
                equation,
                "Combined Axial & Biaxial Flexure Interaction (Pr/Pc < 0.2)",
                "Unity = (Pr / (2 * Pc)) + (Mrx / Mcx + Mry / Mcy) <= 1.0",
                string.Format(
                    CultureInfo.InvariantCulture,
                    "({0:F4} / 2) + {1:F4} + {2:F4}  [Axial: {3}]",
                    axialRatio,
                    majorFlexRatio,
                    minorFlexRatio,
                    prN == 0.0 ? "None" : (isTension ? "Tension" : "Compression")),
                string.Format(CultureInfo.InvariantCulture, "Interaction = {0:F4} ({1})", interaction, interaction <= 1.0 ? "PASS" : "FAIL"),
                interaction);
        }

        return new ChapterHResult(
            isTension,
            axialRatio,
            majorFlexRatio,
            minorFlexRatio,
            equation,
            interaction,
            interaction <= 1.0,
            trace.Build());
    }
}
