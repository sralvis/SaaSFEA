using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Web.Components.Spreadsheets;

/// <summary>
/// Maps <see cref="StructuralModelValidator"/> diagnostics and structural modeling checks
/// onto exact <c>(RowKey, ColumnKey)</c> spreadsheet cells for per-cell validation highlighting.
/// </summary>
public static class SpreadsheetValidationHelper
{
    /// <summary>Gets cell validations for the Nodes spreadsheet.</summary>
    public static Dictionary<(string RowKey, string ColKey), SpreadsheetCellValidation> ForNodes(
        StructuralModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var map = new Dictionary<(string, string), SpreadsheetCellValidation>();
        List<StructuralNode> nodes = model.Nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal).ToList();

        for (int i = 0; i < nodes.Count; i++)
        {
            for (int j = i + 1; j < nodes.Count; j++)
            {
                if (nodes[i].DistanceTo(nodes[j]).Meters <= GeometryGuard.DefaultLengthToleranceMeters)
                {
                    var warnA = new SpreadsheetCellValidation(
                        SpreadsheetValidationSeverity.Warning,
                        $"Node '{nodes[i].Id}' has identical coordinates to Node '{nodes[j].Id}'.");
                    var warnB = new SpreadsheetCellValidation(
                        SpreadsheetValidationSeverity.Warning,
                        $"Node '{nodes[j].Id}' has identical coordinates to Node '{nodes[i].Id}'.");

                    map[(nodes[i].Id, "X")] = warnA;
                    map[(nodes[i].Id, "Y")] = warnA;
                    map[(nodes[i].Id, "Z")] = warnA;
                    map[(nodes[j].Id, "X")] = warnB;
                    map[(nodes[j].Id, "Y")] = warnB;
                    map[(nodes[j].Id, "Z")] = warnB;
                }
            }
        }

        return map;
    }

    /// <summary>Gets cell validations for the Supports/Springs spreadsheet.</summary>
    public static Dictionary<(string RowKey, string ColKey), SpreadsheetCellValidation> ForSupports(
        StructuralModel model,
        ModelValidationResult validation)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(validation);
        var map = new Dictionary<(string, string), SpreadsheetCellValidation>();

        foreach (ModelValidationIssue issue in validation.Issues)
        {
            if (string.IsNullOrEmpty(issue.EntityId))
            {
                continue;
            }

            SpreadsheetValidationSeverity sev = ToSeverity(issue.Severity);
            var cellVal = new SpreadsheetCellValidation(sev, issue.Message);
            switch (issue.Code)
            {
                case "SUPPORT_MISSING_NODE":
                    map[(issue.EntityId, "NodeId")] = cellVal;
                    break;
                case "SUPPORT_NO_RESTRAINT":
                    map[(issue.EntityId, "Dx")] = cellVal;
                    map[(issue.EntityId, "Dy")] = cellVal;
                    map[(issue.EntityId, "Dz")] = cellVal;
                    break;
            }
        }

        // Flag duplicate supports targeting the same NodeId as advisory warnings.
        foreach (IGrouping<string, NodalSupport> group in model.Supports.Values.GroupBy(s => s.NodeId, StringComparer.Ordinal))
        {
            if (group.Count() > 1)
            {
                foreach (NodalSupport sup in group)
                {
                    if (!map.ContainsKey((sup.Id, "NodeId")))
                    {
                        map[(sup.Id, "NodeId")] = new SpreadsheetCellValidation(
                            SpreadsheetValidationSeverity.Warning,
                            $"Multiple supports reference Node '{sup.NodeId}'. Restraints/springs combine additively.");
                    }
                }
            }
        }

        return map;
    }

    /// <summary>Gets cell validations for the Members spreadsheet.</summary>
    public static Dictionary<(string RowKey, string ColKey), SpreadsheetCellValidation> ForMembers(
        ModelValidationResult validation)
    {
        ArgumentNullException.ThrowIfNull(validation);
        var map = new Dictionary<(string, string), SpreadsheetCellValidation>();

        foreach (ModelValidationIssue issue in validation.Issues)
        {
            if (string.IsNullOrEmpty(issue.EntityId))
            {
                continue;
            }

            var cellVal = new SpreadsheetCellValidation(ToSeverity(issue.Severity), issue.Message);
            switch (issue.Code)
            {
                case "MEMBER_MISSING_START_NODE":
                    map[(issue.EntityId, "StartNodeId")] = cellVal;
                    break;
                case "MEMBER_MISSING_END_NODE":
                    map[(issue.EntityId, "EndNodeId")] = cellVal;
                    break;
                case "MEMBER_MISSING_MATERIAL":
                    map[(issue.EntityId, "MaterialId")] = cellVal;
                    break;
                case "MEMBER_MISSING_SECTION":
                    map[(issue.EntityId, "CrossSectionId")] = cellVal;
                    break;
                case "MEMBER_ZERO_LENGTH":
                    map[(issue.EntityId, "StartNodeId")] = cellVal;
                    map[(issue.EntityId, "EndNodeId")] = cellVal;
                    map[(issue.EntityId, "Length")] = cellVal;
                    break;
                case "MEMBER_MISSING_K_NODE":
                case "MEMBER_COLLINEAR_K_NODE":
                    map[(issue.EntityId, "OrientationNodeId")] = cellVal;
                    break;
                case "MEMBER_OFFSETS_EXCEED_LENGTH":
                    map[(issue.EntityId, "ReleasesSummary")] = cellVal;
                    break;
            }
        }

        return map;
    }

    /// <summary>Gets cell validations for the End Releases &amp; Rigid Offsets spreadsheet.</summary>
    public static Dictionary<(string RowKey, string ColKey), SpreadsheetCellValidation> ForEndReleases(
        StructuralModel model,
        ModelValidationResult validation,
        AnalysisDimension dimension)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(validation);
        var map = new Dictionary<(string, string), SpreadsheetCellValidation>();

        foreach (ModelValidationIssue issue in validation.Issues)
        {
            if (string.IsNullOrEmpty(issue.EntityId))
            {
                continue;
            }

            if (issue.Code == "MEMBER_OFFSETS_EXCEED_LENGTH")
            {
                var cellVal = new SpreadsheetCellValidation(ToSeverity(issue.Severity), issue.Message);
                map[(issue.EntityId, "StartOffset")] = cellVal;
                map[(issue.EntityId, "EndOffset")] = cellVal;
            }
        }

        foreach (FrameMember mem in model.Members.Values)
        {
            if (mem.StartReleases.ReleaseFx && mem.EndReleases.ReleaseFx)
            {
                var warn = new SpreadsheetCellValidation(
                    SpreadsheetValidationSeverity.Warning,
                    $"Member '{mem.Id}' releases axial force Fx at both ends, creating an axial mechanism.");
                map[(mem.Id, "I_Fx")] = warn;
                map[(mem.Id, "J_Fx")] = warn;
            }

            if (dimension == AnalysisDimension.Space3D &&
                mem.MemberType == FrameMemberType.Frame &&
                mem.StartReleases.ReleaseMx &&
                mem.EndReleases.ReleaseMx)
            {
                var warn = new SpreadsheetCellValidation(
                    SpreadsheetValidationSeverity.Warning,
                    $"Member '{mem.Id}' releases torsion Mx at both ends, which can cause a 3D torsional mechanism.");
                map[(mem.Id, "I_Mx")] = warn;
                map[(mem.Id, "J_Mx")] = warn;
            }
        }

        return map;
    }

    /// <summary>Gets cell validations for the Nodal Loads spreadsheet.</summary>
    public static Dictionary<(string RowKey, string ColKey), SpreadsheetCellValidation> ForNodalLoads(
        ModelValidationResult validation)
    {
        ArgumentNullException.ThrowIfNull(validation);
        var map = new Dictionary<(string, string), SpreadsheetCellValidation>();

        foreach (ModelValidationIssue issue in validation.Issues)
        {
            if (string.IsNullOrEmpty(issue.EntityId))
            {
                continue;
            }

            var cellVal = new SpreadsheetCellValidation(ToSeverity(issue.Severity), issue.Message);
            switch (issue.Code)
            {
                case "NODAL_LOAD_MISSING_CASE":
                    map[(issue.EntityId, "LoadCaseId")] = cellVal;
                    break;
                case "NODAL_LOAD_MISSING_NODE":
                    map[(issue.EntityId, "NodeId")] = cellVal;
                    break;
            }
        }

        return map;
    }

    /// <summary>Gets cell validations for Member Distributed, Point, or Thermal Loads spreadsheets.</summary>
    public static Dictionary<(string RowKey, string ColKey), SpreadsheetCellValidation> ForMemberLoads(
        ModelValidationResult validation,
        string missingCaseCode,
        string missingMemberCode)
    {
        ArgumentNullException.ThrowIfNull(validation);
        var map = new Dictionary<(string, string), SpreadsheetCellValidation>();

        foreach (ModelValidationIssue issue in validation.Issues)
        {
            if (string.IsNullOrEmpty(issue.EntityId))
            {
                continue;
            }

            var cellVal = new SpreadsheetCellValidation(ToSeverity(issue.Severity), issue.Message);
            if (issue.Code == missingCaseCode)
            {
                map[(issue.EntityId, "LoadCaseId")] = cellVal;
            }
            else if (issue.Code == missingMemberCode)
            {
                map[(issue.EntityId, "MemberId")] = cellVal;
            }
        }

        return map;
    }

    /// <summary>Gets cell validations for the Load Combinations spreadsheet.</summary>
    public static Dictionary<(string RowKey, string ColKey), SpreadsheetCellValidation> ForLoadCombinations(
        ModelValidationResult validation)
    {
        ArgumentNullException.ThrowIfNull(validation);
        var map = new Dictionary<(string, string), SpreadsheetCellValidation>();

        foreach (ModelValidationIssue issue in validation.Issues)
        {
            if (string.IsNullOrEmpty(issue.EntityId))
            {
                continue;
            }

            if (issue.Code == "COMBO_MISSING_LOAD_CASE")
            {
                map[(issue.EntityId, "Formula")] = new SpreadsheetCellValidation(
                    ToSeverity(issue.Severity),
                    issue.Message);
            }
        }

        return map;
    }

    /// <summary>Gets cell validations for the Plate / Shell Elements spreadsheet.</summary>
    public static Dictionary<(string RowKey, string ColKey), SpreadsheetCellValidation> ForShells(
        ModelValidationResult validation)
    {
        ArgumentNullException.ThrowIfNull(validation);
        var map = new Dictionary<(string, string), SpreadsheetCellValidation>();

        foreach (ModelValidationIssue issue in validation.Issues)
        {
            if (string.IsNullOrEmpty(issue.EntityId))
            {
                continue;
            }

            var cellVal = new SpreadsheetCellValidation(ToSeverity(issue.Severity), issue.Message);
            switch (issue.Code)
            {
                case "SHELL_MISSING_MATERIAL":
                    map[(issue.EntityId, "MaterialId")] = cellVal;
                    break;
                case "SHELL_MISSING_NODE":
                case "SHELL_DEGENERATE_GEOMETRY":
                case "SHELL_NONCONVEX_OR_INVERTED":
                    map[(issue.EntityId, "Nodes")] = cellVal;
                    break;
            }
        }

        return map;
    }

    /// <summary>Gets cell validations for the Rigid Diaphragms spreadsheet.</summary>
    public static Dictionary<(string RowKey, string ColKey), SpreadsheetCellValidation> ForRigidDiaphragms(
        ModelValidationResult validation)
    {
        ArgumentNullException.ThrowIfNull(validation);
        var map = new Dictionary<(string, string), SpreadsheetCellValidation>();

        foreach (ModelValidationIssue issue in validation.Issues)
        {
            if (string.IsNullOrEmpty(issue.EntityId))
            {
                continue;
            }

            var cellVal = new SpreadsheetCellValidation(ToSeverity(issue.Severity), issue.Message);
            switch (issue.Code)
            {
                case "DIAPHRAGM_MISSING_MASTER_NODE":
                    map[(issue.EntityId, "MasterNodeId")] = cellVal;
                    break;
                case "DIAPHRAGM_MISSING_SLAVE_NODE":
                case "DIAPHRAGM_DUPLICATE_SLAVE_NODE":
                    map[(issue.EntityId, "SlaveNodes")] = cellVal;
                    break;
            }
        }

        return map;
    }

    /// <summary>Gets cell validations for the Area / Surface Pressure Loads spreadsheet.</summary>
    public static Dictionary<(string RowKey, string ColKey), SpreadsheetCellValidation> ForAreaPressureLoads(
        ModelValidationResult validation)
    {
        ArgumentNullException.ThrowIfNull(validation);
        var map = new Dictionary<(string, string), SpreadsheetCellValidation>();

        foreach (ModelValidationIssue issue in validation.Issues)
        {
            if (string.IsNullOrEmpty(issue.EntityId))
            {
                continue;
            }

            var cellVal = new SpreadsheetCellValidation(ToSeverity(issue.Severity), issue.Message);
            switch (issue.Code)
            {
                case "AREA_LOAD_MISSING_CASE":
                    map[(issue.EntityId, "LoadCaseId")] = cellVal;
                    break;
                case "AREA_LOAD_MISSING_SHELL":
                    map[(issue.EntityId, "ShellId")] = cellVal;
                    break;
                case "AREA_LOAD_NODAL_COUNT_MISMATCH":
                    map[(issue.EntityId, "Distribution")] = cellVal;
                    break;
            }
        }

        return map;
    }

    private static SpreadsheetValidationSeverity ToSeverity(ValidationSeverity severity) => severity switch
    {
        ValidationSeverity.Error => SpreadsheetValidationSeverity.Error,
        ValidationSeverity.Warning => SpreadsheetValidationSeverity.Warning,
        _ => SpreadsheetValidationSeverity.None,
    };
}
