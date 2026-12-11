using System.Globalization;
using System.Text;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.IO.Sap2000;

/// <summary>
/// Client-side exporter converting a canonical SI <see cref="StructuralModel"/> into a
/// CSI SAP2000-compatible <c>.s2k</c> / <c>$2k</c> text file with <c>TABLE:</c> blocks.
/// </summary>
public static class Sap2000Exporter
{
    private const double StandardGravity = 9.80665;

    /// <summary>
    /// Exports <paramref name="model"/> to SAP2000 <c>.s2k</c> / <c>$2k</c> text format.
    /// </summary>
    /// <param name="model">Canonical structural model in SI units.</param>
    /// <param name="options">Optional export configuration.</param>
    /// <returns>Complete SAP2000 text file content.</returns>
    public static string Export(StructuralModel model, Sap2000ExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        options ??= Sap2000ExportOptions.Default;

        Sap2000UnitContext units = ResolveExportUnits(model, options);
        var sb = new StringBuilder(4096);

        sb.AppendLine("; Exported by SaaSFEA (100% client-side SAP2000 text translator)");
        sb.AppendLine();

        WriteProgramControl(sb, units, options);
        WriteProjectInformation(sb, model);
        WriteJointCoordinates(sb, model, units, options.CoordinateMapping);
        WriteJointRestraints(sb, model, options.CoordinateMapping);
        WriteMaterials(sb, model, units);
        WriteFrameSections(sb, model, units);
        WriteFrameConnectivity(sb, model);
        WriteFrameSectionAssignments(sb, model);
        WriteFrameLocalAxes(sb, model);
        WriteFrameReleases(sb, model);
        WriteLoadPatterns(sb, model);
        WriteJointLoadsForce(sb, model, units, options.CoordinateMapping);
        WriteFrameLoadsDistributed(sb, model, units, options.CoordinateMapping);
        WriteFrameLoadsPoint(sb, model, units, options.CoordinateMapping);
        WriteCombinationDefinitions(sb, model);

        sb.AppendLine("END TABLE DATA");
        return sb.ToString();
    }

    private static Sap2000UnitContext ResolveExportUnits(StructuralModel model, Sap2000ExportOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.CurrUnitsOverride) &&
            Sap2000UnitContext.TryParse(options.CurrUnitsOverride, out Sap2000UnitContext parsed))
        {
            return parsed;
        }

        return Sap2000UnitContext.FromPreset(options.UnitPresetOverride ?? model.Metadata.DisplayUnitPreset);
    }

    private static void WriteProgramControl(StringBuilder sb, Sap2000UnitContext units, Sap2000ExportOptions options)
    {
        WriteTableHeader(sb, "PROGRAM CONTROL");
        sb.Append("   ProgramName=SAP2000");
        sb.Append("   Version=").Append(FormatValue(options.Sap2000Version));
        sb.Append("   CurrUnits=").Append(FormatQuoted(units.CurrUnitsLabel));
        sb.AppendLine();
        sb.AppendLine();
    }

    private static void WriteProjectInformation(StringBuilder sb, StructuralModel model)
    {
        if (string.IsNullOrWhiteSpace(model.Metadata.Title))
        {
            return;
        }

        WriteTableHeader(sb, "PROJECT INFORMATION");
        sb.Append("   ModelName=").Append(FormatValue(model.Metadata.Title));
        sb.AppendLine();
        sb.AppendLine();
    }

    private static void WriteJointCoordinates(
        StringBuilder sb,
        StructuralModel model,
        Sap2000UnitContext units,
        Sap2000CoordinateMapping mapping)
    {
        if (model.Nodes.Count == 0)
        {
            return;
        }

        WriteTableHeader(sb, "JOINT COORDINATES");
        foreach (StructuralNode node in model.Nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal))
        {
            (double xSapM, double ySapM, double zSapM) = MapVectorToSap2000(
                node.X.Meters, node.Y.Meters, node.Z.Meters, mapping);

            sb.Append("   Joint=").Append(FormatValue(node.Id));
            sb.Append("   CoordSys=GLOBAL   CoordType=Cartesian");
            sb.Append("   XorR=").Append(FormatNumber(xSapM / units.LengthToMeters));
            sb.Append("   Y=").Append(FormatNumber(ySapM / units.LengthToMeters));
            sb.Append("   Z=").Append(FormatNumber(zSapM / units.LengthToMeters));
            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteJointRestraints(
        StringBuilder sb,
        StructuralModel model,
        Sap2000CoordinateMapping mapping)
    {
        var restrained = model.Supports.Values
            .Where(s => s.RestrainDx || s.RestrainDy || s.RestrainDz || s.RestrainRx || s.RestrainRy || s.RestrainRz)
            .OrderBy(s => s.NodeId, StringComparer.Ordinal)
            .ToList();

        if (restrained.Count == 0)
        {
            return;
        }

        WriteTableHeader(sb, "JOINT RESTRAINT ASSIGNMENTS");
        foreach (NodalSupport sup in restrained)
        {
            (bool u1, bool u2, bool u3) = mapping == Sap2000CoordinateMapping.ZUpToYUp
                ? (sup.RestrainDx, sup.RestrainDz, sup.RestrainDy)
                : (sup.RestrainDx, sup.RestrainDy, sup.RestrainDz);
            (bool r1, bool r2, bool r3) = mapping == Sap2000CoordinateMapping.ZUpToYUp
                ? (sup.RestrainRx, sup.RestrainRz, sup.RestrainRy)
                : (sup.RestrainRx, sup.RestrainRy, sup.RestrainRz);

            sb.Append("   Joint=").Append(FormatValue(sup.NodeId));
            sb.Append("   U1=").Append(FormatBool(u1));
            sb.Append("   U2=").Append(FormatBool(u2));
            sb.Append("   U3=").Append(FormatBool(u3));
            sb.Append("   R1=").Append(FormatBool(r1));
            sb.Append("   R2=").Append(FormatBool(r2));
            sb.Append("   R3=").Append(FormatBool(r3));
            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteMaterials(StringBuilder sb, StructuralModel model, Sap2000UnitContext units)
    {
        if (model.Materials.Count == 0)
        {
            return;
        }

        List<Material> ordered = [.. model.Materials.Values.OrderBy(m => m.Id, StringComparer.Ordinal)];

        WriteTableHeader(sb, "MATERIAL PROPERTIES 01 - GENERAL");
        foreach (Material mat in ordered)
        {
            sb.Append("   Material=").Append(FormatValue(mat.Id));
            sb.Append("   Type=").Append(FormatValue(MapMaterialType(mat.Category)));
            sb.Append("   SymType=").Append(mat is OrthotropicMaterial ? "Orthotropic" : "Isotropic");
            sb.AppendLine();
        }

        sb.AppendLine();

        WriteTableHeader(sb, "MATERIAL PROPERTIES 02 - BASIC MECHANICAL PROPERTIES");
        foreach (Material mat in ordered)
        {
            double unitMass = mat.DensityKgPerCubicMeter / units.UnitMassToKgPerCubicMeter;
            double unitWeight = (mat.DensityKgPerCubicMeter * StandardGravity) / units.UnitWeightToNewtonsPerCubicMeter;

            sb.Append("   Material=").Append(FormatValue(mat.Id));
            sb.Append("   UnitWeight=").Append(FormatNumber(unitWeight));
            sb.Append("   UnitMass=").Append(FormatNumber(unitMass));

            if (mat is OrthotropicMaterial ortho)
            {
                sb.Append("   E1=").Append(FormatNumber(ortho.Ex.Pascals / units.StressToPascals));
                sb.Append("   E2=").Append(FormatNumber(ortho.Ey.Pascals / units.StressToPascals));
                sb.Append("   E3=").Append(FormatNumber(ortho.Ez.Pascals / units.StressToPascals));
                sb.Append("   U12=").Append(FormatNumber(ortho.Nuxy));
                sb.Append("   U13=").Append(FormatNumber(ortho.Nuxz));
                sb.Append("   U23=").Append(FormatNumber(ortho.Nuyz));
                sb.Append("   G12=").Append(FormatNumber(ortho.Gxy.Pascals / units.StressToPascals));
                sb.Append("   G13=").Append(FormatNumber(ortho.Gxz.Pascals / units.StressToPascals));
                sb.Append("   G23=").Append(FormatNumber(ortho.Gyz.Pascals / units.StressToPascals));
                sb.Append("   A1=").Append(FormatNumber(ortho.AlphaX / units.ThermalAlphaToPerKelvin));
                sb.Append("   A2=").Append(FormatNumber(ortho.AlphaY / units.ThermalAlphaToPerKelvin));
                sb.Append("   A3=").Append(FormatNumber(ortho.AlphaZ / units.ThermalAlphaToPerKelvin));
            }
            else if (mat is IsotropicMaterial iso)
            {
                sb.Append("   E1=").Append(FormatNumber(iso.ElasticModulus.Pascals / units.StressToPascals));
                sb.Append("   G12=").Append(FormatNumber(iso.ShearModulus.Pascals / units.StressToPascals));
                sb.Append("   U12=").Append(FormatNumber(iso.PoissonsRatio));
                sb.Append("   A1=").Append(FormatNumber(iso.ThermalExpansionCoefficient / units.ThermalAlphaToPerKelvin));
            }

            sb.AppendLine();
        }

        sb.AppendLine();

        List<Material> steelStrengths = [.. ordered.Where(m => m.YieldStrength.HasValue || m.UltimateStrength.HasValue)];
        if (steelStrengths.Count > 0)
        {
            WriteTableHeader(sb, "MATERIAL PROPERTIES 03A - STEEL DATA");
            foreach (Material mat in steelStrengths)
            {
                sb.Append("   Material=").Append(FormatValue(mat.Id));
                if (mat.YieldStrength.HasValue)
                {
                    sb.Append("   Fy=").Append(FormatNumber(mat.YieldStrength.Value.Pascals / units.StressToPascals));
                }

                if (mat.UltimateStrength.HasValue)
                {
                    sb.Append("   Fu=").Append(FormatNumber(mat.UltimateStrength.Value.Pascals / units.StressToPascals));
                }

                sb.AppendLine();
            }

            sb.AppendLine();
        }

        List<Material> concreteStrengths = [.. ordered.Where(m => m.CompressiveStrength.HasValue)];
        if (concreteStrengths.Count > 0)
        {
            WriteTableHeader(sb, "MATERIAL PROPERTIES 03B - CONCRETE DATA");
            foreach (Material mat in concreteStrengths)
            {
                sb.Append("   Material=").Append(FormatValue(mat.Id));
                sb.Append("   Fc=").Append(FormatNumber(mat.CompressiveStrength!.Value.Pascals / units.StressToPascals));
                sb.AppendLine();
            }

            sb.AppendLine();
        }
    }

    private static void WriteFrameSections(StringBuilder sb, StructuralModel model, Sap2000UnitContext units)
    {
        if (model.CrossSections.Count == 0)
        {
            return;
        }

        string? fallbackMaterialId = model.Materials.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault();

        WriteTableHeader(sb, "FRAME SECTION PROPERTIES 01 - GENERAL");
        foreach (CrossSection sec in model.CrossSections.Values.OrderBy(s => s.Id, StringComparer.Ordinal))
        {
            string? associatedMat = model.Members.Values
                .Where(m => string.Equals(m.CrossSectionId, sec.Id, StringComparison.Ordinal))
                .OrderBy(m => m.Id, StringComparer.Ordinal)
                .Select(m => m.MaterialId)
                .FirstOrDefault() ?? fallbackMaterialId;

            sb.Append("   SectionName=").Append(FormatValue(sec.Id));
            if (!string.IsNullOrWhiteSpace(associatedMat))
            {
                sb.Append("   Material=").Append(FormatValue(associatedMat));
            }

            sb.Append("   Shape=").Append(FormatValue(MapSapShapeName(sec.ShapeType)));

            if (sec.Dimensions is CrossSectionDimensions dims)
            {
                if (dims.Depth.HasValue)
                {
                    sb.Append("   t3=").Append(FormatNumber(dims.Depth.Value.Meters / units.LengthToMeters));
                }

                if (dims.Width.HasValue)
                {
                    sb.Append("   t2=").Append(FormatNumber(dims.Width.Value.Meters / units.LengthToMeters));
                }

                if (dims.FlangeThickness.HasValue)
                {
                    sb.Append("   tf=").Append(FormatNumber(dims.FlangeThickness.Value.Meters / units.LengthToMeters));
                }

                Length? twVal = dims.WebThickness ?? dims.WallThickness;
                if (twVal.HasValue)
                {
                    sb.Append("   tw=").Append(FormatNumber(twVal.Value.Meters / units.LengthToMeters));
                }
            }

            sb.Append("   Area=").Append(FormatNumber(sec.Area.SquareMeters / units.AreaToSquareMeters));
            sb.Append("   TorsConst=").Append(FormatNumber(sec.TorsionalConstant.MetersToFourth / units.InertiaToMetersToFourth));
            sb.Append("   I33=").Append(FormatNumber(sec.InertiaZ.MetersToFourth / units.InertiaToMetersToFourth));
            sb.Append("   I22=").Append(FormatNumber(sec.InertiaY.MetersToFourth / units.InertiaToMetersToFourth));
            sb.Append("   AS2=").Append(FormatNumber(sec.ShearAreaY.SquareMeters / units.AreaToSquareMeters));
            sb.Append("   AS3=").Append(FormatNumber(sec.ShearAreaZ.SquareMeters / units.AreaToSquareMeters));
            sb.Append("   S33=").Append(FormatNumber(sec.SectionModulusZ.CubicMeters / units.SectionModulusToCubicMeters));
            sb.Append("   S22=").Append(FormatNumber(sec.SectionModulusY.CubicMeters / units.SectionModulusToCubicMeters));
            sb.Append("   Z33=").Append(FormatNumber(sec.PlasticModulusZ.CubicMeters / units.SectionModulusToCubicMeters));
            sb.Append("   Z22=").Append(FormatNumber(sec.PlasticModulusY.CubicMeters / units.SectionModulusToCubicMeters));
            if (sec.WarpingConstantM6 > 0.0)
            {
                sb.Append("   Cw=").Append(FormatNumber(sec.WarpingConstantM6 / units.WarpingToMetersToSixth));
            }

            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteFrameConnectivity(StringBuilder sb, StructuralModel model)
    {
        if (model.Members.Count == 0)
        {
            return;
        }

        WriteTableHeader(sb, "CONNECTIVITY - FRAME");
        foreach (FrameMember m in model.Members.Values.OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            sb.Append("   Frame=").Append(FormatValue(m.Id));
            sb.Append("   JointI=").Append(FormatValue(m.StartNodeId));
            sb.Append("   JointJ=").Append(FormatValue(m.EndNodeId));
            sb.Append("   IsCurved=No");
            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteFrameSectionAssignments(StringBuilder sb, StructuralModel model)
    {
        if (model.Members.Count == 0)
        {
            return;
        }

        WriteTableHeader(sb, "FRAME SECTION ASSIGNMENTS");
        foreach (FrameMember m in model.Members.Values.OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            string secShape = model.CrossSections.TryGetValue(m.CrossSectionId, out CrossSection? sec)
                ? MapSapShapeName(sec.ShapeType)
                : "General";

            sb.Append("   Frame=").Append(FormatValue(m.Id));
            sb.Append("   SectionType=").Append(FormatValue(secShape));
            sb.Append("   AutoSelect=N.A.");
            sb.Append("   AnalSect=").Append(FormatValue(m.CrossSectionId));
            sb.Append("   MatProp=").Append(FormatValue(m.MaterialId));
            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteFrameLocalAxes(StringBuilder sb, StructuralModel model)
    {
        var rotated = model.Members.Values
            .Where(m => Math.Abs(m.RollAngle.Radians) > 1e-12)
            .OrderBy(m => m.Id, StringComparer.Ordinal)
            .ToList();

        if (rotated.Count == 0)
        {
            return;
        }

        WriteTableHeader(sb, "FRAME LOCAL AXES ASSIGNMENTS 1 - TYPICAL");
        foreach (FrameMember m in rotated)
        {
            sb.Append("   Frame=").Append(FormatValue(m.Id));
            sb.Append("   Angle=").Append(FormatNumber(m.RollAngle.ToDegrees()));
            sb.Append("   AdvanceAxes=No");
            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteFrameReleases(StringBuilder sb, StructuralModel model)
    {
        var released = model.Members.Values
            .Where(m => m.StartReleases.HasAnyRelease || m.EndReleases.HasAnyRelease || m.MemberType == FrameMemberType.Truss)
            .OrderBy(m => m.Id, StringComparer.Ordinal)
            .ToList();

        if (released.Count == 0)
        {
            return;
        }

        WriteTableHeader(sb, "FRAME RELEASES 1 - GENERAL");
        foreach (FrameMember m in released)
        {
            EndReleases start = m.MemberType == FrameMemberType.Truss && !m.StartReleases.HasAnyRelease
                ? EndReleases.TrussPin
                : m.StartReleases;
            EndReleases end = m.MemberType == FrameMemberType.Truss && !m.EndReleases.HasAnyRelease
                ? EndReleases.PinnedMoments
                : m.EndReleases;

            sb.Append("   Frame=").Append(FormatValue(m.Id));
            sb.Append("   PI=").Append(FormatBool(start.ReleaseFx));
            sb.Append("   V2I=").Append(FormatBool(start.ReleaseFy));
            sb.Append("   V3I=").Append(FormatBool(start.ReleaseFz));
            sb.Append("   TI=").Append(FormatBool(start.ReleaseMx));
            sb.Append("   M2I=").Append(FormatBool(start.ReleaseMy));
            sb.Append("   M3I=").Append(FormatBool(start.ReleaseMz));
            sb.Append("   PJ=").Append(FormatBool(end.ReleaseFx));
            sb.Append("   V2J=").Append(FormatBool(end.ReleaseFy));
            sb.Append("   V3J=").Append(FormatBool(end.ReleaseFz));
            sb.Append("   TJ=").Append(FormatBool(end.ReleaseMx));
            sb.Append("   M2J=").Append(FormatBool(end.ReleaseMy));
            sb.Append("   M3J=").Append(FormatBool(end.ReleaseMz));
            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteLoadPatterns(StringBuilder sb, StructuralModel model)
    {
        if (model.LoadCases.Count == 0)
        {
            return;
        }

        WriteTableHeader(sb, "LOAD PATTERN DEFINITIONS");
        foreach (LoadCase lc in model.LoadCases.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            sb.Append("   LoadPat=").Append(FormatValue(lc.Id));
            sb.Append("   DesignType=").Append(FormatValue(MapSapDesignType(lc.Category)));
            sb.Append("   SelfWtMult=").Append(FormatNumber(lc.SelfWeightFactor));
            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteJointLoadsForce(
        StringBuilder sb,
        StructuralModel model,
        Sap2000UnitContext units,
        Sap2000CoordinateMapping mapping)
    {
        if (model.NodalLoads.Count == 0)
        {
            return;
        }

        WriteTableHeader(sb, "JOINT LOADS - FORCE");
        foreach (NodalLoad load in model.NodalLoads.Values.OrderBy(l => l.Id, StringComparer.Ordinal))
        {
            (double f1N, double f2N, double f3N) = MapVectorToSap2000(
                load.Fx.Newtons, load.Fy.Newtons, load.Fz.Newtons, mapping);
            (double m1Nm, double m2Nm, double m3Nm) = MapVectorToSap2000(
                load.Mx.NewtonMeters, load.My.NewtonMeters, load.Mz.NewtonMeters, mapping);

            sb.Append("   Joint=").Append(FormatValue(load.NodeId));
            sb.Append("   LoadPat=").Append(FormatValue(load.LoadCaseId));
            sb.Append("   CoordSys=GLOBAL");
            sb.Append("   F1=").Append(FormatNumber(f1N / units.ForceToNewtons));
            sb.Append("   F2=").Append(FormatNumber(f2N / units.ForceToNewtons));
            sb.Append("   F3=").Append(FormatNumber(f3N / units.ForceToNewtons));
            sb.Append("   M1=").Append(FormatNumber(m1Nm / units.MomentToNewtonMeters));
            sb.Append("   M2=").Append(FormatNumber(m2Nm / units.MomentToNewtonMeters));
            sb.Append("   M3=").Append(FormatNumber(m3Nm / units.MomentToNewtonMeters));
            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteFrameLoadsDistributed(
        StringBuilder sb,
        StructuralModel model,
        Sap2000UnitContext units,
        Sap2000CoordinateMapping mapping)
    {
        if (model.MemberDistributedLoads.Count == 0)
        {
            return;
        }

        WriteTableHeader(sb, "FRAME LOADS - DISTRIBUTED");
        foreach (MemberDistributedLoad dl in model.MemberDistributedLoads.Values.OrderBy(l => l.Id, StringComparer.Ordinal))
        {
            (string coordSys, string dirLabel, double sign) = MapDirectionToSap2000(dl.Direction, dl.IsProjected, mapping);
            double fA = dl.StartIntensity.NewtonsPerMeter * sign / units.DistributedLoadToNewtonsPerMeter;
            double fB = dl.EndIntensity.NewtonsPerMeter * sign / units.DistributedLoadToNewtonsPerMeter;

            sb.Append("   Frame=").Append(FormatValue(dl.MemberId));
            sb.Append("   LoadPat=").Append(FormatValue(dl.LoadCaseId));
            sb.Append("   CoordSys=").Append(coordSys);
            sb.Append("   Type=Force");
            sb.Append("   Dir=").Append(FormatValue(dirLabel));
            sb.Append("   DistType=RelDist");
            sb.Append("   RelDistA=").Append(FormatNumber(dl.StartRelativePosition));
            sb.Append("   RelDistB=").Append(FormatNumber(dl.EndRelativePosition));
            sb.Append("   FOverLA=").Append(FormatNumber(fA));
            sb.Append("   FOverLB=").Append(FormatNumber(fB));
            sb.AppendLine();
        }

        sb.AppendLine();
    }

    private static void WriteFrameLoadsPoint(
        StringBuilder sb,
        StructuralModel model,
        Sap2000UnitContext units,
        Sap2000CoordinateMapping mapping)
    {
        if (model.MemberPointLoads.Count == 0)
        {
            return;
        }

        WriteTableHeader(sb, "FRAME LOADS - POINT");
        foreach (MemberPointLoad pl in model.MemberPointLoads.Values.OrderBy(l => l.Id, StringComparer.Ordinal))
        {
            (string coordSys, string dirLabel, double sign) = MapDirectionToSap2000(pl.Direction, isProjected: false, mapping);
            bool hasForce = Math.Abs(pl.ForceMagnitude.Newtons) > 0.0;
            bool hasMoment = Math.Abs(pl.MomentMagnitude.NewtonMeters) > 0.0;

            if (hasForce || !hasMoment)
            {
                double val = pl.ForceMagnitude.Newtons * sign / units.ForceToNewtons;
                WriteFramePointLoadRow(sb, pl.MemberId, pl.LoadCaseId, coordSys, "Force", dirLabel, pl.RelativePosition, val);
            }

            if (hasMoment)
            {
                double val = pl.MomentMagnitude.NewtonMeters * sign / units.MomentToNewtonMeters;
                WriteFramePointLoadRow(sb, pl.MemberId, pl.LoadCaseId, coordSys, "Moment", dirLabel, pl.RelativePosition, val);
            }
        }

        sb.AppendLine();
    }

    private static void WriteFramePointLoadRow(
        StringBuilder sb,
        string frameId,
        string loadPat,
        string coordSys,
        string type,
        string dirLabel,
        double relDist,
        double val)
    {
        sb.Append("   Frame=").Append(FormatValue(frameId));
        sb.Append("   LoadPat=").Append(FormatValue(loadPat));
        sb.Append("   CoordSys=").Append(coordSys);
        sb.Append("   Type=").Append(type);
        sb.Append("   Dir=").Append(FormatValue(dirLabel));
        sb.Append("   DistType=RelDist");
        sb.Append("   RelDist=").Append(FormatNumber(relDist));
        sb.Append("   Val=").Append(FormatNumber(val));
        sb.AppendLine();
    }

    private static void WriteCombinationDefinitions(StringBuilder sb, StructuralModel model)
    {
        if (model.LoadCombinations.Count == 0)
        {
            return;
        }

        WriteTableHeader(sb, "COMBINATION DEFINITIONS");
        foreach (LoadCombination combo in model.LoadCombinations.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            for (int i = 0; i < combo.Factors.Length; i++)
            {
                LoadCaseFactor factor = combo.Factors[i];
                sb.Append("   ComboName=").Append(FormatValue(combo.Name));
                if (i == 0)
                {
                    sb.Append("   ComboType=\"Linear Add\"   AutoDesign=No");
                }

                sb.Append("   CaseType=\"Linear Static\"");
                sb.Append("   CaseName=").Append(FormatValue(factor.LoadCaseId));
                sb.Append("   ScaleFactor=").Append(FormatNumber(factor.Factor));
                sb.AppendLine();
            }
        }

        sb.AppendLine();
    }

    private static (double XSap, double YSap, double ZSap) MapVectorToSap2000(
        double xSaas,
        double ySaas,
        double zSaas,
        Sap2000CoordinateMapping mapping) =>
        mapping == Sap2000CoordinateMapping.ZUpToYUp
            ? (xSaas, -zSaas, ySaas)
            : (xSaas, ySaas, zSaas);

    private static (string CoordSys, string DirLabel, double Sign) MapDirectionToSap2000(
        LoadDirection direction,
        bool isProjected,
        Sap2000CoordinateMapping mapping)
    {
        string projSuffix = isProjected ? " Projected" : string.Empty;
        return direction switch
        {
            LoadDirection.LocalX => ("LOCAL", "1", 1.0),
            LoadDirection.LocalY => ("LOCAL", "2", 1.0),
            LoadDirection.LocalZ => ("LOCAL", "3", 1.0),
            LoadDirection.GlobalX => ("GLOBAL", $"X{projSuffix}", 1.0),
            LoadDirection.GlobalY => mapping == Sap2000CoordinateMapping.ZUpToYUp
                ? ("GLOBAL", $"Z{projSuffix}", 1.0)
                : ("GLOBAL", $"Y{projSuffix}", 1.0),
            LoadDirection.GlobalZ => mapping == Sap2000CoordinateMapping.ZUpToYUp
                ? ("GLOBAL", $"Y{projSuffix}", -1.0)
                : ("GLOBAL", $"Z{projSuffix}", 1.0),
            _ => ("GLOBAL", "Z", 1.0),
        };
    }

    private static string MapMaterialType(MaterialCategory category) => category switch
    {
        MaterialCategory.Steel => "Steel",
        MaterialCategory.Concrete => "Concrete",
        MaterialCategory.Aluminum => "Aluminum",
        MaterialCategory.ColdFormed => "ColdFormed",
        MaterialCategory.Wood => "Wood",
        _ => "Other",
    };

    private static string MapSapShapeName(CrossSectionShapeType shapeType) => shapeType switch
    {
        CrossSectionShapeType.IShape => "I/Wide Flange",
        CrossSectionShapeType.Rectangular => "Rectangular",
        CrossSectionShapeType.Pipe => "Pipe",
        CrossSectionShapeType.Tube => "Box/Tube",
        CrossSectionShapeType.Channel => "Channel",
        CrossSectionShapeType.Angle => "Angle",
        CrossSectionShapeType.Tee => "Tee",
        _ => "General",
    };

    private static string MapSapDesignType(LoadCaseCategory category) => category switch
    {
        LoadCaseCategory.Dead => "DEAD",
        LoadCaseCategory.Live => "LIVE",
        LoadCaseCategory.RoofLive => "ROOF LIVE",
        LoadCaseCategory.Snow => "SNOW",
        LoadCaseCategory.Wind => "WIND",
        LoadCaseCategory.Seismic => "QUAKE",
        LoadCaseCategory.Thermal => "TEMPERATURE",
        _ => "OTHER",
    };

    private static void WriteTableHeader(StringBuilder sb, string tableName) =>
        sb.Append("TABLE:  ").Append(FormatQuoted(tableName)).AppendLine();

    private static string FormatBool(bool value) => value ? "Yes" : "No";

    private static string FormatNumber(double value)
    {
        double clean = Math.Abs(value) < 1e-300 ? 0.0 : value;
        return clean.ToString("G15", CultureInfo.InvariantCulture);
    }

    private static string FormatQuoted(string value) =>
        $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    private static string FormatValue(string value)
    {
        if (value.Length == 0)
        {
            return "\"\"";
        }

        foreach (char c in value)
        {
            if (char.IsWhiteSpace(c) || c is '"' or '\'' or ',' or '=' or '(' or ')')
            {
                return FormatQuoted(value);
            }
        }

        return value;
    }
}
