using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;

namespace SaaSFEA.Web.Components.Spreadsheets;

/// <summary>
/// Provides atomic, unit-safe batch edit/paste/fill-down/add/delete mutations for load spreadsheets
/// (Load Cases, Nodal Loads, Member Distributed/Point/Thermal Loads, and Load Combinations).
/// </summary>
public static class SpreadsheetLoadsMutator
{
    /// <summary>Column key prefix for dynamic load-case factor columns in Load Combinations.</summary>
    public const string CaseFactorColumnPrefix = "CASE:";

    /// <summary>Applies a batch edit request to the Load Cases table.</summary>
    public static (StructuralModel Model, SpreadsheetBatchEditResult Result) ApplyLoadCasesBatch(
        StructuralModel model,
        IReadOnlyList<LoadCase> orderedRows,
        SpreadsheetBatchEditRequest request)
    {
        var cellErrors = new Dictionary<(int, string), string>();
        var rowsByIndex = SpreadsheetStructureMutator.InitWorkingRows(orderedRows, c => c.Id, "LC", (_, id) =>
            new LoadCase(id, $"Load Case {id}", LoadCaseCategory.Live, 0.0),
            request, allowAdd: true, cellErrors);

        var writes = new List<(string Key, LoadCase Value)>();
        var removals = new List<string>();
        var renameMap = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (IGrouping<int, SpreadsheetCellEdit> group in request.Edits.GroupBy(e => e.RowIndex))
        {
            int rIdx = group.Key;
            if (!rowsByIndex.TryGetValue(rIdx, out SpreadsheetStructureMutator.WorkingRow<LoadCase>? entry))
            {
                continue;
            }

            LoadCase cur = entry.Row;
            string id = entry.ResolvedId;
            string name = cur.Name;
            LoadCaseCategory category = cur.Category;
            double swFactor = cur.SelfWeightFactor;
            bool valid = true;

            foreach (SpreadsheetCellEdit edit in group)
            {
                switch (edit.ColumnKey)
                {
                    case "Name":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "Name")] = "Load Case name cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            name = edit.RawText.Trim();
                        }

                        break;

                    case "Category":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out LoadCaseCategory parsedCat))
                        {
                            category = parsedCat;
                        }
                        else
                        {
                            cellErrors[(rIdx, "Category")] = $"Invalid LoadCaseCategory '{edit.RawText}'.";
                            valid = false;
                        }

                        break;

                    case "SelfWeightFactor":
                        if (SpreadsheetNavigationHelper.TryParseFiniteDouble(edit.RawText, out double parsedSw))
                        {
                            swFactor = parsedSw;
                        }
                        else
                        {
                            cellErrors[(rIdx, "SelfWeightFactor")] = $"Invalid self-weight factor '{edit.RawText}'.";
                            valid = false;
                        }

                        break;
                }
            }

            if (!valid)
            {
                continue;
            }

            var updated = new LoadCase(id, name, category, swFactor);
            SpreadsheetStructureMutator.StageRowUpdate(entry, id, updated, writes, removals, renameMap);
        }

        StructuralModel resultModel = model with
        {
            LoadCases = SpreadsheetStructureMutator.ApplyDictionaryChanges(model.LoadCases, removals, writes),
        };
        if (renameMap.Count > 0)
        {
            resultModel = CascadeLoadCaseRenames(resultModel, renameMap);
        }

        return (resultModel, SpreadsheetStructureMutator.BuildResult(cellErrors));
    }

    /// <summary>Applies a batch edit request to the Nodal Loads table.</summary>
    public static (StructuralModel Model, SpreadsheetBatchEditResult Result) ApplyNodalLoadsBatch(
        StructuralModel model,
        AnalysisDimension dimension,
        IReadOnlyList<NodalLoad> orderedRows,
        SpreadsheetBatchEditRequest request)
    {
        var cellErrors = new Dictionary<(int, string), string>();
        string defCase = model.LoadCases.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "DL";
        string defNode = model.Nodes.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "N1";

        var rowsByIndex = SpreadsheetStructureMutator.InitWorkingRows(orderedRows, l => l.Id, "NL-", (_, id) =>
            new NodalLoad(id, defCase, defNode),
            request, allowAdd: true, cellErrors);

        var writes = new List<(string Key, NodalLoad Value)>();
        var removals = new List<string>();
        var renameMap = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (IGrouping<int, SpreadsheetCellEdit> group in request.Edits.GroupBy(e => e.RowIndex))
        {
            int rIdx = group.Key;
            if (!rowsByIndex.TryGetValue(rIdx, out SpreadsheetStructureMutator.WorkingRow<NodalLoad>? entry))
            {
                continue;
            }

            NodalLoad cur = entry.Row;
            string id = entry.ResolvedId;
            string caseId = cur.LoadCaseId;
            string nodeId = cur.NodeId;
            double fx = cur.Fx.Newtons;
            double fy = cur.Fy.Newtons;
            double fz = cur.Fz.Newtons;
            double mx = cur.Mx.NewtonMeters;
            double my = cur.My.NewtonMeters;
            double mz = cur.Mz.NewtonMeters;
            bool valid = true;

            foreach (SpreadsheetCellEdit edit in group)
            {
                switch (edit.ColumnKey)
                {
                    case "LoadCaseId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "LoadCaseId")] = "Load Case ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            caseId = edit.RawText.Trim();
                        }

                        break;

                    case "NodeId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "NodeId")] = "Node ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            nodeId = edit.RawText.Trim();
                        }

                        break;

                    case "Fx": if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vFx, out string? eFx)) fx = vFx; else { cellErrors[(rIdx, "Fx")] = eFx!; valid = false; } break;
                    case "Fy": if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vFy, out string? eFy)) fy = vFy; else { cellErrors[(rIdx, "Fy")] = eFy!; valid = false; } break;
                    case "Fz":
                        if (dimension != AnalysisDimension.PlaneXY2D)
                        {
                            if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vFz, out string? eFz)) fz = vFz;
                            else { cellErrors[(rIdx, "Fz")] = eFz!; valid = false; }
                        }

                        break;
                    case "Mx":
                        if (dimension != AnalysisDimension.PlaneXY2D)
                        {
                            if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vMx, out string? eMx)) mx = vMx;
                            else { cellErrors[(rIdx, "Mx")] = eMx!; valid = false; }
                        }

                        break;
                    case "My":
                        if (dimension != AnalysisDimension.PlaneXY2D)
                        {
                            if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vMy, out string? eMy)) my = vMy;
                            else { cellErrors[(rIdx, "My")] = eMy!; valid = false; }
                        }

                        break;
                    case "Mz": if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vMz, out string? eMz)) mz = vMz; else { cellErrors[(rIdx, "Mz")] = eMz!; valid = false; } break;
                }
            }

            if (!valid)
            {
                continue;
            }

            var updated = new NodalLoad(
                id, caseId, nodeId,
                Force.FromNewtons(fx), Force.FromNewtons(fy), Force.FromNewtons(fz),
                Moment.FromNewtonMeters(mx), Moment.FromNewtonMeters(my), Moment.FromNewtonMeters(mz));

            SpreadsheetStructureMutator.StageRowUpdate(entry, id, updated, writes, removals, renameMap);
        }

        return (model with { NodalLoads = SpreadsheetStructureMutator.ApplyDictionaryChanges(model.NodalLoads, removals, writes) },
            SpreadsheetStructureMutator.BuildResult(cellErrors));
    }

    /// <summary>Applies a batch edit request to the Member Distributed Loads table.</summary>
    public static (StructuralModel Model, SpreadsheetBatchEditResult Result) ApplyMemberDistributedLoadsBatch(
        StructuralModel model,
        IReadOnlyList<MemberDistributedLoad> orderedRows,
        SpreadsheetBatchEditRequest request)
    {
        var cellErrors = new Dictionary<(int, string), string>();
        string defCase = model.LoadCases.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "DL";
        string defMember = model.Members.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "M1";

        var rowsByIndex = SpreadsheetStructureMutator.InitWorkingRows(orderedRows, l => l.Id, "UDL-", (_, id) =>
            MemberDistributedLoad.Uniform(id, defCase, defMember, LoadDirection.GlobalY, DistributedLoad.Zero),
            request, allowAdd: true, cellErrors);

        var writes = new List<(string Key, MemberDistributedLoad Value)>();
        var removals = new List<string>();
        var renameMap = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (IGrouping<int, SpreadsheetCellEdit> group in request.Edits.GroupBy(e => e.RowIndex))
        {
            int rIdx = group.Key;
            if (!rowsByIndex.TryGetValue(rIdx, out SpreadsheetStructureMutator.WorkingRow<MemberDistributedLoad>? entry))
            {
                continue;
            }

            MemberDistributedLoad cur = entry.Row;
            string id = entry.ResolvedId;
            string caseId = cur.LoadCaseId;
            string memberId = cur.MemberId;
            LoadDirection dir = cur.Direction;
            double w1 = cur.StartIntensity.NewtonsPerMeter;
            double w2 = cur.EndIntensity.NewtonsPerMeter;
            double x1 = cur.StartRelativePosition;
            double x2 = cur.EndRelativePosition;
            bool projected = cur.IsProjected;
            bool valid = true;

            foreach (SpreadsheetCellEdit edit in group)
            {
                switch (edit.ColumnKey)
                {
                    case "LoadCaseId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "LoadCaseId")] = "Load Case ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            caseId = edit.RawText.Trim();
                        }

                        break;

                    case "MemberId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "MemberId")] = "Member ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            memberId = edit.RawText.Trim();
                        }

                        break;

                    case "Direction":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out LoadDirection parsedDir))
                        {
                            dir = parsedDir;
                        }
                        else
                        {
                            cellErrors[(rIdx, "Direction")] = $"Invalid LoadDirection '{edit.RawText}'.";
                            valid = false;
                        }

                        break;

                    case "StartIntensity":
                        if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vw1, out string? ew1)) w1 = vw1;
                        else { cellErrors[(rIdx, "StartIntensity")] = ew1!; valid = false; }
                        break;

                    case "EndIntensity":
                        if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vw2, out string? ew2)) w2 = vw2;
                        else { cellErrors[(rIdx, "EndIntensity")] = ew2!; valid = false; }
                        break;

                    case "StartRelativePosition":
                        if (SpreadsheetNavigationHelper.TryParseFiniteDouble(edit.RawText, out double vx1)) x1 = vx1;
                        else { cellErrors[(rIdx, "StartRelativePosition")] = $"Invalid number '{edit.RawText}'."; valid = false; }
                        break;

                    case "EndRelativePosition":
                        if (SpreadsheetNavigationHelper.TryParseFiniteDouble(edit.RawText, out double vx2)) x2 = vx2;
                        else { cellErrors[(rIdx, "EndRelativePosition")] = $"Invalid number '{edit.RawText}'."; valid = false; }
                        break;

                    case "IsProjected":
                        if (SpreadsheetStructureMutator.TryParseBoolCell(edit, out bool bp, out string? ep)) projected = bp;
                        else { cellErrors[(rIdx, "IsProjected")] = ep!; valid = false; }
                        break;
                }
            }

            if (x1 < 0.0 || x1 >= 1.0)
            {
                cellErrors[(rIdx, "StartRelativePosition")] = "Start position x1/L must lie in [0.0, 1.0).";
                valid = false;
            }

            if (x2 <= x1 || x2 > 1.0)
            {
                cellErrors[(rIdx, "EndRelativePosition")] = "End position x2/L must satisfy x1/L < x2/L <= 1.0.";
                valid = false;
            }

            if (!valid)
            {
                continue;
            }

            var updated = new MemberDistributedLoad(
                id, caseId, memberId, dir,
                DistributedLoad.FromNewtonsPerMeter(w1),
                DistributedLoad.FromNewtonsPerMeter(w2),
                x1, x2, projected);

            SpreadsheetStructureMutator.StageRowUpdate(entry, id, updated, writes, removals, renameMap);
        }

        return (model with { MemberDistributedLoads = SpreadsheetStructureMutator.ApplyDictionaryChanges(model.MemberDistributedLoads, removals, writes) },
            SpreadsheetStructureMutator.BuildResult(cellErrors));
    }

    /// <summary>Applies a batch edit request to the Member Point Loads table.</summary>
    public static (StructuralModel Model, SpreadsheetBatchEditResult Result) ApplyMemberPointLoadsBatch(
        StructuralModel model,
        IReadOnlyList<MemberPointLoad> orderedRows,
        SpreadsheetBatchEditRequest request)
    {
        var cellErrors = new Dictionary<(int, string), string>();
        string defCase = model.LoadCases.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "DL";
        string defMember = model.Members.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "M1";

        var rowsByIndex = SpreadsheetStructureMutator.InitWorkingRows(orderedRows, l => l.Id, "MPL-", (_, id) =>
            new MemberPointLoad(id, defCase, defMember, LoadDirection.GlobalY, Force.Zero, 0.5),
            request, allowAdd: true, cellErrors);

        var writes = new List<(string Key, MemberPointLoad Value)>();
        var removals = new List<string>();
        var renameMap = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (IGrouping<int, SpreadsheetCellEdit> group in request.Edits.GroupBy(e => e.RowIndex))
        {
            int rIdx = group.Key;
            if (!rowsByIndex.TryGetValue(rIdx, out SpreadsheetStructureMutator.WorkingRow<MemberPointLoad>? entry))
            {
                continue;
            }

            MemberPointLoad cur = entry.Row;
            string id = entry.ResolvedId;
            string caseId = cur.LoadCaseId;
            string memberId = cur.MemberId;
            LoadDirection dir = cur.Direction;
            double forceN = cur.ForceMagnitude.Newtons;
            double momentNm = cur.MomentMagnitude.NewtonMeters;
            double relPos = cur.RelativePosition;
            bool valid = true;

            foreach (SpreadsheetCellEdit edit in group)
            {
                switch (edit.ColumnKey)
                {
                    case "LoadCaseId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "LoadCaseId")] = "Load Case ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            caseId = edit.RawText.Trim();
                        }

                        break;

                    case "MemberId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "MemberId")] = "Member ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            memberId = edit.RawText.Trim();
                        }

                        break;

                    case "Direction":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out LoadDirection parsedDir))
                        {
                            dir = parsedDir;
                        }
                        else
                        {
                            cellErrors[(rIdx, "Direction")] = $"Invalid LoadDirection '{edit.RawText}'.";
                            valid = false;
                        }

                        break;

                    case "ForceMagnitude":
                        if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vF, out string? eF)) forceN = vF;
                        else { cellErrors[(rIdx, "ForceMagnitude")] = eF!; valid = false; }
                        break;

                    case "MomentMagnitude":
                        if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vM, out string? eM)) momentNm = vM;
                        else { cellErrors[(rIdx, "MomentMagnitude")] = eM!; valid = false; }
                        break;

                    case "RelativePosition":
                        if (SpreadsheetNavigationHelper.TryParseFiniteDouble(edit.RawText, out double vp))
                        {
                            if (vp < 0.0 || vp > 1.0)
                            {
                                cellErrors[(rIdx, "RelativePosition")] = "Relative position x/L must lie in [0.0, 1.0].";
                                valid = false;
                            }
                            else
                            {
                                relPos = vp;
                            }
                        }
                        else
                        {
                            cellErrors[(rIdx, "RelativePosition")] = $"Invalid number '{edit.RawText}'.";
                            valid = false;
                        }

                        break;
                }
            }

            if (!valid)
            {
                continue;
            }

            var updated = new MemberPointLoad(
                id, caseId, memberId, dir,
                Force.FromNewtons(forceN), relPos, Moment.FromNewtonMeters(momentNm));

            SpreadsheetStructureMutator.StageRowUpdate(entry, id, updated, writes, removals, renameMap);
        }

        return (model with { MemberPointLoads = SpreadsheetStructureMutator.ApplyDictionaryChanges(model.MemberPointLoads, removals, writes) },
            SpreadsheetStructureMutator.BuildResult(cellErrors));
    }

    /// <summary>Applies a batch edit request to the Member Thermal Loads table.</summary>
    public static (StructuralModel Model, SpreadsheetBatchEditResult Result) ApplyMemberThermalLoadsBatch(
        StructuralModel model,
        IReadOnlyList<MemberThermalLoad> orderedRows,
        SpreadsheetBatchEditRequest request)
    {
        var cellErrors = new Dictionary<(int, string), string>();
        string defCase = model.LoadCases.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "DL";
        string defMember = model.Members.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "M1";

        var rowsByIndex = SpreadsheetStructureMutator.InitWorkingRows(orderedRows, l => l.Id, "TH-", (_, id) =>
            new MemberThermalLoad(id, defCase, defMember, 0.0),
            request, allowAdd: true, cellErrors);

        var writes = new List<(string Key, MemberThermalLoad Value)>();
        var removals = new List<string>();
        var renameMap = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (IGrouping<int, SpreadsheetCellEdit> group in request.Edits.GroupBy(e => e.RowIndex))
        {
            int rIdx = group.Key;
            if (!rowsByIndex.TryGetValue(rIdx, out SpreadsheetStructureMutator.WorkingRow<MemberThermalLoad>? entry))
            {
                continue;
            }

            MemberThermalLoad cur = entry.Row;
            string id = entry.ResolvedId;
            string caseId = cur.LoadCaseId;
            string memberId = cur.MemberId;
            double deltaT = cur.UniformTemperatureChangeKelvin;
            double gradY = cur.GradientYKelvinPerMeter;
            double gradZ = cur.GradientZKelvinPerMeter;
            bool valid = true;

            foreach (SpreadsheetCellEdit edit in group)
            {
                switch (edit.ColumnKey)
                {
                    case "LoadCaseId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "LoadCaseId")] = "Load Case ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            caseId = edit.RawText.Trim();
                        }

                        break;

                    case "MemberId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "MemberId")] = "Member ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            memberId = edit.RawText.Trim();
                        }

                        break;

                    case "UniformDeltaT":
                        if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vT, out string? eT)) deltaT = vT;
                        else { cellErrors[(rIdx, "UniformDeltaT")] = eT!; valid = false; }
                        break;

                    case "GradientY":
                        if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vGy, out string? eGy)) gradY = vGy;
                        else { cellErrors[(rIdx, "GradientY")] = eGy!; valid = false; }
                        break;

                    case "GradientZ":
                        if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vGz, out string? eGz)) gradZ = vGz;
                        else { cellErrors[(rIdx, "GradientZ")] = eGz!; valid = false; }
                        break;
                }
            }

            if (!valid)
            {
                continue;
            }

            var updated = new MemberThermalLoad(id, caseId, memberId, deltaT, gradY, gradZ);
            SpreadsheetStructureMutator.StageRowUpdate(entry, id, updated, writes, removals, renameMap);
        }

        return (model with { MemberThermalLoads = SpreadsheetStructureMutator.ApplyDictionaryChanges(model.MemberThermalLoads, removals, writes) },
            SpreadsheetStructureMutator.BuildResult(cellErrors));
    }

    /// <summary>Applies a batch edit request to the Load Combinations table.</summary>
    public static (StructuralModel Model, SpreadsheetBatchEditResult Result) ApplyLoadCombinationsBatch(
        StructuralModel model,
        IReadOnlyList<LoadCombination> orderedRows,
        SpreadsheetBatchEditRequest request)
    {
        var cellErrors = new Dictionary<(int, string), string>();
        string defCase = model.LoadCases.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "DL";

        var rowsByIndex = SpreadsheetStructureMutator.InitWorkingRows(orderedRows, c => c.Id, "LCB-", (_, id) =>
            new LoadCombination(id, $"Combo {id}", LoadCombinationType.Lrfd, [new LoadCaseFactor(defCase, 1.0)]),
            request, allowAdd: true, cellErrors);

        var writes = new List<(string Key, LoadCombination Value)>();
        var removals = new List<string>();
        var renameMap = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (IGrouping<int, SpreadsheetCellEdit> group in request.Edits.GroupBy(e => e.RowIndex))
        {
            int rIdx = group.Key;
            if (!rowsByIndex.TryGetValue(rIdx, out SpreadsheetStructureMutator.WorkingRow<LoadCombination>? entry))
            {
                continue;
            }

            LoadCombination cur = entry.Row;
            string id = entry.ResolvedId;
            string name = cur.Name;
            LoadCombinationType comboType = cur.CombinationType;
            var factorMap = cur.Factors.ToDictionary(f => f.LoadCaseId, f => f.Factor, StringComparer.Ordinal);
            string? lastEditedFactorCol = null;
            bool valid = true;

            foreach (SpreadsheetCellEdit edit in group)
            {
                if (edit.ColumnKey.StartsWith(CaseFactorColumnPrefix, StringComparison.Ordinal))
                {
                    string caseId = edit.ColumnKey[CaseFactorColumnPrefix.Length..];
                    lastEditedFactorCol = edit.ColumnKey;
                    if (string.IsNullOrWhiteSpace(edit.RawText))
                    {
                        factorMap.Remove(caseId);
                    }
                    else if (SpreadsheetNavigationHelper.TryParseFiniteDouble(edit.RawText, out double factorVal))
                    {
                        if (Math.Abs(factorVal) <= 1e-12)
                        {
                            factorMap.Remove(caseId);
                        }
                        else
                        {
                            factorMap[caseId] = factorVal;
                        }
                    }
                    else
                    {
                        cellErrors[(rIdx, edit.ColumnKey)] = $"Invalid factor '{edit.RawText}'.";
                        valid = false;
                    }

                    continue;
                }

                switch (edit.ColumnKey)
                {
                    case "Name":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "Name")] = "Combination name cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            name = edit.RawText.Trim();
                        }

                        break;

                    case "CombinationType":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out LoadCombinationType parsedType))
                        {
                            comboType = parsedType;
                        }
                        else
                        {
                            cellErrors[(rIdx, "CombinationType")] = $"Invalid CombinationType '{edit.RawText}'.";
                            valid = false;
                        }

                        break;
                }
            }

            if (factorMap.Count == 0)
            {
                string errCol = lastEditedFactorCol ?? "Formula";
                cellErrors[(rIdx, errCol)] = "Load combination must have at least one non-zero load case factor.";
                valid = false;
            }

            if (!valid)
            {
                continue;
            }

            List<LoadCaseFactor> nextFactors = factorMap
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => new LoadCaseFactor(kv.Key, kv.Value))
                .ToList();

            var updated = new LoadCombination(id, name, comboType, nextFactors);
            SpreadsheetStructureMutator.StageRowUpdate(entry, id, updated, writes, removals, renameMap);
        }

        return (model with { LoadCombinations = SpreadsheetStructureMutator.ApplyDictionaryChanges(model.LoadCombinations, removals, writes) },
            SpreadsheetStructureMutator.BuildResult(cellErrors));
    }

    private static string MapCaseId(string id, Dictionary<string, string> renameMap) =>
        renameMap.TryGetValue(id, out string? next) ? next : id;

    private static StructuralModel CascadeLoadCaseRenames(StructuralModel model, Dictionary<string, string> renameMap)
    {
        var nodal = model.NodalLoads.ToBuilder();
        foreach ((string id, NodalLoad l) in model.NodalLoads)
        {
            string cId = MapCaseId(l.LoadCaseId, renameMap);
            if (!string.Equals(cId, l.LoadCaseId, StringComparison.Ordinal))
            {
                nodal[id] = new NodalLoad(l.Id, cId, l.NodeId, l.Fx, l.Fy, l.Fz, l.Mx, l.My, l.Mz);
            }
        }

        var dist = model.MemberDistributedLoads.ToBuilder();
        foreach ((string id, MemberDistributedLoad l) in model.MemberDistributedLoads)
        {
            string cId = MapCaseId(l.LoadCaseId, renameMap);
            if (!string.Equals(cId, l.LoadCaseId, StringComparison.Ordinal))
            {
                dist[id] = new MemberDistributedLoad(
                    l.Id, cId, l.MemberId, l.Direction,
                    l.StartIntensity, l.EndIntensity,
                    l.StartRelativePosition, l.EndRelativePosition, l.IsProjected);
            }
        }

        var point = model.MemberPointLoads.ToBuilder();
        foreach ((string id, MemberPointLoad l) in model.MemberPointLoads)
        {
            string cId = MapCaseId(l.LoadCaseId, renameMap);
            if (!string.Equals(cId, l.LoadCaseId, StringComparison.Ordinal))
            {
                point[id] = new MemberPointLoad(
                    l.Id, cId, l.MemberId, l.Direction,
                    l.ForceMagnitude, l.RelativePosition, l.MomentMagnitude);
            }
        }

        var thermal = model.MemberThermalLoads.ToBuilder();
        foreach ((string id, MemberThermalLoad l) in model.MemberThermalLoads)
        {
            string cId = MapCaseId(l.LoadCaseId, renameMap);
            if (!string.Equals(cId, l.LoadCaseId, StringComparison.Ordinal))
            {
                thermal[id] = new MemberThermalLoad(
                    l.Id, cId, l.MemberId,
                    l.UniformTemperatureChangeKelvin, l.GradientYKelvinPerMeter, l.GradientZKelvinPerMeter);
            }
        }

        var combos = model.LoadCombinations.ToBuilder();
        foreach ((string id, LoadCombination c) in model.LoadCombinations)
        {
            if (c.Factors.Any(f => renameMap.ContainsKey(f.LoadCaseId)))
            {
                IEnumerable<LoadCaseFactor> mapped = c.Factors.Select(f =>
                    new LoadCaseFactor(MapCaseId(f.LoadCaseId, renameMap), f.Factor));
                combos[id] = new LoadCombination(c.Id, c.Name, c.CombinationType, mapped);
            }
        }

        var area = model.AreaPressureLoads.ToBuilder();
        foreach ((string id, AreaPressureLoad al) in model.AreaPressureLoads)
        {
            string cId = MapCaseId(al.LoadCaseId, renameMap);
            if (!string.Equals(cId, al.LoadCaseId, StringComparison.Ordinal))
            {
                area[id] = CloneAreaLoadWithCase(al, cId);
            }
        }

        return model with
        {
            NodalLoads = nodal.ToImmutable(),
            MemberDistributedLoads = dist.ToImmutable(),
            MemberPointLoads = point.ToImmutable(),
            MemberThermalLoads = thermal.ToImmutable(),
            AreaPressureLoads = area.ToImmutable(),
            LoadCombinations = combos.ToImmutable(),
        };
    }

    /// <summary>Applies a batch edit request to the Area Pressure Loads table.</summary>
    public static (StructuralModel Model, SpreadsheetBatchEditResult Result) ApplyAreaPressureLoadsBatch(
        StructuralModel model,
        IReadOnlyList<AreaPressureLoad> orderedRows,
        SpreadsheetBatchEditRequest request)
    {
        var cellErrors = new Dictionary<(int, string), string>();
        string defCase = model.LoadCases.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "DL";
        string defShell = model.Shells.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault() ?? "S1";

        var rowsByIndex = SpreadsheetStructureMutator.InitWorkingRows(orderedRows, l => l.Id, "AL-", (_, id) =>
            AreaPressureLoad.Uniform(id, defCase, defShell, AreaLoadDirection.GlobalY, Stress.Zero),
            request, allowAdd: true, cellErrors);

        var writes = new List<(string Key, AreaPressureLoad Value)>();
        var removals = new List<string>();
        var renameMap = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (IGrouping<int, SpreadsheetCellEdit> group in request.Edits.GroupBy(e => e.RowIndex))
        {
            int rIdx = group.Key;
            if (!rowsByIndex.TryGetValue(rIdx, out SpreadsheetStructureMutator.WorkingRow<AreaPressureLoad>? entry))
            {
                continue;
            }

            AreaPressureLoad cur = entry.Row;
            string id = entry.ResolvedId;
            string caseId = cur.LoadCaseId;
            string shellId = cur.ShellId;
            AreaLoadDirection dir = cur.Direction;
            AreaPressureDistribution dist = cur.Distribution;
            double pressurePa = cur.Pressure.Pascals;
            double refElevM = cur.ReferenceElevation.Meters;
            double gradientNPerM3 = cur.PressureGradientNewtonsPerCubicMeter;
            HydrostaticAxis elevAxis = cur.ElevationAxis;
            bool clampZero = cur.ClampNegativeToZero;
            IReadOnlyList<Stress>? nodalPressures = cur.NodalPressures;
            bool valid = true;

            foreach (SpreadsheetCellEdit edit in group)
            {
                switch (edit.ColumnKey)
                {
                    case "LoadCaseId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "LoadCaseId")] = "Load Case ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            caseId = edit.RawText.Trim();
                        }

                        break;

                    case "ShellId":
                        if (string.IsNullOrWhiteSpace(edit.RawText))
                        {
                            cellErrors[(rIdx, "ShellId")] = "Target Shell ID cannot be blank.";
                            valid = false;
                        }
                        else
                        {
                            shellId = edit.RawText.Trim();
                        }

                        break;

                    case "Direction":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out AreaLoadDirection d))
                        {
                            dir = d;
                        }
                        else
                        {
                            cellErrors[(rIdx, "Direction")] = $"Invalid direction '{edit.RawText}'.";
                            valid = false;
                        }

                        break;

                    case "Distribution":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out AreaPressureDistribution dst))
                        {
                            dist = dst;
                        }
                        else
                        {
                            cellErrors[(rIdx, "Distribution")] = $"Invalid distribution '{edit.RawText}'.";
                            valid = false;
                        }

                        break;

                    case "Pressure":
                        if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vP, out string? eP))
                        {
                            pressurePa = vP;
                        }
                        else
                        {
                            cellErrors[(rIdx, "Pressure")] = eP!;
                            valid = false;
                        }

                        break;

                    case "ReferenceElevation":
                        if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vEl, out string? eEl))
                        {
                            refElevM = vEl;
                        }
                        else
                        {
                            cellErrors[(rIdx, "ReferenceElevation")] = eEl!;
                            valid = false;
                        }

                        break;

                    case "PressureGradient":
                        if (SpreadsheetStructureMutator.TryParseFiniteSi(edit, out double vGr, out string? eGr))
                        {
                            gradientNPerM3 = vGr;
                        }
                        else
                        {
                            cellErrors[(rIdx, "PressureGradient")] = eGr!;
                            valid = false;
                        }

                        break;

                    case "ElevationAxis":
                        if (Enum.TryParse(edit.RawText.Trim(), ignoreCase: true, out HydrostaticAxis ax))
                        {
                            elevAxis = ax;
                        }
                        else
                        {
                            cellErrors[(rIdx, "ElevationAxis")] = $"Invalid axis '{edit.RawText}'.";
                            valid = false;
                        }

                        break;

                    case "ClampNegativeToZero":
                        if (SpreadsheetStructureMutator.TryParseBoolCell(edit, out bool bCl, out string? eCl))
                        {
                            clampZero = bCl;
                        }
                        else
                        {
                            cellErrors[(rIdx, "ClampNegativeToZero")] = eCl!;
                            valid = false;
                        }

                        break;
                }
            }

            if (!valid)
            {
                continue;
            }

            AreaPressureLoad updated = dist switch
            {
                AreaPressureDistribution.Hydrostatic => AreaPressureLoad.Hydrostatic(
                    id,
                    caseId,
                    shellId,
                    dir,
                    Length.FromMeters(refElevM),
                    gradientNPerM3,
                    Stress.FromPascals(pressurePa),
                    elevAxis,
                    clampZero),
                AreaPressureDistribution.NodalVarying => AreaPressureLoad.NodalVarying(
                    id,
                    caseId,
                    shellId,
                    dir,
                    nodalPressures is { Count: >= 3 }
                        ? nodalPressures
                        : Enumerable.Repeat(
                            Stress.FromPascals(pressurePa),
                            model.Shells.TryGetValue(shellId, out ShellElement? sh) ? sh.NodeIds.Count : 4).ToList()),
                _ => AreaPressureLoad.Uniform(id, caseId, shellId, dir, Stress.FromPascals(pressurePa)),
            };

            SpreadsheetStructureMutator.StageRowUpdate(entry, id, updated, writes, removals, renameMap);
        }

        return (model with { AreaPressureLoads = SpreadsheetStructureMutator.ApplyDictionaryChanges(model.AreaPressureLoads, removals, writes) },
            SpreadsheetStructureMutator.BuildResult(cellErrors));
    }

    private static AreaPressureLoad CloneAreaLoadWithCase(AreaPressureLoad al, string newCaseId) =>
        al.Distribution switch
        {
            AreaPressureDistribution.Hydrostatic => AreaPressureLoad.Hydrostatic(
                al.Id, newCaseId, al.ShellId, al.Direction, al.ReferenceElevation,
                al.PressureGradientNewtonsPerCubicMeter, al.Pressure, al.ElevationAxis, al.ClampNegativeToZero),
            AreaPressureDistribution.NodalVarying => AreaPressureLoad.NodalVarying(
                al.Id, newCaseId, al.ShellId, al.Direction, al.NodalPressures ?? []),
            _ => AreaPressureLoad.Uniform(al.Id, newCaseId, al.ShellId, al.Direction, al.Pressure),
        };
}
