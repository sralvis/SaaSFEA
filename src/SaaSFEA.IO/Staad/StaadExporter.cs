using System.Globalization;
using System.Text;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;
using SaaSFEA.IO.Catalogs;

namespace SaaSFEA.IO.Staad;

/// <summary>
/// Client-side exporter converting a canonical SI <see cref="StructuralModel"/> into a
/// Bentley STAAD.Pro (<c>.std</c>) free-format command file with stateful <c>UNIT</c> directives,
/// <c>TABLE ST</c> / <c>PRIS</c> section definitions, <c>CONSTANTS</c>, <c>SUPPORTS</c>,
/// <c>MEMBER RELEASE</c>, <c>MEMBER TENSION/COMPRESSION</c>, <c>LOAD</c>, <c>LOAD COMB</c>,
/// and <c>PERFORM ANALYSIS</c>.
/// </summary>
public static class StaadExporter
{
    private const double StandardGravity = 9.80665;

    /// <summary>
    /// Exports <paramref name="model"/> to STAAD.Pro (<c>.std</c>) free-format command text.
    /// </summary>
    /// <param name="model">Canonical structural model in SI units.</param>
    /// <param name="options">Optional export configuration.</param>
    /// <returns>Complete STAAD.Pro <c>.std</c> file content.</returns>
    public static string Export(StructuralModel model, StaadExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(model);
        options ??= StaadExportOptions.Default;

        StaadUnitContext baseUnits = StaadUnitContext.FromPreset(
            options.UnitPresetOverride ?? model.Metadata.DisplayUnitPreset);
        StaadStructureType structureType = ResolveStructureType(model, options);

        Dictionary<string, int> nodeIds = BuildIntegerIdMap(model.Nodes.Keys);
        Dictionary<string, int> memberIds = BuildIntegerIdMap(model.Members.Keys);
        Dictionary<string, int> loadCaseIds = BuildIntegerIdMap(model.LoadCases.Keys);
        Dictionary<string, int> comboIds = BuildIntegerIdMap(model.LoadCombinations.Keys);

        var sb = new StringBuilder(4096);
        if (options.IncludeComments)
        {
            sb.AppendLine("* Exported by SaaSFEA (100% client-side STAAD.Pro .std translator)");
        }

        string headerKeyword = structureType switch
        {
            StaadStructureType.Plane => "STAAD PLANE",
            StaadStructureType.Truss => "STAAD TRUSS",
            _ => "STAAD SPACE",
        };
        if (!string.IsNullOrWhiteSpace(model.Metadata.Title))
        {
            sb.Append(headerKeyword).Append(' ').AppendLine(SanitizeSingleLine(model.Metadata.Title));
        }
        else
        {
            sb.AppendLine(headerKeyword);
        }

        sb.AppendLine("START JOB INFORMATION");
        sb.AppendLine("ENGINEER DATE 11-Dec-26");
        if (!string.IsNullOrWhiteSpace(model.Metadata.Title))
        {
            sb.Append("JOB NAME ").AppendLine(SanitizeSingleLine(model.Metadata.Title));
        }

        sb.AppendLine("END JOB INFORMATION");
        sb.AppendLine("INPUT WIDTH 79");
        sb.AppendLine(baseUnits.FormatStaadUnitLine());

        WriteJointCoordinates(sb, model, nodeIds, baseUnits);
        WriteMemberIncidences(sb, model, nodeIds, memberIds);

        // Switch to INCHES for properties & constants when FEET is the base length unit (idiomatic STAAD)
        StaadUnitContext propUnits = string.Equals(baseUnits.LengthKey, "FEET", StringComparison.Ordinal)
            ? baseUnits with
            {
                LengthKey = "INCH",
                LengthToMeters = 0.0254,
                IsMetricLength = false,
            }
            : baseUnits;

        bool switchedPropUnits = !string.Equals(propUnits.LengthKey, baseUnits.LengthKey, StringComparison.Ordinal);
        if (switchedPropUnits && (model.Members.Count > 0))
        {
            sb.AppendLine(propUnits.FormatStaadUnitLine());
        }

        WriteMemberProperties(sb, model, memberIds, propUnits);
        WriteConstants(sb, model, memberIds, propUnits);

        if (switchedPropUnits && (model.Members.Count > 0))
        {
            sb.AppendLine(baseUnits.FormatStaadUnitLine());
        }

        WriteSupports(sb, model, nodeIds, baseUnits);
        WriteMemberReleases(sb, model, memberIds);
        WriteMemberFlags(sb, model, memberIds, structureType);
        WriteLoadCases(sb, model, nodeIds, memberIds, loadCaseIds, baseUnits);
        WriteLoadCombinations(sb, model, loadCaseIds, comboIds);

        sb.AppendLine("PERFORM ANALYSIS");
        sb.AppendLine("FINISH");
        return sb.ToString();
    }

    private static StaadStructureType ResolveStructureType(StructuralModel model, StaadExportOptions options)
    {
        if (options.StructureTypeOverride.HasValue)
        {
            return options.StructureTypeOverride.Value;
        }

        if (model.Members.Count > 0 && model.Members.Values.All(m => m.MemberType == FrameMemberType.Truss))
        {
            return StaadStructureType.Truss;
        }

        bool planarNodes = model.Nodes.Values.All(n => Math.Abs(n.Z.Meters) < 1e-9);
        bool planarLoads = model.NodalLoads.Values.All(l =>
                               Math.Abs(l.Fz.Newtons) < 1e-9 &&
                               Math.Abs(l.Mx.NewtonMeters) < 1e-9 &&
                               Math.Abs(l.My.NewtonMeters) < 1e-9) &&
                           model.MemberPointLoads.Values.All(l =>
                               (Math.Abs(l.ForceMagnitude.Newtons) < 1e-9 || l.Direction is not (LoadDirection.GlobalZ or LoadDirection.LocalZ)) &&
                               (Math.Abs(l.MomentMagnitude.NewtonMeters) < 1e-9 || l.Direction is LoadDirection.GlobalZ or LoadDirection.LocalZ)) &&
                           model.MemberDistributedLoads.Values.All(l => l.Direction is not (LoadDirection.GlobalZ or LoadDirection.LocalZ));

        return planarNodes && planarLoads ? StaadStructureType.Plane : StaadStructureType.Space;
    }

    private static Dictionary<string, int> BuildIntegerIdMap(IEnumerable<string> rawIds)
    {
        List<string> ordered = [.. rawIds];
        var parsed = new Dictionary<string, int>(StringComparer.Ordinal);
        var used = new HashSet<int>();
        bool allPositiveUniqueInts = true;

        foreach (string id in ordered)
        {
            if (int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out int num) &&
                num > 0 &&
                used.Add(num))
            {
                parsed[id] = num;
            }
            else
            {
                allPositiveUniqueInts = false;
                break;
            }
        }

        if (allPositiveUniqueInts)
        {
            return parsed;
        }

        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        int seq = 1;
        foreach (string id in ordered.OrderBy(s => s, NaturalIdComparer.Instance))
        {
            result[id] = seq++;
        }

        return result;
    }

    private static void WriteJointCoordinates(
        StringBuilder sb,
        StructuralModel model,
        Dictionary<string, int> nodeIds,
        StaadUnitContext units)
    {
        if (model.Nodes.Count == 0)
        {
            return;
        }

        sb.AppendLine("JOINT COORDINATES");
        foreach (StructuralNode node in model.Nodes.Values.OrderBy(n => nodeIds[n.Id]))
        {
            int id = nodeIds[node.Id];
            double x = node.X.Meters / units.LengthToMeters;
            double y = node.Y.Meters / units.LengthToMeters;
            double z = node.Z.Meters / units.LengthToMeters;
            sb.Append(id.ToString(CultureInfo.InvariantCulture)).Append(' ')
              .Append(FormatNumber(x)).Append(' ')
              .Append(FormatNumber(y)).Append(' ')
              .AppendLine(FormatNumber(z));
        }
    }

    private static void WriteMemberIncidences(
        StringBuilder sb,
        StructuralModel model,
        Dictionary<string, int> nodeIds,
        Dictionary<string, int> memberIds)
    {
        if (model.Members.Count == 0)
        {
            return;
        }

        sb.AppendLine("MEMBER INCIDENCES");
        foreach (FrameMember mem in model.Members.Values.OrderBy(m => memberIds[m.Id]))
        {
            sb.Append(memberIds[mem.Id].ToString(CultureInfo.InvariantCulture)).Append(' ')
              .Append(nodeIds[mem.StartNodeId].ToString(CultureInfo.InvariantCulture)).Append(' ')
              .AppendLine(nodeIds[mem.EndNodeId].ToString(CultureInfo.InvariantCulture));
        }
    }

    private static void WriteMemberProperties(
        StringBuilder sb,
        StructuralModel model,
        Dictionary<string, int> memberIds,
        StaadUnitContext units)
    {
        if (model.Members.Count == 0)
        {
            return;
        }

        sb.AppendLine("MEMBER PROPERTY AMERICAN");
        foreach (IGrouping<string, FrameMember> grp in model.Members.Values
                     .GroupBy(m => m.CrossSectionId, StringComparer.Ordinal)
                     .OrderBy(g => g.Min(m => memberIds[m.Id])))
        {
            if (!model.CrossSections.TryGetValue(grp.Key, out CrossSection? sec))
            {
                continue;
            }

            string memList = FormatCompactIntList(grp.Select(m => memberIds[m.Id]));
            if (TryGetMatchingCatalogName(sec, out string catalogName))
            {
                sb.Append(memList).Append(" TABLE ST ").AppendLine(catalogName);
                continue;
            }

            double ax = sec.Area.SquareMeters / units.AreaToSquareMeters;
            double ix = sec.TorsionalConstant.MetersToFourth / units.InertiaToMetersToFourth;
            double iy = sec.InertiaY.MetersToFourth / units.InertiaToMetersToFourth;
            double iz = sec.InertiaZ.MetersToFourth / units.InertiaToMetersToFourth;
            double ay = sec.ShearAreaY.SquareMeters / units.AreaToSquareMeters;
            double az = sec.ShearAreaZ.SquareMeters / units.AreaToSquareMeters;

            sb.Append(memList).Append(" PRIS AX ").Append(FormatNumber(ax))
              .Append(" IX ").Append(FormatNumber(ix))
              .Append(" IY ").Append(FormatNumber(iy))
              .Append(" IZ ").Append(FormatNumber(iz));

            if (Math.Abs(ay - ax) > 1e-6 * ax)
            {
                sb.Append(" AY ").Append(FormatNumber(ay));
            }

            if (Math.Abs(az - ax) > 1e-6 * ax)
            {
                sb.Append(" AZ ").Append(FormatNumber(az));
            }

            if (sec.Dimensions?.Depth is { } depth)
            {
                sb.Append(" YD ").Append(FormatNumber(depth.Meters / units.LengthToMeters));
            }

            if (sec.Dimensions?.Width is { } width)
            {
                sb.Append(" ZD ").Append(FormatNumber(width.Meters / units.LengthToMeters));
            }

            sb.AppendLine();
        }
    }

    private static void WriteConstants(
        StringBuilder sb,
        StructuralModel model,
        Dictionary<string, int> memberIds,
        StaadUnitContext units)
    {
        if (model.Members.Count == 0)
        {
            return;
        }

        sb.AppendLine("CONSTANTS");
        foreach (IGrouping<string, FrameMember> grp in model.Members.Values
                     .GroupBy(m => m.MaterialId, StringComparer.Ordinal)
                     .OrderBy(g => g.Min(m => memberIds[m.Id])))
        {
            if (!model.Materials.TryGetValue(grp.Key, out Material? mat))
            {
                continue;
            }

            string memList = FormatCompactIntList(grp.Select(m => memberIds[m.Id]));
            double e = mat.LongitudinalElasticModulus.Pascals / units.StressToPascals;
            double nu = mat switch
            {
                IsotropicMaterial iso => iso.PoissonsRatio,
                OrthotropicMaterial ortho => ortho.Nuxy,
                _ => 0.3,
            };
            double density = (mat.DensityKgPerCubicMeter * StandardGravity) / units.UnitWeightToNewtonsPerCubicMeter;
            double alpha = mat.LongitudinalThermalExpansion / units.ThermalAlphaToPerKelvin;

            sb.Append("E ").Append(FormatNumber(e)).Append(' ').AppendLine(memList);
            sb.Append("POISSON ").Append(FormatNumber(nu)).Append(' ').AppendLine(memList);
            sb.Append("DENSITY ").Append(FormatNumber(density)).Append(' ').AppendLine(memList);
            sb.Append("ALPHA ").Append(FormatNumber(alpha)).Append(' ').AppendLine(memList);
        }

        foreach (IGrouping<double, FrameMember> betaGrp in model.Members.Values
                     .Where(m => Math.Abs(m.RollAngle.ToDegrees()) > 1e-9)
                     .GroupBy(m => Math.Round(m.RollAngle.ToDegrees(), 6)))
        {
            string memList = FormatCompactIntList(betaGrp.Select(m => memberIds[m.Id]));
            sb.Append("BETA ").Append(FormatNumber(betaGrp.Key)).Append(' ').AppendLine(memList);
        }
    }

    private static void WriteSupports(
        StringBuilder sb,
        StructuralModel model,
        Dictionary<string, int> nodeIds,
        StaadUnitContext units)
    {
        var active = model.Supports.Values
            .Where(s => s.HasAnyRestraintOrSpring)
            .OrderBy(s => nodeIds[s.NodeId])
            .ToList();

        if (active.Count == 0)
        {
            return;
        }

        sb.AppendLine("SUPPORTS");
        foreach (NodalSupport sup in active)
        {
            string nStr = nodeIds[sup.NodeId].ToString(CultureInfo.InvariantCulture);
            bool hasSprings = sup.SpringKxNewtonsPerMeter > 0.0 ||
                              sup.SpringKyNewtonsPerMeter > 0.0 ||
                              sup.SpringKzNewtonsPerMeter > 0.0 ||
                              sup.SpringKrxNewtonMetersPerRad > 0.0 ||
                              sup.SpringKryNewtonMetersPerRad > 0.0 ||
                              sup.SpringKrzNewtonMetersPerRad > 0.0;

            if (!hasSprings &&
                sup.RestrainDx && sup.RestrainDy && sup.RestrainDz &&
                sup.RestrainRx && sup.RestrainRy && sup.RestrainRz)
            {
                sb.Append(nStr).AppendLine(" FIXED");
            }
            else if (!hasSprings &&
                     sup.RestrainDx && sup.RestrainDy && sup.RestrainDz &&
                     !sup.RestrainRx && !sup.RestrainRy && !sup.RestrainRz)
            {
                sb.Append(nStr).AppendLine(" PINNED");
            }
            else
            {
                sb.Append(nStr).Append(" FIXED BUT");
                AppendFixedButDof(sb, "FX", "KFX", sup.RestrainDx, sup.SpringKxNewtonsPerMeter, units.DistributedLoadToNewtonsPerMeter);
                AppendFixedButDof(sb, "FY", "KFY", sup.RestrainDy, sup.SpringKyNewtonsPerMeter, units.DistributedLoadToNewtonsPerMeter);
                AppendFixedButDof(sb, "FZ", "KFZ", sup.RestrainDz, sup.SpringKzNewtonsPerMeter, units.DistributedLoadToNewtonsPerMeter);
                AppendFixedButDof(sb, "MX", "KMX", sup.RestrainRx, sup.SpringKrxNewtonMetersPerRad, units.MomentToNewtonMeters);
                AppendFixedButDof(sb, "MY", "KMY", sup.RestrainRy, sup.SpringKryNewtonMetersPerRad, units.MomentToNewtonMeters);
                AppendFixedButDof(sb, "MZ", "KMZ", sup.RestrainRz, sup.SpringKrzNewtonMetersPerRad, units.MomentToNewtonMeters);
                sb.AppendLine();
            }
        }
    }

    private static void AppendFixedButDof(
        StringBuilder sb,
        string releaseToken,
        string springToken,
        bool isRestrained,
        double springSi,
        double scaleToSi)
    {
        if (springSi > 0.0)
        {
            sb.Append(' ').Append(springToken).Append(' ').Append(FormatNumber(springSi / scaleToSi));
        }
        else if (!isRestrained)
        {
            sb.Append(' ').Append(releaseToken);
        }
    }

    private static void WriteMemberReleases(
        StringBuilder sb,
        StructuralModel model,
        Dictionary<string, int> memberIds)
    {
        var released = model.Members.Values
            .Where(m => m.StartReleases.HasAnyRelease || m.EndReleases.HasAnyRelease)
            .OrderBy(m => memberIds[m.Id])
            .ToList();

        if (released.Count == 0)
        {
            return;
        }

        sb.AppendLine("MEMBER RELEASE");
        foreach (FrameMember mem in released)
        {
            string mStr = memberIds[mem.Id].ToString(CultureInfo.InvariantCulture);
            if (mem.StartReleases.HasAnyRelease)
            {
                sb.Append(mStr).Append(" START").AppendLine(FormatReleaseDofs(mem.StartReleases));
            }

            if (mem.EndReleases.HasAnyRelease)
            {
                sb.Append(mStr).Append(" END").AppendLine(FormatReleaseDofs(mem.EndReleases));
            }
        }
    }

    private static string FormatReleaseDofs(EndReleases rel)
    {
        var sb = new StringBuilder();
        if (rel.ReleaseFx) sb.Append(" FX");
        if (rel.ReleaseFy) sb.Append(" FY");
        if (rel.ReleaseFz) sb.Append(" FZ");
        if (rel.ReleaseMx) sb.Append(" MX");
        if (rel.ReleaseMy) sb.Append(" MY");
        if (rel.ReleaseMz) sb.Append(" MZ");
        return sb.ToString();
    }

    private static void WriteMemberFlags(
        StringBuilder sb,
        StructuralModel model,
        Dictionary<string, int> memberIds,
        StaadStructureType structureType)
    {
        List<int> tensionOnly = [.. model.Members.Values
            .Where(m => m.TensionCompressionFlag == TensionCompressionFlag.TensionOnly)
            .Select(m => memberIds[m.Id])];
        if (tensionOnly.Count > 0)
        {
            sb.AppendLine("MEMBER TENSION");
            sb.AppendLine(FormatCompactIntList(tensionOnly));
        }

        List<int> compOnly = [.. model.Members.Values
            .Where(m => m.TensionCompressionFlag == TensionCompressionFlag.CompressionOnly)
            .Select(m => memberIds[m.Id])];
        if (compOnly.Count > 0)
        {
            sb.AppendLine("MEMBER COMPRESSION");
            sb.AppendLine(FormatCompactIntList(compOnly));
        }

        if (structureType != StaadStructureType.Truss)
        {
            List<int> trussMembers = [.. model.Members.Values
                .Where(m => m.MemberType == FrameMemberType.Truss)
                .Select(m => memberIds[m.Id])];
            if (trussMembers.Count > 0)
            {
                sb.AppendLine("MEMBER TRUSS");
                sb.AppendLine(FormatCompactIntList(trussMembers));
            }
        }
    }

    private static void WriteLoadCases(
        StringBuilder sb,
        StructuralModel model,
        Dictionary<string, int> nodeIds,
        Dictionary<string, int> memberIds,
        Dictionary<string, int> loadCaseIds,
        StaadUnitContext units)
    {
        foreach (LoadCase lc in model.LoadCases.Values.OrderBy(c => loadCaseIds[c.Id]))
        {
            int lcNum = loadCaseIds[lc.Id];
            sb.Append("LOAD ").Append(lcNum.ToString(CultureInfo.InvariantCulture))
              .Append(" LOADTYPE ").Append(MapLoadCaseCategory(lc.Category))
              .Append(" TITLE ").AppendLine(SanitizeSingleLine(lc.Name));

            if (Math.Abs(lc.SelfWeightFactor) > 1e-12)
            {
                // SaaSFEA SelfWeightFactor = +1.0 for -GlobalY; STAAD uses SELFWEIGHT Y -1.0
                sb.Append("SELFWEIGHT Y ").AppendLine(FormatNumber(-lc.SelfWeightFactor));
            }

            List<NodalLoad> nodal = [.. model.NodalLoads.Values
                .Where(n => string.Equals(n.LoadCaseId, lc.Id, StringComparison.Ordinal))
                .OrderBy(n => nodeIds[n.NodeId])];
            if (nodal.Count > 0)
            {
                sb.AppendLine("JOINT LOAD");
                foreach (NodalLoad nl in nodal)
                {
                    sb.Append(nodeIds[nl.NodeId].ToString(CultureInfo.InvariantCulture));
                    AppendNonZero(sb, "FX", nl.Fx.Newtons / units.ForceToNewtons);
                    AppendNonZero(sb, "FY", nl.Fy.Newtons / units.ForceToNewtons);
                    AppendNonZero(sb, "FZ", nl.Fz.Newtons / units.ForceToNewtons);
                    AppendNonZero(sb, "MX", nl.Mx.NewtonMeters / units.MomentToNewtonMeters);
                    AppendNonZero(sb, "MY", nl.My.NewtonMeters / units.MomentToNewtonMeters);
                    AppendNonZero(sb, "MZ", nl.Mz.NewtonMeters / units.MomentToNewtonMeters);
                    sb.AppendLine();
                }
            }

            List<MemberDistributedLoad> dists = [.. model.MemberDistributedLoads.Values
                .Where(d => string.Equals(d.LoadCaseId, lc.Id, StringComparison.Ordinal))
                .OrderBy(d => memberIds[d.MemberId])
                .ThenBy(d => d.Id, StringComparer.Ordinal)];
            List<MemberPointLoad> pts = [.. model.MemberPointLoads.Values
                .Where(p => string.Equals(p.LoadCaseId, lc.Id, StringComparison.Ordinal))
                .OrderBy(p => memberIds[p.MemberId])
                .ThenBy(p => p.Id, StringComparer.Ordinal)];
            List<MemberThermalLoad> therms = [.. model.MemberThermalLoads.Values
                .Where(t => string.Equals(t.LoadCaseId, lc.Id, StringComparison.Ordinal))
                .OrderBy(t => memberIds[t.MemberId])
                .ThenBy(t => t.Id, StringComparer.Ordinal)];

            if (dists.Count > 0 || pts.Count > 0 || therms.Count > 0)
            {
                sb.AppendLine("MEMBER LOAD");
                foreach (MemberDistributedLoad dl in dists)
                {
                    double lenM = ComputeMemberLengthMeters(model, dl.MemberId);
                    string mStr = memberIds[dl.MemberId].ToString(CultureInfo.InvariantCulture);
                    string dir = MapStaadLoadDirection(dl.Direction, dl.IsProjected);
                    double w1 = dl.StartIntensity.NewtonsPerMeter / units.DistributedLoadToNewtonsPerMeter;
                    double w2 = dl.EndIntensity.NewtonsPerMeter / units.DistributedLoadToNewtonsPerMeter;
                    double d1 = (dl.StartRelativePosition * lenM) / units.LengthToMeters;
                    double d2 = (dl.EndRelativePosition * lenM) / units.LengthToMeters;
                    bool fullSpan = dl.StartRelativePosition <= 1e-9 && dl.EndRelativePosition >= 1.0 - 1e-9;

                    if (dl.IsUniform)
                    {
                        sb.Append(mStr).Append(" UNI ").Append(dir).Append(' ').Append(FormatNumber(w1));
                        if (!fullSpan)
                        {
                            sb.Append(' ').Append(FormatNumber(d1)).Append(' ').Append(FormatNumber(d2));
                        }

                        sb.AppendLine();
                    }
                    else
                    {
                        sb.Append(mStr).Append(" LIN ").Append(dir).Append(' ')
                          .Append(FormatNumber(w1)).Append(' ').Append(FormatNumber(w2));
                        if (!fullSpan)
                        {
                            sb.Append(' ').Append(FormatNumber(d1)).Append(' ').Append(FormatNumber(d2));
                        }

                        sb.AppendLine();
                    }
                }

                foreach (MemberPointLoad pl in pts)
                {
                    double lenM = ComputeMemberLengthMeters(model, pl.MemberId);
                    string mStr = memberIds[pl.MemberId].ToString(CultureInfo.InvariantCulture);
                    string dir = MapStaadLoadDirection(pl.Direction, isProjected: false);
                    double d1 = (pl.RelativePosition * lenM) / units.LengthToMeters;

                    if (Math.Abs(pl.ForceMagnitude.Newtons) > 1e-12 || Math.Abs(pl.MomentMagnitude.NewtonMeters) <= 1e-12)
                    {
                        double pVal = pl.ForceMagnitude.Newtons / units.ForceToNewtons;
                        sb.Append(mStr).Append(" CON ").Append(dir).Append(' ')
                          .Append(FormatNumber(pVal)).Append(' ').AppendLine(FormatNumber(d1));
                    }

                    if (Math.Abs(pl.MomentMagnitude.NewtonMeters) > 1e-12)
                    {
                        double mVal = pl.MomentMagnitude.NewtonMeters / units.MomentToNewtonMeters;
                        sb.Append(mStr).Append(" CMOM ").Append(dir).Append(' ')
                          .Append(FormatNumber(mVal)).Append(' ').AppendLine(FormatNumber(d1));
                    }
                }

                foreach (MemberThermalLoad tl in therms)
                {
                    string mStr = memberIds[tl.MemberId].ToString(CultureInfo.InvariantCulture);
                    double dt = tl.UniformTemperatureChangeKelvin / (units.IsMetricLength ? 1.0 : 5.0 / 9.0);
                    sb.Append(mStr).Append(" TEMP ").AppendLine(FormatNumber(dt));
                }
            }
        }
    }

    private static void WriteLoadCombinations(
        StringBuilder sb,
        StructuralModel model,
        Dictionary<string, int> loadCaseIds,
        Dictionary<string, int> comboIds)
    {
        foreach (LoadCombination combo in model.LoadCombinations.Values.OrderBy(c => comboIds[c.Id]))
        {
            int cNum = comboIds[combo.Id];
            sb.Append("LOAD COMB ").Append(cNum.ToString(CultureInfo.InvariantCulture))
              .Append(' ').AppendLine(SanitizeSingleLine(combo.Name));
            for (int i = 0; i < combo.Factors.Length; i++)
            {
                LoadCaseFactor factor = combo.Factors[i];
                if (i > 0)
                {
                    sb.Append(' ');
                }

                int lcNum = loadCaseIds.TryGetValue(factor.LoadCaseId, out int mapped) ? mapped : 1;
                sb.Append(lcNum.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(FormatNumber(factor.Factor));
            }

            sb.AppendLine();
        }
    }

    private static bool TryGetMatchingCatalogName(CrossSection section, out string catalogName)
    {
        if (section.ShapeType != CrossSectionShapeType.General &&
            ShapeCatalogService.Default.TryGetShape(section.Name, out CatalogShapeEntry? entry) &&
            entry is not null)
        {
            const double tol = 1e-4;
            bool areaMatch = Math.Abs(section.Area.SquareMeters - entry.AreaM2) <= Math.Max(1e-10, tol * entry.AreaM2);
            bool izMatch = Math.Abs(section.InertiaZ.MetersToFourth - entry.InertiaZM4) <= Math.Max(1e-12, tol * entry.InertiaZM4);
            bool iyMatch = Math.Abs(section.InertiaY.MetersToFourth - entry.InertiaYM4) <= Math.Max(1e-12, tol * entry.InertiaYM4);
            bool jMatch = Math.Abs(section.TorsionalConstant.MetersToFourth - entry.TorsionalConstantM4) <= Math.Max(1e-12, tol * entry.TorsionalConstantM4);
            if (areaMatch && izMatch && iyMatch && jMatch)
            {
                catalogName = entry.Name;
                return true;
            }
        }

        catalogName = string.Empty;
        return false;
    }

    private static double ComputeMemberLengthMeters(StructuralModel model, string memberId)
    {
        FrameMember m = model.Members[memberId];
        StructuralNode nI = model.Nodes[m.StartNodeId];
        StructuralNode nJ = model.Nodes[m.EndNodeId];
        double dx = nJ.X.Meters - nI.X.Meters;
        double dy = nJ.Y.Meters - nI.Y.Meters;
        double dz = nJ.Z.Meters - nI.Z.Meters;
        return Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
    }

    private static string MapLoadCaseCategory(LoadCaseCategory cat) => cat switch
    {
        LoadCaseCategory.Dead => "Dead",
        LoadCaseCategory.Live => "Live",
        LoadCaseCategory.RoofLive => "Roof Live",
        LoadCaseCategory.Snow => "Snow",
        LoadCaseCategory.Wind => "Wind",
        LoadCaseCategory.Seismic => "Seismic",
        LoadCaseCategory.Thermal => "Temperature",
        _ => "None",
    };

    private static string MapStaadLoadDirection(LoadDirection dir, bool isProjected) => (dir, isProjected) switch
    {
        (LoadDirection.GlobalX, true) => "PX",
        (LoadDirection.GlobalY, true) => "PY",
        (LoadDirection.GlobalZ, true) => "PZ",
        (LoadDirection.GlobalX, false) => "GX",
        (LoadDirection.GlobalY, false) => "GY",
        (LoadDirection.GlobalZ, false) => "GZ",
        (LoadDirection.LocalX, _) => "X",
        (LoadDirection.LocalY, _) => "Y",
        (LoadDirection.LocalZ, _) => "Z",
        _ => "GY",
    };

    private static void AppendNonZero(StringBuilder sb, string dof, double value)
    {
        if (Math.Abs(value) > 1e-12)
        {
            sb.Append(' ').Append(dof).Append(' ').Append(FormatNumber(value));
        }
    }

    private static string FormatCompactIntList(IEnumerable<int> ids)
    {
        List<int> sorted = [.. ids.Distinct().OrderBy(x => x)];
        if (sorted.Count == 0)
        {
            return string.Empty;
        }

        var parts = new List<string>();
        int runStart = sorted[0];
        int runEnd = sorted[0];
        for (int i = 1; i < sorted.Count; i++)
        {
            if (sorted[i] == runEnd + 1)
            {
                runEnd = sorted[i];
            }
            else
            {
                AppendRun(parts, runStart, runEnd);
                runStart = sorted[i];
                runEnd = sorted[i];
            }
        }

        AppendRun(parts, runStart, runEnd);
        return string.Join(' ', parts);

        static void AppendRun(List<string> list, int s, int e)
        {
            if (e - s >= 2)
            {
                list.Add($"{s.ToString(CultureInfo.InvariantCulture)} TO {e.ToString(CultureInfo.InvariantCulture)}");
            }
            else if (e == s + 1)
            {
                list.Add(s.ToString(CultureInfo.InvariantCulture));
                list.Add(e.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                list.Add(s.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    private static string FormatNumber(double value) =>
        Math.Abs(value) < 1e-15
            ? "0"
            : value.ToString("G10", CultureInfo.InvariantCulture);

    private static string SanitizeSingleLine(string text) =>
        text.Replace('\r', ' ').Replace('\n', ' ').Trim();

    private sealed class NaturalIdComparer : IComparer<string>
    {
        public static NaturalIdComparer Instance { get; } = new();

        public int Compare(string? x, string? y)
        {
            if (ReferenceEquals(x, y)) return 0;
            if (x is null) return -1;
            if (y is null) return 1;

            bool xInt = int.TryParse(x, NumberStyles.Integer, CultureInfo.InvariantCulture, out int xi);
            bool yInt = int.TryParse(y, NumberStyles.Integer, CultureInfo.InvariantCulture, out int yi);
            if (xInt && yInt) return xi.CompareTo(yi);
            return StringComparer.Ordinal.Compare(x, y);
        }
    }
}
