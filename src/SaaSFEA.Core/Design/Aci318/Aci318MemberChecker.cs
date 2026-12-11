using SaaSFEA.Core.Design.Aisc360;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;

namespace SaaSFEA.Core.Design.Aci318;

/// <summary>
/// Aggregates the complete ACI 318-19 reinforced concrete beam code check (flexure + one-way shear).
/// </summary>
public sealed record Aci318BeamDesignResult(
    string MaterialName,
    Aci318BeamDemands Demands,
    Aci318BeamFlexureResult Flexure,
    Aci318BeamShearResult Shear,
    double GoverningDcr,
    string GoverningLimitState,
    bool IsPassing,
    CalculationTrace FullTrace);

/// <summary>
/// Entry point for performing ACI 318-19 reinforced concrete beam (flexure and shear) and column (P-M interaction) checks.
/// </summary>
public static class Aci318MemberChecker
{
    /// <summary>
    /// Evaluates a reinforced concrete beam for ACI 318-19 flexure and one-way shear.
    /// </summary>
    public static Aci318BeamDesignResult EvaluateBeam(
        Material concreteMaterial,
        Aci318BeamParameters parameters,
        Aci318BeamDemands demands)
    {
        ArgumentNullException.ThrowIfNull(concreteMaterial);
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(demands);

        Aci318BeamFlexureResult flexure = Aci318BeamFlexure.Evaluate(concreteMaterial, parameters, demands.FactoredMoment);
        Aci318BeamShearResult shear = Aci318BeamShear.Evaluate(concreteMaterial, parameters, demands.FactoredShear, demands.FactoredAxialForce);

        double governingDcr = flexure.DemandCapacityRatio;
        string governingLimitState = "ACI 318-19 Section 22.2 (Flexure)";

        if (shear.DemandCapacityRatio > governingDcr)
        {
            governingDcr = shear.DemandCapacityRatio;
            governingLimitState = "ACI 318-19 Section 22.5 (One-Way Shear)";
        }

        var fullTrace = new CalculationTraceBuilder();
        fullTrace.AddRange(flexure.Trace);
        fullTrace.AddRange(shear.Trace);

        return new Aci318BeamDesignResult(
            MaterialName: concreteMaterial.Name,
            Demands: demands,
            Flexure: flexure,
            Shear: shear,
            GoverningDcr: governingDcr,
            GoverningLimitState: governingLimitState,
            IsPassing: flexure.IsPassing && shear.IsPassing,
            FullTrace: fullTrace.Build());
    }

    /// <summary>
    /// Evaluates a solved <see cref="FrameMember"/> as an ACI 318-19 reinforced concrete beam.
    /// </summary>
    public static Aci318BeamDesignResult EvaluateBeamMember(
        StructuralModel model,
        FrameMember member,
        MemberResult memberResult,
        Aci318BeamParameters parameters,
        string? loadCombinationId = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(memberResult);
        ArgumentNullException.ThrowIfNull(parameters);

        if (!model.Materials.TryGetValue(member.MaterialId, out Material? material))
        {
            throw new KeyNotFoundException($"Material '{member.MaterialId}' was not found in the model.");
        }

        Aci318BeamDemands demands = Aci318BeamDemands.FromMemberResult(memberResult, loadCombinationId);
        return EvaluateBeam(material, parameters, demands);
    }

    /// <summary>
    /// Evaluates a reinforced concrete column for ACI 318-19 P-M interaction.
    /// </summary>
    public static Aci318ColumnResult EvaluateColumn(
        Material concreteMaterial,
        Aci318ColumnParameters parameters,
        Aci318ColumnDemands demands)
    {
        return Aci318ColumnInteraction.Evaluate(concreteMaterial, parameters, demands);
    }

    /// <summary>
    /// Evaluates a solved <see cref="FrameMember"/> as an ACI 318-19 reinforced concrete column.
    /// </summary>
    public static Aci318ColumnResult EvaluateColumnMember(
        StructuralModel model,
        FrameMember member,
        MemberResult memberResult,
        Aci318ColumnParameters parameters,
        string? loadCombinationId = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(memberResult);
        ArgumentNullException.ThrowIfNull(parameters);

        if (!model.Materials.TryGetValue(member.MaterialId, out Material? material))
        {
            throw new KeyNotFoundException($"Material '{member.MaterialId}' was not found in the model.");
        }

        Aci318ColumnDemands demands = Aci318ColumnDemands.FromMemberResult(memberResult, loadCombinationId);
        return EvaluateColumn(material, parameters, demands);
    }
}
