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
        ValidateShells(model, issues);
        ValidateSupports(model, issues);
        ValidateRigidDiaphragms(model, issues);
        ValidateLoads(model, issues);
        ValidateLoadCombinations(model, issues);

        if ((model.Members.Count > 0 || model.Shells.Count > 0) && model.Supports.Count == 0)
        {
            issues.Add(new ModelValidationIssue(
                ValidationSeverity.Error,
                "MODEL_NO_SUPPORTS",
                null,
                "Model contains structural elements but has no nodal supports."));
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

    private static void ValidateShells(StructuralModel model, List<ModelValidationIssue> issues)
    {
        foreach (ShellElement shell in model.Shells.Values)
        {
            if (!model.Materials.ContainsKey(shell.MaterialId))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "SHELL_MISSING_MATERIAL",
                    shell.Id,
                    $"Shell '{shell.Id}' references missing Material '{shell.MaterialId}'."));
            }

            bool allNodesExist = true;
            var nodes = new StructuralNode[shell.NodeIds.Count];
            for (int i = 0; i < shell.NodeIds.Count; i++)
            {
                string nid = shell.NodeIds[i];
                if (!model.Nodes.TryGetValue(nid, out StructuralNode? node))
                {
                    allNodesExist = false;
                    issues.Add(new ModelValidationIssue(
                        ValidationSeverity.Error,
                        "SHELL_MISSING_NODE",
                        shell.Id,
                        $"Shell '{shell.Id}' references missing Node '{nid}'."));
                }
                else
                {
                    nodes[i] = node;
                }
            }

            if (!allNodesExist)
            {
                continue;
            }

            if (nodes.Length == 3)
            {
                double area = ComputeTriangleArea(nodes[0], nodes[1], nodes[2]);
                if (area <= 1e-12)
                {
                    issues.Add(new ModelValidationIssue(
                        ValidationSeverity.Error,
                        "SHELL_DEGENERATE_GEOMETRY",
                        shell.Id,
                        $"Triangular shell '{shell.Id}' has zero or near-zero area ({area:E3} m²)."));
                }
            }
            else if (nodes.Length == 4)
            {
                // Diagonal cross product for mean normal
                double d13x = nodes[2].X.Meters - nodes[0].X.Meters;
                double d13y = nodes[2].Y.Meters - nodes[0].Y.Meters;
                double d13z = nodes[2].Z.Meters - nodes[0].Z.Meters;
                double d24x = nodes[3].X.Meters - nodes[1].X.Meters;
                double d24y = nodes[3].Y.Meters - nodes[1].Y.Meters;
                double d24z = nodes[3].Z.Meters - nodes[1].Z.Meters;

                double nx = (d13y * d24z) - (d13z * d24y);
                double ny = (d13z * d24x) - (d13x * d24z);
                double nz = (d13x * d24y) - (d13y * d24x);
                double nLen = Math.Sqrt((nx * nx) + (ny * ny) + (nz * nz));

                if (nLen <= 1e-12)
                {
                    issues.Add(new ModelValidationIssue(
                        ValidationSeverity.Error,
                        "SHELL_DEGENERATE_GEOMETRY",
                        shell.Id,
                        $"Quadrilateral shell '{shell.Id}' has zero or near-zero area."));
                    continue;
                }

                nx /= nLen;
                ny /= nLen;
                nz /= nLen;

                // Check all 4 corner sub-triangle signed areas along the mean normal (convexity & positive Jacobian)
                bool validConvex = true;
                for (int i = 0; i < 4; i++)
                {
                    StructuralNode a = nodes[i];
                    StructuralNode b = nodes[(i + 1) % 4];
                    StructuralNode c = nodes[(i + 3) % 4];
                    double ux = b.X.Meters - a.X.Meters;
                    double uy = b.Y.Meters - a.Y.Meters;
                    double uz = b.Z.Meters - a.Z.Meters;
                    double vx = c.X.Meters - a.X.Meters;
                    double vy = c.Y.Meters - a.Y.Meters;
                    double vz = c.Z.Meters - a.Z.Meters;

                    double cx = (uy * vz) - (uz * vy);
                    double cy = (uz * vx) - (ux * vz);
                    double cz = (ux * vy) - (uy * vx);
                    double signedDoubleArea = (cx * nx) + (cy * ny) + (cz * nz);
                    if (signedDoubleArea <= 1e-12)
                    {
                        validConvex = false;
                        break;
                    }
                }

                if (!validConvex)
                {
                    issues.Add(new ModelValidationIssue(
                        ValidationSeverity.Error,
                        "SHELL_NONCONVEX_OR_INVERTED",
                        shell.Id,
                        $"Quadrilateral shell '{shell.Id}' is non-convex, self-intersecting, or has inverted corner ordering."));
                }
            }
        }
    }

    private static double ComputeTriangleArea(StructuralNode a, StructuralNode b, StructuralNode c)
    {
        double ux = b.X.Meters - a.X.Meters;
        double uy = b.Y.Meters - a.Y.Meters;
        double uz = b.Z.Meters - a.Z.Meters;
        double vx = c.X.Meters - a.X.Meters;
        double vy = c.Y.Meters - a.Y.Meters;
        double vz = c.Z.Meters - a.Z.Meters;

        double cx = (uy * vz) - (uz * vy);
        double cy = (uz * vx) - (ux * vz);
        double cz = (ux * vy) - (uy * vx);
        return 0.5 * Math.Sqrt((cx * cx) + (cy * cy) + (cz * cz));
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

    private static void ValidateRigidDiaphragms(StructuralModel model, List<ModelValidationIssue> issues)
    {
        var constrainedSlavePlanes = new HashSet<(string NodeId, DiaphragmPlane Plane)>();

        foreach (RigidDiaphragm diaphragm in model.RigidDiaphragms.Values)
        {
            if (!model.Nodes.ContainsKey(diaphragm.MasterNodeId))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "DIAPHRAGM_MISSING_MASTER_NODE",
                    diaphragm.Id,
                    $"RigidDiaphragm '{diaphragm.Id}' references missing MasterNode '{diaphragm.MasterNodeId}'."));
            }

            foreach (string slaveId in diaphragm.SlaveNodeIds)
            {
                if (!model.Nodes.ContainsKey(slaveId))
                {
                    issues.Add(new ModelValidationIssue(
                        ValidationSeverity.Error,
                        "DIAPHRAGM_MISSING_SLAVE_NODE",
                        diaphragm.Id,
                        $"RigidDiaphragm '{diaphragm.Id}' references missing SlaveNode '{slaveId}'."));
                }

                if (!constrainedSlavePlanes.Add((slaveId, diaphragm.Plane)))
                {
                    issues.Add(new ModelValidationIssue(
                        ValidationSeverity.Error,
                        "DIAPHRAGM_DUPLICATE_SLAVE_NODE",
                        diaphragm.Id,
                        $"Node '{slaveId}' is assigned as a slave in multiple rigid diaphragms on plane '{diaphragm.Plane}'."));
                }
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

        foreach (AreaPressureLoad load in model.AreaPressureLoads.Values)
        {
            if (!model.LoadCases.ContainsKey(load.LoadCaseId))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "AREA_LOAD_MISSING_CASE",
                    load.Id,
                    $"AreaPressureLoad '{load.Id}' references missing LoadCase '{load.LoadCaseId}'."));
            }

            if (!model.Shells.TryGetValue(load.ShellId, out ShellElement? shell))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "AREA_LOAD_MISSING_SHELL",
                    load.Id,
                    $"AreaPressureLoad '{load.Id}' references missing Shell '{load.ShellId}'."));
            }
            else if (load.Distribution == AreaPressureDistribution.NodalVarying &&
                     (load.NodalPressures is null || load.NodalPressures.Count != shell.NodeIds.Count))
            {
                issues.Add(new ModelValidationIssue(
                    ValidationSeverity.Error,
                    "AREA_LOAD_NODAL_COUNT_MISMATCH",
                    load.Id,
                    $"AreaPressureLoad '{load.Id}' nodal pressure count does not match shell '{shell.Id}' node count ({shell.NodeIds.Count})."));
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
