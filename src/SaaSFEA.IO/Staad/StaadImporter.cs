using System.Collections.Immutable;
using System.Globalization;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.IO.Catalogs;
using SaaSFEA.IO.Sap2000;

namespace SaaSFEA.IO.Staad;

/// <summary>
/// Client-side free-format command interpreter for Bentley STAAD.Pro (<c>.std</c>) files,
/// supporting <c>STAAD SPACE/PLANE/TRUSS</c>, stateful <c>UNIT</c> switching,
/// <c>REPEAT</c>/<c>TO</c>/<c>BY</c> generators, <c>TABLE ST</c> and <c>PRIS</c> sections,
/// <c>CONSTANTS</c>, <c>SUPPORTS</c>, <c>MEMBER RELEASE</c>, <c>MEMBER TENSION/COMPRESSION</c>,
/// <c>LOAD</c>/<c>SELFWEIGHT</c>/<c>JOINT LOAD</c>/<c>MEMBER LOAD</c>, <c>LOAD COMB</c>, and <c>PERFORM ANALYSIS</c>.
/// </summary>
public static class StaadImporter
{
    private const double StandardGravity = 9.80665;

    private enum ActiveBlock
    {
        None,
        JobInfo,
        GroupDef,
        DefineMaterial,
        JointCoordinates,
        MemberIncidences,
        ElementIncidences,
        ElementProperty,
        MemberProperty,
        Constants,
        Supports,
        MemberRelease,
        MemberTension,
        MemberCompression,
        MemberTruss,
        LoadCaseRoot,
        JointLoad,
        MemberLoad,
        TemperatureLoad,
        UnsupportedLoadSubBlock,
        LoadComb,
        IgnoreUntilNextCommand,
    }

    private sealed class MemberSpec
    {
        public required string Id { get; init; }
        public required int LineNumber { get; init; }
        public required string StartNodeId { get; init; }
        public required string EndNodeId { get; init; }
        public FrameMemberType MemberType { get; set; } = FrameMemberType.Frame;
        public TensionCompressionFlag TensionCompressionFlag { get; set; } = TensionCompressionFlag.Both;
        public string? CrossSectionId { get; set; }
        public string? NamedMaterialId { get; set; }
        public double? ElasticModulusPa { get; set; }
        public double? ShearModulusPa { get; set; }
        public double? PoissonsRatio { get; set; }
        public double? DensityKgPerM3 { get; set; }
        public double? ThermalAlphaPerK { get; set; }
        public double RollAngleDegrees { get; set; }
        public EndReleases StartReleases { get; set; } = EndReleases.Fixed;
        public EndReleases EndReleases { get; set; } = EndReleases.Fixed;
    }

    private sealed class MaterialTemplate
    {
        public required string Id { get; init; }
        public MaterialCategory Category { get; set; } = MaterialCategory.Steel;
        public double? ElasticModulusPa { get; set; }
        public double? ShearModulusPa { get; set; }
        public double? PoissonsRatio { get; set; }
        public double? DensityKgPerM3 { get; set; }
        public double? ThermalAlphaPerK { get; set; }
    }

    private sealed class LoadCaseBuilder
    {
        public required string Id { get; init; }
        public required string Name { get; set; }
        public LoadCaseCategory Category { get; set; } = LoadCaseCategory.Live;
        public double SelfWeightFactor { get; set; }
    }

    private sealed class NodalLoadAccumulator
    {
        public required string LoadCaseId { get; init; }
        public required string NodeId { get; init; }
        public double FxN { get; set; }
        public double FyN { get; set; }
        public double FzN { get; set; }
        public double MxNm { get; set; }
        public double MyNm { get; set; }
        public double MzNm { get; set; }
    }

    private sealed class ComboBuilder
    {
        public required string Id { get; init; }
        public required string Name { get; init; }
        public required int LineNumber { get; init; }
        public List<LoadCaseFactor> Factors { get; } = [];
    }

    /// <summary>
    /// Parses a STAAD.Pro (<c>.std</c>) text string into a <see cref="StaadImportResult"/>.
    /// </summary>
    /// <param name="content">Full contents of the <c>.std</c> text file.</param>
    /// <param name="options">Optional import configuration.</param>
    public static StaadImportResult Import(string content, StaadImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        using var reader = new StringReader(content);
        return Import(reader, options);
    }

    /// <summary>
    /// Parses a STAAD.Pro (<c>.std</c>) text reader into a <see cref="StaadImportResult"/>.
    /// </summary>
    /// <param name="reader">Text reader positioned at the start of the <c>.std</c> file.</param>
    /// <param name="options">Optional import configuration.</param>
    public static StaadImportResult Import(TextReader reader, StaadImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        options ??= StaadImportOptions.Default;

        var warnings = new List<ImportWarning>();
        List<StaadStatement> statements = StaadLexer.Parse(reader, warnings);

        var tablesProcessed = new List<string>();
        var unrecognizedTables = new List<string>();
        var unitHistory = new List<string>();

        StaadStructureType structureType = StaadStructureType.Space;
        bool sawHeader = false;
        string? title = null;
        bool isCylindricalCoords = false;
        bool isCylindricalReverse = false;

        StaadUnitContext units = StaadUnitContext.Default;
        StaadUnitContext? primaryUnits = null;
        bool hasExplicitUnit = false;
        bool warnedDefaultUnits = false;

        ActiveBlock block = ActiveBlock.None;
        string? activeMaterialDefId = null;
        string? activeLoadCaseId = null;
        string? activeComboId = null;

        var nodes = new Dictionary<string, StructuralNode>(StringComparer.Ordinal);
        var orderedNodeIds = new List<string>();
        var lastJointGroup = new List<string>();
        int lastJointLine = -1;

        var members = new Dictionary<string, MemberSpec>(StringComparer.Ordinal);
        var orderedMemberIds = new List<string>();
        var lastMemberGroup = new List<string>();
        int lastMemberLine = -1;

        var elements = new List<(string Id, string[] NodeIds)>();
        var lastElementGroup = new List<(string Id, string[] NodeIds)>();
        int lastElementLine = -1;
        int areaElementsSkipped = 0;

        var sections = new Dictionary<string, CrossSection>(StringComparer.OrdinalIgnoreCase);
        var definedMaterials = new Dictionary<string, MaterialTemplate>(StringComparer.OrdinalIgnoreCase);
        var groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var supports = new Dictionary<string, NodalSupport>(StringComparer.Ordinal);
        var loadCases = new Dictionary<string, LoadCaseBuilder>(StringComparer.OrdinalIgnoreCase);
        var nodalAccumulators = new Dictionary<(string CaseId, string NodeId), NodalLoadAccumulator>();
        var memberPointLoads = new Dictionary<string, MemberPointLoad>(StringComparer.Ordinal);
        var memberDistLoads = new Dictionary<string, MemberDistributedLoad>(StringComparer.Ordinal);
        var memberThermalLoads = new Dictionary<string, MemberThermalLoad>(StringComparer.Ordinal);
        var comboBuilders = new Dictionary<string, ComboBuilder>(StringComparer.OrdinalIgnoreCase);

        int pointLoadSeq = 0;
        int distLoadSeq = 0;
        int thermalLoadSeq = 0;

        void EnsureUnitNotice(int lineNum, string section)
        {
            if (!hasExplicitUnit && !warnedDefaultUnits)
            {
                warnedDefaultUnits = true;
                warnings.Add(new ImportWarning(
                    lineNum,
                    "STAAD_DEFAULT_UNITS_ASSUMED",
                    section,
                    $"No explicit UNIT directive preceded '{section}'; assuming STAAD default '{units.UnitsLabel}'."));
            }
        }

        foreach (StaadStatement stmt in statements)
        {
            IReadOnlyList<StaadToken> tok = stmt.Tokens;
            if (tok.Count == 0)
            {
                continue;
            }

            if (block == ActiveBlock.JobInfo)
            {
                if (MatchesPrefix(tok, "END", "JOB"))
                {
                    block = ActiveBlock.None;
                    continue;
                }

                if (MatchesPrefix(tok, "JOB", "NAME") && tok.Count >= 3 && string.IsNullOrWhiteSpace(title))
                {
                    title = string.Join(' ', tok.Skip(2).Select(t => t.Text));
                }

                continue;
            }

            if (block == ActiveBlock.GroupDef)
            {
                if (MatchesPrefix(tok, "END", "GROUP"))
                {
                    block = ActiveBlock.None;
                    continue;
                }

                if (tok[0].Text.StartsWith('_'))
                {
                    var ids = new List<string>();
                    for (int i = 1; i < tok.Count; i++)
                    {
                        if (i + 2 < tok.Count &&
                            tok[i + 1].Text.Equals("TO", StringComparison.OrdinalIgnoreCase) &&
                            StaadListExpander.TryParseInt(tok[i].Text, out int s) &&
                            StaadListExpander.TryParseInt(tok[i + 2].Text, out int e))
                        {
                            int step = s <= e ? 1 : -1;
                            if (i + 4 < tok.Count && tok[i + 3].Text.Equals("BY", StringComparison.OrdinalIgnoreCase) &&
                                StaadListExpander.TryParseInt(tok[i + 4].Text, out int st) && st != 0)
                            {
                                step = s <= e ? Math.Abs(st) : -Math.Abs(st);
                                i += 2;
                            }

                            for (int id = s; step > 0 ? id <= e : id >= e; id += step)
                            {
                                ids.Add(id.ToString(CultureInfo.InvariantCulture));
                            }

                            i += 2;
                        }
                        else if (!tok[i].Text.Equals("MEMBER", StringComparison.OrdinalIgnoreCase) &&
                                 !tok[i].Text.Equals("JOINT", StringComparison.OrdinalIgnoreCase))
                        {
                            ids.Add(tok[i].Text);
                        }
                    }

                    groups[tok[0].Text] = ids;
                }

                continue;
            }

            if (block == ActiveBlock.DefineMaterial)
            {
                if (MatchesPrefix(tok, "END", "DEFINE"))
                {
                    block = ActiveBlock.None;
                    activeMaterialDefId = null;
                    continue;
                }

                ParseDefineMaterialLine(tok, units, definedMaterials, ref activeMaterialDefId);
                continue;
            }

            // Check top-level / block-switching commands
            if (TryHandleCommandHeader(
                stmt,
                ref block,
                ref structureType,
                ref sawHeader,
                ref title,
                ref isCylindricalCoords,
                ref isCylindricalReverse,
                ref units,
                ref primaryUnits,
                ref hasExplicitUnit,
                ref activeMaterialDefId,
                ref activeLoadCaseId,
                ref activeComboId,
                unitHistory,
                loadCases,
                comboBuilders,
                tablesProcessed,
                unrecognizedTables,
                warnings,
                out bool stopParsing))
            {
                if (stopParsing)
                {
                    break;
                }

                continue;
            }

            // Dispatch data statement inside the current active block
            switch (block)
            {
                case ActiveBlock.JointCoordinates:
                    EnsureUnitNotice(stmt.LineNumber, "JOINT COORDINATES");
                    ParseJointCoordinatesStatement(
                        stmt, units, isCylindricalCoords, isCylindricalReverse,
                        nodes, orderedNodeIds, lastJointGroup, ref lastJointLine, warnings);
                    break;

                case ActiveBlock.MemberIncidences:
                    ParseMemberIncidencesStatement(
                        stmt, structureType, nodes, members, orderedMemberIds, lastMemberGroup, ref lastMemberLine, warnings);
                    break;

                case ActiveBlock.ElementIncidences:
                    areaElementsSkipped += ParseElementIncidencesStatement(
                        stmt, nodes, elements, lastElementGroup, ref lastElementLine, warnings);
                    break;

                case ActiveBlock.ElementProperty:
                    // Consumed cleanly (warnings already emitted on ELEMENT INCIDENCES)
                    break;

                case ActiveBlock.MemberProperty:
                    EnsureUnitNotice(stmt.LineNumber, "MEMBER PROPERTY");
                    ParseMemberPropertyStatement(
                        stmt, structureType, units, options, members, orderedMemberIds, groups, sections, warnings);
                    break;

                case ActiveBlock.Constants:
                    EnsureUnitNotice(stmt.LineNumber, "CONSTANTS");
                    ParseConstantsStatement(
                        stmt, units, options, members, orderedMemberIds, groups, definedMaterials, warnings);
                    break;

                case ActiveBlock.Supports:
                    EnsureUnitNotice(stmt.LineNumber, "SUPPORTS");
                    ParseSupportsStatement(
                        stmt, units, nodes, orderedNodeIds, groups, supports, warnings);
                    break;

                case ActiveBlock.MemberRelease:
                    ParseMemberReleaseStatement(
                        stmt, members, orderedMemberIds, groups, warnings);
                    break;

                case ActiveBlock.MemberTension:
                    ApplyTensionCompression(
                        stmt, TensionCompressionFlag.TensionOnly, "MEMBER TENSION",
                        members, orderedMemberIds, groups, warnings);
                    break;

                case ActiveBlock.MemberCompression:
                    ApplyTensionCompression(
                        stmt, TensionCompressionFlag.CompressionOnly, "MEMBER COMPRESSION",
                        members, orderedMemberIds, groups, warnings);
                    break;

                case ActiveBlock.MemberTruss:
                    ApplyMemberTruss(stmt, members, orderedMemberIds, groups, warnings);
                    break;

                case ActiveBlock.JointLoad:
                    EnsureUnitNotice(stmt.LineNumber, "JOINT LOAD");
                    if (activeLoadCaseId is not null)
                    {
                        ParseJointLoadStatement(
                            stmt, activeLoadCaseId, units, nodes, orderedNodeIds, groups, nodalAccumulators, warnings);
                    }

                    break;

                case ActiveBlock.MemberLoad:
                    EnsureUnitNotice(stmt.LineNumber, "MEMBER LOAD");
                    if (activeLoadCaseId is not null)
                    {
                        ParseMemberLoadStatement(
                            stmt, activeLoadCaseId, units, nodes, members, orderedMemberIds, groups,
                            memberPointLoads, memberDistLoads, memberThermalLoads,
                            ref pointLoadSeq, ref distLoadSeq, ref thermalLoadSeq, warnings);
                    }

                    break;

                case ActiveBlock.TemperatureLoad:
                    if (activeLoadCaseId is not null)
                    {
                        ParseTemperatureLoadStatement(
                            stmt, activeLoadCaseId, units, members, orderedMemberIds, groups,
                            memberThermalLoads, ref thermalLoadSeq, warnings);
                    }

                    break;

                case ActiveBlock.UnsupportedLoadSubBlock:
                    break;

                case ActiveBlock.LoadComb:
                    if (activeComboId is not null && comboBuilders.TryGetValue(activeComboId, out ComboBuilder? cb))
                    {
                        ParseLoadCombFactorsStatement(stmt, cb, loadCases, warnings);
                    }

                    break;

                case ActiveBlock.IgnoreUntilNextCommand:
                case ActiveBlock.None:
                    break;
            }
        }

        if (!sawHeader && nodes.Count == 0 && members.Count == 0)
        {
            warnings.Add(new ImportWarning(
                0,
                "STAAD_EMPTY_OR_NO_HEADER",
                null,
                "No STAAD SPACE/PLANE/TRUSS header or structural entities were found."));
        }

        // Materialize deduplicated Materials and FrameMembers
        Dictionary<string, Material> materials = [];
        Dictionary<string, FrameMember> frameMembers = BuildMaterialsAndMembers(
            members, sections, definedMaterials, options, materials, warnings);

        // Materialize NodalLoads
        var nodalLoads = new Dictionary<string, NodalLoad>(StringComparer.Ordinal);
        foreach (((string caseId, string nodeId), NodalLoadAccumulator acc) in nodalAccumulators)
        {
            string nlId = $"NL_{caseId}_{nodeId}";
            nodalLoads[nlId] = new NodalLoad(
                nlId,
                caseId,
                nodeId,
                Force.FromNewtons(acc.FxN),
                Force.FromNewtons(acc.FyN),
                Force.FromNewtons(acc.FzN),
                Moment.FromNewtonMeters(acc.MxNm),
                Moment.FromNewtonMeters(acc.MyNm),
                Moment.FromNewtonMeters(acc.MzNm));
        }

        // Materialize LoadCases
        var builtLoadCases = new Dictionary<string, LoadCase>(StringComparer.Ordinal);
        foreach (LoadCaseBuilder lcb in loadCases.Values)
        {
            builtLoadCases[lcb.Id] = new LoadCase(lcb.Id, lcb.Name, lcb.Category, lcb.SelfWeightFactor);
        }

        // Materialize LoadCombinations
        var builtCombos = new Dictionary<string, LoadCombination>(StringComparer.Ordinal);
        foreach (ComboBuilder cb in comboBuilders.Values)
        {
            if (cb.Factors.Count == 0)
            {
                warnings.Add(new ImportWarning(
                    cb.LineNumber,
                    "STAAD_EMPTY_LOAD_COMB",
                    "LOAD COMB",
                    $"Load combination '{cb.Id}' has no valid load case factors and was skipped."));
                continue;
            }

            builtCombos[cb.Id] = new LoadCombination(
                cb.Id,
                cb.Name,
                InferCombinationType(cb.Name),
                cb.Factors);
        }

        StaadUnitContext reportUnits = primaryUnits ?? units;
        string detectedUnitText = unitHistory.Count switch
        {
            0 => reportUnits.UnitsLabel,
            1 => unitHistory[0],
            _ => $"{unitHistory[0]} (switched: {string.Join(" -> ", unitHistory)})",
        };

        AnalysisDimension suggestedDimension = structureType switch
        {
            StaadStructureType.Plane => AnalysisDimension.PlaneXY2D,
            StaadStructureType.Truss => nodes.Values.All(n => Math.Abs(n.Z.Meters) < 1e-9)
                ? AnalysisDimension.PlaneXY2D
                : AnalysisDimension.Space3D,
            _ => AnalysisDimension.Space3D,
        };

        string defaultTitle = structureType switch
        {
            StaadStructureType.Plane => "Imported STAAD.Pro Plane Model",
            StaadStructureType.Truss => "Imported STAAD.Pro Truss Model",
            _ => "Imported STAAD.Pro Space Model",
        };

        var model = new StructuralModel
        {
            Metadata = new StructuralModelMetadata
            {
                Title = string.IsNullOrWhiteSpace(title)
                    ? (options.DefaultTitle ?? defaultTitle)
                    : title,
                DisplayUnitPreset = reportUnits.ClosestPreset,
            },
            Nodes = nodes.Values.ToImmutableDictionary(n => n.Id, StringComparer.Ordinal),
            Materials = materials.Values.ToImmutableDictionary(m => m.Id, StringComparer.Ordinal),
            CrossSections = sections.Values.ToImmutableDictionary(s => s.Id, StringComparer.Ordinal),
            Members = frameMembers.ToImmutableDictionary(StringComparer.Ordinal),
            Supports = supports.ToImmutableDictionary(StringComparer.Ordinal),
            LoadCases = builtLoadCases.ToImmutableDictionary(StringComparer.Ordinal),
            NodalLoads = nodalLoads.ToImmutableDictionary(StringComparer.Ordinal),
            MemberPointLoads = memberPointLoads.ToImmutableDictionary(StringComparer.Ordinal),
            MemberDistributedLoads = memberDistLoads.ToImmutableDictionary(StringComparer.Ordinal),
            MemberThermalLoads = memberThermalLoads.ToImmutableDictionary(StringComparer.Ordinal),
            LoadCombinations = builtCombos.ToImmutableDictionary(StringComparer.Ordinal),
        };

        var counts = new MappedEntityCounts
        {
            Nodes = model.Nodes.Count,
            Materials = model.Materials.Count,
            CrossSections = model.CrossSections.Count,
            Members = model.Members.Count,
            Supports = model.Supports.Count,
            LoadCases = model.LoadCases.Count,
            NodalLoads = model.NodalLoads.Count,
            MemberPointLoads = model.MemberPointLoads.Count,
            MemberDistributedLoads = model.MemberDistributedLoads.Count,
            MemberThermalLoads = model.MemberThermalLoads.Count,
            LoadCombinations = model.LoadCombinations.Count,
            AreaElementsSkipped = areaElementsSkipped,
        };

        var report = new ImportReport
        {
            SourceFormat = $"STAAD.Pro ({structureType.ToString().ToUpperInvariant()}) (.std)",
            DetectedUnits = detectedUnitText,
            MappedUnitPreset = reportUnits.ClosestPreset,
            EntityCounts = counts,
            TablesProcessed = tablesProcessed,
            UnrecognizedTables = unrecognizedTables,
            Warnings = warnings,
        };

        return new StaadImportResult(model, report)
        {
            StructureType = structureType,
            SuggestedDimension = suggestedDimension,
            UnitHistory = unitHistory,
        };
    }

    private static bool TryHandleCommandHeader(
        StaadStatement stmt,
        ref ActiveBlock block,
        ref StaadStructureType structureType,
        ref bool sawHeader,
        ref string? title,
        ref bool isCylindricalCoords,
        ref bool isCylindricalReverse,
        ref StaadUnitContext units,
        ref StaadUnitContext? primaryUnits,
        ref bool hasExplicitUnit,
        ref string? activeMaterialDefId,
        ref string? activeLoadCaseId,
        ref string? activeComboId,
        List<string> unitHistory,
        Dictionary<string, LoadCaseBuilder> loadCases,
        Dictionary<string, ComboBuilder> comboBuilders,
        List<string> tablesProcessed,
        List<string> unrecognizedTables,
        List<ImportWarning> warnings,
        out bool stopParsing)
    {
        stopParsing = false;
        IReadOnlyList<StaadToken> tok = stmt.Tokens;
        string t0 = tok[0].Text.ToUpperInvariant();
        string? t1 = tok.Count > 1 ? tok[1].Text.ToUpperInvariant() : null;

        // STAAD SPACE / PLANE / TRUSS [title]
        if (t0 == "STAAD")
        {
            sawHeader = true;
            block = ActiveBlock.None;
            if (t1 == "SPACE")
            {
                structureType = StaadStructureType.Space;
                RecordProcessed(tablesProcessed, "STAAD SPACE");
            }
            else if (t1 == "PLANE")
            {
                structureType = StaadStructureType.Plane;
                RecordProcessed(tablesProcessed, "STAAD PLANE");
            }
            else if (t1 == "TRUSS")
            {
                structureType = StaadStructureType.Truss;
                RecordProcessed(tablesProcessed, "STAAD TRUSS");
            }
            else
            {
                structureType = StaadStructureType.Space;
                RecordProcessed(tablesProcessed, $"STAAD {t1 ?? "SPACE"}");
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_UNSUPPORTED_STRUCTURE_TYPE",
                    "STAAD",
                    $"STAAD structure type '{t1 ?? "(missing)"}' was treated as STAAD SPACE."));
            }

            if (tok.Count > 2)
            {
                title = string.Join(' ', tok.Skip(2).Select(t => t.Text));
            }

            return true;
        }

        if (MatchesPrefix(tok, "START", "JOB"))
        {
            block = ActiveBlock.JobInfo;
            RecordProcessed(tablesProcessed, "JOB INFORMATION");
            return true;
        }

        if (MatchesPrefix(tok, "START", "GROUP"))
        {
            block = ActiveBlock.GroupDef;
            RecordProcessed(tablesProcessed, "GROUP DEFINITION");
            return true;
        }

        if (MatchesPrefix(tok, "INPUT", "WIDTH"))
        {
            RecordProcessed(tablesProcessed, "INPUT WIDTH");
            return true;
        }

        if (t0 == "SET")
        {
            if (tok.Any(x => x.Text.Equals("Z", StringComparison.OrdinalIgnoreCase)) &&
                tok.Any(x => x.Text.Equals("UP", StringComparison.OrdinalIgnoreCase)))
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_SET_Z_UP_IGNORED",
                    "SET Z UP",
                    "STAAD 'SET Z UP' was encountered; SaaSFEA uses Y-up global coordinates."));
            }

            RecordProcessed(tablesProcessed, "SET");
            return true;
        }

        if (t0 is "UNIT" or "UNITS")
        {
            var unitTokens = tok.Skip(1).Select(t => t.Text).ToList();
            StaadUnitContext next = units.ApplyTokens(unitTokens, out bool recognized, out IReadOnlyList<string> unknown);
            if (!recognized)
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_INVALID_UNIT",
                    "UNIT",
                    $"No valid length/force unit keywords found in '{string.Join(' ', unitTokens)}'."));
                return true;
            }

            foreach (string unk in unknown)
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_UNKNOWN_UNIT_TOKEN",
                    "UNIT",
                    $"Unrecognized UNIT token '{unk}' was ignored."));
            }

            units = next;
            primaryUnits ??= units;
            hasExplicitUnit = true;
            unitHistory.Add(units.UnitsLabel);
            RecordProcessed(tablesProcessed, "UNIT");
            return true;
        }

        if (MatchesPrefix(tok, "JOINT", "COORDINATES"))
        {
            block = ActiveBlock.JointCoordinates;
            isCylindricalCoords = tok.Any(t => t.Text.Equals("CYLINDRICAL", StringComparison.OrdinalIgnoreCase));
            isCylindricalReverse = tok.Any(t => t.Text.Equals("REVERSE", StringComparison.OrdinalIgnoreCase));
            RecordProcessed(tablesProcessed, "JOINT COORDINATES");
            return true;
        }

        if (MatchesPrefix(tok, "MEMBER", "INCIDENCES"))
        {
            block = ActiveBlock.MemberIncidences;
            RecordProcessed(tablesProcessed, "MEMBER INCIDENCES");
            return true;
        }

        if (MatchesPrefix(tok, "ELEMENT", "INCIDENCES"))
        {
            block = ActiveBlock.ElementIncidences;
            RecordProcessed(tablesProcessed, "ELEMENT INCIDENCES");
            return true;
        }

        if (MatchesPrefix(tok, "ELEMENT", "PROPERTY") || MatchesPrefix(tok, "ELEMENT", "PROPERTIES"))
        {
            block = ActiveBlock.ElementProperty;
            RecordProcessed(tablesProcessed, "ELEMENT PROPERTY");
            return true;
        }

        if (MatchesPrefix(tok, "DEFINE", "MATERIAL"))
        {
            block = ActiveBlock.DefineMaterial;
            activeMaterialDefId = null;
            RecordProcessed(tablesProcessed, "DEFINE MATERIAL");
            return true;
        }

        if (MatchesPrefix(tok, "MEMBER", "PROPERTY") || MatchesPrefix(tok, "MEMBER", "PROPERTIES"))
        {
            block = ActiveBlock.MemberProperty;
            RecordProcessed(tablesProcessed, "MEMBER PROPERTY");
            return true;
        }

        if (t0 is "CONSTANTS" or "CONSTANT")
        {
            block = ActiveBlock.Constants;
            RecordProcessed(tablesProcessed, "CONSTANTS");
            return true;
        }

        if (t0 is "SUPPORTS" or "SUPPORT")
        {
            block = ActiveBlock.Supports;
            RecordProcessed(tablesProcessed, "SUPPORTS");
            return true;
        }

        if (MatchesPrefix(tok, "MEMBER", "RELEASE") || MatchesPrefix(tok, "MEMBER", "RELEASES"))
        {
            block = ActiveBlock.MemberRelease;
            RecordProcessed(tablesProcessed, "MEMBER RELEASE");
            return true;
        }

        if (MatchesPrefix(tok, "MEMBER", "TENSION"))
        {
            block = ActiveBlock.MemberTension;
            RecordProcessed(tablesProcessed, "MEMBER TENSION");
            return true;
        }

        if (MatchesPrefix(tok, "MEMBER", "COMPRESSION"))
        {
            block = ActiveBlock.MemberCompression;
            RecordProcessed(tablesProcessed, "MEMBER COMPRESSION");
            return true;
        }

        if (MatchesPrefix(tok, "MEMBER", "TRUSS"))
        {
            block = ActiveBlock.MemberTruss;
            RecordProcessed(tablesProcessed, "MEMBER TRUSS");
            return true;
        }

        if (MatchesPrefix(tok, "LOAD", "COMB") || MatchesPrefix(tok, "LOAD", "COMBINATION"))
        {
            RecordProcessed(tablesProcessed, "LOAD COMB");
            activeLoadCaseId = null;
            if (tok.Count < 3)
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_MALFORMED_LOAD_COMB",
                    "LOAD COMB",
                    "LOAD COMB directive requires a combination ID."));
                block = ActiveBlock.IgnoreUntilNextCommand;
                return true;
            }

            string comboId = tok[2].Text;
            string comboName = tok.Count > 3
                ? string.Join(' ', tok.Skip(3).Select(t => t.Text))
                : $"COMB_{comboId}";
            if (!comboBuilders.ContainsKey(comboId))
            {
                comboBuilders[comboId] = new ComboBuilder
                {
                    Id = comboId,
                    Name = comboName,
                    LineNumber = stmt.LineNumber,
                };
            }

            activeComboId = comboId;
            block = ActiveBlock.LoadComb;
            return true;
        }

        if (t0 == "LOAD")
        {
            RecordProcessed(tablesProcessed, "LOAD");
            activeComboId = null;
            if (tok.Count < 2)
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_MALFORMED_LOAD",
                    "LOAD",
                    "LOAD directive requires a load case ID."));
                block = ActiveBlock.IgnoreUntilNextCommand;
                return true;
            }

            string caseId = tok[1].Text;
            (LoadCaseCategory cat, string caseName) = ParseLoadHeaderAttributes(tok);
            if (!loadCases.TryGetValue(caseId, out LoadCaseBuilder? lcb))
            {
                loadCases[caseId] = new LoadCaseBuilder
                {
                    Id = caseId,
                    Name = caseName,
                    Category = cat,
                };
            }
            else
            {
                lcb.Name = caseName;
                lcb.Category = cat;
            }

            activeLoadCaseId = caseId;
            block = ActiveBlock.LoadCaseRoot;
            return true;
        }

        if (t0 == "SELFWEIGHT")
        {
            RecordProcessed(tablesProcessed, "SELFWEIGHT");
            if (activeLoadCaseId is null || !loadCases.TryGetValue(activeLoadCaseId, out LoadCaseBuilder? lcb))
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_SELFWEIGHT_OUTSIDE_LOAD",
                    "SELFWEIGHT",
                    "SELFWEIGHT appeared outside an active LOAD case and was ignored."));
                return true;
            }

            if (tok.Count < 3 || !StaadListExpander.TryParseDouble(tok[2].Text, out double factor))
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_MALFORMED_SELFWEIGHT",
                    "SELFWEIGHT",
                    "Expected 'SELFWEIGHT <X|Y|Z> <factor>'."));
                return true;
            }

            string dir = tok[1].Text.ToUpperInvariant();
            if (dir == "Y")
            {
                // STAAD SELFWEIGHT Y -1.0 means downward gravity (-GlobalY); SaaSFEA SelfWeightFactor = +1.0 for -GlobalY.
                lcb.SelfWeightFactor += -factor;
            }
            else if (Math.Abs(factor) > 1e-12)
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_LATERAL_SELFWEIGHT_UNSUPPORTED",
                    "SELFWEIGHT",
                    $"Lateral SELFWEIGHT along '{dir}' (factor {factor}) is not supported directly by LoadCase.SelfWeightFactor and was skipped."));
            }

            block = ActiveBlock.LoadCaseRoot;
            return true;
        }

        if (MatchesPrefix(tok, "JOINT", "LOAD"))
        {
            RecordProcessed(tablesProcessed, "JOINT LOAD");
            block = activeLoadCaseId is not null ? ActiveBlock.JointLoad : ActiveBlock.IgnoreUntilNextCommand;
            return true;
        }

        if (MatchesPrefix(tok, "MEMBER", "LOAD"))
        {
            RecordProcessed(tablesProcessed, "MEMBER LOAD");
            block = activeLoadCaseId is not null ? ActiveBlock.MemberLoad : ActiveBlock.IgnoreUntilNextCommand;
            return true;
        }

        if (MatchesPrefix(tok, "TEMPERATURE", "LOAD"))
        {
            RecordProcessed(tablesProcessed, "TEMPERATURE LOAD");
            block = activeLoadCaseId is not null ? ActiveBlock.TemperatureLoad : ActiveBlock.IgnoreUntilNextCommand;
            return true;
        }

        if (MatchesPrefix(tok, "ELEMENT", "LOAD") ||
            MatchesPrefix(tok, "FLOOR", "LOAD") ||
            MatchesPrefix(tok, "AREA", "LOAD") ||
            MatchesPrefix(tok, "ONEWAY", "LOAD"))
        {
            string cmd = $"{t0} {t1}";
            RecordUnrecognized(unrecognizedTables, cmd);
            warnings.Add(new ImportWarning(
                stmt.LineNumber,
                "STAAD_UNSUPPORTED_LOAD_TYPE",
                cmd,
                $"STAAD '{cmd}' is not currently supported in 1D frame import and was skipped."));
            block = ActiveBlock.UnsupportedLoadSubBlock;
            return true;
        }

        if (MatchesPrefix(tok, "PERFORM", "ANALYSIS"))
        {
            RecordProcessed(tablesProcessed, "PERFORM ANALYSIS");
            block = ActiveBlock.None;
            return true;
        }

        if (t0 == "FINISH")
        {
            RecordProcessed(tablesProcessed, "FINISH");
            block = ActiveBlock.None;
            stopParsing = true;
            return true;
        }

        if (t0 is "PRINT" or "CHANGE" or "SAVE" or "PARAMETER" or "CHECK" or "STEEL" or "CONCRETE")
        {
            string cmdName = tok.Count > 1 && t0 is "CHECK" or "STEEL" or "CONCRETE" ? $"{t0} {t1}" : t0;
            RecordProcessed(tablesProcessed, cmdName);
            block = t0 == "PARAMETER" ? ActiveBlock.IgnoreUntilNextCommand : ActiveBlock.None;
            return true;
        }

        return false;
    }

    private static void ParseJointCoordinatesStatement(
        StaadStatement stmt,
        StaadUnitContext units,
        bool isCylindrical,
        bool isCylindricalReverse,
        Dictionary<string, StructuralNode> nodes,
        List<string> orderedNodeIds,
        List<string> lastJointGroup,
        ref int lastJointLine,
        List<ImportWarning> warnings)
    {
        IReadOnlyList<StaadToken> tok = stmt.Tokens;
        if (tok[0].Text.Equals("REPEAT", StringComparison.OrdinalIgnoreCase))
        {
            bool repeatAll = tok.Count > 1 && tok[1].Text.Equals("ALL", StringComparison.OrdinalIgnoreCase);
            int numStart = repeatAll ? 2 : 1;
            if (tok.Count < numStart + 4 ||
                !StaadListExpander.TryParseInt(tok[numStart].Text, out int count) || count < 1 ||
                !StaadListExpander.TryParseDouble(tok[numStart + 1].Text, out double dx) ||
                !StaadListExpander.TryParseDouble(tok[numStart + 2].Text, out double dy) ||
                !StaadListExpander.TryParseDouble(tok[numStart + 3].Text, out double dz))
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_MALFORMED_REPEAT",
                    "JOINT COORDINATES",
                    "Expected 'REPEAT [ALL] <n> <dx> <dy> <dz>' in JOINT COORDINATES."));
                return;
            }

            List<string> sourceIds = repeatAll ? [.. orderedNodeIds] : [.. lastJointGroup];
            if (sourceIds.Count == 0)
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_EMPTY_REPEAT_SOURCE",
                    "JOINT COORDINATES",
                    "REPEAT had no preceding joints to repeat."));
                return;
            }

            int nextNumericId = FindMaxNumericId(orderedNodeIds) + 1;
            double dxM = dx * units.LengthToMeters;
            double dyM = dy * units.LengthToMeters;
            double dzM = dz * units.LengthToMeters;

            var generated = new List<string>(sourceIds.Count * count);
            for (int step = 1; step <= count; step++)
            {
                foreach (string srcId in sourceIds)
                {
                    StructuralNode src = nodes[srcId];
                    string newId = (nextNumericId++).ToString(CultureInfo.InvariantCulture);
                    var created = new StructuralNode(
                        newId,
                        Length.FromMeters(src.X.Meters + (step * dxM)),
                        Length.FromMeters(src.Y.Meters + (step * dyM)),
                        Length.FromMeters(src.Z.Meters + (step * dzM)));
                    nodes[newId] = created;
                    orderedNodeIds.Add(newId);
                    generated.Add(newId);
                }
            }

            lastJointGroup.Clear();
            lastJointGroup.AddRange(generated);
            lastJointLine = stmt.LineNumber;
            return;
        }

        // Parse 1 or more joint records on this statement:
        // Standard: id x y z (4 tokens), or 2D: id x y (3 tokens).
        int stride = 4;
        if (tok.Count % 4 != 0 && tok.Count % 3 == 0)
        {
            stride = 3;
        }
        else if (tok.Count < 3)
        {
            warnings.Add(new ImportWarning(
                stmt.LineNumber,
                "STAAD_MALFORMED_JOINT",
                "JOINT COORDINATES",
                "Expected '<id> <x> <y> [z]' in JOINT COORDINATES."));
            return;
        }

        var newlyAdded = new List<string>();
        for (int idx = 0; idx + stride <= tok.Count; idx += stride)
        {
            string id = tok[idx].Text;
            if (!StaadListExpander.TryParseDouble(tok[idx + 1].Text, out double c1) ||
                !StaadListExpander.TryParseDouble(tok[idx + 2].Text, out double c2))
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_MALFORMED_JOINT",
                    "JOINT COORDINATES",
                    $"Invalid coordinate number for joint '{id}'."));
                continue;
            }

            double c3 = 0.0;
            if (stride == 4 && !StaadListExpander.TryParseDouble(tok[idx + 3].Text, out c3))
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_MALFORMED_JOINT",
                    "JOINT COORDINATES",
                    $"Invalid Z coordinate for joint '{id}'."));
                continue;
            }

            (double xM, double yM, double zM) = ConvertJointCoordinates(
                c1, c2, c3, units.LengthToMeters, isCylindrical, isCylindricalReverse);

            bool isNew = !nodes.ContainsKey(id);
            nodes[id] = new StructuralNode(id, Length.FromMeters(xM), Length.FromMeters(yM), Length.FromMeters(zM));
            if (isNew)
            {
                orderedNodeIds.Add(id);
            }

            newlyAdded.Add(id);
        }

        if (newlyAdded.Count > 0)
        {
            if (stmt.LineNumber != lastJointLine)
            {
                lastJointGroup.Clear();
                lastJointLine = stmt.LineNumber;
            }

            lastJointGroup.AddRange(newlyAdded);
        }
    }

    private static (double XMeters, double YMeters, double ZMeters) ConvertJointCoordinates(
        double c1,
        double c2,
        double c3,
        double lengthToMeters,
        bool isCylindrical,
        bool isCylindricalReverse)
    {
        if (!isCylindrical)
        {
            return (c1 * lengthToMeters, c2 * lengthToMeters, c3 * lengthToMeters);
        }

        // STAAD CYLINDRICAL: (r, theta_deg, y) or CYLINDRICAL REVERSE: (r, y, theta_deg)
        double rM = c1 * lengthToMeters;
        double thetaRad = (isCylindricalReverse ? c3 : c2) * (Math.PI / 180.0);
        double yM = (isCylindricalReverse ? c2 : c3) * lengthToMeters;
        return (rM * Math.Cos(thetaRad), yM, rM * Math.Sin(thetaRad));
    }

    private static void ParseMemberIncidencesStatement(
        StaadStatement stmt,
        StaadStructureType structureType,
        Dictionary<string, StructuralNode> nodes,
        Dictionary<string, MemberSpec> members,
        List<string> orderedMemberIds,
        List<string> lastMemberGroup,
        ref int lastMemberLine,
        List<ImportWarning> warnings)
    {
        IReadOnlyList<StaadToken> tok = stmt.Tokens;
        FrameMemberType defaultType = structureType == StaadStructureType.Truss
            ? FrameMemberType.Truss
            : FrameMemberType.Frame;

        if (tok[0].Text.Equals("REPEAT", StringComparison.OrdinalIgnoreCase))
        {
            bool repeatAll = tok.Count > 1 && tok[1].Text.Equals("ALL", StringComparison.OrdinalIgnoreCase);
            int numStart = repeatAll ? 2 : 1;
            if (tok.Count < numStart + 2 ||
                !StaadListExpander.TryParseInt(tok[numStart].Text, out int count) || count < 1 ||
                !StaadListExpander.TryParseInt(tok[numStart + 1].Text, out int memInc))
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_MALFORMED_REPEAT",
                    "MEMBER INCIDENCES",
                    "Expected 'REPEAT [ALL] <n> <mem_inc> [joint_inc]' in MEMBER INCIDENCES."));
                return;
            }

            int jointInc = tok.Count > numStart + 2 && StaadListExpander.TryParseInt(tok[numStart + 2].Text, out int jInc)
                ? jInc
                : 1;

            List<string> sourceIds = repeatAll ? [.. orderedMemberIds] : [.. lastMemberGroup];
            if (sourceIds.Count == 0)
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_EMPTY_REPEAT_SOURCE",
                    "MEMBER INCIDENCES",
                    "REPEAT had no preceding members to repeat."));
                return;
            }

            var generated = new List<string>(sourceIds.Count * count);
            for (int step = 1; step <= count; step++)
            {
                foreach (string srcId in sourceIds)
                {
                    MemberSpec src = members[srcId];
                    if (!StaadListExpander.TryParseInt(src.Id, out int baseMem) ||
                        !StaadListExpander.TryParseInt(src.StartNodeId, out int baseI) ||
                        !StaadListExpander.TryParseInt(src.EndNodeId, out int baseJ))
                    {
                        continue;
                    }

                    string newId = (baseMem + (step * memInc)).ToString(CultureInfo.InvariantCulture);
                    string newI = (baseI + (step * jointInc)).ToString(CultureInfo.InvariantCulture);
                    string newJ = (baseJ + (step * jointInc)).ToString(CultureInfo.InvariantCulture);
                    if (AddMemberSpec(newId, newI, newJ, stmt.LineNumber, defaultType, nodes, members, orderedMemberIds, warnings))
                    {
                        generated.Add(newId);
                    }
                }
            }

            if (generated.Count > 0)
            {
                lastMemberGroup.Clear();
                lastMemberGroup.AddRange(generated);
                lastMemberLine = stmt.LineNumber;
            }

            return;
        }

        // Check for TO generator: <id1> <i1> <j1> TO <id2> [memInc [jointInc]] or [BY memInc [jointInc]]
        if (tok.Count >= 5 && tok[3].Text.Equals("TO", StringComparison.OrdinalIgnoreCase))
        {
            if (!StaadListExpander.TryParseInt(tok[0].Text, out int startMem) ||
                !StaadListExpander.TryParseInt(tok[1].Text, out int startI) ||
                !StaadListExpander.TryParseInt(tok[2].Text, out int startJ) ||
                !StaadListExpander.TryParseInt(tok[4].Text, out int endMem))
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_MALFORMED_MEMBER_TO",
                    "MEMBER INCIDENCES",
                    "Malformed TO generator in MEMBER INCIDENCES."));
                return;
            }

            int memInc = 1;
            int jointInc = 1;
            int optIdx = 5;
            if (optIdx < tok.Count && tok[optIdx].Text.Equals("BY", StringComparison.OrdinalIgnoreCase))
            {
                optIdx++;
            }

            if (optIdx < tok.Count && StaadListExpander.TryParseInt(tok[optIdx].Text, out int mInc) && mInc != 0)
            {
                memInc = mInc;
                optIdx++;
            }

            if (optIdx < tok.Count && StaadListExpander.TryParseInt(tok[optIdx].Text, out int jInc))
            {
                jointInc = jInc;
            }

            var generated = new List<string>();
            int stepCount = 0;
            for (int mId = startMem; memInc > 0 ? mId <= endMem : mId >= endMem; mId += memInc)
            {
                string idStr = mId.ToString(CultureInfo.InvariantCulture);
                string iStr = (startI + (stepCount * jointInc)).ToString(CultureInfo.InvariantCulture);
                string jStr = (startJ + (stepCount * jointInc)).ToString(CultureInfo.InvariantCulture);
                if (AddMemberSpec(idStr, iStr, jStr, stmt.LineNumber, defaultType, nodes, members, orderedMemberIds, warnings))
                {
                    generated.Add(idStr);
                }

                stepCount++;
            }

            if (generated.Count > 0)
            {
                if (stmt.LineNumber != lastMemberLine)
                {
                    lastMemberGroup.Clear();
                    lastMemberLine = stmt.LineNumber;
                }

                lastMemberGroup.AddRange(generated);
            }

            return;
        }

        // Standard single or multiple triples: id i j [id2 i2 j2 ...]
        if (tok.Count < 3 || tok.Count % 3 != 0)
        {
            warnings.Add(new ImportWarning(
                stmt.LineNumber,
                "STAAD_MALFORMED_MEMBER",
                "MEMBER INCIDENCES",
                "Expected '<memberId> <startJoint> <endJoint>' in MEMBER INCIDENCES."));
            return;
        }

        var newlyAdded = new List<string>();
        for (int idx = 0; idx + 3 <= tok.Count; idx += 3)
        {
            string mId = tok[idx].Text;
            string iId = tok[idx + 1].Text;
            string jId = tok[idx + 2].Text;
            if (AddMemberSpec(mId, iId, jId, stmt.LineNumber, defaultType, nodes, members, orderedMemberIds, warnings))
            {
                newlyAdded.Add(mId);
            }
        }

        if (newlyAdded.Count > 0)
        {
            if (stmt.LineNumber != lastMemberLine)
            {
                lastMemberGroup.Clear();
                lastMemberLine = stmt.LineNumber;
            }

            lastMemberGroup.AddRange(newlyAdded);
        }
    }

    private static bool AddMemberSpec(
        string id,
        string startNodeId,
        string endNodeId,
        int lineNumber,
        FrameMemberType defaultType,
        Dictionary<string, StructuralNode> nodes,
        Dictionary<string, MemberSpec> members,
        List<string> orderedMemberIds,
        List<ImportWarning> warnings)
    {
        if (!nodes.ContainsKey(startNodeId) || !nodes.ContainsKey(endNodeId))
        {
            warnings.Add(new ImportWarning(
                lineNumber,
                "STAAD_MISSING_NODE_REF",
                "MEMBER INCIDENCES",
                $"Member '{id}' references undefined joint(s) '{startNodeId}' -> '{endNodeId}' and was skipped."));
            return false;
        }

        if (string.Equals(startNodeId, endNodeId, StringComparison.Ordinal))
        {
            warnings.Add(new ImportWarning(
                lineNumber,
                "STAAD_ZERO_LENGTH_MEMBER",
                "MEMBER INCIDENCES",
                $"Member '{id}' has identical start and end joint '{startNodeId}' and was skipped."));
            return false;
        }

        bool isNew = !members.ContainsKey(id);
        members[id] = new MemberSpec
        {
            Id = id,
            LineNumber = lineNumber,
            StartNodeId = startNodeId,
            EndNodeId = endNodeId,
            MemberType = defaultType,
        };
        if (isNew)
        {
            orderedMemberIds.Add(id);
        }

        return true;
    }

    private static int ParseElementIncidencesStatement(
        StaadStatement stmt,
        Dictionary<string, StructuralNode> nodes,
        List<(string Id, string[] NodeIds)> elements,
        List<(string Id, string[] NodeIds)> lastElementGroup,
        ref int lastElementLine,
        List<ImportWarning> warnings)
    {
        IReadOnlyList<StaadToken> tok = stmt.Tokens;
        int skipped = 0;

        if (tok[0].Text.Equals("REPEAT", StringComparison.OrdinalIgnoreCase))
        {
            bool repeatAll = tok.Count > 1 && tok[1].Text.Equals("ALL", StringComparison.OrdinalIgnoreCase);
            int numStart = repeatAll ? 2 : 1;
            if (tok.Count < numStart + 2 ||
                !StaadListExpander.TryParseInt(tok[numStart].Text, out int count) || count < 1 ||
                !StaadListExpander.TryParseInt(tok[numStart + 1].Text, out int elemInc))
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_MALFORMED_REPEAT",
                    "ELEMENT INCIDENCES",
                    "Expected 'REPEAT [ALL] <n> <elem_inc> [joint_inc]' in ELEMENT INCIDENCES."));
                return 0;
            }

            int jointInc = tok.Count > numStart + 2 && StaadListExpander.TryParseInt(tok[numStart + 2].Text, out int jInc)
                ? jInc
                : 1;

            List<(string Id, string[] NodeIds)> srcList = repeatAll ? [.. elements] : [.. lastElementGroup];
            var generated = new List<(string Id, string[] NodeIds)>();
            for (int step = 1; step <= count; step++)
            {
                foreach ((string eId, string[] nIds) in srcList)
                {
                    if (!StaadListExpander.TryParseInt(eId, out int baseE))
                    {
                        continue;
                    }

                    string[] newNodes = new string[nIds.Length];
                    bool valid = true;
                    for (int k = 0; k < nIds.Length; k++)
                    {
                        if (!StaadListExpander.TryParseInt(nIds[k], out int baseN))
                        {
                            valid = false;
                            break;
                        }

                        newNodes[k] = (baseN + (step * jointInc)).ToString(CultureInfo.InvariantCulture);
                    }

                    if (!valid)
                    {
                        continue;
                    }

                    string newEId = (baseE + (step * elemInc)).ToString(CultureInfo.InvariantCulture);
                    var entry = (newEId, newNodes);
                    elements.Add(entry);
                    generated.Add(entry);
                    skipped++;
                }
            }

            if (generated.Count > 0)
            {
                lastElementGroup.Clear();
                lastElementGroup.AddRange(generated);
                lastElementLine = stmt.LineNumber;
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_UNSUPPORTED_PLATE_ELEMENT",
                    "ELEMENT INCIDENCES",
                    $"Skipped {generated.Count} generated 2D plate/shell element(s); plate/shell elements are not yet supported (scheduled in Phase 5)."));
            }

            return skipped;
        }

        // Check for TO generator: <eId> <n1> <n2> <n3> [n4] TO <eEnd> [eInc [nInc]]
        int toIdx = -1;
        for (int i = 0; i < tok.Count; i++)
        {
            if (tok[i].Text.Equals("TO", StringComparison.OrdinalIgnoreCase))
            {
                toIdx = i;
                break;
            }
        }

        if (toIdx >= 4 && toIdx + 1 < tok.Count &&
            StaadListExpander.TryParseInt(tok[0].Text, out int startElem) &&
            StaadListExpander.TryParseInt(tok[toIdx + 1].Text, out int endElem))
        {
            string[] baseNodes = [.. tok.Skip(1).Take(toIdx - 1).Select(t => t.Text)];
            int eInc = 1;
            int nInc = 1;
            int optIdx = toIdx + 2;
            if (optIdx < tok.Count && tok[optIdx].Text.Equals("BY", StringComparison.OrdinalIgnoreCase))
            {
                optIdx++;
            }

            if (optIdx < tok.Count && StaadListExpander.TryParseInt(tok[optIdx].Text, out int parsedEInc) && parsedEInc != 0)
            {
                eInc = parsedEInc;
                optIdx++;
            }

            if (optIdx < tok.Count && StaadListExpander.TryParseInt(tok[optIdx].Text, out int parsedNInc))
            {
                nInc = parsedNInc;
            }

            var generated = new List<(string Id, string[] NodeIds)>();
            int stepCount = 0;
            for (int eId = startElem; eInc > 0 ? eId <= endElem : eId >= endElem; eId += eInc)
            {
                string[] newNodes = new string[baseNodes.Length];
                bool ok = true;
                for (int k = 0; k < baseNodes.Length; k++)
                {
                    if (!StaadListExpander.TryParseInt(baseNodes[k], out int bn))
                    {
                        ok = false;
                        break;
                    }

                    newNodes[k] = (bn + (stepCount * nInc)).ToString(CultureInfo.InvariantCulture);
                }

                if (ok)
                {
                    var entry = (eId.ToString(CultureInfo.InvariantCulture), newNodes);
                    elements.Add(entry);
                    generated.Add(entry);
                    skipped++;
                }

                stepCount++;
            }

            if (generated.Count > 0)
            {
                if (stmt.LineNumber != lastElementLine)
                {
                    lastElementGroup.Clear();
                    lastElementLine = stmt.LineNumber;
                }

                lastElementGroup.AddRange(generated);
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_UNSUPPORTED_PLATE_ELEMENT",
                    "ELEMENT INCIDENCES",
                    $"Skipped {generated.Count} plate/shell element(s) ({startElem} TO {endElem}); plate/shell elements are scheduled in Phase 5."));
            }

            return skipped;
        }

        if (tok.Count >= 4)
        {
            string eId = tok[0].Text;
            string[] nodeIds = [.. tok.Skip(1).Select(t => t.Text)];
            foreach (string nid in nodeIds)
            {
                if (!nodes.ContainsKey(nid))
                {
                    warnings.Add(new ImportWarning(
                        stmt.LineNumber,
                        "STAAD_MISSING_NODE_REF",
                        "ELEMENT INCIDENCES",
                        $"Plate/shell element '{eId}' references undefined joint '{nid}'."));
                }
            }

            var entry = (eId, nodeIds);
            elements.Add(entry);
            if (stmt.LineNumber != lastElementLine)
            {
                lastElementGroup.Clear();
                lastElementLine = stmt.LineNumber;
            }

            lastElementGroup.Add(entry);
            warnings.Add(new ImportWarning(
                stmt.LineNumber,
                "STAAD_UNSUPPORTED_PLATE_ELEMENT",
                "ELEMENT INCIDENCES",
                $"Skipped plate/shell element '{eId}' ({nodeIds.Length} nodes); plate/shell elements are scheduled in Phase 5."));
            return 1;
        }

        warnings.Add(new ImportWarning(
            stmt.LineNumber,
            "STAAD_MALFORMED_ELEMENT",
            "ELEMENT INCIDENCES",
            "Expected '<elemId> <n1> <n2> <n3> [n4]' in ELEMENT INCIDENCES."));
        return 0;
    }

    private static void ParseMemberPropertyStatement(
        StaadStatement stmt,
        StaadStructureType structureType,
        StaadUnitContext units,
        StaadImportOptions options,
        Dictionary<string, MemberSpec> members,
        List<string> orderedMemberIds,
        Dictionary<string, List<string>> groups,
        Dictionary<string, CrossSection> sections,
        List<ImportWarning> warnings)
    {
        IReadOnlyList<StaadToken> tok = stmt.Tokens;
        int propIdx = -1;
        for (int i = 0; i < tok.Count; i++)
        {
            string u = tok[i].Text.ToUpperInvariant();
            if (u is "TABLE" or "PRIS" or "PRISMATIC" or "UPTABLE" or "TAPERED")
            {
                propIdx = i;
                break;
            }
        }

        if (propIdx <= 0)
        {
            warnings.Add(new ImportWarning(
                stmt.LineNumber,
                "STAAD_MALFORMED_MEMBER_PROPERTY",
                "MEMBER PROPERTY",
                "Expected '<member-list> TABLE ST <shape>' or '<member-list> PRIS ...'."));
            return;
        }

        List<string> targetMembers = StaadListExpander.ExpandSelectionList(
            tok, 0, propIdx, orderedMemberIds, groups, "member", stmt.LineNumber, "MEMBER PROPERTY", warnings);
        if (targetMembers.Count == 0)
        {
            return;
        }

        string propKeyword = tok[propIdx].Text.ToUpperInvariant();
        CrossSection? resolvedSection = null;

        if (propKeyword == "TABLE")
        {
            resolvedSection = ResolveTableSection(tok, propIdx, options, sections, stmt.LineNumber, warnings);
        }
        else if (propKeyword is "PRIS" or "PRISMATIC")
        {
            resolvedSection = ResolvePrismaticSection(
                tok, propIdx, structureType, units, sections, stmt.LineNumber, warnings);
        }
        else
        {
            warnings.Add(new ImportWarning(
                stmt.LineNumber,
                "STAAD_UNSUPPORTED_SECTION_TYPE",
                "MEMBER PROPERTY",
                $"Section property keyword '{tok[propIdx].Text}' is not supported; assign TABLE ST or PRIS."));
            return;
        }

        if (resolvedSection is null)
        {
            return;
        }

        foreach (string mId in targetMembers)
        {
            members[mId].CrossSectionId = resolvedSection.Id;
        }
    }

    private static CrossSection? ResolveTableSection(
        IReadOnlyList<StaadToken> tok,
        int propIdx,
        StaadImportOptions options,
        Dictionary<string, CrossSection> sections,
        int lineNumber,
        List<ImportWarning> warnings)
    {
        if (propIdx + 1 >= tok.Count)
        {
            warnings.Add(new ImportWarning(
                lineNumber,
                "STAAD_MISSING_TABLE_SHAPE",
                "MEMBER PROPERTY",
                "TABLE directive missing section type and shape name."));
            return null;
        }

        int shapeStart = propIdx + 1;
        string tableType = tok[shapeStart].Text.ToUpperInvariant();
        if (tableType is "ST" or "T" or "D" or "LD" or "SD" or "TC" or "CM" or "RA" or "FR")
        {
            if (tableType != "ST")
            {
                warnings.Add(new ImportWarning(
                    lineNumber,
                    "STAAD_TABLE_MODIFIER_APPROXIMATED",
                    "MEMBER PROPERTY",
                    $"STAAD 'TABLE {tableType}' compound/tee modifier was looked up as single catalog shape; verify section properties."));
            }

            shapeStart++;
        }

        if (shapeStart >= tok.Count)
        {
            warnings.Add(new ImportWarning(
                lineNumber,
                "STAAD_MISSING_TABLE_SHAPE",
                "MEMBER PROPERTY",
                "TABLE directive missing shape designation."));
            return null;
        }

        // Collect shape designation tokens until optional modifiers (SP, WP, TH, AX, IX, IY, IZ)
        var shapeTokens = new List<string>();
        for (int i = shapeStart; i < tok.Count; i++)
        {
            string u = tok[i].Text.ToUpperInvariant();
            if (u is "SP" or "WP" or "TH" or "DT" or "DB" or "AX" or "IX" or "IY" or "IZ" or "AY" or "AZ" or "YD" or "ZD")
            {
                break;
            }

            shapeTokens.Add(tok[i].Text);
        }

        string rawLabel = string.Join(' ', shapeTokens);
        string firstToken = shapeTokens[0];

        if (sections.TryGetValue(rawLabel, out CrossSection? existing))
        {
            return existing;
        }

        if (options.UseEmbeddedCatalogFallback)
        {
            if (ShapeCatalogService.Default.TryGetShape(rawLabel, out CatalogShapeEntry? entry) && entry is not null)
            {
                if (!sections.TryGetValue(entry.Name, out CrossSection? cached))
                {
                    cached = entry.ToCrossSection(entry.Name);
                    sections[cached.Id] = cached;
                }

                return cached;
            }

            if (!string.Equals(rawLabel, firstToken, StringComparison.Ordinal) &&
                ShapeCatalogService.Default.TryGetShape(firstToken, out CatalogShapeEntry? firstEntry) && firstEntry is not null)
            {
                if (!sections.TryGetValue(firstEntry.Name, out CrossSection? cached))
                {
                    cached = firstEntry.ToCrossSection(firstEntry.Name);
                    sections[cached.Id] = cached;
                }

                return cached;
            }

            if (ShapeCatalogService.Default.TryFindShapeFuzzy(rawLabel, out ShapeMatchResult? fuzzy, minSimilarity: 0.78) && fuzzy is not null)
            {
                warnings.Add(new ImportWarning(
                    lineNumber,
                    "STAAD_FUZZY_SHAPE_MATCH",
                    "MEMBER PROPERTY",
                    $"STAAD shape '{rawLabel}' was fuzzy-matched to embedded catalog shape '{fuzzy.Shape.Name}' ({fuzzy.Similarity:P0})."));
                if (!sections.TryGetValue(fuzzy.Shape.Name, out CrossSection? cached))
                {
                    cached = fuzzy.Shape.ToCrossSection(fuzzy.Shape.Name);
                    sections[cached.Id] = cached;
                }

                return cached;
            }
        }

        warnings.Add(new ImportWarning(
            lineNumber,
            "STAAD_UNKNOWN_SHAPE",
            "MEMBER PROPERTY",
            $"Shape '{rawLabel}' was not found in the embedded catalogs; using a default 12x12 steel placeholder."));
        string fallbackId = rawLabel.Replace(' ', '_');
        if (!sections.TryGetValue(fallbackId, out CrossSection? fallback))
        {
            fallback = CrossSection.CreateRectangular(fallbackId, fallbackId, Length.FromInches(12.0), Length.FromInches(12.0));
            sections[fallbackId] = fallback;
        }

        return fallback;
    }

    private static CrossSection? ResolvePrismaticSection(
        IReadOnlyList<StaadToken> tok,
        int propIdx,
        StaadStructureType structureType,
        StaadUnitContext units,
        Dictionary<string, CrossSection> sections,
        int lineNumber,
        List<ImportWarning> warnings)
    {
        double? ax = null, ay = null, az = null, ix = null, iy = null, iz = null, yd = null, zd = null;

        for (int i = propIdx + 1; i + 1 < tok.Count; i += 2)
        {
            string key = tok[i].Text.ToUpperInvariant();
            if (!StaadListExpander.TryParseDouble(tok[i + 1].Text, out double val))
            {
                warnings.Add(new ImportWarning(
                    lineNumber,
                    "STAAD_MALFORMED_PRIS_VALUE",
                    "MEMBER PROPERTY",
                    $"Invalid numeric value '{tok[i + 1].Text}' for PRIS parameter '{key}'."));
                continue;
            }

            switch (key)
            {
                case "AX": ax = val * units.AreaToSquareMeters; break;
                case "AY": ay = val * units.AreaToSquareMeters; break;
                case "AZ": az = val * units.AreaToSquareMeters; break;
                case "IX": ix = val * units.InertiaToMetersToFourth; break;
                case "IY": iy = val * units.InertiaToMetersToFourth; break;
                case "IZ": iz = val * units.InertiaToMetersToFourth; break;
                case "YD": yd = val * units.LengthToMeters; break;
                case "ZD": zd = val * units.LengthToMeters; break;
                case "YB" or "ZB":
                    // T-beam / tapered parameters ignored for 1D uniform prismatics
                    break;
                default:
                    warnings.Add(new ImportWarning(
                        lineNumber,
                        "STAAD_UNKNOWN_PRIS_PARAM",
                        "MEMBER PROPERTY",
                        $"Unrecognized PRIS parameter '{tok[i].Text}' was ignored."));
                    break;
            }
        }

        // Parametric rectangular section (PRIS YD <depth> ZD <width>)
        if (yd is > 0.0 && zd is > 0.0 && ax is null && iz is null && iy is null)
        {
            string rectName = string.Create(CultureInfo.InvariantCulture, $"PRIS_{yd.Value:G6}x{zd.Value:G6}");
            if (!sections.TryGetValue(rectName, out CrossSection? rect))
            {
                rect = CrossSection.CreateRectangular(
                    $"PRIS_{sections.Count + 1}",
                    rectName,
                    Length.FromMeters(zd.Value),
                    Length.FromMeters(yd.Value));
                sections[rect.Id] = rect;
            }

            return rect;
        }

        // Parametric circular section (PRIS YD <diameter>)
        if (yd is > 0.0 && zd is null && ax is null && iz is null && iy is null)
        {
            double d = yd.Value;
            double r = d * 0.5;
            double area = Math.PI * r * r;
            double inertia = Math.PI * Math.Pow(r, 4) * 0.25;
            double j = 2.0 * inertia;
            double s = inertia / r;
            double z = 4.0 * Math.Pow(r, 3) / 3.0;
            string circId = $"PRIS_{sections.Count + 1}";
            var circ = new CrossSection(
                circId,
                string.Create(CultureInfo.InvariantCulture, $"PRIS_D{d:G6}"),
                CrossSectionShapeType.General,
                Area.FromSquareMeters(area),
                Inertia.FromMetersToFourth(inertia),
                Inertia.FromMetersToFourth(inertia),
                Inertia.FromMetersToFourth(j),
                Area.FromSquareMeters(0.9 * area),
                Area.FromSquareMeters(0.9 * area),
                SectionModulus.FromCubicMeters(s),
                SectionModulus.FromCubicMeters(s),
                SectionModulus.FromCubicMeters(z),
                SectionModulus.FromCubicMeters(z))
            {
                Dimensions = new CrossSectionDimensions(Width: Length.FromMeters(d), Depth: Length.FromMeters(d)),
            };
            sections[circId] = circ;
            return circ;
        }

        double effArea = ax is > 0.0 ? ax.Value : 0.01;
        if (ax is not > 0.0)
        {
            warnings.Add(new ImportWarning(
                lineNumber,
                "STAAD_MISSING_PRIS_AREA",
                "MEMBER PROPERTY",
                "PRIS section omitted positive AX; defaulted area to 0.01 m²."));
        }

        double effIz = iz is > 0.0 ? iz.Value : (iy is > 0.0 ? iy.Value : 1e-4);
        double effIy = iy is > 0.0 ? iy.Value : effIz;
        if (iy is not > 0.0 && structureType == StaadStructureType.Space)
        {
            warnings.Add(new ImportWarning(
                lineNumber,
                "STAAD_PRIS_IY_DEFAULTED",
                "MEMBER PROPERTY",
                "PRIS section omitted IY in 3D STAAD SPACE; defaulted IY = IZ."));
        }

        double effIx = ix is >= 0.0 ? ix.Value : Math.Max(1e-8, 0.01 * Math.Min(effIy, effIz));
        double effAvy = ay is >= 0.0 ? ay.Value : effArea;
        double effAvz = az is >= 0.0 ? az.Value : effArea;
        SectionModulus sz = yd is > 0.0 ? SectionModulus.FromCubicMeters(2.0 * effIz / yd.Value) : SectionModulus.Zero;
        SectionModulus sy = zd is > 0.0 ? SectionModulus.FromCubicMeters(2.0 * effIy / zd.Value) : SectionModulus.Zero;

        // Reuse identical PRIS section if already defined
        foreach (CrossSection existing in sections.Values)
        {
            if (existing.ShapeType == CrossSectionShapeType.General &&
                Math.Abs(existing.Area.SquareMeters - effArea) <= 1e-12 * effArea &&
                Math.Abs(existing.InertiaY.MetersToFourth - effIy) <= 1e-12 * effIy &&
                Math.Abs(existing.InertiaZ.MetersToFourth - effIz) <= 1e-12 * effIz &&
                Math.Abs(existing.TorsionalConstant.MetersToFourth - effIx) <= 1e-12 * Math.Max(1e-12, effIx) &&
                Math.Abs(existing.ShearAreaY.SquareMeters - effAvy) <= 1e-12 * Math.Max(1e-12, effAvy) &&
                Math.Abs(existing.ShearAreaZ.SquareMeters - effAvz) <= 1e-12 * Math.Max(1e-12, effAvz))
            {
                return existing;
            }
        }

        string secId = $"PRIS_{sections.Count + 1}";
        CrossSectionDimensions? dims = yd.HasValue || zd.HasValue
            ? new CrossSectionDimensions(
                Width: zd.HasValue ? Length.FromMeters(zd.Value) : null,
                Depth: yd.HasValue ? Length.FromMeters(yd.Value) : null)
            : null;

        var created = new CrossSection(
            secId,
            secId,
            CrossSectionShapeType.General,
            Area.FromSquareMeters(effArea),
            Inertia.FromMetersToFourth(effIy),
            Inertia.FromMetersToFourth(effIz),
            Inertia.FromMetersToFourth(effIx),
            Area.FromSquareMeters(effAvy),
            Area.FromSquareMeters(effAvz),
            sy,
            sz)
        {
            Dimensions = dims,
        };

        sections[secId] = created;
        return created;
    }

    private static void ParseDefineMaterialLine(
        IReadOnlyList<StaadToken> tok,
        StaadUnitContext units,
        Dictionary<string, MaterialTemplate> definedMaterials,
        ref string? activeMatId)
    {
        string k = tok[0].Text.ToUpperInvariant();
        if (k is "ISOTROPIC" or "ORTHOTROPIC")
        {
            if (tok.Count >= 2)
            {
                activeMatId = tok[1].Text;
                if (!definedMaterials.ContainsKey(activeMatId))
                {
                    definedMaterials[activeMatId] = new MaterialTemplate { Id = activeMatId };
                }
            }

            return;
        }

        if (activeMatId is null || !definedMaterials.TryGetValue(activeMatId, out MaterialTemplate? mat))
        {
            return;
        }

        if (tok.Count < 2)
        {
            return;
        }

        switch (k)
        {
            case "E" when StaadListExpander.TryParseDouble(tok[1].Text, out double eVal) && eVal > 0:
                mat.ElasticModulusPa = eVal * units.StressToPascals;
                break;
            case "G" when StaadListExpander.TryParseDouble(tok[1].Text, out double gVal) && gVal > 0:
                mat.ShearModulusPa = gVal * units.StressToPascals;
                break;
            case "POISSON" or "POIS" when StaadListExpander.TryParseDouble(tok[1].Text, out double nu):
                mat.PoissonsRatio = nu;
                break;
            case "DENSITY" when StaadListExpander.TryParseDouble(tok[1].Text, out double rho) && rho >= 0:
                mat.DensityKgPerM3 = (rho * units.UnitWeightToNewtonsPerCubicMeter) / StandardGravity;
                break;
            case "ALPHA" when StaadListExpander.TryParseDouble(tok[1].Text, out double alpha) && alpha >= 0:
                mat.ThermalAlphaPerK = alpha * units.ThermalAlphaToPerKelvin;
                break;
            case "TYPE":
                mat.Category = tok[1].Text.ToUpperInvariant() switch
                {
                    "CONCRETE" => MaterialCategory.Concrete,
                    "ALUMINUM" => MaterialCategory.Aluminum,
                    "TIMBER" or "WOOD" => MaterialCategory.Wood,
                    _ => MaterialCategory.Steel,
                };
                break;
        }
    }

    private static void ParseConstantsStatement(
        StaadStatement stmt,
        StaadUnitContext units,
        StaadImportOptions options,
        Dictionary<string, MemberSpec> members,
        List<string> orderedMemberIds,
        Dictionary<string, List<string>> groups,
        Dictionary<string, MaterialTemplate> definedMaterials,
        List<ImportWarning> warnings)
    {
        IReadOnlyList<StaadToken> tok = stmt.Tokens;
        int i = 0;
        while (i < tok.Count)
        {
            string key = tok[i].Text.ToUpperInvariant();
            if (key == "BETA" && i + 1 < tok.Count && tok[i + 1].Text.Equals("ANGLE", StringComparison.OrdinalIgnoreCase))
            {
                i++;
            }

            if (key is not ("E" or "G" or "POISSON" or "POIS" or "DENSITY" or "ALPHA" or "BETA" or "MATERIAL"))
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_UNKNOWN_CONSTANT",
                    "CONSTANTS",
                    $"Unrecognized CONSTANTS keyword '{tok[i].Text}' was skipped."));
                return;
            }

            if (i + 1 >= tok.Count)
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_MALFORMED_CONSTANT",
                    "CONSTANTS",
                    $"CONSTANTS keyword '{tok[i].Text}' missing value."));
                return;
            }

            string rawValue = tok[i + 1].Text;
            int listStart = i + 2;
            int listEnd = tok.Count;
            for (int j = listStart; j < tok.Count; j++)
            {
                string u = tok[j].Text.ToUpperInvariant();
                if (u is "E" or "G" or "POISSON" or "POIS" or "DENSITY" or "ALPHA" or "BETA" or "MATERIAL")
                {
                    listEnd = j;
                    break;
                }
            }

            List<string> targetMembers = listStart < listEnd
                ? StaadListExpander.ExpandSelectionList(
                    tok, listStart, listEnd, orderedMemberIds, groups, "member", stmt.LineNumber, "CONSTANTS", warnings)
                : [.. orderedMemberIds];

            if (key == "MATERIAL")
            {
                foreach (string mId in targetMembers)
                {
                    MemberSpec m = members[mId];
                    m.NamedMaterialId = rawValue;
                    if (definedMaterials.TryGetValue(rawValue, out MaterialTemplate? tmpl))
                    {
                        m.ElasticModulusPa ??= tmpl.ElasticModulusPa;
                        m.ShearModulusPa ??= tmpl.ShearModulusPa;
                        m.PoissonsRatio ??= tmpl.PoissonsRatio;
                        m.DensityKgPerM3 ??= tmpl.DensityKgPerM3;
                        m.ThermalAlphaPerK ??= tmpl.ThermalAlphaPerK;
                    }
                    else if (options.UseEmbeddedCatalogFallback &&
                             ShapeCatalogService.Default.TryGetMaterial(rawValue, out CatalogMaterialEntry? catMat) &&
                             catMat is not null)
                    {
                        m.ElasticModulusPa ??= catMat.ElasticModulusPa;
                        m.ShearModulusPa ??= catMat.ShearModulusPa;
                        m.PoissonsRatio ??= catMat.PoissonsRatio;
                        m.DensityKgPerM3 ??= catMat.DensityKgPerM3;
                        m.ThermalAlphaPerK ??= catMat.ThermalExpansionPerK;
                    }
                }

                i = listEnd;
                continue;
            }

            if (!StaadListExpander.TryParseDouble(rawValue, out double numVal))
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_MALFORMED_CONSTANT",
                    "CONSTANTS",
                    $"Invalid numeric value '{rawValue}' for CONSTANTS '{key}'."));
                i = listEnd;
                continue;
            }

            foreach (string mId in targetMembers)
            {
                MemberSpec m = members[mId];
                switch (key)
                {
                    case "E":
                        if (numVal <= 0.0)
                        {
                            warnings.Add(new ImportWarning(stmt.LineNumber, "STAAD_NONPOSITIVE_E", "CONSTANTS", "Elastic modulus E must be positive."));
                        }
                        else
                        {
                            m.ElasticModulusPa = numVal * units.StressToPascals;
                        }

                        break;
                    case "G":
                        if (numVal > 0.0)
                        {
                            m.ShearModulusPa = numVal * units.StressToPascals;
                        }

                        break;
                    case "POISSON" or "POIS":
                        if (numVal > -1.0 && numVal < 0.5)
                        {
                            m.PoissonsRatio = numVal;
                        }
                        else
                        {
                            warnings.Add(new ImportWarning(stmt.LineNumber, "STAAD_INVALID_POISSON", "CONSTANTS", $"Poisson's ratio {numVal} is outside (-1, 0.5) and was ignored."));
                        }

                        break;
                    case "DENSITY":
                        if (numVal >= 0.0)
                        {
                            m.DensityKgPerM3 = (numVal * units.UnitWeightToNewtonsPerCubicMeter) / StandardGravity;
                        }

                        break;
                    case "ALPHA":
                        if (numVal >= 0.0)
                        {
                            m.ThermalAlphaPerK = numVal * units.ThermalAlphaToPerKelvin;
                        }

                        break;
                    case "BETA":
                        m.RollAngleDegrees = numVal;
                        break;
                }
            }

            i = listEnd;
        }
    }

    private static void ParseSupportsStatement(
        StaadStatement stmt,
        StaadUnitContext units,
        Dictionary<string, StructuralNode> nodes,
        List<string> orderedNodeIds,
        Dictionary<string, List<string>> groups,
        Dictionary<string, NodalSupport> supports,
        List<ImportWarning> warnings)
    {
        IReadOnlyList<StaadToken> tok = stmt.Tokens;
        int kwIdx = -1;
        for (int i = 0; i < tok.Count; i++)
        {
            string u = tok[i].Text.ToUpperInvariant();
            if (u is "FIXED" or "PINNED" or "ENFORCED")
            {
                kwIdx = i;
                break;
            }
        }

        if (kwIdx <= 0)
        {
            warnings.Add(new ImportWarning(
                stmt.LineNumber,
                "STAAD_MALFORMED_SUPPORT",
                "SUPPORTS",
                "Expected '<node-list> FIXED|PINNED|FIXED BUT ...' in SUPPORTS."));
            return;
        }

        List<string> targetNodes = StaadListExpander.ExpandSelectionList(
            tok, 0, kwIdx, orderedNodeIds, groups, "joint", stmt.LineNumber, "SUPPORTS", warnings);
        if (targetNodes.Count == 0)
        {
            return;
        }

        string kind = tok[kwIdx].Text.ToUpperInvariant();
        bool dx = true, dy = true, dz = true, rx = true, ry = true, rz = true;
        double kx = 0.0, ky = 0.0, kz = 0.0, krx = 0.0, kry = 0.0, krz = 0.0;

        if (kind == "PINNED")
        {
            rx = false;
            ry = false;
            rz = false;
        }
        else if (kwIdx + 1 < tok.Count && tok[kwIdx + 1].Text.Equals("BUT", StringComparison.OrdinalIgnoreCase))
        {
            for (int i = kwIdx + 2; i < tok.Count; i++)
            {
                string opt = tok[i].Text.ToUpperInvariant();
                switch (opt)
                {
                    case "FX": dx = false; break;
                    case "FY": dy = false; break;
                    case "FZ": dz = false; break;
                    case "MX": rx = false; break;
                    case "MY": ry = false; break;
                    case "MZ": rz = false; break;
                    case "KFX" when i + 1 < tok.Count && StaadListExpander.TryParseDouble(tok[++i].Text, out double vkx):
                        dx = false;
                        kx = Math.Max(0.0, vkx * units.DistributedLoadToNewtonsPerMeter);
                        break;
                    case "KFY" when i + 1 < tok.Count && StaadListExpander.TryParseDouble(tok[++i].Text, out double vky):
                        dy = false;
                        ky = Math.Max(0.0, vky * units.DistributedLoadToNewtonsPerMeter);
                        break;
                    case "KFZ" when i + 1 < tok.Count && StaadListExpander.TryParseDouble(tok[++i].Text, out double vkz):
                        dz = false;
                        kz = Math.Max(0.0, vkz * units.DistributedLoadToNewtonsPerMeter);
                        break;
                    case "KMX" when i + 1 < tok.Count && StaadListExpander.TryParseDouble(tok[++i].Text, out double vkrx):
                        rx = false;
                        krx = Math.Max(0.0, vkrx * units.MomentToNewtonMeters);
                        break;
                    case "KMY" when i + 1 < tok.Count && StaadListExpander.TryParseDouble(tok[++i].Text, out double vkry):
                        ry = false;
                        kry = Math.Max(0.0, vkry * units.MomentToNewtonMeters);
                        break;
                    case "KMZ" when i + 1 < tok.Count && StaadListExpander.TryParseDouble(tok[++i].Text, out double vkrz):
                        rz = false;
                        krz = Math.Max(0.0, vkrz * units.MomentToNewtonMeters);
                        break;
                    default:
                        warnings.Add(new ImportWarning(
                            stmt.LineNumber,
                            "STAAD_UNKNOWN_SUPPORT_OPTION",
                            "SUPPORTS",
                            $"Unrecognized support option '{tok[i].Text}' was ignored."));
                        break;
                }
            }
        }

        foreach (string nodeId in targetNodes)
        {
            if (!nodes.ContainsKey(nodeId))
            {
                continue;
            }

            string supId = $"SUP_{nodeId}";
            var sup = new NodalSupport(supId, nodeId, dx, dy, dz, rx, ry, rz, kx, ky, kz, krx, kry, krz);
            if (sup.HasAnyRestraintOrSpring)
            {
                supports[supId] = sup;
            }
        }
    }

    private static void ParseMemberReleaseStatement(
        StaadStatement stmt,
        Dictionary<string, MemberSpec> members,
        List<string> orderedMemberIds,
        Dictionary<string, List<string>> groups,
        List<ImportWarning> warnings)
    {
        IReadOnlyList<StaadToken> tok = stmt.Tokens;
        int endListIdx = -1;
        for (int i = 0; i < tok.Count; i++)
        {
            string u = tok[i].Text.ToUpperInvariant();
            if (u is "START" or "END")
            {
                endListIdx = i;
                break;
            }
        }

        if (endListIdx <= 0)
        {
            warnings.Add(new ImportWarning(
                stmt.LineNumber,
                "STAAD_MALFORMED_RELEASE",
                "MEMBER RELEASE",
                "Expected '<member-list> START|END <FX|FY|FZ|MX|MY|MZ>' in MEMBER RELEASE."));
            return;
        }

        List<string> targetMembers = StaadListExpander.ExpandSelectionList(
            tok, 0, endListIdx, orderedMemberIds, groups, "member", stmt.LineNumber, "MEMBER RELEASE", warnings);
        if (targetMembers.Count == 0)
        {
            return;
        }

        bool isStart = true;
        bool hasStart = false, hasEnd = false;
        bool sFx = false, sFy = false, sFz = false, sMx = false, sMy = false, sMz = false;
        bool eFx = false, eFy = false, eFz = false, eMx = false, eMy = false, eMz = false;

        for (int i = endListIdx; i < tok.Count; i++)
        {
            string u = tok[i].Text.ToUpperInvariant();
            if (u == "START")
            {
                isStart = true;
                hasStart = true;
                continue;
            }

            if (u == "END")
            {
                isStart = false;
                hasEnd = true;
                continue;
            }

            switch (u)
            {
                case "FX":
                    if (isStart) sFx = true; else eFx = true;
                    break;
                case "FY":
                    if (isStart) sFy = true; else eFy = true;
                    break;
                case "FZ":
                    if (isStart) sFz = true; else eFz = true;
                    break;
                case "MX":
                    if (isStart) sMx = true; else eMx = true;
                    break;
                case "MY":
                    if (isStart) sMy = true; else eMy = true;
                    break;
                case "MZ":
                    if (isStart) sMz = true; else eMz = true;
                    break;
                case "MP" or "MPX" or "MPY" or "MPZ":
                    warnings.Add(new ImportWarning(
                        stmt.LineNumber,
                        "STAAD_PARTIAL_RELEASE_UNSUPPORTED",
                        "MEMBER RELEASE",
                        $"Partial moment release '{u}' is not directly supported and was skipped."));
                    if (i + 1 < tok.Count && StaadListExpander.TryParseDouble(tok[i + 1].Text, out _))
                    {
                        i++;
                    }

                    break;
                default:
                    warnings.Add(new ImportWarning(
                        stmt.LineNumber,
                        "STAAD_UNKNOWN_RELEASE_DOF",
                        "MEMBER RELEASE",
                        $"Unrecognized release token '{tok[i].Text}' was ignored."));
                    break;
            }
        }

        foreach (string mId in targetMembers)
        {
            MemberSpec m = members[mId];
            if (hasStart)
            {
                EndReleases prev = m.StartReleases;
                m.StartReleases = new EndReleases(
                    prev.ReleaseFx || sFx,
                    prev.ReleaseFy || sFy,
                    prev.ReleaseFz || sFz,
                    prev.ReleaseMx || sMx,
                    prev.ReleaseMy || sMy,
                    prev.ReleaseMz || sMz);
            }

            if (hasEnd)
            {
                EndReleases prev = m.EndReleases;
                m.EndReleases = new EndReleases(
                    prev.ReleaseFx || eFx,
                    prev.ReleaseFy || eFy,
                    prev.ReleaseFz || eFz,
                    prev.ReleaseMx || eMx,
                    prev.ReleaseMy || eMy,
                    prev.ReleaseMz || eMz);
            }
        }
    }

    private static void ApplyTensionCompression(
        StaadStatement stmt,
        TensionCompressionFlag flag,
        string sectionName,
        Dictionary<string, MemberSpec> members,
        List<string> orderedMemberIds,
        Dictionary<string, List<string>> groups,
        List<ImportWarning> warnings)
    {
        List<string> targetMembers = StaadListExpander.ExpandSelectionList(
            stmt.Tokens, 0, stmt.Tokens.Count, orderedMemberIds, groups, "member", stmt.LineNumber, sectionName, warnings);
        foreach (string mId in targetMembers)
        {
            members[mId].TensionCompressionFlag = flag;
        }
    }

    private static void ApplyMemberTruss(
        StaadStatement stmt,
        Dictionary<string, MemberSpec> members,
        List<string> orderedMemberIds,
        Dictionary<string, List<string>> groups,
        List<ImportWarning> warnings)
    {
        List<string> targetMembers = StaadListExpander.ExpandSelectionList(
            stmt.Tokens, 0, stmt.Tokens.Count, orderedMemberIds, groups, "member", stmt.LineNumber, "MEMBER TRUSS", warnings);
        foreach (string mId in targetMembers)
        {
            members[mId].MemberType = FrameMemberType.Truss;
        }
    }

    private static void ParseJointLoadStatement(
        StaadStatement stmt,
        string loadCaseId,
        StaadUnitContext units,
        Dictionary<string, StructuralNode> nodes,
        List<string> orderedNodeIds,
        Dictionary<string, List<string>> groups,
        Dictionary<(string CaseId, string NodeId), NodalLoadAccumulator> accumulators,
        List<ImportWarning> warnings)
    {
        IReadOnlyList<StaadToken> tok = stmt.Tokens;
        int dofIdx = -1;
        for (int i = 0; i < tok.Count; i++)
        {
            if (tok[i].Text.ToUpperInvariant() is "FX" or "FY" or "FZ" or "MX" or "MY" or "MZ")
            {
                dofIdx = i;
                break;
            }
        }

        if (dofIdx <= 0)
        {
            warnings.Add(new ImportWarning(
                stmt.LineNumber,
                "STAAD_MALFORMED_JOINT_LOAD",
                "JOINT LOAD",
                "Expected '<node-list> FX|FY|FZ|MX|MY|MZ <value> ...' in JOINT LOAD."));
            return;
        }

        List<string> targetNodes = StaadListExpander.ExpandSelectionList(
            tok, 0, dofIdx, orderedNodeIds, groups, "joint", stmt.LineNumber, "JOINT LOAD", warnings);
        if (targetNodes.Count == 0)
        {
            return;
        }

        double fx = 0, fy = 0, fz = 0, mx = 0, my = 0, mz = 0;
        for (int i = dofIdx; i < tok.Count; i++)
        {
            string dof = tok[i].Text.ToUpperInvariant();
            if (i + 1 >= tok.Count || !StaadListExpander.TryParseDouble(tok[i + 1].Text, out double val))
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_MALFORMED_JOINT_LOAD",
                    "JOINT LOAD",
                    $"Missing or invalid numeric value after '{tok[i].Text}' in JOINT LOAD."));
                break;
            }

            i++;
            switch (dof)
            {
                case "FX": fx += val * units.ForceToNewtons; break;
                case "FY": fy += val * units.ForceToNewtons; break;
                case "FZ": fz += val * units.ForceToNewtons; break;
                case "MX": mx += val * units.MomentToNewtonMeters; break;
                case "MY": my += val * units.MomentToNewtonMeters; break;
                case "MZ": mz += val * units.MomentToNewtonMeters; break;
            }
        }

        foreach (string nodeId in targetNodes)
        {
            if (!nodes.ContainsKey(nodeId))
            {
                continue;
            }

            var key = (loadCaseId, nodeId);
            if (!accumulators.TryGetValue(key, out NodalLoadAccumulator? acc))
            {
                acc = new NodalLoadAccumulator { LoadCaseId = loadCaseId, NodeId = nodeId };
                accumulators[key] = acc;
            }

            acc.FxN += fx;
            acc.FyN += fy;
            acc.FzN += fz;
            acc.MxNm += mx;
            acc.MyNm += my;
            acc.MzNm += mz;
        }
    }

    private static void ParseMemberLoadStatement(
        StaadStatement stmt,
        string loadCaseId,
        StaadUnitContext units,
        Dictionary<string, StructuralNode> nodes,
        Dictionary<string, MemberSpec> members,
        List<string> orderedMemberIds,
        Dictionary<string, List<string>> groups,
        Dictionary<string, MemberPointLoad> pointLoads,
        Dictionary<string, MemberDistributedLoad> distLoads,
        Dictionary<string, MemberThermalLoad> thermalLoads,
        ref int pointSeq,
        ref int distSeq,
        ref int thermalSeq,
        List<ImportWarning> warnings)
    {
        IReadOnlyList<StaadToken> tok = stmt.Tokens;
        int typeIdx = -1;
        for (int i = 0; i < tok.Count; i++)
        {
            string u = tok[i].Text.ToUpperInvariant();
            if (u is "UNI" or "UMOM" or "LIN" or "TRAP" or "CON" or "CMOM" or "TEMP")
            {
                typeIdx = i;
                break;
            }
        }

        if (typeIdx <= 0)
        {
            warnings.Add(new ImportWarning(
                stmt.LineNumber,
                "STAAD_MALFORMED_MEMBER_LOAD",
                "MEMBER LOAD",
                "Expected '<member-list> UNI|LIN|TRAP|CON|CMOM <dir> <values...>' in MEMBER LOAD."));
            return;
        }

        List<string> targetMembers = StaadListExpander.ExpandSelectionList(
            tok, 0, typeIdx, orderedMemberIds, groups, "member", stmt.LineNumber, "MEMBER LOAD", warnings);
        if (targetMembers.Count == 0)
        {
            return;
        }

        string loadType = tok[typeIdx].Text.ToUpperInvariant();
        if (loadType == "TEMP")
        {
            if (typeIdx + 1 >= tok.Count || !StaadListExpander.TryParseDouble(tok[typeIdx + 1].Text, out double dt))
            {
                warnings.Add(new ImportWarning(stmt.LineNumber, "STAAD_MALFORMED_TEMP_LOAD", "MEMBER LOAD", "Expected 'TEMP <dT> [dTy [dTz]]'."));
                return;
            }

            double dtK = dt * (units.IsMetricLength ? 1.0 : 5.0 / 9.0);
            foreach (string mId in targetMembers)
            {
                string tid = $"TL_{++thermalSeq}";
                thermalLoads[tid] = new MemberThermalLoad(tid, loadCaseId, mId, dtK);
            }

            return;
        }

        if (loadType == "UMOM")
        {
            warnings.Add(new ImportWarning(
                stmt.LineNumber,
                "STAAD_UNSUPPORTED_MEMBER_LOAD_TYPE",
                "MEMBER LOAD",
                "Uniform distributed moment (UMOM) is not currently supported and was skipped."));
            return;
        }

        if (typeIdx + 2 >= tok.Count)
        {
            warnings.Add(new ImportWarning(
                stmt.LineNumber,
                "STAAD_MALFORMED_MEMBER_LOAD",
                "MEMBER LOAD",
                $"Member load '{loadType}' missing direction or magnitude."));
            return;
        }

        if (!TryParseStaadLoadDirection(tok[typeIdx + 1].Text, out LoadDirection direction, out bool isProjected))
        {
            warnings.Add(new ImportWarning(
                stmt.LineNumber,
                "STAAD_UNKNOWN_LOAD_DIRECTION",
                "MEMBER LOAD",
                $"Unrecognized member load direction '{tok[typeIdx + 1].Text}' was skipped."));
            return;
        }

        var numericParams = new List<double>();
        for (int i = typeIdx + 2; i < tok.Count; i++)
        {
            if (StaadListExpander.TryParseDouble(tok[i].Text, out double v))
            {
                numericParams.Add(v);
            }
            else
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_MALFORMED_MEMBER_LOAD",
                    "MEMBER LOAD",
                    $"Invalid numeric load parameter '{tok[i].Text}'."));
                return;
            }
        }

        foreach (string mId in targetMembers)
        {
            MemberSpec m = members[mId];
            StructuralNode nI = nodes[m.StartNodeId];
            StructuralNode nJ = nodes[m.EndNodeId];
            double dx = nJ.X.Meters - nI.X.Meters;
            double dy = nJ.Y.Meters - nI.Y.Meters;
            double dz = nJ.Z.Meters - nI.Z.Meters;
            double lenMeters = Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
            if (lenMeters <= 1e-12)
            {
                continue;
            }

            switch (loadType)
            {
                case "UNI":
                {
                    double w1NPerM = numericParams[0] * units.DistributedLoadToNewtonsPerMeter;
                    double d1M = numericParams.Count >= 2 ? numericParams[1] * units.LengthToMeters : 0.0;
                    double d2M = numericParams.Count >= 3 ? numericParams[2] * units.LengthToMeters : lenMeters;
                    if (!NormalizeLoadSpan(d1M, d2M, lenMeters, stmt.LineNumber, mId, warnings, out double relA, out double relB))
                    {
                        continue;
                    }

                    string id = $"DL_{++distSeq}";
                    distLoads[id] = new MemberDistributedLoad(
                        id, loadCaseId, mId, direction,
                        DistributedLoad.FromNewtonsPerMeter(w1NPerM),
                        DistributedLoad.FromNewtonsPerMeter(w1NPerM),
                        relA, relB, isProjected);
                    break;
                }

                case "LIN" or "TRAP":
                {
                    if (numericParams.Count < 2)
                    {
                        warnings.Add(new ImportWarning(stmt.LineNumber, "STAAD_MALFORMED_MEMBER_LOAD", "MEMBER LOAD", $"Expected '{loadType} <dir> <w1> <w2> [d1 [d2]]'."));
                        return;
                    }

                    double w1NPerM = numericParams[0] * units.DistributedLoadToNewtonsPerMeter;
                    double w2NPerM = numericParams[1] * units.DistributedLoadToNewtonsPerMeter;
                    double d1M = numericParams.Count >= 3 ? numericParams[2] * units.LengthToMeters : 0.0;
                    double d2M = numericParams.Count >= 4 ? numericParams[3] * units.LengthToMeters : lenMeters;
                    if (!NormalizeLoadSpan(d1M, d2M, lenMeters, stmt.LineNumber, mId, warnings, out double relA, out double relB))
                    {
                        continue;
                    }

                    string id = $"DL_{++distSeq}";
                    distLoads[id] = new MemberDistributedLoad(
                        id, loadCaseId, mId, direction,
                        DistributedLoad.FromNewtonsPerMeter(w1NPerM),
                        DistributedLoad.FromNewtonsPerMeter(w2NPerM),
                        relA, relB, isProjected);
                    break;
                }

                case "CON":
                {
                    double pN = numericParams[0] * units.ForceToNewtons;
                    double d1M = numericParams.Count >= 2 ? numericParams[1] * units.LengthToMeters : 0.5 * lenMeters;
                    double relPos = ClampRelativePosition(d1M / lenMeters, stmt.LineNumber, mId, warnings);
                    string id = $"PL_{++pointSeq}";
                    pointLoads[id] = new MemberPointLoad(
                        id, loadCaseId, mId, direction, Force.FromNewtons(pN), relPos);
                    break;
                }

                case "CMOM":
                {
                    double momNm = numericParams[0] * units.MomentToNewtonMeters;
                    double d1M = numericParams.Count >= 2 ? numericParams[1] * units.LengthToMeters : 0.5 * lenMeters;
                    double relPos = ClampRelativePosition(d1M / lenMeters, stmt.LineNumber, mId, warnings);
                    string id = $"PL_{++pointSeq}";
                    pointLoads[id] = new MemberPointLoad(
                        id, loadCaseId, mId, direction, Force.Zero, relPos, Moment.FromNewtonMeters(momNm));
                    break;
                }
            }
        }
    }

    private static void ParseTemperatureLoadStatement(
        StaadStatement stmt,
        string loadCaseId,
        StaadUnitContext units,
        Dictionary<string, MemberSpec> members,
        List<string> orderedMemberIds,
        Dictionary<string, List<string>> groups,
        Dictionary<string, MemberThermalLoad> thermalLoads,
        ref int thermalSeq,
        List<ImportWarning> warnings)
    {
        IReadOnlyList<StaadToken> tok = stmt.Tokens;
        int tempIdx = -1;
        for (int i = 0; i < tok.Count; i++)
        {
            if (tok[i].Text.Equals("TEMP", StringComparison.OrdinalIgnoreCase))
            {
                tempIdx = i;
                break;
            }
        }

        if (tempIdx <= 0 || tempIdx + 1 >= tok.Count ||
            !StaadListExpander.TryParseDouble(tok[tempIdx + 1].Text, out double dt))
        {
            warnings.Add(new ImportWarning(
                stmt.LineNumber,
                "STAAD_MALFORMED_TEMP_LOAD",
                "TEMPERATURE LOAD",
                "Expected '<member-list> TEMP <dT>' in TEMPERATURE LOAD."));
            return;
        }

        List<string> targetMembers = StaadListExpander.ExpandSelectionList(
            tok, 0, tempIdx, orderedMemberIds, groups, "member", stmt.LineNumber, "TEMPERATURE LOAD", warnings);

        double dtK = dt * (units.IsMetricLength ? 1.0 : 5.0 / 9.0);
        foreach (string mId in targetMembers)
        {
            if (!members.ContainsKey(mId))
            {
                continue;
            }

            string tid = $"TL_{++thermalSeq}";
            thermalLoads[tid] = new MemberThermalLoad(tid, loadCaseId, mId, dtK);
        }
    }

    private static void ParseLoadCombFactorsStatement(
        StaadStatement stmt,
        ComboBuilder combo,
        Dictionary<string, LoadCaseBuilder> loadCases,
        List<ImportWarning> warnings)
    {
        IReadOnlyList<StaadToken> tok = stmt.Tokens;
        for (int i = 0; i + 1 < tok.Count; i += 2)
        {
            string caseId = tok[i].Text;
            if (!StaadListExpander.TryParseDouble(tok[i + 1].Text, out double factor))
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_MALFORMED_COMB_FACTOR",
                    "LOAD COMB",
                    $"Invalid factor '{tok[i + 1].Text}' for load case '{caseId}' in LOAD COMB '{combo.Id}'."));
                continue;
            }

            if (!loadCases.ContainsKey(caseId))
            {
                warnings.Add(new ImportWarning(
                    stmt.LineNumber,
                    "STAAD_UNKNOWN_LOAD_CASE_REF",
                    "LOAD COMB",
                    $"LOAD COMB '{combo.Id}' references undefined load case '{caseId}'."));
                continue;
            }

            combo.Factors.Add(new LoadCaseFactor(caseId, factor));
        }
    }

    private static Dictionary<string, FrameMember> BuildMaterialsAndMembers(
        Dictionary<string, MemberSpec> memberSpecs,
        Dictionary<string, CrossSection> sections,
        Dictionary<string, MaterialTemplate> definedMaterials,
        StaadImportOptions options,
        Dictionary<string, Material> materials,
        List<ImportWarning> warnings)
    {
        var result = new Dictionary<string, FrameMember>(StringComparer.Ordinal);
        if (memberSpecs.Count == 0)
        {
            return result;
        }

        // Default steel fallback section/material if any member omitted properties or constants
        CrossSection? fallbackSection = null;
        var matKeyToId = new Dictionary<(string Name, double E, double G, double Nu, double Rho, double Alpha), string>();
        int autoMatIdx = 0;

        foreach (MemberSpec spec in memberSpecs.Values)
        {
            string secId = spec.CrossSectionId ?? string.Empty;
            if (string.IsNullOrEmpty(secId) || !sections.ContainsKey(secId))
            {
                warnings.Add(new ImportWarning(
                    spec.LineNumber,
                    "STAAD_MISSING_MEMBER_SECTION",
                    "MEMBER PROPERTY",
                    $"Member '{spec.Id}' had no MEMBER PROPERTY assigned; defaulted to W14X90/12x12 placeholder."));
                if (fallbackSection is null)
                {
                    if (options.UseEmbeddedCatalogFallback &&
                        ShapeCatalogService.Default.TryCreateCrossSection("W14X90", out CrossSection? w14, "W14X90") &&
                        w14 is not null)
                    {
                        fallbackSection = w14;
                    }
                    else
                    {
                        fallbackSection = CrossSection.CreateRectangular(
                            "DEFAULT_SEC", "DEFAULT_SEC", Length.FromInches(12.0), Length.FromInches(12.0));
                    }

                    sections[fallbackSection.Id] = fallbackSection;
                }

                secId = fallbackSection.Id;
            }

            double ePa = spec.ElasticModulusPa ?? Stress.FromKsi(29000.0).Pascals;
            if (!spec.ElasticModulusPa.HasValue)
            {
                warnings.Add(new ImportWarning(
                    spec.LineNumber,
                    "STAAD_MISSING_MEMBER_E",
                    "CONSTANTS",
                    $"Member '{spec.Id}' had no CONSTANTS E assigned; defaulted to structural steel (29,000 ksi)."));
            }

            double nu = spec.PoissonsRatio ?? 0.30;
            double gPa = spec.ShearModulusPa ?? (ePa / (2.0 * (1.0 + nu)));
            double rho = spec.DensityKgPerM3 ?? 7850.0;
            double alpha = spec.ThermalAlphaPerK ?? 1.17e-5;
            string matBaseName = spec.NamedMaterialId ?? string.Empty;

            var matKey = (
                matBaseName,
                Math.Round(ePa, 2),
                Math.Round(gPa, 2),
                Math.Round(nu, 6),
                Math.Round(rho, 4),
                Math.Round(alpha, 10));

            if (!matKeyToId.TryGetValue(matKey, out string? matId))
            {
                if (!string.IsNullOrWhiteSpace(matBaseName) && !materials.ContainsKey(matBaseName))
                {
                    matId = matBaseName;
                }
                else
                {
                    matId = $"MAT_{++autoMatIdx}";
                }

                MaterialCategory cat = MaterialCategory.Steel;
                if (!string.IsNullOrWhiteSpace(matBaseName) && definedMaterials.TryGetValue(matBaseName, out MaterialTemplate? tmpl))
                {
                    cat = tmpl.Category;
                }
                else if (ePa < 50e9)
                {
                    cat = ePa < 15e9 ? MaterialCategory.Wood : MaterialCategory.Concrete;
                }

                string displayName = string.IsNullOrWhiteSpace(matBaseName) ? matId : matBaseName;
                materials[matId] = new IsotropicMaterial(
                    matId,
                    displayName,
                    cat,
                    Stress.FromPascals(ePa),
                    nu,
                    rho,
                    alpha,
                    Stress.FromPascals(gPa));
                matKeyToId[matKey] = matId;
            }

            result[spec.Id] = new FrameMember(spec.Id, spec.StartNodeId, spec.EndNodeId, matId, secId)
            {
                RollAngle = Angle.FromDegrees(spec.RollAngleDegrees),
                MemberType = spec.MemberType,
                StartReleases = spec.StartReleases,
                EndReleases = spec.EndReleases,
                TensionCompressionFlag = spec.TensionCompressionFlag,
            };
        }

        return result;
    }

    private static (LoadCaseCategory Category, string Name) ParseLoadHeaderAttributes(IReadOnlyList<StaadToken> tok)
    {
        LoadCaseCategory category = LoadCaseCategory.Live;
        string? title = null;
        var untagged = new List<string>();

        for (int i = 2; i < tok.Count; i++)
        {
            string u = tok[i].Text.ToUpperInvariant();
            if (u == "LOADTYPE" && i + 1 < tok.Count)
            {
                string rawType = tok[i + 1].Text.ToUpperInvariant();
                if (rawType == "ROOF" && i + 2 < tok.Count && tok[i + 2].Text.Equals("LIVE", StringComparison.OrdinalIgnoreCase))
                {
                    category = LoadCaseCategory.RoofLive;
                    i += 2;
                }
                else
                {
                    category = MapStaadLoadType(rawType);
                    i++;
                }
            }
            else if (u == "TITLE" && i + 1 < tok.Count)
            {
                title = string.Join(' ', tok.Skip(i + 1).Select(t => t.Text));
                break;
            }
            else
            {
                untagged.Add(tok[i].Text);
            }
        }

        string effectiveName = !string.IsNullOrWhiteSpace(title)
            ? title
            : (untagged.Count > 0 ? string.Join(' ', untagged) : $"LOAD {tok[1].Text}");

        if (category == LoadCaseCategory.Live && untagged.Count > 0)
        {
            string u = effectiveName.ToUpperInvariant();
            if (u.Contains("DEAD")) category = LoadCaseCategory.Dead;
            else if (u.Contains("WIND")) category = LoadCaseCategory.Wind;
            else if (u.Contains("SNOW")) category = LoadCaseCategory.Snow;
            else if (u.Contains("SEIS") || u.Contains("QUAKE")) category = LoadCaseCategory.Seismic;
            else if (u.Contains("THERM") || u.Contains("TEMP")) category = LoadCaseCategory.Thermal;
        }

        return (category, effectiveName);
    }

    private static LoadCaseCategory MapStaadLoadType(string raw) => raw switch
    {
        "DEAD" => LoadCaseCategory.Dead,
        "LIVE" => LoadCaseCategory.Live,
        "ROOF" or "ROOFLIVE" => LoadCaseCategory.RoofLive,
        "SNOW" or "ICE" => LoadCaseCategory.Snow,
        "WIND" => LoadCaseCategory.Wind,
        "SEISMIC" or "QUAKE" => LoadCaseCategory.Seismic,
        "TEMPERATURE" or "THERMAL" => LoadCaseCategory.Thermal,
        _ => LoadCaseCategory.Live,
    };

    private static bool TryParseStaadLoadDirection(string token, out LoadDirection direction, out bool isProjected)
    {
        isProjected = false;
        switch (token.Trim().ToUpperInvariant())
        {
            case "GX": direction = LoadDirection.GlobalX; return true;
            case "GY": direction = LoadDirection.GlobalY; return true;
            case "GZ": direction = LoadDirection.GlobalZ; return true;
            case "PX": direction = LoadDirection.GlobalX; isProjected = true; return true;
            case "PY": direction = LoadDirection.GlobalY; isProjected = true; return true;
            case "PZ": direction = LoadDirection.GlobalZ; isProjected = true; return true;
            case "X": direction = LoadDirection.LocalX; return true;
            case "Y": direction = LoadDirection.LocalY; return true;
            case "Z": direction = LoadDirection.LocalZ; return true;
            default: direction = LoadDirection.GlobalY; return false;
        }
    }

    private static bool NormalizeLoadSpan(
        double d1M,
        double d2M,
        double lenMeters,
        int lineNumber,
        string memberId,
        List<ImportWarning> warnings,
        out double relA,
        out double relB)
    {
        double a = d1M / lenMeters;
        double b = d2M / lenMeters;
        if (a < -1e-4 || b > 1.0 + 1e-4)
        {
            warnings.Add(new ImportWarning(
                lineNumber,
                "STAAD_LOAD_SPAN_CLAMPED",
                "MEMBER LOAD",
                $"Distributed load span [{a:F3}, {b:F3}] on member '{memberId}' was clamped to [0, 1]."));
        }

        relA = Math.Clamp(a, 0.0, 1.0);
        relB = Math.Clamp(b, 0.0, 1.0);
        if (relB <= relA + 1e-9)
        {
            warnings.Add(new ImportWarning(
                lineNumber,
                "STAAD_ZERO_LENGTH_LOAD_SPAN",
                "MEMBER LOAD",
                $"Distributed load on member '{memberId}' had zero or negative span and was skipped."));
            return false;
        }

        return true;
    }

    private static double ClampRelativePosition(
        double relPos,
        int lineNumber,
        string memberId,
        List<ImportWarning> warnings)
    {
        if (relPos < -1e-4 || relPos > 1.0 + 1e-4)
        {
            warnings.Add(new ImportWarning(
                lineNumber,
                "STAAD_POINT_LOAD_CLAMPED",
                "MEMBER LOAD",
                $"Point load position {relPos:F3} on member '{memberId}' was clamped to [0, 1]."));
        }

        return Math.Clamp(relPos, 0.0, 1.0);
    }

    private static LoadCombinationType InferCombinationType(string comboName)
    {
        string u = comboName.ToUpperInvariant();
        if (u.Contains("ASD")) return LoadCombinationType.Asd;
        if (u.Contains("SERV") || u.Contains("SLS")) return LoadCombinationType.Service;
        return LoadCombinationType.Lrfd;
    }

    private static int FindMaxNumericId(IEnumerable<string> ids)
    {
        int max = 0;
        foreach (string id in ids)
        {
            if (StaadListExpander.TryParseInt(id, out int v) && v > max)
            {
                max = v;
            }
        }

        return max;
    }

    private static bool MatchesPrefix(IReadOnlyList<StaadToken> tok, string first, string second) =>
        tok.Count >= 2 &&
        tok[0].Text.Equals(first, StringComparison.OrdinalIgnoreCase) &&
        tok[1].Text.Equals(second, StringComparison.OrdinalIgnoreCase);

    private static void RecordProcessed(List<string> processed, string cmd)
    {
        if (!processed.Contains(cmd, StringComparer.OrdinalIgnoreCase))
        {
            processed.Add(cmd);
        }
    }

    private static void RecordUnrecognized(List<string> unrecognized, string cmd)
    {
        if (!unrecognized.Contains(cmd, StringComparer.OrdinalIgnoreCase))
        {
            unrecognized.Add(cmd);
        }
    }
}
