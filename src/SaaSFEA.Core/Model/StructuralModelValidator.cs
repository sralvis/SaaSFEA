using SaaSFEA.Core.Units;

namespace SaaSFEA.Core.Model;

/// <summary>
/// Severity level for a structural model validation issue.
/// </summary>
public enum ValidationSeverity
{
    /// <summary>Non-fatal advisory warning.</summary>
    Warning = 0,

    /// <summary>Fatal error that prevents valid structural analysis.</summary>
    Error = 1,
}

/// <summary>
/// Represents a single validation diagnostic on a <see cref="StructuralModel"/>.
/// </summary>
/// <param name="Severity">Issue severity.</param>
/// <param name="Code">Stable machine-readable diagnostic code.</param>
/// <param name="EntityId">Optional identifier of the offending entity.</param>
/// <param name="Message">Human-readable description of the issue.</param>
public sealed record ModelValidationIssue(
    ValidationSeverity Severity,
    string Code,
    string? EntityId,
    string Message);

/// <summary>
/// Aggregates all validation diagnostics produced for a <see cref="StructuralModel"/>.
/// </summary>
public sealed record ModelValidationResult
{
    /// <summary>Gets all validation issues (errors and warnings).</summary>
    public IReadOnlyList<ModelValidationIssue> Issues { get; }

    /// <summary>Gets whether the model has zero <see cref="ValidationSeverity.Error"/> diagnostics.</summary>
    public bool IsValid => Issues.All(i => i.Severity != ValidationSeverity.Error);

    /// <summary>Gets only error-level diagnostics.</summary>
    public IReadOnlyList<ModelValidationIssue> Errors =>
        Issues.Where(i => i.Severity == ValidationSeverity.Error).ToList();

    /// <summary>Gets only warning-level diagnostics.</summary>
    public IReadOnlyList<ModelValidationIssue> Warnings =>
        Issues.Where(i => i.Severity == ValidationSeverity.Warning).ToList();

    /// <summary>
    /// Initializes a new <see cref="ModelValidationResult"/>.
    /// </summary>
    public ModelValidationResult(IReadOnlyList<ModelValidationIssue> issues)
    {
        Issues = issues ?? throw new ArgumentNullException(nameof(issues));
    }
}

/// <summary>
/// Validates referential integrity, geometry, releases, offsets, and boundary conditions of a <see cref="StructuralModel"/>.
/// </summary>
public static class StructuralModelValidator
{
    /// <summary>
    /// Validates the specified <see cref="StructuralModel"/> and returns a <see cref="ModelValidationResult"/>.
    /// </summary>
    public static ModelValidationResult Validate(StructuralModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var issues = new List<ModelValidationIssue>();

        if (!double.IsFinite(model.Metadata.GravityMetersPerSecondSquared) ||
            model.Metadata.GravityMetersPerSecondSquared < 0.0)
        {
            issues.Add(new ModelValidationIssue(
                ValidationSeverity.Error,
                "MODEL_INVALID_GRAVITY",
                null,
                "Gravitational acceleration must be finite and non-negative."));
        }

        ValidateMembers(model, issues);
        ValidateSupports(model, issues);
        ValidateLoads(model, issues);
        ValidateLoadCombinations(model, issues);

        if (model.Members.Count > 0 && model.Supports.Count == 0)
        {
            issues.Add(new ModelValidationIssue(
                ValidationSeverity.Error,
                "MODEL_NO_SUPPORTS",
                null,
                "Model contains members but has no nodal supports."));
        }

        return new ModelValidationResult(issues);
    }

    private static void ValidateMembers(StructuralModel model, List<ModelValidationIssue> issues)
    {
        foreach (FrameMember member in model.Members.Values)
        {
            bool hasStart = model.Nodes.TryGetValue(member.StartNodeId, out StructuralNode? startNode);
            bool hasEnd = model.Nodes.TryGetValue(member.EndNodeId, out StructuralNode? endNode);

            if (!hasStart)
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "MEMBER_MISSING_START_NODE",
                    member.Id,
                    $"Member '{member.Id}' references missing StartNode '{member.StartNodeId}'."));
            }

            if (!hasEnd)
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "MEMBER_MISSING_END_NODE",
                    member.Id,
                    $"Member '{member.Id}' references missing EndNode '{member.EndNodeId}'."));
            }

            if (!model.Materials.ContainsKey(member.MaterialId))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "MEMBER_MISSING_MATERIAL",
                    member.Id,
                    $"Member '{member.Id}' references missing Material '{member.MaterialId}'."));
            }

            if (!model.CrossSections.ContainsKey(member.CrossSectionId))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "MEMBER_MISSING_SECTION",
                    member.Id,
                    $"Member '{member.Id}' references missing CrossSection '{member.CrossSectionId}'."));
            }

            if (hasStart && hasEnd && startNode is not null && endNode is not null)
            {
                double lengthMeters = startNode.DistanceTo(endNode).Meters;
                if (lengthMeters <= GeometryGuard.DefaultLengthToleranceMeters)
                {
                    issues.Add(new ModelValidationIssue(
                        ValidationSeverity.Error,
                        "MEMBER_ZERO_LENGTH",
                        member.Id,
                        $"Member '{member.Id}' has zero or near-zero length ({lengthMeters:E3} m)."));
                }
                else
                {
                    double totalOffset = member.RigidOffsets.StartOffset.Meters + member.RigidOffsets.EndOffset.Meters;
                    if (totalOffset >= lengthMeters - GeometryGuard.DefaultLengthToleranceMeters)
                    {
                        issues.Add(new ModelValidationIssue(
                            ValidationSeverity.Error,
                            "MEMBER_OFFSETS_EXCEED_LENGTH",
                            member.Id,
                            $"Member '{member.Id}' rigid offsets ({totalOffset:G4} m) meet or exceed member length ({lengthMeters:G4} m)."));
                    }

                    if (member.OrientationNodeId is not null)
                    {
                        if (!model.Nodes.TryGetValue(member.OrientationNodeId, out StructuralNode? kNode))
                        {
                            issues.Add(new ModelValidationIssue(
                                ValidationSeverity.Error,
                                "MEMBER_MISSING_K_NODE",
                                member.Id,
                                $"Member '{member.Id}' references missing OrientationNode '{member.OrientationNodeId}'."));
                        }
                        else if (IsCollinear(startNode, endNode, kNode))
                        {
                            issues.Add(new ModelValidationIssue(
                                ValidationSeverity.Error,
                                "MEMBER_COLLINEAR_K_NODE",
                                member.Id,
                                $"Member '{member.Id}' OrientationNode '{kNode.Id}' is collinear with member axis I-J."));
                        }
                    }
                }
            }
        }
    }

    private static bool IsCollinear(StructuralNode i, StructuralNode j, StructuralNode k)
    {
        double ux = j.X.Meters - i.X.Meters;
        double uy = j.Y.Meters - i.Y.Meters;
        double uz = j.Z.Meters - i.Z.Meters;
        double vx = k.X.Meters - i.X.Meters;
        double vy = k.Y.Meters - i.Y.Meters;
        double vz = k.Z.Meters - i.Z.Meters;

        double uLen = Math.Sqrt((ux * ux) + (uy * uy) + (uz * uz));
        double vLen = Math.Sqrt((vx * vx) + (vy * vy) + (vz * vz));
        if (uLen <= GeometryGuard.DefaultLengthToleranceMeters || vLen <= GeometryGuard.DefaultLengthToleranceMeters)
        {
            return true;
        }

        double cx = (uy * vz) - (uz * vy);
        double cy = (uz * vx) - (ux * vz);
        double cz = (ux * vy) - (uy * vx);
        double crossNorm = Math.Sqrt((cx * cx) + (cy * cy) + (cz * cz));

        return (crossNorm / (uLen * vLen)) <= 1e-8;
    }

    private static void ValidateSupports(StructuralModel model, List<ModelValidationIssue> issues)
    {
        foreach (NodalSupport support in model.Supports.Values)
        {
            if (!model.Nodes.ContainsKey(support.NodeId))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "SUPPORT_MISSING_NODE",
                    support.Id,
                    $"Support '{support.Id}' references missing Node '{support.NodeId}'."));
            }

            if (!support.HasAnyRestraintOrSpring)
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Warning,
                    "SUPPORT_NO_RESTRAINT",
                    support.Id,
                    $"Support '{support.Id}' on Node '{support.NodeId}' has no restrained DOFs or positive springs."));
            }
        }
    }

    private static void ValidateLoads(StructuralModel model, List<ModelValidationIssue> issues)
    {
        foreach (NodalLoad load in model.NodalLoads.Values)
        {
            if (!model.LoadCases.ContainsKey(load.LoadCaseId))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "NODAL_LOAD_MISSING_CASE",
                    load.Id,
                    $"NodalLoad '{load.Id}' references missing LoadCase '{load.LoadCaseId}'."));
            }

            if (!model.Nodes.ContainsKey(load.NodeId))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "NODAL_LOAD_MISSING_NODE",
                    load.Id,
                    $"NodalLoad '{load.Id}' references missing Node '{load.NodeId}'."));
            }
        }

        foreach (MemberPointLoad load in model.MemberPointLoads.Values)
        {
            if (!model.LoadCases.ContainsKey(load.LoadCaseId))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "MEMBER_POINT_LOAD_MISSING_CASE",
                    load.Id,
                    $"MemberPointLoad '{load.Id}' references missing LoadCase '{load.LoadCaseId}'."));
            }

            if (!model.Members.ContainsKey(load.MemberId))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "MEMBER_POINT_LOAD_MISSING_MEMBER",
                    load.Id,
                    $"MemberPointLoad '{load.Id}' references missing Member '{load.MemberId}'."));
            }
        }

        foreach (MemberDistributedLoad load in model.MemberDistributedLoads.Values)
        {
            if (!model.LoadCases.ContainsKey(load.LoadCaseId))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "MEMBER_DIST_LOAD_MISSING_CASE",
                    load.Id,
                    $"MemberDistributedLoad '{load.Id}' references missing LoadCase '{load.LoadCaseId}'."));
            }

            if (!model.Members.ContainsKey(load.MemberId))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "MEMBER_DIST_LOAD_MISSING_MEMBER",
                    load.Id,
                    $"MemberDistributedLoad '{load.Id}' references missing Member '{load.MemberId}'."));
            }
        }

        foreach (MemberThermalLoad load in model.MemberThermalLoads.Values)
        {
            if (!model.LoadCases.ContainsKey(load.LoadCaseId))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "MEMBER_THERMAL_LOAD_MISSING_CASE",
                    load.Id,
                    $"MemberThermalLoad '{load.Id}' references missing LoadCase '{load.LoadCaseId}'."));
            }

            if (!model.Members.ContainsKey(load.MemberId))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "MEMBER_THERMAL_LOAD_MISSING_MEMBER",
                    load.Id,
                    $"MemberThermalLoad '{load.Id}' references missing Member '{load.MemberId}'."));
            }
        }
    }

    private static void ValidateLoadCombinations(StructuralModel model, List<ModelValidationIssue> issues)
    {
        foreach (LoadCombination combo in model.LoadCombinations.Values)
        {
            foreach (LoadCaseFactor factor in combo.Factors)
            {
                if (!model.LoadCases.ContainsKey(factor.LoadCaseId))
                {
                    issues.Add(new ModelValidationIssue(
                        ValidationSeverity.Error,
                        "COMBO_MISSING_LOAD_CASE",
                        combo.Id,
                        $"LoadCombination '{combo.Id}' references missing LoadCase '{factor.LoadCaseId}'."));
                }
            }
        }
    }
}
