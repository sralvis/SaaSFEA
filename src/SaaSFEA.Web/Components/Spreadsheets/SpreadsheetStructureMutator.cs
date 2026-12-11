using System.Collections.Immutable;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Web.Components.Spreadsheets;

/// <summary>
/// Provides atomic, unit-safe batch edit/paste/fill-down/add/delete mutations for structural geometry
/// and property spreadsheets (Nodes, Materials, Sections, Supports, Members, and End Releases).
/// </summary>
public static class SpreadsheetStructureMutator
{
    /// <summary>Support restraint quick-preset identifiers shown in the Supports/Springs grid.</summary>
    public enum SupportPresetKind
    {
        /// <summary>User-defined restraint combination.</summary>
        Custom = 0,

        /// <summary>All 6 DOFs restrained.</summary>
        Fixed = 1,

        /// <summary>Translations Dx, Dy, Dz restrained; rotations free.</summary>
        Pinned = 2,

        /// <summary>Vertical Dy restrained.</summary>
        RollerY = 3,

        /// <summary>Horizontal Dx restrained.</summary>
        RollerX = 4,
    }

    /// <summary>End-release quick-preset identifiers shown in the End Releases grid.</summary>
    public enum EndReleasePresetKind
    {
        /// <summary>Custom combination of end-release flags.</summary>
        Custom = 0,

        /// <summary>All 6 DOFs fixed (no releases).</summary>
        Fixed = 1,

        /// <summary>Bending moments My and Mz released (pinned frame end).</summary>
        PinnedMoments = 2,

        /// <summary>Torsion Mx and bending My, Mz released.</summary>
        TrussPin = 3,
    }

    /// <summary>Detects the matching <see cref="SupportPresetKind"/> for <paramref name="support"/>.</summary>
    public static SupportPresetKind GetSupportPreset(NodalSupport support)
    {
        if (support.RestrainDx && support.RestrainDy && support.RestrainDz &&
            support.RestrainRx && support.RestrainRy && support.RestrainRz)
        {
            return SupportPresetKind.Fixed;
        }

        if (support.RestrainDx && support.RestrainDy && support.RestrainDz &&
            !support.RestrainRx && !support.RestrainRy && !support.RestrainRz)
        {
            return SupportPresetKind.Pinned;
        }

        if (!support.RestrainDx && support.RestrainDy && !support.RestrainDz &&
            !support.RestrainRx && !support.RestrainRy && !support.RestrainRz)
        {
            return SupportPresetKind.RollerY;
        }

        if (support.RestrainDx && !support.RestrainDy && !support.RestrainDz &&
            !support.RestrainRx && !support.RestrainRy && !support.RestrainRz)
        {
            return SupportPresetKind.RollerX;
        }

        return SupportPresetKind.Custom;
    }

    /// <summary>Detects the matching <see cref="EndReleasePresetKind"/> for <paramref name="releases"/>.</summary>
    public static EndReleasePresetKind GetReleasePreset(EndReleases releases)
    {
        if (!releases.HasAnyRelease)
        {
            return EndReleasePresetKind.Fixed;
        }

        if (!releases.ReleaseFx && !releases.ReleaseFy && !releases.ReleaseFz &&
            !releases.ReleaseMx && releases.ReleaseMy && releases.ReleaseMz)
        {
            return EndReleasePresetKind.PinnedMoments;
        }

        if (!releases.ReleaseFx && !releases.ReleaseFy && !releases.ReleaseFz &&
            releases.ReleaseMx && releases.ReleaseMy && releases.ReleaseMz)
        {
            return EndReleasePresetKind.TrussPin;
        }

        return EndReleasePresetKind.Custom;
    }

    /// <summary>Generates the next unique identifier with <paramref name="prefix"/>.</summary>
    public static string GenerateNextId(IEnumerable<string> existingIds, string prefix)
    {
        var used = new HashSet<string>(existingIds, StringComparer.Ordinal);
        int index = used.Count + 1;
        while (used.Contains($"{prefix}{index}"))
        {
            index++;
        }

        return $"{prefix}{index}";
    }

    /// <summary>Applies a batch edit request to the Nodes table.</summary>
    public static (StructuralModel Model, SpreadsheetBatchEditResult Result) ApplyNodesBatch(
        StructuralModel model,
        AnalysisDimension dimension,
        IReadOnlyList<StructuralNode> orderedRows,
        SpreadsheetBatchEditRequest request)
    {
        var cellErrors = new Dictionary<(int, string), string>();
        double defaultNextX = orderedRows.Count == 0 ? 0.0 : orderedRows.Max(n => n.X.Meters) + 3.0;
        var rowsByIndex = InitWorkingRows(orderedRows, n => n.Id, "N", (_, id) =>
            new StructuralNode(id, Length.FromMeters(defaultNextX), Length.Zero, Length.Zero),
            request, allowAdd: true, cellErrors);

        var writes = new List<(string Key, StructuralNode Value)>();
        var removals = new List<string>();
        var renameMap = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (IGrouping<int, SpreadsheetCellEdit> group in request.Edits.GroupBy(e => e.RowIndex))
        {
            int rIdx = group.Key;
            if (!rowsByIndex.TryGetValue(rIdx, out WorkingRow<StructuralNode>? entry))
            {
                continue;
            }

            StructuralNode cur = entry.Row;
            string id = entry.ResolvedId;
            double x = cur.X.Meters;
            double y = cur.Y.Meters;
            double z = cur.Z.Meters;
            string? label = cur.Label;
            bool valid = true;

            foreach (SpreadsheetCellEdit edit in group)
            {
                switch (edit.ColumnKey)
                {
                    case "X":
                        if (TryParseFiniteSi(edit, out double vx, out string? errX)) x = vx;
                        else { cellErrors[(rIdx, "X")] = errX!; valid = false; }
                        break;

                    case "Y":
                        if (TryParseFiniteSi(edit, out double vy, out string? errY)) y = vy;
                        else { cellErrors[(rIdx, "Y")] = errY!; valid = false; }
                        break;

                    case "Z":
                        if (dimension == AnalysisDimension.PlaneXY2D)
                        {
                            z = 0.0;
                        }
                        else if (TryParseFiniteSi(edit, out double vz, out string? errZ))
                        {
                            z = vz;
                        }
                        else
                        {
                            cellErrors[(rIdx, "Z")] = errZ!;
                            valid = false;
                        }

                        break;

                    case "Label":
                        label = string.IsNullOrWhiteSpace(edit.RawText) ? null : edit.RawText.Trim();
                        break;
                }
            }

            if (!valid)
            {
                continue;
            }

            var updated = new StructuralNode(id, Length.FromMeters(x), Length.FromMeters(y), Length.FromMeters(z), label);
            StageRowUpdate(entry, id, updated, writes, removals, renameMap);
        }

        StructuralModel resultModel = model with { Nodes = ApplyDictionaryChanges(model.Nodes, removals, writes) };
        if (renameMap.Count > 0)
        {
            resultModel = CascadeNodeRenames(resultModel, renameMap);
        }

        return (resultModel, BuildResult(cellErrors));
    }

    /// <summary>Applies a batch edit request to the Materials table.</summary>
    public static (StructuralModel Model, SpreadsheetBatchEditResult Result) ApplyMaterialsBatch(
        StructuralModel model,
        IReadOnlyList<Material> orderedRows,
        SpreadsheetBatchEditRequest request)
    {
        var cellErrors = new Dictionary<(int, string), string>();
        var rowsByIndex = InitWorkingRows(orderedRows, m => m.Id, "MAT-", (_, id) =>
        {
            Material preset = MaterialPresets.SteelA992(id);
            return (Material)new IsotropicMaterial(
                id,
                $"Material {id}",
                preset.Category,
                preset.LongitudinalElasticModulus,
                0.30,
                preset.DensityKgPerCubicMeter,
                preset.LongitudinalThermalExpansion)
            {
                YieldStrength = preset.YieldStrength,
                UltimateStrength = preset.UltimateStrength,
            };
        }, request, allowAdd: true, cellErrors);

        var writes = new List<(string Key, Material Value)>();
        var removals = new List<string>();
        var renameMap = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (IGrouping<int, SpreadsheetCellEdit> group in request.Edits.GroupBy(e => e.RowIndex))
        {
            int rIdx = group.Key;
            if (!rowsByIndex.TryGetValue(rIdx, out WorkingRow<Material>? entry))
            {
                continue;
            }

            Material cur = entry.Row;
            string id = entry.ResolvedId;
            string name = cur.Name;
            MaterialCategory category = cur.Category;
            double ePa = cur.LongitudinalElasticModulus.Pascals;
            double nu = cur is IsotropicMaterial iso0 ? iso0.PoissonsRatio : ((OrthotropicMaterial)cur).Nuxy;
            double gPa = cur.EffectiveShearModulus.Pascals;
            double density = cur.DensityKgPerCubicMeter;
            double alpha = cur.LongitudinalThermalExpansion;
            Stress? fy = cur.YieldStrength;
            Stress? fu = cur.UltimateStrength;
            Stress? fc = cur.CompressiveStrength;

            bool editedEOrNu = false;
            bool editedG = false;
            bool valid = true;

            foreach (SpreadsheetCellEdit edit in group)
            {
                switch (edit.ColumnKey)
                {
                    case "Name":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "Name")] = "Material name cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            name = edit.RawText.Trim();
                        }

                        break;

                    case "Category":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out MaterialCategory parsedCat))
                        {
                            category = parsedCat;
                        }
                        else
                        {
                            cellErrors[(rIdx, "Category")] = $"Invalid material category '{edit.RawText}'.";
                            valid = false;
                        }

                        break;

                    case "E":
                        if (TryParsePositiveSi(edit, "Elastic modulus E", out double parsedE, out string? errE))
                        {
                            ePa = parsedE;
                            editedEOrNu = true;
                        }
                        else
                        {
                            cellErrors[(rIdx, "E")] = errE!;
                            valid = false;
                        }

                        break;

                    case "Nu":
                        if (SpreadsheetNavigationHelper.TryParseFiniteDouble(edit.RawText, out double parsedNu))
                        {
                            double maxNu = cur is OrthotropicMaterial ? 0.99 : 0.5;
                            if (parsedNu <= -1.0 || parsedNu >= maxNu)
                            {
                                cellErrors[(rIdx, "Nu")] = $"Poisson's ratio must lie in (-1.0, {maxNu}).";
                                valid = false;
                            }
                            else
                            {
                                nu = parsedNu;
                                editedEOrNu = true;
                            }
                        }
                        else
                        {
                            cellErrors[(rIdx, "Nu")] = $"Invalid number '{edit.RawText}'.";
                            valid = false;
                        }

                        break;

                    case "G":
                        if (TryParsePositiveSi(edit, "Shear modulus G", out double parsedG, out string? errG))
                        {
                            gPa = parsedG;
                            editedG = true;
                        }
                        else
                        {
                            cellErrors[(rIdx, "G")] = errG!;
                            valid = false;
                        }

                        break;

                    case "Density":
                        if (TryParseNonNegativeSi(edit, "Density", out double parsedRho, out string? errRho))
                        {
                            density = parsedRho;
                        }
                        else
                        {
                            cellErrors[(rIdx, "Density")] = errRho!;
                            valid = false;
                        }

                        break;

                    case "Alpha":
                        if (TryParseNonNegativeSi(edit, "Thermal expansion α", out double parsedAlpha, out string? errAlpha))
                        {
                            alpha = parsedAlpha;
                        }
                        else
                        {
                            cellErrors[(rIdx, "Alpha")] = errAlpha!;
                            valid = false;
                        }

                        break;

                    case "Fy":
                        if (TryParseOptionalNonNegativeStress(edit, out Stress? nextFy, out string? errFy)) fy = nextFy;
                        else { cellErrors[(rIdx, "Fy")] = errFy!; valid = false; }
                        break;

                    case "Fu":
                        if (TryParseOptionalNonNegativeStress(edit, out Stress? nextFu, out string? errFu)) fu = nextFu;
                        else { cellErrors[(rIdx, "Fu")] = errFu!; valid = false; }
                        break;

                    case "Fc":
                        if (TryParseOptionalNonNegativeStress(edit, out Stress? nextFc, out string? errFc)) fc = nextFc;
                        else { cellErrors[(rIdx, "Fc")] = errFc!; valid = false; }
                        break;
                }
            }

            if (!valid)
            {
                continue;
            }

            Material updated;
            if (cur is OrthotropicMaterial ortho)
            {
                updated = new OrthotropicMaterial(
                    id, name, category,
                    Stress.FromPascals(ePa), ortho.Ey, ortho.Ez,
                    nu, ortho.Nuyz, ortho.Nuxz,
                    Stress.FromPascals(gPa), ortho.Gyz, ortho.Gxz,
                    density, alpha, ortho.AlphaY, ortho.AlphaZ)
                {
                    YieldStrength = fy,
                    UltimateStrength = fu,
                    CompressiveStrength = fc,
                };
            }
            else
            {
                Stress? explicitG = (!editedG && editedEOrNu) ? null : Stress.FromPascals(gPa);
                updated = new IsotropicMaterial(
                    id, name, category,
                    Stress.FromPascals(ePa), nu, density, alpha, explicitG)
                {
                    YieldStrength = fy,
                    UltimateStrength = fu,
                    CompressiveStrength = fc,
                };
            }

            StageRowUpdate(entry, id, updated, writes, removals, renameMap);
        }

        StructuralModel resultModel = model with { Materials = ApplyDictionaryChanges(model.Materials, removals, writes) };
        if (renameMap.Count > 0)
        {
            resultModel = CascadeMaterialRenames(resultModel, renameMap);
        }

        return (resultModel, BuildResult(cellErrors));
    }

    /// <summary>Applies a batch edit request to the Cross-Sections table.</summary>
    public static (StructuralModel Model, SpreadsheetBatchEditResult Result) ApplySectionsBatch(
        StructuralModel model,
        IReadOnlyList<CrossSection> orderedRows,
        SpreadsheetBatchEditRequest request)
    {
        var cellErrors = new Dictionary<(int, string), string>();
        var rowsByIndex = InitWorkingRows(orderedRows, s => s.Id, "SEC-", (_, id) =>
            CrossSection.CreateRectangular(id, $"Rect 12x24 ({id})", Length.FromInches(12.0), Length.FromInches(24.0)),
            request, allowAdd: true, cellErrors);

        var writes = new List<(string Key, CrossSection Value)>();
        var removals = new List<string>();
        var renameMap = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (IGrouping<int, SpreadsheetCellEdit> group in request.Edits.GroupBy(e => e.RowIndex))
        {
            int rIdx = group.Key;
            if (!rowsByIndex.TryGetValue(rIdx, out WorkingRow<CrossSection>? entry))
            {
                continue;
            }

            CrossSection cur = entry.Row;
            string id = entry.ResolvedId;
            string name = cur.Name;
            CrossSectionShapeType shape = cur.ShapeType;
            double area = cur.Area.SquareMeters;
            double iy = cur.InertiaY.MetersToFourth;
            double iz = cur.InertiaZ.MetersToFourth;
            double j = cur.TorsionalConstant.MetersToFourth;
            double avy = cur.ShearAreaY.SquareMeters;
            double avz = cur.ShearAreaZ.SquareMeters;
            double sy = cur.SectionModulusY.CubicMeters;
            double sz = cur.SectionModulusZ.CubicMeters;
            double zy = cur.PlasticModulusY.CubicMeters;
            double zz = cur.PlasticModulusZ.CubicMeters;
            Length? depth = cur.Dimensions?.Depth;
            Length? width = cur.Dimensions?.Width;

            bool editedMech = false;
            bool editedDims = false;
            bool valid = true;

            foreach (SpreadsheetCellEdit edit in group)
            {
                switch (edit.ColumnKey)
                {
                    case "Name":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "Name")] = "Section name cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            name = edit.RawText.Trim();
                        }

                        break;

                    case "ShapeType":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out CrossSectionShapeType parsedShape))
                        {
                            shape = parsedShape;
                        }
                        else
                        {
                            cellErrors[(rIdx, "ShapeType")] = $"Invalid shape type '{edit.RawText}'.";
                            valid = false;
                        }

                        break;

                    case "Area":
                        if (TryParsePositiveSi(edit, "Area", out double vA, out string? errA)) { area = vA; editedMech = true; }
                        else { cellErrors[(rIdx, "Area")] = errA!; valid = false; }
                        break;

                    case "Iy":
                        if (TryParsePositiveSi(edit, "Iy", out double vIy, out string? errIy)) { iy = vIy; editedMech = true; }
                        else { cellErrors[(rIdx, "Iy")] = errIy!; valid = false; }
                        break;

                    case "Iz":
                        if (TryParsePositiveSi(edit, "Iz", out double vIz, out string? errIz)) { iz = vIz; editedMech = true; }
                        else { cellErrors[(rIdx, "Iz")] = errIz!; valid = false; }
                        break;

                    case "J":
                        if (TryParseNonNegativeSi(edit, "J", out double vJ, out string? errJ)) { j = vJ; editedMech = true; }
                        else { cellErrors[(rIdx, "J")] = errJ!; valid = false; }
                        break;

                    case "Avy":
                        if (TryParseNonNegativeSi(edit, "Avy", out double vAvy, out string? errAvy)) { avy = vAvy; editedMech = true; }
                        else { cellErrors[(rIdx, "Avy")] = errAvy!; valid = false; }
                        break;

                    case "Avz":
                        if (TryParseNonNegativeSi(edit, "Avz", out double vAvz, out string? errAvz)) { avz = vAvz; editedMech = true; }
                        else { cellErrors[(rIdx, "Avz")] = errAvz!; valid = false; }
                        break;

                    case "Sy":
                        if (TryParseNonNegativeSi(edit, "Sy", out double vSy, out string? errSy)) { sy = vSy; editedMech = true; }
                        else { cellErrors[(rIdx, "Sy")] = errSy!; valid = false; }
                        break;

                    case "Sz":
                        if (TryParseNonNegativeSi(edit, "Sz", out double vSz, out string? errSz)) { sz = vSz; editedMech = true; }
                        else { cellErrors[(rIdx, "Sz")] = errSz!; valid = false; }
                        break;

                    case "Zy":
                        if (TryParseNonNegativeSi(edit, "Zy", out double vZy, out string? errZy)) { zy = vZy; editedMech = true; }
                        else { cellErrors[(rIdx, "Zy")] = errZy!; valid = false; }
                        break;

                    case "Zz":
                        if (TryParseNonNegativeSi(edit, "Zz", out double vZz, out string? errZz)) { zz = vZz; editedMech = true; }
                        else { cellErrors[(rIdx, "Zz")] = errZz!; valid = false; }
                        break;

                    case "Depth":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            depth = null;
                        }
                        else if (TryParsePositiveSi(edit, "Depth", out double vD, out string? errD))
                        {
                            depth = Length.FromMeters(vD);
                            editedDims = true;
                        }
                        else
                        {
                            cellErrors[(rIdx, "Depth")] = errD!;
                            valid = false;
                        }

                        break;

                    case "Width":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            width = null;
                        }
                        else if (TryParsePositiveSi(edit, "Width", out double vB, out string? errB))
                        {
                            width = Length.FromMeters(vB);
                            editedDims = true;
                        }
                        else
                        {
                            cellErrors[(rIdx, "Width")] = errB!;
                            valid = false;
                        }

                        break;
                }
            }

            if (!valid)
            {
                continue;
            }

            CrossSection updated;
            // Recompute rectangular properties automatically when dimensions change without explicit mechanical overrides.
            if (!editedMech && editedDims && shape == CrossSectionShapeType.Rectangular && depth is not null && width is not null)
            {
                updated = CrossSection.CreateRectangular(id, name, width.Value, depth.Value);
            }
            else
            {
                CrossSectionDimensions? dims = (cur.Dimensions, depth, width) switch
                {
                    (null, null, null) => null,
                    (var d, _, _) => (d ?? new CrossSectionDimensions()) with { Depth = depth, Width = width },
                };

                updated = new CrossSection(
                    id, name, shape,
                    Area.FromSquareMeters(area),
                    Inertia.FromMetersToFourth(iy),
                    Inertia.FromMetersToFourth(iz),
                    Inertia.FromMetersToFourth(j),
                    Area.FromSquareMeters(avy),
                    Area.FromSquareMeters(avz),
                    SectionModulus.FromCubicMeters(sy),
                    SectionModulus.FromCubicMeters(sz),
                    SectionModulus.FromCubicMeters(zy),
                    SectionModulus.FromCubicMeters(zz),
                    cur.WarpingConstantM6)
                {
                    Dimensions = dims,
                };
            }

            StageRowUpdate(entry, id, updated, writes, removals, renameMap);
        }

        StructuralModel resultModel = model with { CrossSections = ApplyDictionaryChanges(model.CrossSections, removals, writes) };
        if (renameMap.Count > 0)
        {
            resultModel = CascadeSectionRenames(resultModel, renameMap);
        }

        return (resultModel, BuildResult(cellErrors));
    }

    /// <summary>Applies a batch edit request to the Supports/Springs table.</summary>
    public static (StructuralModel Model, SpreadsheetBatchEditResult Result) ApplySupportsBatch(
        StructuralModel model,
        IReadOnlyList<NodalSupport> orderedRows,
        SpreadsheetBatchEditRequest request)
    {
        var cellErrors = new Dictionary<(int, string), string>();
        string fallbackNode = model.Nodes.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "N1";

        var rowsByIndex = InitWorkingRows(orderedRows, s => s.Id, "SUP-", (_, id) =>
            NodalSupport.Pinned(id, fallbackNode),
            request, allowAdd: true, cellErrors);

        var writes = new List<(string Key, NodalSupport Value)>();
        var removals = new List<string>();
        var renameMap = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (IGrouping<int, SpreadsheetCellEdit> group in request.Edits.GroupBy(e => e.RowIndex))
        {
            int rIdx = group.Key;
            if (!rowsByIndex.TryGetValue(rIdx, out WorkingRow<NodalSupport>? entry))
            {
                continue;
            }

            NodalSupport cur = entry.Row;
            string id = entry.ResolvedId;
            string nodeId = cur.NodeId;
            bool dx = cur.RestrainDx;
            bool dy = cur.RestrainDy;
            bool dz = cur.RestrainDz;
            bool rx = cur.RestrainRx;
            bool ry = cur.RestrainRy;
            bool rz = cur.RestrainRz;
            double kx = cur.SpringKxNewtonsPerMeter;
            double ky = cur.SpringKyNewtonsPerMeter;
            double kz = cur.SpringKzNewtonsPerMeter;
            double krx = cur.SpringKrxNewtonMetersPerRad;
            double kry = cur.SpringKryNewtonMetersPerRad;
            double krz = cur.SpringKrzNewtonMetersPerRad;
            TensionCompressionFlag kxBehavior = cur.SpringKxBehavior;
            TensionCompressionFlag kyBehavior = cur.SpringKyBehavior;
            TensionCompressionFlag kzBehavior = cur.SpringKzBehavior;
            bool valid = true;

            foreach (SpreadsheetCellEdit edit in group)
            {
                switch (edit.ColumnKey)
                {
                    case "NodeId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "NodeId")] = "Target Node ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            nodeId = edit.RawText.Trim();
                        }

                        break;

                    case "Preset":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out SupportPresetKind preset))
                        {
                            switch (preset)
                            {
                                case SupportPresetKind.Fixed:
                                    dx = dy = dz = rx = ry = rz = true;
                                    break;
                                case SupportPresetKind.Pinned:
                                    dx = dy = dz = true;
                                    rx = ry = rz = false;
                                    break;
                                case SupportPresetKind.RollerY:
                                    dx = dz = rx = ry = rz = false;
                                    dy = true;
                                    break;
                                case SupportPresetKind.RollerX:
                                    dy = dz = rx = ry = rz = false;
                                    dx = true;
                                    break;
                            }
                        }

                        break;

                    case "Dx": if (TryParseBoolCell(edit, out bool bDx, out string? eDx)) dx = bDx; else { cellErrors[(rIdx, "Dx")] = eDx!; valid = false; } break;
                    case "Dy": if (TryParseBoolCell(edit, out bool bDy, out string? eDy)) dy = bDy; else { cellErrors[(rIdx, "Dy")] = eDy!; valid = false; } break;
                    case "Dz": if (TryParseBoolCell(edit, out bool bDz, out string? eDz)) dz = bDz; else { cellErrors[(rIdx, "Dz")] = eDz!; valid = false; } break;
                    case "Rx": if (TryParseBoolCell(edit, out bool bRx, out string? eRx)) rx = bRx; else { cellErrors[(rIdx, "Rx")] = eRx!; valid = false; } break;
                    case "Ry": if (TryParseBoolCell(edit, out bool bRy, out string? eRy)) ry = bRy; else { cellErrors[(rIdx, "Ry")] = eRy!; valid = false; } break;
                    case "Rz": if (TryParseBoolCell(edit, out bool bRz, out string? eRz)) rz = bRz; else { cellErrors[(rIdx, "Rz")] = eRz!; valid = false; } break;

                    case "Kx": if (TryParseNonNegativeSi(edit, "Kx", out double vKx, out string? eKx)) kx = vKx; else { cellErrors[(rIdx, "Kx")] = eKx!; valid = false; } break;
                    case "Ky": if (TryParseNonNegativeSi(edit, "Ky", out double vKy, out string? eKy)) ky = vKy; else { cellErrors[(rIdx, "Ky")] = eKy!; valid = false; } break;
                    case "Kz": if (TryParseNonNegativeSi(edit, "Kz", out double vKz, out string? eKz)) kz = vKz; else { cellErrors[(rIdx, "Kz")] = eKz!; valid = false; } break;
                    case "Krx": if (TryParseNonNegativeSi(edit, "Krx", out double vKrx, out string? eKrx)) krx = vKrx; else { cellErrors[(rIdx, "Krx")] = eKrx!; valid = false; } break;
                    case "Kry": if (TryParseNonNegativeSi(edit, "Kry", out double vKry, out string? eKry)) kry = vKry; else { cellErrors[(rIdx, "Kry")] = eKry!; valid = false; } break;
                    case "Krz": if (TryParseNonNegativeSi(edit, "Krz", out double vKrz, out string? eKrz)) krz = vKrz; else { cellErrors[(rIdx, "Krz")] = eKrz!; valid = false; } break;
                    case "KxDir":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out TensionCompressionFlag fkX)) kxBehavior = fkX;
                        else { cellErrors[(rIdx, "KxDir")] = $"Invalid spring direction '{edit.RawText}'."; valid = false; }
                        break;
                    case "KyDir":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out TensionCompressionFlag fkY)) kyBehavior = fkY;
                        else { cellErrors[(rIdx, "KyDir")] = $"Invalid spring direction '{edit.RawText}'."; valid = false; }
                        break;
                    case "KzDir":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out TensionCompressionFlag fkZ)) kzBehavior = fkZ;
                        else { cellErrors[(rIdx, "KzDir")] = $"Invalid spring direction '{edit.RawText}'."; valid = false; }
                        break;
                }
            }

            if (!valid)
            {
                continue;
            }

            var updated = new NodalSupport(id, nodeId, dx, dy, dz, rx, ry, rz, kx, ky, kz, krx, kry, krz)
            {
                SpringKxBehavior = kxBehavior,
                SpringKyBehavior = kyBehavior,
                SpringKzBehavior = kzBehavior,
            };
            StageRowUpdate(entry, id, updated, writes, removals, renameMap);
        }

        return (model with { Supports = ApplyDictionaryChanges(model.Supports, removals, writes) }, BuildResult(cellErrors));
    }

    /// <summary>Applies a batch edit request to the Members table.</summary>
    public static (StructuralModel Model, SpreadsheetBatchEditResult Result) ApplyMembersBatch(
        StructuralModel model,
        IReadOnlyList<FrameMember> orderedRows,
        SpreadsheetBatchEditRequest request)
    {
        var cellErrors = new Dictionary<(int, string), string>();
        List<string> nodeIds = model.Nodes.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        string defStart = nodeIds.Count >= 1 ? nodeIds[0] : "N1";
        string defEnd = nodeIds.Count >= 2 ? nodeIds[1] : (defStart == "N1" ? "N2" : "N1");
        string defMat = model.Materials.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "MAT-A992";
        string defSec = model.CrossSections.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "SEC-1";

        var rowsByIndex = InitWorkingRows(orderedRows, m => m.Id, "M", (_, id) =>
            new FrameMember(id, defStart, defEnd, defMat, defSec),
            request, allowAdd: true, cellErrors);

        var writes = new List<(string Key, FrameMember Value)>();
        var removals = new List<string>();
        var renameMap = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (IGrouping<int, SpreadsheetCellEdit> group in request.Edits.GroupBy(e => e.RowIndex))
        {
            int rIdx = group.Key;
            if (!rowsByIndex.TryGetValue(rIdx, out WorkingRow<FrameMember>? entry))
            {
                continue;
            }

            FrameMember cur = entry.Row;
            string id = entry.ResolvedId;
            FrameMemberType memberType = cur.MemberType;
            string startNodeId = cur.StartNodeId;
            string endNodeId = cur.EndNodeId;
            string materialId = cur.MaterialId;
            string sectionId = cur.CrossSectionId;
            double rollAngleRad = cur.RollAngle.Radians;
            string? kNodeId = cur.OrientationNodeId;
            TensionCompressionFlag tcFlag = cur.TensionCompressionFlag;
            bool shearDef = cur.ShearDeformationFlag;
            string? label = cur.Label;
            bool valid = true;

            foreach (SpreadsheetCellEdit edit in group)
            {
                switch (edit.ColumnKey)
                {
                    case "MemberType":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out FrameMemberType parsedType))
                        {
                            memberType = parsedType;
                        }
                        else
                        {
                            cellErrors[(rIdx, "MemberType")] = $"Invalid MemberType '{edit.RawText}'. Expected Frame or Truss.";
                            valid = false;
                        }

                        break;

                    case "StartNodeId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "StartNodeId")] = "Start node ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            startNodeId = edit.RawText.Trim();
                        }

                        break;

                    case "EndNodeId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "EndNodeId")] = "End node ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            endNodeId = edit.RawText.Trim();
                        }

                        break;

                    case "MaterialId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "MaterialId")] = "Material ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            materialId = edit.RawText.Trim();
                        }

                        break;

                    case "CrossSectionId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "CrossSectionId")] = "Cross-Section ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            sectionId = edit.RawText.Trim();
                        }

                        break;

                    case "RollAngle":
                        if (TryParseFiniteSi(edit, out double rad, out string? errRoll)) rollAngleRad = rad;
                        else { cellErrors[(rIdx, "RollAngle")] = errRoll!; valid = false; }
                        break;

                    case "OrientationNodeId":
                        kNodeId = string.IsNullOrWhiteSpace(edit.RawText) ? null : edit.RawText.Trim();
                        break;

                    case "TensionCompressionFlag":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out TensionCompressionFlag parsedTc))
                        {
                            tcFlag = parsedTc;
                        }
                        else
                        {
                            cellErrors[(rIdx, "TensionCompressionFlag")] = $"Invalid Tension/Compression flag '{edit.RawText}'.";
                            valid = false;
                        }

                        break;

                    case "ShearDeformationFlag":
                        if (TryParseBoolCell(edit, out bool bShear, out string? errShear)) shearDef = bShear;
                        else { cellErrors[(rIdx, "ShearDeformationFlag")] = errShear!; valid = false; }
                        break;

                    case "Label":
                        label = string.IsNullOrWhiteSpace(edit.RawText) ? null : edit.RawText.Trim();
                        break;
                }
            }

            if (string.Equals(startNodeId, endNodeId, StringComparison.Ordinal))
            {
                cellErrors[(rIdx, "EndNodeId")] = "StartNodeId and EndNodeId must reference distinct nodes.";
                valid = false;
            }

            if (!valid)
            {
                continue;
            }

            FrameMember updated = new(id, startNodeId, endNodeId, materialId, sectionId)
            {
                MemberType = memberType,
                RollAngle = Angle.FromRadians(rollAngleRad),
                OrientationNodeId = kNodeId,
                StartReleases = cur.StartReleases,
                EndReleases = cur.EndReleases,
                RigidOffsets = cur.RigidOffsets,
                TensionCompressionFlag = tcFlag,
                ShearDeformationFlag = shearDef,
                Label = label,
            };

            StageRowUpdate(entry, id, updated, writes, removals, renameMap);
        }

        StructuralModel resultModel = model with { Members = ApplyDictionaryChanges(model.Members, removals, writes) };
        if (renameMap.Count > 0)
        {
            resultModel = CascadeMemberRenames(resultModel, renameMap);
        }

        return (resultModel, BuildResult(cellErrors));
    }

    /// <summary>Applies a batch edit request to the End Releases &amp; Rigid Offsets table.</summary>
    public static (StructuralModel Model, SpreadsheetBatchEditResult Result) ApplyEndReleasesBatch(
        StructuralModel model,
        IReadOnlyList<FrameMember> orderedRows,
        SpreadsheetBatchEditRequest request)
    {
        var cellErrors = new Dictionary<(int, string), string>();
        var nextMembers = model.Members.ToBuilder();

        foreach (IGrouping<int, SpreadsheetCellEdit> group in request.Edits.GroupBy(e => e.RowIndex))
        {
            int rIdx = group.Key;
            if (rIdx < 0 || rIdx >= orderedRows.Count)
            {
                continue;
            }

            FrameMember cur = orderedRows[rIdx];
            EndReleases iRel = cur.StartReleases;
            EndReleases jRel = cur.EndReleases;
            double startOffset = cur.RigidOffsets.StartOffset.Meters;
            double endOffset = cur.RigidOffsets.EndOffset.Meters;
            bool valid = true;

            foreach (SpreadsheetCellEdit edit in group)
            {
                switch (edit.ColumnKey)
                {
                    case "I_Preset":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out EndReleasePresetKind iPreset))
                        {
                            iRel = ApplyReleasePreset(iRel, iPreset);
                        }

                        break;
                    case "I_Fx": if (TryParseBoolCell(edit, out bool iFx, out string? e1)) iRel = iRel with { ReleaseFx = iFx }; else { cellErrors[(rIdx, "I_Fx")] = e1!; valid = false; } break;
                    case "I_Fy": if (TryParseBoolCell(edit, out bool iFy, out string? e2)) iRel = iRel with { ReleaseFy = iFy }; else { cellErrors[(rIdx, "I_Fy")] = e2!; valid = false; } break;
                    case "I_Fz": if (TryParseBoolCell(edit, out bool iFz, out string? e3)) iRel = iRel with { ReleaseFz = iFz }; else { cellErrors[(rIdx, "I_Fz")] = e3!; valid = false; } break;
                    case "I_Mx": if (TryParseBoolCell(edit, out bool iMx, out string? e4)) iRel = iRel with { ReleaseMx = iMx }; else { cellErrors[(rIdx, "I_Mx")] = e4!; valid = false; } break;
                    case "I_My": if (TryParseBoolCell(edit, out bool iMy, out string? e5)) iRel = iRel with { ReleaseMy = iMy }; else { cellErrors[(rIdx, "I_My")] = e5!; valid = false; } break;
                    case "I_Mz": if (TryParseBoolCell(edit, out bool iMz, out string? e6)) iRel = iRel with { ReleaseMz = iMz }; else { cellErrors[(rIdx, "I_Mz")] = e6!; valid = false; } break;

                    case "J_Preset":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out EndReleasePresetKind jPreset))
                        {
                            jRel = ApplyReleasePreset(jRel, jPreset);
                        }

                        break;
                    case "J_Fx": if (TryParseBoolCell(edit, out bool jFx, out string? e7)) jRel = jRel with { ReleaseFx = jFx }; else { cellErrors[(rIdx, "J_Fx")] = e7!; valid = false; } break;
                    case "J_Fy": if (TryParseBoolCell(edit, out bool jFy, out string? e8)) jRel = jRel with { ReleaseFy = jFy }; else { cellErrors[(rIdx, "J_Fy")] = e8!; valid = false; } break;
                    case "J_Fz": if (TryParseBoolCell(edit, out bool jFz, out string? e9)) jRel = jRel with { ReleaseFz = jFz }; else { cellErrors[(rIdx, "J_Fz")] = e9!; valid = false; } break;
                    case "J_Mx": if (TryParseBoolCell(edit, out bool jMx, out string? e10)) jRel = jRel with { ReleaseMx = jMx }; else { cellErrors[(rIdx, "J_Mx")] = e10!; valid = false; } break;
                    case "J_My": if (TryParseBoolCell(edit, out bool jMy, out string? e11)) jRel = jRel with { ReleaseMy = jMy }; else { cellErrors[(rIdx, "J_My")] = e11!; valid = false; } break;
                    case "J_Mz": if (TryParseBoolCell(edit, out bool jMz, out string? e12)) jRel = jRel with { ReleaseMz = jMz }; else { cellErrors[(rIdx, "J_Mz")] = e12!; valid = false; } break;

                    case "StartOffset":
                        if (TryParseNonNegativeSi(edit, "Start Offset", out double vSo, out string? errSo)) startOffset = vSo;
                        else { cellErrors[(rIdx, "StartOffset")] = errSo!; valid = false; }
                        break;

                    case "EndOffset":
                        if (TryParseNonNegativeSi(edit, "End Offset", out double vEo, out string? errEo)) endOffset = vEo;
                        else { cellErrors[(rIdx, "EndOffset")] = errEo!; valid = false; }
                        break;
                }
            }

            if (!valid)
            {
                continue;
            }

            nextMembers[cur.Id] = cur with
            {
                StartReleases = iRel,
                EndReleases = jRel,
                RigidOffsets = new RigidOffsets(Length.FromMeters(startOffset), Length.FromMeters(endOffset)),
            };
        }

        return (model with { Members = nextMembers.ToImmutable() }, BuildResult(cellErrors));
    }

    internal static EndReleases ApplyReleasePreset(EndReleases current, EndReleasePresetKind preset) => preset switch
    {
        EndReleasePresetKind.Fixed => EndReleases.Fixed,
        EndReleasePresetKind.PinnedMoments => EndReleases.PinnedMoments,
        EndReleasePresetKind.TrussPin => EndReleases.TrussPin,
        _ => current,
    };

    internal sealed record WorkingRow<TRow>(string? OriginalKey, string ResolvedId, TRow Row, bool IsNew);

    internal static Dictionary<int, WorkingRow<TRow>> InitWorkingRows<TRow>(
        IReadOnlyList<TRow> orderedRows,
        Func<TRow, string> keySelector,
        string idPrefix,
        Func<int, string, TRow> newRowFactory,
        SpreadsheetBatchEditRequest request,
        bool allowAdd,
        Dictionary<(int, string), string> cellErrors)
    {
        var explicitIds = new Dictionary<int, string>();
        foreach (SpreadsheetCellEdit edit in request.Edits)
        {
            if (string.Equals(edit.ColumnKey, "Id", StringComparison.Ordinal))
            {
                explicitIds[edit.RowIndex] = edit.RawText.Trim();
            }
        }

        // Untouched rows (and rows not explicitly changing their ID) retain priority over their existing keys.
        var untouchedClaimed = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < orderedRows.Count; i++)
        {
            if (!explicitIds.ContainsKey(i))
            {
                untouchedClaimed.Add(keySelector(orderedRows[i]));
            }
        }

        var reserved = new HashSet<string>(untouchedClaimed, StringComparer.Ordinal);
        foreach (string raw in explicitIds.Values)
        {
            if (!string.IsNullOrWhiteSpace(raw))
            {
                reserved.Add(raw);
            }
        }

        var editedClaimed = new HashSet<string>(StringComparer.Ordinal);
        var map = new Dictionary<int, WorkingRow<TRow>>();

        foreach (int rIdx in request.Edits.Select(e => e.RowIndex).Distinct().OrderBy(i => i))
        {
            string targetId;
            if (explicitIds.TryGetValue(rIdx, out string? rawId))
            {
                if (string.IsNullOrWhiteSpace(rawId))
                {
                    cellErrors[(rIdx, "Id")] = "ID cannot be blank.";
                    continue;
                }

                if (untouchedClaimed.Contains(rawId) || !editedClaimed.Add(rawId))
                {
                    cellErrors[(rIdx, "Id")] = $"Duplicate ID '{rawId}'.";
                    continue;
                }

                targetId = rawId;
            }
            else if (rIdx >= 0 && rIdx < orderedRows.Count)
            {
                targetId = keySelector(orderedRows[rIdx]);
                editedClaimed.Add(targetId);
            }
            else if (allowAdd && rIdx >= orderedRows.Count)
            {
                targetId = GenerateNextId(reserved, idPrefix);
                reserved.Add(targetId);
                editedClaimed.Add(targetId);
            }
            else
            {
                continue;
            }

            if (rIdx >= 0 && rIdx < orderedRows.Count)
            {
                TRow row = orderedRows[rIdx];
                map[rIdx] = new WorkingRow<TRow>(keySelector(row), targetId, row, IsNew: false);
            }
            else if (allowAdd && rIdx >= orderedRows.Count)
            {
                TRow created = newRowFactory(rIdx, targetId);
                map[rIdx] = new WorkingRow<TRow>(null, targetId, created, IsNew: true);
            }
        }

        return map;
    }

    internal static void StageRowUpdate<TRow>(
        WorkingRow<TRow> entry,
        string newId,
        TRow updated,
        List<(string Key, TRow Value)> writes,
        List<string> removals,
        Dictionary<string, string> renameMap)
    {
        if (!entry.IsNew && !string.Equals(entry.OriginalKey, newId, StringComparison.Ordinal))
        {
            removals.Add(entry.OriginalKey!);
            renameMap[entry.OriginalKey!] = newId;
        }

        writes.Add((newId, updated));
    }

    internal static ImmutableDictionary<string, TRow> ApplyDictionaryChanges<TRow>(
        ImmutableDictionary<string, TRow> source,
        IReadOnlyList<string> removals,
        IReadOnlyList<(string Key, TRow Value)> writes)
    {
        if (removals.Count == 0 && writes.Count == 0)
        {
            return source;
        }

        ImmutableDictionary<string, TRow>.Builder builder = source.ToBuilder();
        foreach (string key in removals)
        {
            builder.Remove(key);
        }

        foreach ((string key, TRow val) in writes)
        {
            builder[key] = val;
        }

        return builder.ToImmutable();
    }

    internal static bool TryParseFiniteSi(SpreadsheetCellEdit edit, out double siValue, out string? error)
    {
        if (!SpreadsheetNavigationHelper.TryParseFiniteDouble(edit.RawText, out double displayVal))
        {
            siValue = 0.0;
            error = $"Invalid number '{edit.RawText}'.";
            return false;
        }

        siValue = edit.ActiveUnit.ToSi(displayVal);
        if (!double.IsFinite(siValue))
        {
            error = "Converted value is out of finite range.";
            return false;
        }

        error = null;
        return true;
    }

    internal static bool TryParseNonNegativeSi(SpreadsheetCellEdit edit, string fieldLabel, out double siValue, out string? error)
    {
        if (!TryParseFiniteSi(edit, out siValue, out error))
        {
            return false;
        }

        if (siValue < 0.0)
        {
            error = $"{fieldLabel} must be non-negative (>= 0).";
            return false;
        }

        return true;
    }

    internal static bool TryParsePositiveSi(SpreadsheetCellEdit edit, string fieldLabel, out double siValue, out string? error)
    {
        if (!TryParseFiniteSi(edit, out siValue, out error))
        {
            return false;
        }

        if (siValue <= 0.0)
        {
            error = $"{fieldLabel} must be strictly positive (> 0).";
            return false;
        }

        return true;
    }

    internal static bool TryParseBoolCell(SpreadsheetCellEdit edit, out bool value, out string? error)
    {
        if (SpreadsheetNavigationHelper.TryParseBoolean(edit.RawText, out value))
        {
            error = null;
            return true;
        }

        error = $"Invalid boolean '{edit.RawText}'. Expected TRUE/FALSE or 1/0.";
        return false;
    }

    internal static SpreadsheetBatchEditResult BuildResult(Dictionary<(int, string), string> cellErrors) =>
        cellErrors.Count == 0
            ? SpreadsheetBatchEditResult.Success
            : new SpreadsheetBatchEditResult
            {
                CellErrors = cellErrors,
                SummaryMessage = $"{cellErrors.Count} cell(s) rejected by validation; valid cells were saved.",
            };

    private static bool TryParseOptionalNonNegativeStress(SpreadsheetCellEdit edit, out Stress? stress, out string? error)
    {
        if (string.IsNullOrWhiteSpace(edit.RawText) || string.Equals(edit.RawText.Trim(), "—", StringComparison.Ordinal))
        {
            stress = null;
            error = null;
            return true;
        }

        if (TryParseNonNegativeSi(edit, "Strength", out double pa, out error))
        {
            stress = Stress.FromPascals(pa);
            return true;
        }

        stress = null;
        return false;
    }

    private static string MapId(string id, Dictionary<string, string> renameMap) =>
        renameMap.TryGetValue(id, out string? next) ? next : id;

    private static StructuralModel CascadeNodeRenames(StructuralModel model, Dictionary<string, string> renameMap)
    {
        var members = model.Members.ToBuilder();
        foreach ((string mid, FrameMember m) in model.Members)
        {
            string sId = MapId(m.StartNodeId, renameMap);
            string eId = MapId(m.EndNodeId, renameMap);
            string? kId = m.OrientationNodeId is not null ? MapId(m.OrientationNodeId, renameMap) : null;
            if (!string.Equals(sId, m.StartNodeId, StringComparison.Ordinal) ||
                !string.Equals(eId, m.EndNodeId, StringComparison.Ordinal) ||
                !string.Equals(kId, m.OrientationNodeId, StringComparison.Ordinal))
            {
                members[mid] = new FrameMember(m.Id, sId, eId, m.MaterialId, m.CrossSectionId)
                {
                    RollAngle = m.RollAngle,
                    OrientationNodeId = kId,
                    MemberType = m.MemberType,
                    StartReleases = m.StartReleases,
                    EndReleases = m.EndReleases,
                    RigidOffsets = m.RigidOffsets,
                    TensionCompressionFlag = m.TensionCompressionFlag,
                    ShearDeformationFlag = m.ShearDeformationFlag,
                    Label = m.Label,
                };
            }
        }

        var supports = model.Supports.ToBuilder();
        foreach ((string sid, NodalSupport s) in model.Supports)
        {
            string nId = MapId(s.NodeId, renameMap);
            if (!string.Equals(nId, s.NodeId, StringComparison.Ordinal))
            {
                supports[sid] = new NodalSupport(
                    s.Id, nId,
                    s.RestrainDx, s.RestrainDy, s.RestrainDz,
                    s.RestrainRx, s.RestrainRy, s.RestrainRz,
                    s.SpringKxNewtonsPerMeter, s.SpringKyNewtonsPerMeter, s.SpringKzNewtonsPerMeter,
                    s.SpringKrxNewtonMetersPerRad, s.SpringKryNewtonMetersPerRad, s.SpringKrzNewtonMetersPerRad)
                {
                    SpringKxBehavior = s.SpringKxBehavior,
                    SpringKyBehavior = s.SpringKyBehavior,
                    SpringKzBehavior = s.SpringKzBehavior,
                };
            }
        }

        var nodalLoads = model.NodalLoads.ToBuilder();
        foreach ((string lid, NodalLoad nl) in model.NodalLoads)
        {
            string nId = MapId(nl.NodeId, renameMap);
            if (!string.Equals(nId, nl.NodeId, StringComparison.Ordinal))
            {
                nodalLoads[lid] = new NodalLoad(
                    nl.Id, nl.LoadCaseId, nId,
                    nl.Fx, nl.Fy, nl.Fz, nl.Mx, nl.My, nl.Mz);
            }
        }

        var shells = model.Shells.ToBuilder();
        foreach ((string shId, ShellElement sh) in model.Shells)
        {
            bool changed = false;
            var nextNodes = new string[sh.NodeIds.Count];
            for (int i = 0; i < sh.NodeIds.Count; i++)
            {
                string mapped = MapId(sh.NodeIds[i], renameMap);
                nextNodes[i] = mapped;
                if (!string.Equals(mapped, sh.NodeIds[i], StringComparison.Ordinal))
                {
                    changed = true;
                }
            }

            if (changed)
            {
                shells[shId] = new ShellElement(
                    sh.Id, nextNodes, sh.MaterialId, sh.Thickness, sh.ElementType, sh.Behavior,
                    sh.ShearCorrectionFactor, sh.DrillingStiffnessFactor, sh.MaterialAngle, sh.Label);
            }
        }

        var diaphragms = model.RigidDiaphragms.ToBuilder();
        foreach ((string did, RigidDiaphragm rd) in model.RigidDiaphragms)
        {
            string master = MapId(rd.MasterNodeId, renameMap);
            bool changed = !string.Equals(master, rd.MasterNodeId, StringComparison.Ordinal);
            var slaves = new List<string>(rd.SlaveNodeIds.Length);
            foreach (string sId in rd.SlaveNodeIds)
            {
                string mapped = MapId(sId, renameMap);
                slaves.Add(mapped);
                if (!string.Equals(mapped, sId, StringComparison.Ordinal))
                {
                    changed = true;
                }
            }

            if (changed)
            {
                diaphragms[did] = new RigidDiaphragm(rd.Id, master, slaves, rd.Plane, rd.Label);
            }
        }

        return model with
        {
            Members = members.ToImmutable(),
            Supports = supports.ToImmutable(),
            NodalLoads = nodalLoads.ToImmutable(),
            Shells = shells.ToImmutable(),
            RigidDiaphragms = diaphragms.ToImmutable(),
        };
    }

    private static StructuralModel CascadeMaterialRenames(StructuralModel model, Dictionary<string, string> renameMap)
    {
        var members = model.Members.ToBuilder();
        foreach ((string mid, FrameMember m) in model.Members)
        {
            string matId = MapId(m.MaterialId, renameMap);
            if (!string.Equals(matId, m.MaterialId, StringComparison.Ordinal))
            {
                members[mid] = new FrameMember(m.Id, m.StartNodeId, m.EndNodeId, matId, m.CrossSectionId)
                {
                    RollAngle = m.RollAngle,
                    OrientationNodeId = m.OrientationNodeId,
                    MemberType = m.MemberType,
                    StartReleases = m.StartReleases,
                    EndReleases = m.EndReleases,
                    RigidOffsets = m.RigidOffsets,
                    TensionCompressionFlag = m.TensionCompressionFlag,
                    ShearDeformationFlag = m.ShearDeformationFlag,
                    Label = m.Label,
                };
            }
        }

        var shells = model.Shells.ToBuilder();
        foreach ((string shId, ShellElement sh) in model.Shells)
        {
            string matId = MapId(sh.MaterialId, renameMap);
            if (!string.Equals(matId, sh.MaterialId, StringComparison.Ordinal))
            {
                shells[shId] = new ShellElement(
                    sh.Id, sh.NodeIds, matId, sh.Thickness, sh.ElementType, sh.Behavior,
                    sh.ShearCorrectionFactor, sh.DrillingStiffnessFactor, sh.MaterialAngle, sh.Label);
            }
        }

        return model with
        {
            Members = members.ToImmutable(),
            Shells = shells.ToImmutable(),
        };
    }

    private static StructuralModel CascadeSectionRenames(StructuralModel model, Dictionary<string, string> renameMap)
    {
        var members = model.Members.ToBuilder();
        foreach ((string mid, FrameMember m) in model.Members)
        {
            string secId = MapId(m.CrossSectionId, renameMap);
            if (!string.Equals(secId, m.CrossSectionId, StringComparison.Ordinal))
            {
                members[mid] = new FrameMember(m.Id, m.StartNodeId, m.EndNodeId, m.MaterialId, secId)
                {
                    RollAngle = m.RollAngle,
                    OrientationNodeId = m.OrientationNodeId,
                    MemberType = m.MemberType,
                    StartReleases = m.StartReleases,
                    EndReleases = m.EndReleases,
                    RigidOffsets = m.RigidOffsets,
                    TensionCompressionFlag = m.TensionCompressionFlag,
                    ShearDeformationFlag = m.ShearDeformationFlag,
                    Label = m.Label,
                };
            }
        }

        return model with { Members = members.ToImmutable() };
    }

    private static StructuralModel CascadeMemberRenames(StructuralModel model, Dictionary<string, string> renameMap)
    {
        var dist = model.MemberDistributedLoads.ToBuilder();
        foreach ((string id, MemberDistributedLoad l) in model.MemberDistributedLoads)
        {
            string mId = MapId(l.MemberId, renameMap);
            if (!string.Equals(mId, l.MemberId, StringComparison.Ordinal))
            {
                dist[id] = new MemberDistributedLoad(
                    l.Id, l.LoadCaseId, mId, l.Direction,
                    l.StartIntensity, l.EndIntensity,
                    l.StartRelativePosition, l.EndRelativePosition, l.IsProjected);
            }
        }

        var point = model.MemberPointLoads.ToBuilder();
        foreach ((string id, MemberPointLoad l) in model.MemberPointLoads)
        {
            string mId = MapId(l.MemberId, renameMap);
            if (!string.Equals(mId, l.MemberId, StringComparison.Ordinal))
            {
                point[id] = new MemberPointLoad(
                    l.Id, l.LoadCaseId, mId, l.Direction,
                    l.ForceMagnitude, l.RelativePosition, l.MomentMagnitude);
            }
        }

        var thermal = model.MemberThermalLoads.ToBuilder();
        foreach ((string id, MemberThermalLoad l) in model.MemberThermalLoads)
        {
            string mId = MapId(l.MemberId, renameMap);
            if (!string.Equals(mId, l.MemberId, StringComparison.Ordinal))
            {
                thermal[id] = new MemberThermalLoad(
                    l.Id, l.LoadCaseId, mId,
                    l.UniformTemperatureChangeKelvin, l.GradientYKelvinPerMeter, l.GradientZKelvinPerMeter);
            }
        }

        return model with
        {
            MemberDistributedLoads = dist.ToImmutable(),
            MemberPointLoads = point.ToImmutable(),
            MemberThermalLoads = thermal.ToImmutable(),
        };
    }

    /// <summary>Applies a batch edit request to the Plate/Shell Elements table.</summary>
    public static (StructuralModel Model, SpreadsheetBatchEditResult Result) ApplyShellsBatch(
        StructuralModel model,
        IReadOnlyList<ShellElement> orderedRows,
        SpreadsheetBatchEditRequest request)
    {
        var cellErrors = new Dictionary<(int, string), string>();
        List<string> nodeIds = model.Nodes.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        string[] defNodes =
        [
            nodeIds.ElementAtOrDefault(0) ?? "N1",
            nodeIds.ElementAtOrDefault(1) ?? "N2",
            nodeIds.ElementAtOrDefault(2) ?? "N3",
            nodeIds.ElementAtOrDefault(3) ?? "N4",
        ];
        string defMat = model.Materials.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "MAT-CONC-4000";

        var rowsByIndex = InitWorkingRows(orderedRows, s => s.Id, "S", (_, id) =>
            ShellElement.CreateQuad4(id, defNodes[0], defNodes[1], defNodes[2], defNodes[3], defMat, Length.FromInches(8.0)),
            request, allowAdd: true, cellErrors);

        var writes = new List<(string Key, ShellElement Value)>();
        var removals = new List<string>();
        var renameMap = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (IGrouping<int, SpreadsheetCellEdit> group in request.Edits.GroupBy(e => e.RowIndex))
        {
            int rIdx = group.Key;
            if (!rowsByIndex.TryGetValue(rIdx, out WorkingRow<ShellElement>? entry))
            {
                continue;
            }

            ShellElement cur = entry.Row;
            string id = entry.ResolvedId;
            IReadOnlyList<string> nodes = cur.NodeIds;
            string materialId = cur.MaterialId;
            double thicknessM = cur.Thickness.Meters;
            ShellElementType elemType = cur.ElementType;
            ShellBehavior behavior = cur.Behavior;
            double angleRad = cur.MaterialAngle.Radians;
            string? label = cur.Label;
            bool valid = true;

            foreach (SpreadsheetCellEdit edit in group)
            {
                switch (edit.ColumnKey)
                {
                    case "Nodes":
                        List<string> parsedNodes = ParseNodeIdList(edit.RawText);
                        if (parsedNodes.Count is not (3 or 4))
                        {
                            cellErrors[(rIdx, "Nodes")] = "Enter 3 (DKT) or 4 (Quad4) node IDs separated by commas or spaces.";
                            valid = false;
                        }
                        else
                        {
                            nodes = parsedNodes;
                            if (parsedNodes.Count == 3 && elemType != ShellElementType.DktTriangle3)
                            {
                                elemType = ShellElementType.DktTriangle3;
                            }
                            else if (parsedNodes.Count == 4 && elemType == ShellElementType.DktTriangle3)
                            {
                                elemType = ShellElementType.MindlinQuad4;
                            }
                        }

                        break;

                    case "MaterialId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "MaterialId")] = "Material ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            materialId = edit.RawText.Trim();
                        }

                        break;

                    case "Thickness":
                        if (TryParsePositiveSi(edit, "Thickness", out double vT, out string? eT))
                        {
                            thicknessM = vT;
                        }
                        else
                        {
                            cellErrors[(rIdx, "Thickness")] = eT!;
                            valid = false;
                        }

                        break;

                    case "ElementType":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out ShellElementType et))
                        {
                            elemType = et;
                        }
                        else
                        {
                            cellErrors[(rIdx, "ElementType")] = $"Invalid ShellElementType '{edit.RawText}'.";
                            valid = false;
                        }

                        break;

                    case "Behavior":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out ShellBehavior bh))
                        {
                            behavior = bh;
                        }
                        else
                        {
                            cellErrors[(rIdx, "Behavior")] = $"Invalid ShellBehavior '{edit.RawText}'.";
                            valid = false;
                        }

                        break;

                    case "MaterialAngle":
                        if (TryParseFiniteSi(edit, out double vAng, out string? eAng))
                        {
                            angleRad = vAng;
                        }
                        else
                        {
                            cellErrors[(rIdx, "MaterialAngle")] = eAng!;
                            valid = false;
                        }

                        break;

                    case "Label":
                        label = string.IsNullOrWhiteSpace(edit.RawText) ? null : edit.RawText.Trim();
                        break;
                }
            }

            if (!valid)
            {
                continue;
            }

            int reqNodes = elemType == ShellElementType.DktTriangle3 ? 3 : 4;
            if (nodes.Count != reqNodes)
            {
                cellErrors[(rIdx, "Nodes")] = $"{elemType} requires exactly {reqNodes} node IDs (got {nodes.Count}).";
                continue;
            }

            var updated = new ShellElement(
                id,
                nodes,
                materialId,
                Length.FromMeters(thicknessM),
                elemType,
                behavior,
                cur.ShearCorrectionFactor,
                cur.DrillingStiffnessFactor,
                Angle.FromRadians(angleRad),
                label);

            StageRowUpdate(entry, id, updated, writes, removals, renameMap);
        }

        StructuralModel nextModel = model with { Shells = ApplyDictionaryChanges(model.Shells, removals, writes) };
        if (renameMap.Count > 0)
        {
            nextModel = CascadeShellRenames(nextModel, renameMap);
        }

        return (nextModel, BuildResult(cellErrors));
    }

    /// <summary>Applies a batch edit request to the Rigid Diaphragms table.</summary>
    public static (StructuralModel Model, SpreadsheetBatchEditResult Result) ApplyRigidDiaphragmsBatch(
        StructuralModel model,
        IReadOnlyList<RigidDiaphragm> orderedRows,
        SpreadsheetBatchEditRequest request)
    {
        var cellErrors = new Dictionary<(int, string), string>();
        List<string> nodeIds = model.Nodes.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
        string defMaster = nodeIds.ElementAtOrDefault(0) ?? "N1";
        string defSlave = nodeIds.ElementAtOrDefault(1) ?? "N2";

        var rowsByIndex = InitWorkingRows(orderedRows, d => d.Id, "DIA-", (_, id) =>
            new RigidDiaphragm(id, defMaster, [defSlave], DiaphragmPlane.XZ),
            request, allowAdd: true, cellErrors);

        var writes = new List<(string Key, RigidDiaphragm Value)>();
        var removals = new List<string>();
        var renameMap = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (IGrouping<int, SpreadsheetCellEdit> group in request.Edits.GroupBy(e => e.RowIndex))
        {
            int rIdx = group.Key;
            if (!rowsByIndex.TryGetValue(rIdx, out WorkingRow<RigidDiaphragm>? entry))
            {
                continue;
            }

            RigidDiaphragm cur = entry.Row;
            string id = entry.ResolvedId;
            string master = cur.MasterNodeId;
            IReadOnlyList<string> slaves = cur.SlaveNodeIds.OrderBy(k => k, StringComparer.Ordinal).ToList();
            DiaphragmPlane plane = cur.Plane;
            string? label = cur.Label;
            bool valid = true;

            foreach (SpreadsheetCellEdit edit in group)
            {
                switch (edit.ColumnKey)
                {
                    case "MasterNodeId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "MasterNodeId")] = "Master node ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            master = edit.RawText.Trim();
                        }

                        break;

                    case "SlaveNodes":
                        List<string> parsed = ParseNodeIdList(edit.RawText);
                        if (parsed.Count == 0)
                        {
                            cellErrors[(rIdx, "SlaveNodes")] = "Enter at least one slave node ID separated by commas or spaces.";
                            valid = false;
                        }
                        else
                        {
                            slaves = parsed;
                        }

                        break;

                    case "Plane":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out DiaphragmPlane pl))
                        {
                            plane = pl;
                        }
                        else
                        {
                            cellErrors[(rIdx, "Plane")] = $"Invalid DiaphragmPlane '{edit.RawText}'. Expected XZ, XY, or YZ.";
                            valid = false;
                        }

                        break;

                    case "Label":
                        label = string.IsNullOrWhiteSpace(edit.RawText) ? null : edit.RawText.Trim();
                        break;
                }
            }

            if (!valid)
            {
                continue;
            }

            var updated = new RigidDiaphragm(id, master, slaves, plane, label);
            StageRowUpdate(entry, id, updated, writes, removals, renameMap);
        }

        return (model with { RigidDiaphragms = ApplyDictionaryChanges(model.RigidDiaphragms, removals, writes) }, BuildResult(cellErrors));
    }

    internal static List<string> ParseNodeIdList(string? raw) =>
        string.IsNullOrWhiteSpace(raw)
            ? []
            : raw.Split([',', ';', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.Ordinal)
                .ToList();

    private static StructuralModel CascadeShellRenames(StructuralModel model, Dictionary<string, string> renameMap)
    {
        var areaLoads = model.AreaPressureLoads.ToBuilder();
        foreach ((string lid, AreaPressureLoad al) in model.AreaPressureLoads)
        {
            string shellId = MapId(al.ShellId, renameMap);
            if (!string.Equals(shellId, al.ShellId, StringComparison.Ordinal))
            {
                areaLoads[lid] = al.Distribution switch
                {
                    AreaPressureDistribution.Hydrostatic => AreaPressureLoad.Hydrostatic(
                        al.Id, al.LoadCaseId, shellId, al.Direction, al.ReferenceElevation,
                        al.PressureGradientNewtonsPerCubicMeter, al.Pressure, al.ElevationAxis, al.ClampNegativeToZero),
                    AreaPressureDistribution.NodalVarying => AreaPressureLoad.NodalVarying(
                        al.Id, al.LoadCaseId, shellId, al.Direction, al.NodalPressures ?? []),
                    _ => AreaPressureLoad.Uniform(al.Id, al.LoadCaseId, shellId, al.Direction, al.Pressure),
                };
            }
        }

        return model with { AreaPressureLoads = areaLoads.ToImmutable() };
    }
}
