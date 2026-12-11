using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Design.Aisc360;

/// <summary>
/// Aggregates the complete ANSI/AISC 360-22 hot-rolled steel code check across Chapters B, D, E, F, G, and H,
/// including governing demand-to-capacity ratio (DCR) and structured step-by-step calculation trace.
/// </summary>
public sealed record Aisc360DesignResult(
    string SectionName,
    string MaterialName,
    Aisc360DesignMethod DesignMethod,
    Length MemberLength,
    Aisc360MemberDemands Demands,
    ChapterBResult ChapterB,
    ChapterDResult ChapterD,
    ChapterEResult ChapterE,
    ChapterFResult ChapterF,
    ChapterGResult ChapterG,
    ChapterHResult ChapterH,
    double GoverningDcr,
    string GoverningLimitState,
    bool IsPassing,
    CalculationTrace FullTrace);

/// <summary>
/// Entry point for performing complete ANSI/AISC 360-22 (LRFD and ASD) hot-rolled steel member design checks.
/// </summary>
public static class Aisc360MemberChecker
{
    /// <summary>
    /// Evaluates a hot-rolled steel member against ANSI/AISC 360-22 Chapters B, D, E, F, G, and H
    /// for the specified <paramref name="demands"/> and <paramref name="parameters"/>.
    /// </summary>
    public static Aisc360DesignResult Evaluate(
        CrossSection section,
        Material material,
        Length memberLength,
        Aisc360MemberDemands demands,
        Aisc360MemberParameters? parameters = null)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(demands);
        GeometryGuard.EnsureNonNegative(memberLength);

        Aisc360MemberParameters p = parameters ?? Aisc360MemberParameters.DefaultLrfd;
        p.Validate();

        ChapterBResult chB = Aisc360ChapterB.Evaluate(section, material, p);

        Force tensionDemand = demands.AxialForce.Newtons > 0.0 ? demands.AxialForce : Force.Zero;
        Force compressionDemand = demands.AxialForce.Newtons < 0.0 ? -demands.AxialForce : Force.Zero;

        ChapterDResult chD = Aisc360ChapterD.Evaluate(section, material, memberLength, tensionDemand, p);
        ChapterEResult chE = Aisc360ChapterE.Evaluate(section, material, memberLength, compressionDemand, chB, p);
        ChapterFResult chF = Aisc360ChapterF.Evaluate(
            section,
            material,
            memberLength,
            demands.MajorAxisMoment,
            demands.MinorAxisMoment,
            chB,
            p,
            demands.MajorMomentProfile);
        ChapterGResult chG = Aisc360ChapterG.Evaluate(
            section,
            material,
            memberLength,
            demands.MajorAxisShear,
            demands.MinorAxisShear,
            chB,
            p);
        ChapterHResult chH = Aisc360ChapterH.Evaluate(
            demands.AxialForce,
            demands.MajorAxisMoment,
            demands.MinorAxisMoment,
            chD,
            chE,
            chF);

        // Determine governing DCR across Chapter H interaction and Chapter G major/minor shear
        double governingDcr = chH.InteractionRatio;
        string governingLimitState = chH.GoverningEquation;

        if (chG.MajorDemandCapacityRatio > governingDcr)
        {
            governingDcr = chG.MajorDemandCapacityRatio;
            governingLimitState = "AISC 360-22 Chapter G (Major-Axis Shear)";
        }

        if (chG.MinorDemandCapacityRatio > governingDcr)
        {
            governingDcr = chG.MinorDemandCapacityRatio;
            governingLimitState = "AISC 360-22 Chapter G (Minor-Axis Shear)";
        }

        var fullTrace = new CalculationTraceBuilder();
        fullTrace.AddRange(chB.Trace);
        fullTrace.AddRange(chD.Trace);
        fullTrace.AddRange(chE.Trace);
        fullTrace.AddRange(chF.Trace);
        fullTrace.AddRange(chG.Trace);
        fullTrace.AddRange(chH.Trace);

        return new Aisc360DesignResult(
            section.Name,
            material.Name,
            p.DesignMethod,
            memberLength,
            demands,
            chB,
            chD,
            chE,
            chF,
            chG,
            chH,
            governingDcr,
            governingLimitState,
            governingDcr <= 1.0,
            fullTrace.Build());
    }

    /// <summary>
    /// Evaluates a solved <see cref="FrameMember"/> from a <see cref="StructuralModel"/> using its recovered
    /// <see cref="MemberResult"/>.
    /// </summary>
    public static Aisc360DesignResult EvaluateMember(
        StructuralModel model,
        FrameMember member,
        MemberResult memberResult,
        Aisc360MemberParameters? parameters = null,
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

        Aisc360MemberDemands demands = Aisc360MemberDemands.FromMemberResult(memberResult, loadCombinationId);
        return Evaluate(section, material, memberResult.Length, demands, parameters);
    }
}
