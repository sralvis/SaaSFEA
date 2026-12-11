using System.Globalization;
using System.Text;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.IO.Risa;

/// <summary>
/// Client-side exporter converting a canonical SI <see cref="StructuralModel"/> into
/// RISA-3D (<c>.r3d</c>) or RISA-2D (<c>.r2d</c>) ASCII format with bracketed headers,
/// semicolon-delimited records, quoted shape labels, and <c>//</c> comments.
/// </summary>
public static class RisaExporter
{
    private const double StandardGravity = 9.80665;

    /// <summary>
    /// Exports <paramref name="model"/> to RISA-3D (<c>.r3d</c>) or RISA-2D (<c>.r2d</c>) ASCII text.
    /// </summary>
    /// <param name="model">Canonical structural model in SI units.</param>
    /// <param name="options">Optional export configuration.</param>
    /// <returns>Complete RISA ASCII text file content.</returns>
    public static string Export(StructuralModel model, RisaExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        options ??= RisaExportOptions.Default;

        RisaFileType fileType = options.FileType == RisaFileType.Risa2D
            ? RisaFileType.Risa2D
            : RisaFileType.Risa3D;

        RisaUnitContext units = RisaUnitContext.FromPreset(
            options.UnitPresetOverride ?? model.Metadata.DisplayUnitPreset);

        var sb = new StringBuilder(4096);
        if (options.IncludeComments)
        {
            sb.AppendLine("// Exported by SaaSFEA (100% client-side RISA ASCII translator)");
        }

        sb.AppendLine(fileType == RisaFileType.Risa2D ? "[RISA-2D]" : "[RISA-3D]");
        sb.AppendLine();

        WriteTitle(sb, model);
        WriteUnits(sb, units, options.IncludeComments);
        WriteNodes(sb, model, fileType, units, options.IncludeComments);
        WriteBoundaryConditions(sb, model, fileType, units, options.IncludeComments);
        WriteMaterials(sb, model, units, options.IncludeComments);
        WriteSectionSets(sb, model, units, options.IncludeComments);
        WriteMembers(sb, model, fileType, units, options.IncludeComments);
        WriteBasicLoadCases(sb, model, fileType, options.IncludeComments);
        WriteJointLoads(sb, model, fileType, units, options.IncludeComments);
        WritePointLoads(sb, model, units, options.IncludeComments);
        WriteDistributedLoads(sb, model, units, options.IncludeComments);
        WriteLoadCombinations(sb, model, options.IncludeComments);

        sb.AppendLine("[.END]");
        return sb.ToString();
    }

    private static void WriteTitle(StringBuilder sb, StructuralModel model)
    {
        if (string.IsNullOrWhiteSpace(model.Metadata.Title))
        {
            return;
        }

        sb.AppendLine("[.TITLE]");
        sb.Append(FormatQuoted(model.Metadata.Title)).AppendLine(";");
        sb.AppendLine();
    }

    private static void WriteUnits(StringBuilder sb, RisaUnitContext units, bool comments)
    {
        sb.AppendLine("[.UNITS]");
        if (comments)
        {
            sb.AppendLine("// CoordLen; SecDim; Area; Inertia; Force; DistLoad; Moment; Stress; Temp");
        }

        sb.Append(units.UnitsLabel).AppendLine(";");
        sb.AppendLine();
    }

    private static void WriteNodes(
        StringBuilder sb,
        StructuralModel model,
        RisaFileType fileType,
        RisaUnitContext units,
        bool comments)
    {
        if (model.Nodes.Count == 0)
        {
            return;
        }

        sb.AppendLine("[.NODES]");
        if (comments)
        {
            sb.AppendLine(fileType == RisaFileType.Risa2D ? "// Label; X; Y" : "// Label; X; Y; Z");
        }

        foreach (StructuralNode node in model.Nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal))
        {
            sb.Append(FormatQuoted(node.Id)).Append("; ");
            sb.Append(FormatNumber(node.X.Meters / units.CoordLengthToMeters)).Append("; ");
            sb.Append(FormatNumber(node.Y.Meters / units.CoordLengthToMeters)).Append(';');
            if (fileType != RisaFileType.Risa2D)
            {
                sb.Append(' ').Append(FormatNumber(node.Z.Meters / units.CoordLengthToMeters)).Append(';');
            }

            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteBoundaryConditions(
        StringBuilder sb,
        StructuralModel model,
        RisaFileType fileType,
        RisaUnitContext units,
        bool comments)
    {
        var active = model.Supports.Values
            .Where(s => s.HasAnyRestraintOrSpring)
            .OrderBy(s => s.NodeId, StringComparer.Ordinal)
            .ToList();

        if (active.Count == 0)
        {
            return;
        }

        sb.AppendLine("[.BOUNDARY_CONDITIONS]");
        if (comments)
        {
            sb.AppendLine(fileType == RisaFileType.Risa2D
                ? "// Node; X; Y; Rz"
                : "// Node; X; Y; Z; Rx; Ry; Rz");
        }

        foreach (NodalSupport sup in active)
        {
            sb.Append(FormatQuoted(sup.NodeId)).Append("; ");
            if (fileType == RisaFileType.Risa2D)
            {
                sb.Append(FormatBcCode(sup.RestrainDx, sup.SpringKxNewtonsPerMeter, units.DistributedLoadToNewtonsPerMeter)).Append("; ");
                sb.Append(FormatBcCode(sup.RestrainDy, sup.SpringKyNewtonsPerMeter, units.DistributedLoadToNewtonsPerMeter)).Append("; ");
                sb.Append(FormatBcCode(sup.RestrainRz, sup.SpringKrzNewtonMetersPerRad, units.MomentToNewtonMeters)).Append(';');
            }
            else
            {
                sb.Append(FormatBcCode(sup.RestrainDx, sup.SpringKxNewtonsPerMeter, units.DistributedLoadToNewtonsPerMeter)).Append("; ");
                sb.Append(FormatBcCode(sup.RestrainDy, sup.SpringKyNewtonsPerMeter, units.DistributedLoadToNewtonsPerMeter)).Append("; ");
                sb.Append(FormatBcCode(sup.RestrainDz, sup.SpringKzNewtonsPerMeter, units.DistributedLoadToNewtonsPerMeter)).Append("; ");
                sb.Append(FormatBcCode(sup.RestrainRx, sup.SpringKrxNewtonMetersPerRad, units.MomentToNewtonMeters)).Append("; ");
                sb.Append(FormatBcCode(sup.RestrainRy, sup.SpringKryNewtonMetersPerRad, units.MomentToNewtonMeters)).Append("; ");
                sb.Append(FormatBcCode(sup.RestrainRz, sup.SpringKrzNewtonMetersPerRad, units.MomentToNewtonMeters)).Append(';');
            }

            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteMaterials(
        StringBuilder sb,
        StructuralModel model,
        RisaUnitContext units,
        bool comments)
    {
        if (model.Materials.Count == 0)
        {
            return;
        }

        sb.AppendLine("[.MATERIALS]");
        if (comments)
        {
            sb.AppendLine("// Label; Type; E; G; Nu; ThermAlpha; UnitWeight; Fy_or_Fc; Fu");
        }

        foreach (Material mat in model.Materials.Values.OrderBy(m => m.Id, StringComparer.Ordinal))
        {
            double unitWeight = (mat.DensityKgPerCubicMeter * StandardGravity) / units.UnitWeightToNewtonsPerCubicMeter;

            if (mat is OrthotropicMaterial ortho)
            {
                sb.Append(FormatQuoted(ortho.Id)).Append("; ");
                sb.Append(FormatQuoted($"Ortho:{MapMaterialCategory(ortho.Category)}")).Append("; ");
                sb.Append(FormatNumber(ortho.Ex.Pascals / units.StressToPascals)).Append("; ");
                sb.Append(FormatNumber(ortho.Ey.Pascals / units.StressToPascals)).Append("; ");
                sb.Append(FormatNumber(ortho.Ez.Pascals / units.StressToPascals)).Append("; ");
                sb.Append(FormatNumber(ortho.Nuxy)).Append("; ");
                sb.Append(FormatNumber(ortho.Nuyz)).Append("; ");
                sb.Append(FormatNumber(ortho.Nuxz)).Append("; ");
                sb.Append(FormatNumber(ortho.Gxy.Pascals / units.StressToPascals)).Append("; ");
                sb.Append(FormatNumber(ortho.Gyz.Pascals / units.StressToPascals)).Append("; ");
                sb.Append(FormatNumber(ortho.Gxz.Pascals / units.StressToPascals)).Append("; ");
                sb.Append(FormatNumber(ortho.AlphaX / units.ThermalAlphaToPerKelvin)).Append("; ");
                sb.Append(FormatNumber(ortho.AlphaY / units.ThermalAlphaToPerKelvin)).Append("; ");
                sb.Append(FormatNumber(ortho.AlphaZ / units.ThermalAlphaToPerKelvin)).Append("; ");
                sb.Append(FormatNumber(unitWeight)).Append(';');
                sb.AppendLine();
            }
            else if (mat is IsotropicMaterial iso)
            {
                sb.Append(FormatQuoted(iso.Id)).Append("; ");
                sb.Append(FormatQuoted(MapMaterialCategory(iso.Category))).Append("; ");
                sb.Append(FormatNumber(iso.ElasticModulus.Pascals / units.StressToPascals)).Append("; ");
                sb.Append(FormatNumber(iso.ShearModulus.Pascals / units.StressToPascals)).Append("; ");
                sb.Append(FormatNumber(iso.PoissonsRatio)).Append("; ");
                sb.Append(FormatNumber(iso.ThermalExpansionCoefficient / units.ThermalAlphaToPerKelvin)).Append("; ");
                sb.Append(FormatNumber(unitWeight)).Append(';');

                if (iso.Category == MaterialCategory.Concrete && iso.CompressiveStrength.HasValue)
                {
                    sb.Append(' ').Append(FormatNumber(iso.CompressiveStrength.Value.Pascals / units.StressToPascals)).Append(';');
                }
                else if (iso.YieldStrength.HasValue || iso.UltimateStrength.HasValue)
                {
                    sb.Append(' ').Append(FormatNumber((iso.YieldStrength?.Pascals ?? 0.0) / units.StressToPascals)).Append(';');
                    if (iso.UltimateStrength.HasValue)
                    {
                        sb.Append(' ').Append(FormatNumber(iso.UltimateStrength.Value.Pascals / units.StressToPascals)).Append(';');
                    }
                }

                sb.AppendLine();
            }
        }

        sb.AppendLine();
    }

    private static void WriteSectionSets(
        StringBuilder sb,
        StructuralModel model,
        RisaUnitContext units,
        bool comments)
    {
        if (model.CrossSections.Count == 0)
        {
            return;
        }

        string? fallbackMaterial = model.Materials.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault();

        sb.AppendLine("[.SECTION_SETS]");
        if (comments)
        {
            sb.AppendLine("// Label; \"Shape\"; \"Material\"; Area; Iyy; Izz; J; Avy; Avz; Sy; Sz; Zy; Zz; Depth; Width; Tf; Tw; ShapeType");
        }

        foreach (CrossSection sec in model.CrossSections.Values.OrderBy(s => s.Id, StringComparer.Ordinal))
        {
            string associatedMat = model.Members.Values
                .Where(m => string.Equals(m.CrossSectionId, sec.Id, StringComparison.Ordinal))
                .OrderBy(m => m.Id, StringComparer.Ordinal)
                .Select(m => m.MaterialId)
                .FirstOrDefault() ?? fallbackMaterial ?? string.Empty;

            sb.Append(FormatQuoted(sec.Id)).Append("; ");
            sb.Append(FormatQuoted(sec.Name)).Append("; ");
            sb.Append(FormatQuoted(associatedMat)).Append("; ");
            sb.Append(FormatNumber(sec.Area.SquareMeters / units.AreaToSquareMeters)).Append("; ");
            sb.Append(FormatNumber(sec.InertiaY.MetersToFourth / units.InertiaToMetersToFourth)).Append("; ");
            sb.Append(FormatNumber(sec.InertiaZ.MetersToFourth / units.InertiaToMetersToFourth)).Append("; ");
            sb.Append(FormatNumber(sec.TorsionalConstant.MetersToFourth / units.InertiaToMetersToFourth)).Append("; ");
            sb.Append(FormatNumber(sec.ShearAreaY.SquareMeters / units.AreaToSquareMeters)).Append("; ");
            sb.Append(FormatNumber(sec.ShearAreaZ.SquareMeters / units.AreaToSquareMeters)).Append("; ");
            sb.Append(FormatNumber(sec.SectionModulusY.CubicMeters / units.SectionModulusToCubicMeters)).Append("; ");
            sb.Append(FormatNumber(sec.SectionModulusZ.CubicMeters / units.SectionModulusToCubicMeters)).Append("; ");
            sb.Append(FormatNumber(sec.PlasticModulusY.CubicMeters / units.SectionModulusToCubicMeters)).Append("; ");
            sb.Append(FormatNumber(sec.PlasticModulusZ.CubicMeters / units.SectionModulusToCubicMeters)).Append(';');

            CrossSectionDimensions? dims = sec.Dimensions;
            sb.Append(' ').Append(FormatOptionalDim(dims?.Depth, units.SectionDimToMeters)).Append(';');
            sb.Append(' ').Append(FormatOptionalDim(dims?.Width, units.SectionDimToMeters)).Append(';');
            sb.Append(' ').Append(FormatOptionalDim(dims?.FlangeThickness, units.SectionDimToMeters)).Append(';');
            sb.Append(' ').Append(FormatOptionalDim(dims?.WebThickness ?? dims?.WallThickness, units.SectionDimToMeters)).Append(';');
            sb.Append(' ').Append(FormatQuoted(sec.ShapeType.ToString())).Append(';');

            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteMembers(
        StringBuilder sb,
        StructuralModel model,
        RisaFileType fileType,
        RisaUnitContext units,
        bool comments)
    {
        if (model.Members.Count == 0)
        {
            return;
        }

        sb.AppendLine("[.MEMBERS]");
        if (comments)
        {
            sb.AppendLine(fileType == RisaFileType.Risa2D
                ? "// Label; I_Node; J_Node; \"Section\"; \"Material\"; I_Rel; J_Rel; Type; TC; I_Offset; J_Offset; Shear"
                : "// Label; I_Node; J_Node; K_Node; RotateDeg; \"Section\"; \"Material\"; I_Rel; J_Rel; Type; TC; I_Offset; J_Offset; Shear");
        }

        foreach (FrameMember mem in model.Members.Values.OrderBy(m => m.Id, StringComparer.Ordinal))
        {
            sb.Append(FormatQuoted(mem.Id)).Append("; ");
            sb.Append(FormatQuoted(mem.StartNodeId)).Append("; ");
            sb.Append(FormatQuoted(mem.EndNodeId)).Append("; ");

            if (fileType != RisaFileType.Risa2D)
            {
                sb.Append(FormatQuoted(mem.OrientationNodeId ?? string.Empty)).Append("; ");
                sb.Append(FormatNumber(mem.RollAngle.ToDegrees())).Append("; ");
            }

            sb.Append(FormatQuoted(mem.CrossSectionId)).Append("; ");
            sb.Append(FormatQuoted(mem.MaterialId)).Append("; ");
            sb.Append(FormatQuoted(FormatReleases(mem.StartReleases))).Append("; ");
            sb.Append(FormatQuoted(FormatReleases(mem.EndReleases))).Append("; ");
            sb.Append(FormatQuoted(mem.MemberType == FrameMemberType.Truss ? "Truss" : "Frame")).Append("; ");
            sb.Append(FormatQuoted(FormatTensionCompression(mem.TensionCompressionFlag))).Append("; ");
            sb.Append(FormatNumber(mem.RigidOffsets.StartOffset.Meters / units.CoordLengthToMeters)).Append("; ");
            sb.Append(FormatNumber(mem.RigidOffsets.EndOffset.Meters / units.CoordLengthToMeters)).Append("; ");
            sb.Append(FormatQuoted(mem.ShearDeformationFlag ? "Shear" : "NoShear")).Append(';');
            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteBasicLoadCases(
        StringBuilder sb,
        StructuralModel model,
        RisaFileType fileType,
        bool comments)
    {
        if (model.LoadCases.Count == 0)
        {
            return;
        }

        sb.AppendLine("[.BASIC_LOAD_CASES]");
        if (comments)
        {
            sb.AppendLine(fileType == RisaFileType.Risa2D
                ? "// Id; Name; Category; GravX; GravY"
                : "// Id; Name; Category; GravX; GravY; GravZ");
        }

        foreach (LoadCase lc in model.LoadCases.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            sb.Append(FormatQuoted(lc.Id)).Append("; ");
            sb.Append(FormatQuoted(lc.Name)).Append("; ");
            sb.Append(FormatQuoted(MapRisaLoadCategory(lc.Category))).Append("; ");
            sb.Append("0; ");
            sb.Append(FormatNumber(-lc.SelfWeightFactor)).Append(';');
            if (fileType != RisaFileType.Risa2D)
            {
                sb.Append(" 0;");
            }

            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteJointLoads(
        StringBuilder sb,
        StructuralModel model,
        RisaFileType fileType,
        RisaUnitContext units,
        bool comments)
    {
        if (model.NodalLoads.Count == 0)
        {
            return;
        }

        var rows = new List<string>();
        foreach (NodalLoad nl in model.NodalLoads.Values
            .OrderBy(l => l.LoadCaseId, StringComparer.Ordinal)
            .ThenBy(l => l.NodeId, StringComparer.Ordinal)
            .ThenBy(l => l.Id, StringComparer.Ordinal))
        {
            AppendJointLoadRowIfNonZero(rows, nl.NodeId, nl.LoadCaseId, "FX", nl.Fx.Newtons / units.ForceToNewtons);
            AppendJointLoadRowIfNonZero(rows, nl.NodeId, nl.LoadCaseId, "FY", nl.Fy.Newtons / units.ForceToNewtons);
            if (fileType != RisaFileType.Risa2D)
            {
                AppendJointLoadRowIfNonZero(rows, nl.NodeId, nl.LoadCaseId, "FZ", nl.Fz.Newtons / units.ForceToNewtons);
                AppendJointLoadRowIfNonZero(rows, nl.NodeId, nl.LoadCaseId, "MX", nl.Mx.NewtonMeters / units.MomentToNewtonMeters);
                AppendJointLoadRowIfNonZero(rows, nl.NodeId, nl.LoadCaseId, "MY", nl.My.NewtonMeters / units.MomentToNewtonMeters);
            }

            AppendJointLoadRowIfNonZero(rows, nl.NodeId, nl.LoadCaseId, "MZ", nl.Mz.NewtonMeters / units.MomentToNewtonMeters);
        }

        if (rows.Count == 0)
        {
            return;
        }

        sb.AppendLine("[.JOINT_LOADS]");
        if (comments)
        {
            sb.AppendLine("// Node; BLC; Direction; Magnitude");
        }

        foreach (string row in rows)
        {
            sb.AppendLine(row);
        }

        sb.AppendLine();
    }

    private static void WritePointLoads(
        StringBuilder sb,
        StructuralModel model,
        RisaUnitContext units,
        bool comments)
    {
        if (model.MemberPointLoads.Count == 0)
        {
            return;
        }

        sb.AppendLine("[.POINT_LOADS]");
        if (comments)
        {
            sb.AppendLine("// Member; BLC; Direction; Magnitude; Location");
        }

        foreach (MemberPointLoad pl in model.MemberPointLoads.Values
            .OrderBy(l => l.LoadCaseId, StringComparer.Ordinal)
            .ThenBy(l => l.MemberId, StringComparer.Ordinal)
            .ThenBy(l => l.RelativePosition)
            .ThenBy(l => l.Id, StringComparer.Ordinal))
        {
            string pctLoc = $"{FormatNumber(pl.RelativePosition * 100.0)}%";

            if (Math.Abs(pl.ForceMagnitude.Newtons) > 0.0)
            {
                sb.Append(FormatQuoted(pl.MemberId)).Append("; ");
                sb.Append(FormatQuoted(pl.LoadCaseId)).Append("; ");
                sb.Append(FormatQuoted(MapRisaForceDirection(pl.Direction, isProjected: false))).Append("; ");
                sb.Append(FormatNumber(pl.ForceMagnitude.Newtons / units.ForceToNewtons)).Append("; ");
                sb.Append(pctLoc).Append(';');
                sb.AppendLine();
            }

            if (Math.Abs(pl.MomentMagnitude.NewtonMeters) > 0.0)
            {
                sb.Append(FormatQuoted(pl.MemberId)).Append("; ");
                sb.Append(FormatQuoted(pl.LoadCaseId)).Append("; ");
                sb.Append(FormatQuoted(MapRisaMomentDirection(pl.Direction))).Append("; ");
                sb.Append(FormatNumber(pl.MomentMagnitude.NewtonMeters / units.MomentToNewtonMeters)).Append("; ");
                sb.Append(pctLoc).Append(';');
                sb.AppendLine();
            }
        }

        sb.AppendLine();
    }

    private static void WriteDistributedLoads(
        StringBuilder sb,
        StructuralModel model,
        RisaUnitContext units,
        bool comments)
    {
        if (model.MemberDistributedLoads.Count == 0)
        {
            return;
        }

        sb.AppendLine("[.DISTRIBUTED_LOADS]");
        if (comments)
        {
            sb.AppendLine("// Member; BLC; Direction; StartMag; EndMag; StartLoc; EndLoc");
        }

        foreach (MemberDistributedLoad dl in model.MemberDistributedLoads.Values
            .OrderBy(l => l.LoadCaseId, StringComparer.Ordinal)
            .ThenBy(l => l.MemberId, StringComparer.Ordinal)
            .ThenBy(l => l.StartRelativePosition)
            .ThenBy(l => l.Id, StringComparer.Ordinal))
        {
            sb.Append(FormatQuoted(dl.MemberId)).Append("; ");
            sb.Append(FormatQuoted(dl.LoadCaseId)).Append("; ");
            sb.Append(FormatQuoted(MapRisaForceDirection(dl.Direction, dl.IsProjected))).Append("; ");
            sb.Append(FormatNumber(dl.StartIntensity.NewtonsPerMeter / units.DistributedLoadToNewtonsPerMeter)).Append("; ");
            sb.Append(FormatNumber(dl.EndIntensity.NewtonsPerMeter / units.DistributedLoadToNewtonsPerMeter)).Append("; ");
            sb.Append(FormatNumber(dl.StartRelativePosition * 100.0)).Append("%; ");
            sb.Append(FormatNumber(dl.EndRelativePosition * 100.0)).Append("%;");
            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteLoadCombinations(
        StringBuilder sb,
        StructuralModel model,
        bool comments)
    {
        if (model.LoadCombinations.Count == 0)
        {
            return;
        }

        sb.AppendLine("[.LOAD_COMBINATIONS]");
        if (comments)
        {
            sb.AppendLine("// Label; Type; BLC1; Factor1; BLC2; Factor2; ...");
        }

        foreach (LoadCombination combo in model.LoadCombinations.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            sb.Append(FormatQuoted(combo.Name)).Append("; ");
            sb.Append(FormatQuoted(MapComboType(combo.CombinationType))).Append(';');

            foreach (LoadCaseFactor factor in combo.Factors)
            {
                sb.Append(' ').Append(FormatQuoted(factor.LoadCaseId)).Append("; ");
                sb.Append(FormatNumber(factor.Factor)).Append(';');
            }

            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void AppendJointLoadRowIfNonZero(
        List<string> rows,
        string nodeId,
        string caseId,
        string dir,
        double value)
    {
        if (Math.Abs(value) <= 1e-15)
        {
            return;
        }

        rows.Add($"{FormatQuoted(nodeId)}; {FormatQuoted(caseId)}; {FormatQuoted(dir)}; {FormatNumber(value)};");
    }

    private static string FormatBcCode(bool restrained, double springSi, double scaleToSi)
    {
        if (restrained)
        {
            return "Reaction";
        }

        if (springSi > 0.0)
        {
            return $"S{FormatNumber(springSi / scaleToSi)}";
        }

        return "Free";
    }

    private static string FormatReleases(EndReleases rel)
    {
        if (!rel.HasAnyRelease)
        {
            return "Fixed";
        }

        if (!rel.ReleaseFx && !rel.ReleaseFy && !rel.ReleaseFz && !rel.ReleaseMx && rel.ReleaseMy && rel.ReleaseMz)
        {
            return "Pin";
        }

        if (!rel.ReleaseFx && !rel.ReleaseFy && !rel.ReleaseFz && rel.ReleaseMx && rel.ReleaseMy && rel.ReleaseMz)
        {
            return "TrussPin";
        }

        return string.Concat(
            rel.ReleaseFx ? '1' : '0',
            rel.ReleaseFy ? '1' : '0',
            rel.ReleaseFz ? '1' : '0',
            rel.ReleaseMx ? '1' : '0',
            rel.ReleaseMy ? '1' : '0',
            rel.ReleaseMz ? '1' : '0');
    }

    private static string FormatTensionCompression(TensionCompressionFlag flag) => flag switch
    {
        TensionCompressionFlag.TensionOnly => "TensionOnly",
        TensionCompressionFlag.CompressionOnly => "CompressionOnly",
        _ => "Both",
    };

    private static string MapMaterialCategory(MaterialCategory category) => category switch
    {
        MaterialCategory.Steel => "Steel",
        MaterialCategory.Concrete => "Concrete",
        MaterialCategory.Wood => "Wood",
        MaterialCategory.Aluminum => "Aluminum",
        MaterialCategory.ColdFormed => "ColdFormed",
        _ => "General",
    };

    private static string MapRisaLoadCategory(LoadCaseCategory category) => category switch
    {
        LoadCaseCategory.Dead => "DL",
        LoadCaseCategory.Live => "LL",
        LoadCaseCategory.RoofLive => "RL",
        LoadCaseCategory.Snow => "SL",
        LoadCaseCategory.Wind => "WL",
        LoadCaseCategory.Seismic => "EL",
        LoadCaseCategory.Thermal => "T",
        _ => "LL",
    };

    private static string MapRisaForceDirection(LoadDirection direction, bool isProjected)
    {
        if (isProjected)
        {
            return direction switch
            {
                LoadDirection.GlobalX => "PX",
                LoadDirection.GlobalY => "PY",
                LoadDirection.GlobalZ => "PZ",
                _ => MapRisaForceDirection(direction, isProjected: false),
            };
        }

        return direction switch
        {
            LoadDirection.GlobalX => "X",
            LoadDirection.GlobalY => "Y",
            LoadDirection.GlobalZ => "Z",
            LoadDirection.LocalX => "x",
            LoadDirection.LocalY => "y",
            LoadDirection.LocalZ => "z",
            _ => "Y",
        };
    }

    private static string MapRisaMomentDirection(LoadDirection direction) => direction switch
    {
        LoadDirection.GlobalX => "MX",
        LoadDirection.GlobalY => "MY",
        LoadDirection.GlobalZ => "MZ",
        LoadDirection.LocalX => "mx",
        LoadDirection.LocalY => "my",
        LoadDirection.LocalZ => "mz",
        _ => "MZ",
    };

    private static string MapComboType(LoadCombinationType type) => type switch
    {
        LoadCombinationType.Lrfd => "LRFD",
        LoadCombinationType.Asd => "ASD",
        LoadCombinationType.Service => "Service",
        _ => "LRFD",
    };

    private static string FormatOptionalDim(Length? length, double scaleToMeters) =>
        length.HasValue ? FormatNumber(length.Value.Meters / scaleToMeters) : "0";

    private static string FormatNumber(double value)
    {
        double clean = Math.Abs(value) < 1e-300 ? 0.0 : value;
        return clean.ToString("G15", CultureInfo.InvariantCulture);
    }

    private static string FormatQuoted(string value) =>
        $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}
