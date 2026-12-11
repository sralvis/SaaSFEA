using System.Collections.Immutable;
using System.Globalization;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;
using SaaSFEA.IO.Catalogs;
using SaaSFEA.IO.Sap2000;

namespace SaaSFEA.IO.Risa;

/// <summary>
/// Client-side parser for RISA-3D (<c>.r3d</c>) and RISA-2D (<c>.r2d</c>) ASCII files,
/// converting bracketed semicolon-delimited sections into a canonical SI <see cref="StructuralModel"/>
/// with physical-member intermediate-node auto-meshing and a diagnostic <see cref="ImportReport"/>.
/// </summary>
public static class RisaImporter
{
    private const double StandardGravity = 9.80665;

    private sealed class PhysicalMemberSpec
    {
        public required string Id { get; init; }
        public required int LineNumber { get; init; }
        public required string StartNodeId { get; init; }
        public required string EndNodeId { get; init; }
        public required string MaterialId { get; init; }
        public required string CrossSectionId { get; init; }
        public string? OrientationNodeId { get; init; }
        public Angle RollAngle { get; init; } = Angle.Zero;
        public FrameMemberType MemberType { get; init; } = FrameMemberType.Frame;
        public EndReleases StartReleases { get; init; } = EndReleases.Fixed;
        public EndReleases EndReleases { get; init; } = EndReleases.Fixed;
        public RigidOffsets RigidOffsets { get; init; } = RigidOffsets.Zero;
        public TensionCompressionFlag TensionCompressionFlag { get; init; } = TensionCompressionFlag.Both;
        public bool ShearDeformationFlag { get; init; } = true;
    }

    private sealed record MeshedSubSegment(
        string SubMemberId,
        double StartT,
        double EndT,
        double LengthMeters);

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
        public required string Name { get; init; }
        public required int FirstLine { get; init; }
        public LoadCombinationType? ExplicitType { get; set; }
        public List<LoadCaseFactor> Factors { get; } = [];
    }

    /// <summary>
    /// Parses a RISA-3D (<c>.r3d</c>) or RISA-2D (<c>.r2d</c>) ASCII string into a <see cref="RisaImportResult"/>.
    /// </summary>
    /// <param name="content">Full contents of the <c>.r3d</c> or <c>.r2d</c> ASCII file.</param>
    /// <param name="options">Optional import configuration.</param>
    public static RisaImportResult Import(string content, RisaImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        using var reader = new StringReader(content);
        return Import(reader, options);
    }

    /// <summary>
    /// Parses a RISA-3D (<c>.r3d</c>) or RISA-2D (<c>.r2d</c>) ASCII reader into a <see cref="RisaImportResult"/>.
    /// </summary>
    /// <param name="reader">Text reader positioned at the start of the RISA ASCII file.</param>
    /// <param name="options">Optional import configuration.</param>
    public static RisaImportResult Import(TextReader reader, RisaImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        options ??= RisaImportOptions.Default;

        var warnings = new List<ImportWarning>();
        RisaLexResult lex = RisaLexer.Parse(reader, warnings);

        RisaFileType fileType = ResolveFileType(lex, options);
        string sourceFormat = fileType == RisaFileType.Risa2D ? "RISA-2D (.r2d)" : "RISA-3D (.r3d)";

        var tablesProcessed = new List<string>();
        var unrecognizedTables = new List<string>();

        // Pass 1: Title & Units
        (RisaUnitContext units, string? title) = ParseMetadataAndUnits(lex.Sections, warnings, tablesProcessed);

        // Pass 2: Nodes, Materials, Section Sets, Basic Load Cases
        var nodes = new Dictionary<string, StructuralNode>(StringComparer.Ordinal);
        var materials = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        var sections = new Dictionary<string, CrossSection>(StringComparer.OrdinalIgnoreCase);
        var sectionDefaultMaterials = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var loadCases = new Dictionary<string, LoadCase>(StringComparer.OrdinalIgnoreCase);
        var blcLookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (RisaSectionBlock section in lex.Sections)
        {
            switch (section.NormalizedName)
            {
                case "NODES":
                    RecordProcessed(tablesProcessed, section.RawHeader);
                    ParseNodes(section, fileType, units, nodes, warnings);
                    break;
                case "MATERIALS":
                    RecordProcessed(tablesProcessed, section.RawHeader);
                    ParseMaterials(section, units, options, materials, warnings);
                    break;
                case "SECTION_SETS":
                    RecordProcessed(tablesProcessed, section.RawHeader);
                    ParseSectionSets(section, fileType, units, options, materials, sections, sectionDefaultMaterials, warnings);
                    break;
                case "BASIC_LOAD_CASES":
                    RecordProcessed(tablesProcessed, section.RawHeader);
                    ParseBasicLoadCases(section, fileType, loadCases, blcLookup, warnings);
                    break;
            }
        }

        // Pass 3: Boundary Conditions, Members (with Physical-Member Auto-Meshing), and Plates
        var supports = new Dictionary<string, NodalSupport>(StringComparer.Ordinal);
        var physicalMembers = new Dictionary<string, PhysicalMemberSpec>(StringComparer.Ordinal);
        int areaElementsSkipped = 0;

        foreach (RisaSectionBlock section in lex.Sections)
        {
            switch (section.NormalizedName)
            {
                case "BOUNDARY_CONDITIONS":
                    RecordProcessed(tablesProcessed, section.RawHeader);
                    ParseBoundaryConditions(section, fileType, units, nodes, supports, warnings);
                    break;
                case "MEMBERS":
                    RecordProcessed(tablesProcessed, section.RawHeader);
                    ParseMembers(section, fileType, units, options, nodes, materials, sections, sectionDefaultMaterials, physicalMembers, warnings);
                    break;
                case "PLATES":
                    RecordProcessed(tablesProcessed, section.RawHeader);
                    areaElementsSkipped += ParsePlatesWarnings(section, nodes, warnings);
                    break;
            }
        }

        (Dictionary<string, FrameMember> members,
         Dictionary<string, List<MeshedSubSegment>> memberMeshMap,
         Dictionary<string, IReadOnlyList<string>> publicMeshMap) = BuildAndAutoMeshMembers(
            physicalMembers, nodes, options);

        // Pass 4: Loads & Combinations, plus unrecognized section diagnostics
        var nodalLoadAccumulators = new Dictionary<(string CaseId, string NodeId), NodalLoadAccumulator>();
        var memberPointLoads = new Dictionary<string, MemberPointLoad>(StringComparer.Ordinal);
        var memberDistLoads = new Dictionary<string, MemberDistributedLoad>(StringComparer.Ordinal);
        var loadCombinations = new Dictionary<string, LoadCombination>(StringComparer.Ordinal);

        foreach (RisaSectionBlock section in lex.Sections)
        {
            switch (section.NormalizedName)
            {
                case "JOINT_LOADS":
                    RecordProcessed(tablesProcessed, section.RawHeader);
                    ParseJointLoads(section, fileType, units, nodes, loadCases, blcLookup, nodalLoadAccumulators, warnings);
                    break;
                case "POINT_LOADS":
                    RecordProcessed(tablesProcessed, section.RawHeader);
                    ParsePointLoads(section, units, physicalMembers, memberMeshMap, loadCases, blcLookup, memberPointLoads, warnings);
                    break;
                case "DISTRIBUTED_LOADS":
                    RecordProcessed(tablesProcessed, section.RawHeader);
                    ParseDistributedLoads(section, units, physicalMembers, memberMeshMap, loadCases, blcLookup, memberDistLoads, warnings);
                    break;
                case "LOAD_COMBINATIONS":
                    RecordProcessed(tablesProcessed, section.RawHeader);
                    ParseLoadCombinations(section, loadCases, blcLookup, loadCombinations, warnings);
                    break;
                default:
                    if (!IsKnownSection(section.NormalizedName) &&
                        !unrecognizedTables.Contains(section.RawHeader, StringComparer.OrdinalIgnoreCase))
                    {
                        unrecognizedTables.Add(section.RawHeader);
                        warnings.Add(new ImportWarning(
                            section.HeaderLineNumber,
                            "RISA_UNSUPPORTED_SECTION",
                            section.RawHeader,
                            $"Section '{section.RawHeader}' is not supported by the RISA importer and was ignored ({section.Records.Count} record(s))."));
                    }

                    break;
            }
        }

        var nodalLoads = new Dictionary<string, NodalLoad>(StringComparer.Ordinal);
        foreach (((string caseId, string nodeId), NodalLoadAccumulator acc) in nodalLoadAccumulators)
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

        string defaultTitle = fileType == RisaFileType.Risa2D ? "Imported RISA-2D Model" : "Imported RISA-3D Model";
        StructuralModel model = new()
        {
            Metadata = new StructuralModelMetadata
            {
                Title = string.IsNullOrWhiteSpace(title)
                    ? (options.DefaultTitle ?? defaultTitle)
                    : title,
                DisplayUnitPreset = units.ClosestPreset,
            },
            Nodes = nodes.Values.ToImmutableDictionary(n => n.Id, StringComparer.Ordinal),
            Materials = materials.Values.ToImmutableDictionary(m => m.Id, StringComparer.Ordinal),
            CrossSections = sections.Values.ToImmutableDictionary(s => s.Id, StringComparer.Ordinal),
            Members = members.ToImmutableDictionary(StringComparer.Ordinal),
            Supports = supports.ToImmutableDictionary(StringComparer.Ordinal),
            LoadCases = loadCases.Values.ToImmutableDictionary(c => c.Id, StringComparer.Ordinal),
            NodalLoads = nodalLoads.ToImmutableDictionary(StringComparer.Ordinal),
            MemberPointLoads = memberPointLoads.ToImmutableDictionary(StringComparer.Ordinal),
            MemberDistributedLoads = memberDistLoads.ToImmutableDictionary(StringComparer.Ordinal),
            LoadCombinations = loadCombinations.ToImmutableDictionary(StringComparer.Ordinal),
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
            SourceFormat = sourceFormat,
            DetectedUnits = units.UnitsLabel,
            MappedUnitPreset = units.ClosestPreset,
            EntityCounts = counts,
            TablesProcessed = tablesProcessed,
            UnrecognizedTables = unrecognizedTables,
            Warnings = warnings,
        };

        return new RisaImportResult(model, report)
        {
            PhysicalMemberMeshMap = publicMeshMap,
        };
    }

    private static RisaFileType ResolveFileType(RisaLexResult lex, RisaImportOptions options)
    {
        if (options.FileType != RisaFileType.Auto)
        {
            return options.FileType;
        }

        if (lex.DetectedFileType != RisaFileType.Auto)
        {
            return lex.DetectedFileType;
        }

        RisaSectionBlock? nodesSection = lex.Sections.FirstOrDefault(s => s.NormalizedName == "NODES");
        if (nodesSection is not null && nodesSection.Records.Count > 0)
        {
            bool allTwoDimensional = nodesSection.Records.All(r =>
                r.Fields.Count == 3 ||
                (r.Fields.Count >= 3 && (r.Fields.Count < 4 || !TryParseDouble(r.Fields[3], out _))));
            if (allTwoDimensional)
            {
                return RisaFileType.Risa2D;
            }
        }

        return RisaFileType.Risa3D;
    }

    private static (RisaUnitContext Units, string? Title) ParseMetadataAndUnits(
        List<RisaSectionBlock> sections,
        List<ImportWarning> warnings,
        List<string> tablesProcessed)
    {
        RisaUnitContext? units = null;
        string? title = null;

        foreach (RisaSectionBlock section in sections)
        {
            if (section.NormalizedName is "RISA3D" or "RISA-3D" or "RISA2D" or "RISA-2D")
            {
                RecordProcessed(tablesProcessed, section.RawHeader);
            }
            else if (section.NormalizedName is "TITLE" or "PROJECT" or "PROJECT_INFO")
            {
                RecordProcessed(tablesProcessed, section.RawHeader);
                foreach (RisaRecord rec in section.Records)
                {
                    if (rec.Fields.Count == 0)
                    {
                        continue;
                    }

                    string raw = rec.Fields[0].Trim();
                    if (raw.StartsWith("Title=", StringComparison.OrdinalIgnoreCase))
                    {
                        raw = raw[6..].Trim();
                    }
                    else if (rec.Fields.Count >= 2 &&
                             raw.Equals("Title", StringComparison.OrdinalIgnoreCase))
                    {
                        raw = rec.Fields[1].Trim();
                    }

                    if (!string.IsNullOrWhiteSpace(raw))
                    {
                        title ??= raw;
                    }
                }
            }
            else if (section.NormalizedName == "UNITS")
            {
                RecordProcessed(tablesProcessed, section.RawHeader);
                if (RisaUnitContext.TryParseSection(section.Records, out RisaUnitContext parsed))
                {
                    units = parsed;
                }
                else
                {
                    warnings.Add(new ImportWarning(
                        section.HeaderLineNumber,
                        "RISA_UNRECOGNIZED_UNITS",
                        section.RawHeader,
                        "Could not parse [.UNITS] tokens; defaulted to 'FT; IN; IN2; IN4; KIP; KIP/FT; KIP-FT; KSI; F'."));
                }
            }
        }

        if (units is null)
        {
            if (!sections.Any(s => s.NormalizedName == "UNITS"))
            {
                warnings.Add(new ImportWarning(
                    0,
                    "RISA_DEFAULT_UNITS_ASSUMED",
                    null,
                    "No [.UNITS] section was found; assumed standard RISA US units (kip-ft, in, ksi, F)."));
            }

            units = RisaUnitContext.Default;
        }

        return (units, title);
    }

    private static void ParseNodes(
        RisaSectionBlock section,
        RisaFileType fileType,
        RisaUnitContext units,
        Dictionary<string, StructuralNode> nodes,
        List<ImportWarning> warnings)
    {
        foreach (RisaRecord rec in section.Records)
        {
            if (rec.Fields.Count < 3 || string.IsNullOrWhiteSpace(rec.Fields[0]))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_NODE", section.RawHeader,
                    "Node record requires at least Label, X, and Y fields; skipped."));
                continue;
            }

            string id = rec.Fields[0].Trim();
            if (!TryParseDouble(rec.Fields[1], out double xVal) ||
                !TryParseDouble(rec.Fields[2], out double yVal))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_NUMBER", section.RawHeader,
                    $"Node '{id}' has non-numeric X or Y coordinate; skipped."));
                continue;
            }

            double zVal = 0.0;
            if (fileType != RisaFileType.Risa2D && rec.Fields.Count >= 4 && !string.IsNullOrWhiteSpace(rec.Fields[3]))
            {
                if (!TryParseDouble(rec.Fields[3], out zVal))
                {
                    warnings.Add(new ImportWarning(
                        rec.LineNumber, "RISA_INVALID_NUMBER", section.RawHeader,
                        $"Node '{id}' has non-numeric Z coordinate '{rec.Fields[3]}'; defaulted to 0."));
                    zVal = 0.0;
                }
            }

            if (!double.IsFinite(xVal) || !double.IsFinite(yVal) || !double.IsFinite(zVal))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_NODE", section.RawHeader,
                    $"Node '{id}' has non-finite coordinates; skipped."));
                continue;
            }

            nodes[id] = new StructuralNode(
                id,
                Length.FromMeters(xVal * units.CoordLengthToMeters),
                Length.FromMeters(yVal * units.CoordLengthToMeters),
                Length.FromMeters(zVal * units.CoordLengthToMeters));
        }
    }

    private static void ParseMaterials(
        RisaSectionBlock section,
        RisaUnitContext units,
        RisaImportOptions options,
        Dictionary<string, Material> materials,
        List<ImportWarning> warnings)
    {
        foreach (RisaRecord rec in section.Records)
        {
            if (rec.Fields.Count < 1 || string.IsNullOrWhiteSpace(rec.Fields[0]))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_MATERIAL", section.RawHeader,
                    "Material record is missing Label; skipped."));
                continue;
            }

            string id = rec.Fields[0].Trim();
            string typeRaw = rec.Fields.Count >= 2 ? rec.Fields[1].Trim() : string.Empty;
            MaterialCategory category = MapMaterialCategory(typeRaw, id);

            // Orthotropic RISA material row: Label; "Ortho:<Category>"; Ex; Ey; Ez; Nuxy; Nuyz; Nuxz; Gxy; Gyz; Gxz; AlphaX; AlphaY; AlphaZ; UnitWeight;
            if (typeRaw.StartsWith("ORTHO", StringComparison.OrdinalIgnoreCase) && rec.Fields.Count >= 15)
            {
                if (TryParseOrthotropicMaterial(rec, id, typeRaw, units, section.RawHeader, warnings, out OrthotropicMaterial? ortho))
                {
                    materials[id] = ortho!;
                }

                continue;
            }

            double? eVal = rec.Fields.Count >= 3 ? ParseOptionalPositive(rec.Fields[2]) : null;
            double? gVal = rec.Fields.Count >= 4 ? ParseOptionalPositive(rec.Fields[3]) : null;
            double? nuVal = rec.Fields.Count >= 5 ? ParseOptionalDouble(rec.Fields[4]) : null;
            double? alphaVal = rec.Fields.Count >= 6 ? ParseOptionalDouble(rec.Fields[5]) : null;
            double? unitWtVal = rec.Fields.Count >= 7 ? ParseOptionalDouble(rec.Fields[6]) : null;
            double? strength1 = rec.Fields.Count >= 8 ? ParseOptionalPositive(rec.Fields[7]) : null;
            double? strength2 = rec.Fields.Count >= 9 ? ParseOptionalPositive(rec.Fields[8]) : null;

            // Catalog fallback if modulus E is omitted or zero
            if (!eVal.HasValue && options.UseEmbeddedCatalogFallback &&
                (ShapeCatalogService.Default.TryCreateMaterial(id, out Material? catMat, id) ||
                 (!string.IsNullOrWhiteSpace(typeRaw) &&
                  ShapeCatalogService.Default.TryCreateMaterial(typeRaw, out catMat, id))) &&
                catMat is not null)
            {
                materials[id] = catMat;
                continue;
            }

            if (!eVal.HasValue)
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INCOMPLETE_MATERIAL", section.RawHeader,
                    $"Material '{id}' lacks a positive elastic modulus E and no catalog match was found; skipped."));
                continue;
            }

            double nu = nuVal ?? (category == MaterialCategory.Concrete ? 0.20 : 0.30);
            if (!double.IsFinite(nu) || nu <= -1.0 || nu >= 0.5)
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_POISSON", section.RawHeader,
                    $"Material '{id}' has out-of-range Poisson's ratio {nu:G4}; defaulted to 0.30."));
                nu = 0.30;
            }

            double ePa = eVal.Value * units.StressToPascals;
            Stress? gStress = gVal.HasValue ? Stress.FromPascals(gVal.Value * units.StressToPascals) : null;

            double alphaPerK = alphaVal is >= 0.0
                ? alphaVal.Value * units.ThermalAlphaToPerKelvin
                : 0.0;

            double densityKgM3 = unitWtVal is >= 0.0
                ? (unitWtVal.Value * units.UnitWeightToNewtonsPerCubicMeter) / StandardGravity
                : 0.0;

            Stress? fy = null;
            Stress? fu = null;
            Stress? fc = null;
            if (category == MaterialCategory.Concrete)
            {
                if (strength1.HasValue)
                {
                    fc = Stress.FromPascals(strength1.Value * units.StressToPascals);
                }
            }
            else
            {
                if (strength1.HasValue)
                {
                    fy = Stress.FromPascals(strength1.Value * units.StressToPascals);
                }

                if (strength2.HasValue)
                {
                    fu = Stress.FromPascals(strength2.Value * units.StressToPascals);
                }
            }

            materials[id] = new IsotropicMaterial(
                id,
                id,
                category,
                Stress.FromPascals(ePa),
                nu,
                densityKgM3,
                alphaPerK,
                gStress)
            {
                YieldStrength = fy,
                UltimateStrength = fu,
                CompressiveStrength = fc,
            };
        }
    }

    private static bool TryParseOrthotropicMaterial(
        RisaRecord rec,
        string id,
        string typeRaw,
        RisaUnitContext units,
        string sectionHeader,
        List<ImportWarning> warnings,
        out OrthotropicMaterial? material)
    {
        material = null;
        string catPart = typeRaw.Contains(':', StringComparison.Ordinal)
            ? typeRaw[(typeRaw.IndexOf(':', StringComparison.Ordinal) + 1)..]
            : typeRaw;
        MaterialCategory category = MapMaterialCategory(catPart, id);

        if (!TryParseDouble(rec.Fields[2], out double ex) || ex <= 0.0 ||
            !TryParseDouble(rec.Fields[3], out double ey) || ey <= 0.0 ||
            !TryParseDouble(rec.Fields[4], out double ez) || ez <= 0.0 ||
            !TryParseDouble(rec.Fields[5], out double nuxy) ||
            !TryParseDouble(rec.Fields[6], out double nuyz) ||
            !TryParseDouble(rec.Fields[7], out double nuxz) ||
            !TryParseDouble(rec.Fields[8], out double gxy) || gxy <= 0.0 ||
            !TryParseDouble(rec.Fields[9], out double gyz) || gyz <= 0.0 ||
            !TryParseDouble(rec.Fields[10], out double gxz) || gxz <= 0.0)
        {
            warnings.Add(new ImportWarning(
                rec.LineNumber, "RISA_INCOMPLETE_MATERIAL", sectionHeader,
                $"Orthotropic material '{id}' has invalid elastic constants; skipped."));
            return false;
        }

        double ax = (ParseOptionalDouble(rec.Fields[11]) ?? 0.0) * units.ThermalAlphaToPerKelvin;
        double ay = (ParseOptionalDouble(rec.Fields[12]) ?? 0.0) * units.ThermalAlphaToPerKelvin;
        double az = (ParseOptionalDouble(rec.Fields[13]) ?? 0.0) * units.ThermalAlphaToPerKelvin;
        double unitWt = ParseOptionalDouble(rec.Fields[14]) ?? 0.0;
        double density = unitWt >= 0.0 ? (unitWt * units.UnitWeightToNewtonsPerCubicMeter) / StandardGravity : 0.0;

        material = new OrthotropicMaterial(
            id,
            id,
            category,
            Stress.FromPascals(ex * units.StressToPascals),
            Stress.FromPascals(ey * units.StressToPascals),
            Stress.FromPascals(ez * units.StressToPascals),
            nuxy,
            nuyz,
            nuxz,
            Stress.FromPascals(gxy * units.StressToPascals),
            Stress.FromPascals(gyz * units.StressToPascals),
            Stress.FromPascals(gxz * units.StressToPascals),
            density,
            ax,
            ay,
            az);
        return true;
    }

    private static void ParseSectionSets(
        RisaSectionBlock section,
        RisaFileType fileType,
        RisaUnitContext units,
        RisaImportOptions options,
        Dictionary<string, Material> materials,
        Dictionary<string, CrossSection> sections,
        Dictionary<string, string> sectionDefaultMaterials,
        List<ImportWarning> warnings)
    {
        foreach (RisaRecord rec in section.Records)
        {
            if (rec.Fields.Count < 2 || string.IsNullOrWhiteSpace(rec.Fields[0]))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_SECTION", section.RawHeader,
                    "Section set record requires at least Label and Shape fields; skipped."));
                continue;
            }

            string secId = rec.Fields[0].Trim();
            string shapeLabel = rec.Fields[1].Trim();
            if (string.IsNullOrWhiteSpace(shapeLabel))
            {
                shapeLabel = secId;
            }

            // Detect whether field[2] is a Material ID or Area number
            int numStartIdx = 2;
            string? matId = null;
            if (rec.Fields.Count >= 3)
            {
                string f2 = rec.Fields[2].Trim();
                if (f2.Length == 0 ||
                    rec.WasQuoted[2] ||
                    materials.ContainsKey(f2) ||
                    !TryParseDouble(f2, out _))
                {
                    if (f2.Length > 0)
                    {
                        matId = f2;
                    }

                    numStartIdx = 3;
                }
            }

            if (!string.IsNullOrWhiteSpace(matId))
            {
                sectionDefaultMaterials[secId] = matId;
            }

            double? areaRaw = GetFieldOptionalDouble(rec, numStartIdx);
            double? iyyRaw = GetFieldOptionalDouble(rec, numStartIdx + 1);
            double? izzRaw = GetFieldOptionalDouble(rec, numStartIdx + 2);
            double? jRaw = GetFieldOptionalDouble(rec, numStartIdx + 3);
            double? avyRaw = GetFieldOptionalDouble(rec, numStartIdx + 4);
            double? avzRaw = GetFieldOptionalDouble(rec, numStartIdx + 5);
            double? syRaw = GetFieldOptionalDouble(rec, numStartIdx + 6);
            double? szRaw = GetFieldOptionalDouble(rec, numStartIdx + 7);
            double? zyRaw = GetFieldOptionalDouble(rec, numStartIdx + 8);
            double? zzRaw = GetFieldOptionalDouble(rec, numStartIdx + 9);
            double? depthRaw = GetFieldOptionalDouble(rec, numStartIdx + 10);
            double? widthRaw = GetFieldOptionalDouble(rec, numStartIdx + 11);
            double? tfRaw = GetFieldOptionalDouble(rec, numStartIdx + 12);
            double? twRaw = GetFieldOptionalDouble(rec, numStartIdx + 13);

            // Try catalog or parametric shape lookup first so we inherit ShapeType, dimensions, and fallback properties
            CrossSection? templateSection = null;
            if (options.UseEmbeddedCatalogFallback)
            {
                if (!ShapeCatalogService.Default.TryCreateCrossSection(shapeLabel, out templateSection, secId) &&
                    !string.Equals(shapeLabel, secId, StringComparison.OrdinalIgnoreCase))
                {
                    ShapeCatalogService.Default.TryCreateCrossSection(secId, out templateSection, secId);
                }
            }

            if (templateSection is null)
            {
                TryCreateParametricRisaSection(secId, shapeLabel, units, out templateSection);
            }

            bool hasExplicitAreaAndInertia = areaRaw is > 0.0 && (iyyRaw is > 0.0 || izzRaw is > 0.0);
            if (hasExplicitAreaAndInertia)
            {
                double areaM2 = areaRaw!.Value * units.AreaToSquareMeters;
                double izVal = izzRaw is > 0.0 ? izzRaw.Value : iyyRaw!.Value;
                double iyVal;
                if (iyyRaw is > 0.0)
                {
                    iyVal = iyyRaw.Value;
                }
                else
                {
                    iyVal = izVal;
                    if (fileType != RisaFileType.Risa2D)
                    {
                        warnings.Add(new ImportWarning(
                            rec.LineNumber, "RISA_MISSING_MINOR_INERTIA", section.RawHeader,
                            $"Section '{secId}' lacks positive Iyy; defaulted Iyy to Izz ({izVal:G4})."));
                    }
                }

                double iyM4 = iyVal * units.InertiaToMetersToFourth;
                double izM4 = izVal * units.InertiaToMetersToFourth;
                double jM4 = jRaw is >= 0.0
                    ? jRaw.Value * units.InertiaToMetersToFourth
                    : (templateSection?.TorsionalConstant.MetersToFourth ?? 0.0);

                Area avy = avyRaw is > 0.0
                    ? Area.FromSquareMeters(avyRaw.Value * units.AreaToSquareMeters)
                    : (templateSection?.ShearAreaY ?? Area.FromSquareMeters(areaM2));
                Area avz = avzRaw is > 0.0
                    ? Area.FromSquareMeters(avzRaw.Value * units.AreaToSquareMeters)
                    : (templateSection?.ShearAreaZ ?? Area.FromSquareMeters(areaM2));

                SectionModulus sy = syRaw is > 0.0
                    ? SectionModulus.FromCubicMeters(syRaw.Value * units.SectionModulusToCubicMeters)
                    : (templateSection?.SectionModulusY ?? SectionModulus.Zero);
                SectionModulus sz = szRaw is > 0.0
                    ? SectionModulus.FromCubicMeters(szRaw.Value * units.SectionModulusToCubicMeters)
                    : (templateSection?.SectionModulusZ ?? SectionModulus.Zero);
                SectionModulus zy = zyRaw is > 0.0
                    ? SectionModulus.FromCubicMeters(zyRaw.Value * units.SectionModulusToCubicMeters)
                    : (templateSection?.PlasticModulusY ?? sy);
                SectionModulus zz = zzRaw is > 0.0
                    ? SectionModulus.FromCubicMeters(zzRaw.Value * units.SectionModulusToCubicMeters)
                    : (templateSection?.PlasticModulusZ ?? sz);

                CrossSectionDimensions? dims = (depthRaw is > 0.0 || widthRaw is > 0.0 || tfRaw is > 0.0 || twRaw is > 0.0)
                    ? new CrossSectionDimensions(
                        Width: widthRaw is > 0.0 ? Length.FromMeters(widthRaw.Value * units.SectionDimToMeters) : templateSection?.Dimensions?.Width,
                        Depth: depthRaw is > 0.0 ? Length.FromMeters(depthRaw.Value * units.SectionDimToMeters) : templateSection?.Dimensions?.Depth,
                        FlangeThickness: tfRaw is > 0.0 ? Length.FromMeters(tfRaw.Value * units.SectionDimToMeters) : templateSection?.Dimensions?.FlangeThickness,
                        WebThickness: twRaw is > 0.0 ? Length.FromMeters(twRaw.Value * units.SectionDimToMeters) : templateSection?.Dimensions?.WebThickness,
                        WallThickness: templateSection?.Dimensions?.WallThickness)
                    : templateSection?.Dimensions;

                CrossSectionShapeType shapeType =
                    numStartIdx + 14 < rec.Fields.Count &&
                    Enum.TryParse(rec.Fields[numStartIdx + 14].Trim(), ignoreCase: true, out CrossSectionShapeType explicitShapeType)
                        ? explicitShapeType
                        : (templateSection?.ShapeType ?? InferShapeType(shapeLabel));
                string displayName = templateSection?.Name ?? shapeLabel;

                sections[secId] = new CrossSection(
                    secId,
                    displayName,
                    shapeType,
                    Area.FromSquareMeters(areaM2),
                    Inertia.FromMetersToFourth(iyM4),
                    Inertia.FromMetersToFourth(izM4),
                    Inertia.FromMetersToFourth(jM4),
                    avy,
                    avz,
                    sy,
                    sz,
                    zy,
                    zz,
                    templateSection?.WarpingConstantM6 ?? 0.0)
                {
                    Dimensions = dims,
                };
                continue;
            }

            if (templateSection is not null)
            {
                sections[secId] = templateSection;
                continue;
            }

            warnings.Add(new ImportWarning(
                rec.LineNumber, "RISA_INCOMPLETE_SECTION", section.RawHeader,
                $"Section '{secId}' (shape '{shapeLabel}') lacks positive Area/Iyy/Izz and matched no catalog or parametric shape; skipped."));
        }
    }

    private static void ParseBasicLoadCases(
        RisaSectionBlock section,
        RisaFileType fileType,
        Dictionary<string, LoadCase> loadCases,
        Dictionary<string, string> blcLookup,
        List<ImportWarning> warnings)
    {
        foreach (RisaRecord rec in section.Records)
        {
            if (rec.Fields.Count < 1 || string.IsNullOrWhiteSpace(rec.Fields[0]))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_BLC", section.RawHeader,
                    "Basic load case record is missing ID/Label; skipped."));
                continue;
            }

            string id = rec.Fields[0].Trim();
            string name = id;
            string catRaw = string.Empty;
            int gravStartIdx = 2;

            if (rec.Fields.Count >= 2)
            {
                string f1 = rec.Fields[1].Trim();
                bool f1IsCategory = IsKnownLoadCategoryToken(f1) &&
                                    (rec.Fields.Count == 2 || TryParseDouble(rec.Fields[2], out _));
                if (f1IsCategory)
                {
                    catRaw = f1;
                    gravStartIdx = 2;
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(f1))
                    {
                        name = f1;
                    }

                    catRaw = rec.Fields.Count >= 3 ? rec.Fields[2].Trim() : string.Empty;
                    gravStartIdx = 3;
                }
            }

            if (string.IsNullOrWhiteSpace(catRaw))
            {
                catRaw = name;
            }

            LoadCaseCategory category = MapLoadCaseCategory(catRaw, out bool knownCat);
            if (!knownCat && rec.Fields.Count >= 3 && !string.IsNullOrWhiteSpace(rec.Fields[2]))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_UNKNOWN_LOAD_CATEGORY", section.RawHeader,
                    $"Basic load case '{id}' has unrecognized category '{catRaw}'; mapped to '{category}'."));
            }

            double selfWeightFactor = ParseSelfWeightFactor(rec, gravStartIdx, fileType, id, section.RawHeader, warnings);
            var lc = new LoadCase(id, name, category, selfWeightFactor);
            loadCases[id] = lc;
            blcLookup[id] = id;
            if (!blcLookup.ContainsKey(name))
            {
                blcLookup[name] = id;
            }
        }
    }

    private static double ParseSelfWeightFactor(
        RisaRecord rec,
        int startIdx,
        RisaFileType fileType,
        string blcId,
        string sectionHeader,
        List<ImportWarning> warnings)
    {
        var gravNums = new List<double>();
        for (int i = startIdx; i < rec.Fields.Count && gravNums.Count < 3; i++)
        {
            if (TryParseDouble(rec.Fields[i], out double val))
            {
                gravNums.Add(val);
            }
            else if (string.IsNullOrWhiteSpace(rec.Fields[i]))
            {
                gravNums.Add(0.0);
            }
            else
            {
                break;
            }
        }

        if (gravNums.Count == 0)
        {
            return 0.0;
        }

        if (gravNums.Count == 1)
        {
            return gravNums[0];
        }

        // 2- or 3-axis RISA gravity multipliers: (Gx, Gy) or (Gx, Gy, Gz) where Gy = -1 means +1.0 downward self-weight
        double gx = gravNums[0];
        double gy = gravNums[1];
        double gz = gravNums.Count >= 3 ? gravNums[2] : 0.0;
        if (Math.Abs(gx) > 1e-9 || (fileType != RisaFileType.Risa2D && Math.Abs(gz) > 1e-9))
        {
            warnings.Add(new ImportWarning(
                rec.LineNumber, "RISA_LATERAL_GRAVITY_IGNORED", sectionHeader,
                $"Basic load case '{blcId}' specifies non-vertical gravity ({gx:G3}, {gy:G3}, {gz:G3}); only vertical Y self-weight is applied."));
        }

        return -gy;
    }

    private static void ParseBoundaryConditions(
        RisaSectionBlock section,
        RisaFileType fileType,
        RisaUnitContext units,
        Dictionary<string, StructuralNode> nodes,
        Dictionary<string, NodalSupport> supports,
        List<ImportWarning> warnings)
    {
        foreach (RisaRecord rec in section.Records)
        {
            if (rec.Fields.Count < 2 || string.IsNullOrWhiteSpace(rec.Fields[0]))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_SUPPORT", section.RawHeader,
                    "Boundary condition record requires Node label and restraint codes; skipped."));
                continue;
            }

            string nodeId = rec.Fields[0].Trim();
            if (!nodes.ContainsKey(nodeId))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_MISSING_NODE", section.RawHeader,
                    $"Boundary condition references unknown node '{nodeId}'; skipped."));
                continue;
            }

            bool dx = false, dy = false, dz = false, rx = false, ry = false, rz = false;
            double kx = 0.0, ky = 0.0, kz = 0.0, krx = 0.0, kry = 0.0, krz = 0.0;

            // Shorthand single keyword ("Fixed", "Pinned", "Roller")
            if (rec.Fields.Count == 2)
            {
                string kw = rec.Fields[1].Trim().ToUpperInvariant();
                if (kw is "FIXED" or "FIX")
                {
                    dx = dy = rz = true;
                    if (fileType != RisaFileType.Risa2D)
                    {
                        dz = rx = ry = true;
                    }
                }
                else if (kw is "PINNED" or "PIN")
                {
                    dx = dy = true;
                    if (fileType != RisaFileType.Risa2D)
                    {
                        dz = true;
                    }
                }
                else if (kw is "ROLLER" or "ROLLERY")
                {
                    dy = true;
                }
                else if (kw is "ROLLERX")
                {
                    dx = true;
                }
                else
                {
                    warnings.Add(new ImportWarning(
                        rec.LineNumber, "RISA_UNRECOGNIZED_SUPPORT_CODE", section.RawHeader,
                        $"Unrecognized shorthand boundary condition '{rec.Fields[1]}' on node '{nodeId}'; skipped."));
                    continue;
                }
            }
            else if (fileType == RisaFileType.Risa2D || rec.Fields.Count == 4)
            {
                // RISA-2D format: Node; X; Y; Rz;
                ParseBcDof(rec.Fields[1], units.DistributedLoadToNewtonsPerMeter, rec.LineNumber, section.RawHeader, nodeId, warnings, ref dx, ref kx);
                if (rec.Fields.Count >= 3)
                {
                    ParseBcDof(rec.Fields[2], units.DistributedLoadToNewtonsPerMeter, rec.LineNumber, section.RawHeader, nodeId, warnings, ref dy, ref ky);
                }

                if (rec.Fields.Count >= 4)
                {
                    ParseBcDof(rec.Fields[3], units.MomentToNewtonMeters, rec.LineNumber, section.RawHeader, nodeId, warnings, ref rz, ref krz);
                }
            }
            else
            {
                // RISA-3D format: Node; X; Y; Z; Rx; Ry; Rz;
                ParseBcDof(rec.Fields[1], units.DistributedLoadToNewtonsPerMeter, rec.LineNumber, section.RawHeader, nodeId, warnings, ref dx, ref kx);
                if (rec.Fields.Count >= 3) ParseBcDof(rec.Fields[2], units.DistributedLoadToNewtonsPerMeter, rec.LineNumber, section.RawHeader, nodeId, warnings, ref dy, ref ky);
                if (rec.Fields.Count >= 4) ParseBcDof(rec.Fields[3], units.DistributedLoadToNewtonsPerMeter, rec.LineNumber, section.RawHeader, nodeId, warnings, ref dz, ref kz);
                if (rec.Fields.Count >= 5) ParseBcDof(rec.Fields[4], units.MomentToNewtonMeters, rec.LineNumber, section.RawHeader, nodeId, warnings, ref rx, ref krx);
                if (rec.Fields.Count >= 6) ParseBcDof(rec.Fields[5], units.MomentToNewtonMeters, rec.LineNumber, section.RawHeader, nodeId, warnings, ref ry, ref kry);
                if (rec.Fields.Count >= 7) ParseBcDof(rec.Fields[6], units.MomentToNewtonMeters, rec.LineNumber, section.RawHeader, nodeId, warnings, ref rz, ref krz);
            }

            string supId = $"SUP_{nodeId}";
            if (supports.TryGetValue(supId, out NodalSupport? existing))
            {
                dx |= existing.RestrainDx;
                dy |= existing.RestrainDy;
                dz |= existing.RestrainDz;
                rx |= existing.RestrainRx;
                ry |= existing.RestrainRy;
                rz |= existing.RestrainRz;
                kx = Math.Max(kx, existing.SpringKxNewtonsPerMeter);
                ky = Math.Max(ky, existing.SpringKyNewtonsPerMeter);
                kz = Math.Max(kz, existing.SpringKzNewtonsPerMeter);
                krx = Math.Max(krx, existing.SpringKrxNewtonMetersPerRad);
                kry = Math.Max(kry, existing.SpringKryNewtonMetersPerRad);
                krz = Math.Max(krz, existing.SpringKrzNewtonMetersPerRad);
            }

            var sup = new NodalSupport(supId, nodeId, dx, dy, dz, rx, ry, rz, kx, ky, kz, krx, kry, krz);
            if (sup.HasAnyRestraintOrSpring)
            {
                supports[supId] = sup;
            }
        }
    }

    private static void ParseBcDof(
        string rawCode,
        double springScaleToSi,
        int lineNumber,
        string sectionHeader,
        string nodeId,
        List<ImportWarning> warnings,
        ref bool restrained,
        ref double springSi)
    {
        string code = rawCode.Trim();
        if (code.Length == 0)
        {
            return;
        }

        string upper = code.ToUpperInvariant();
        switch (upper)
        {
            case "REACTION" or "R" or "FIXED" or "FIX" or "F" or "YES" or "TRUE" or "1":
                restrained = true;
                return;
            case "FREE" or "NONE" or "NO" or "FALSE" or "0" or "-":
                return;
            case "T" or "TENSION" or "C" or "COMPRESSION":
                restrained = true;
                warnings.Add(new ImportWarning(
                    lineNumber, "RISA_ONE_WAY_SUPPORT_LINEARIZED", sectionHeader,
                    $"One-way boundary condition '{code}' on node '{nodeId}' was linearized as a rigid restraint."));
                return;
        }

        // Elastic spring syntax: "S1000", "S=1000", "K1000", "K=1000", or bare positive number
        string numPart = upper;
        if (numPart.StartsWith("S=", StringComparison.Ordinal) || numPart.StartsWith("K=", StringComparison.Ordinal))
        {
            numPart = numPart[2..].Trim();
        }
        else if (numPart.StartsWith('S') || numPart.StartsWith('K'))
        {
            numPart = numPart[1..].Trim();
        }

        if (TryParseDouble(numPart, out double kVal) && double.IsFinite(kVal) && kVal > 0.0)
        {
            springSi = kVal * springScaleToSi;
            return;
        }

        warnings.Add(new ImportWarning(
            lineNumber, "RISA_UNRECOGNIZED_SUPPORT_CODE", sectionHeader,
            $"Unrecognized boundary condition token '{code}' on node '{nodeId}'; treated as Free."));
    }

    private static void ParseMembers(
        RisaSectionBlock section,
        RisaFileType fileType,
        RisaUnitContext units,
        RisaImportOptions options,
        Dictionary<string, StructuralNode> nodes,
        Dictionary<string, Material> materials,
        Dictionary<string, CrossSection> sections,
        Dictionary<string, string> sectionDefaultMaterials,
        Dictionary<string, PhysicalMemberSpec> physicalMembers,
        List<ImportWarning> warnings)
    {
        foreach (RisaRecord rec in section.Records)
        {
            if (rec.Fields.Count < 4 || string.IsNullOrWhiteSpace(rec.Fields[0]))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_MEMBER", section.RawHeader,
                    "Member record requires at least Label, I-Node, J-Node, and Section; skipped."));
                continue;
            }

            string id = rec.Fields[0].Trim();
            string iNodeId = rec.Fields[1].Trim();
            string jNodeId = rec.Fields[2].Trim();

            if (!nodes.TryGetValue(iNodeId, out StructuralNode? nodeI))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_MISSING_NODE", section.RawHeader,
                    $"Member '{id}' references unknown I-node '{iNodeId}'; skipped."));
                continue;
            }

            if (!nodes.TryGetValue(jNodeId, out StructuralNode? nodeJ))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_MISSING_NODE", section.RawHeader,
                    $"Member '{id}' references unknown J-node '{jNodeId}'; skipped."));
                continue;
            }

            if (string.Equals(iNodeId, jNodeId, StringComparison.Ordinal) ||
                nodeI.DistanceTo(nodeJ).Meters <= GeometryGuard.DefaultLengthToleranceMeters)
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_ZERO_LENGTH_MEMBER", section.RawHeader,
                    $"Member '{id}' has zero length between '{iNodeId}' and '{jNodeId}'; skipped."));
                continue;
            }

            // Detect 3D layout (K_Node; Rotate; SectionSet; ...) vs 2D/compact layout (SectionSet; ...)
            string? kNodeId = null;
            double rollDeg = 0.0;
            int idx = 3;

            bool is3dLayout = fileType != RisaFileType.Risa2D &&
                              rec.Fields.Count >= 6 &&
                              (string.IsNullOrWhiteSpace(rec.Fields[3]) || nodes.ContainsKey(rec.Fields[3].Trim())) &&
                              (string.IsNullOrWhiteSpace(rec.Fields[4]) || TryParseDouble(rec.Fields[4], out _));

            if (is3dLayout)
            {
                string rawK = rec.Fields[3].Trim();
                if (rawK.Length > 0)
                {
                    kNodeId = rawK;
                }

                rollDeg = ParseOptionalDouble(rec.Fields[4]) ?? 0.0;
                idx = 5;
            }

            string secRef = idx < rec.Fields.Count ? rec.Fields[idx].Trim() : string.Empty;
            idx++;

            if (!TryResolveCrossSection(secRef, options, sections, out CrossSection? resolvedSec, out string resolvedSecId))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_MISSING_SECTION", section.RawHeader,
                    $"Member '{id}' references unknown Section '{secRef}'; skipped."));
                continue;
            }

            // Remaining optional fields: [Material], [I_Release], [J_Release], [MemberType], [TensionCompression], [StartOffset], [EndOffset], [ShearDeformation]
            string? matRef = null;
            EndReleases startRel = EndReleases.Fixed;
            EndReleases endRel = EndReleases.Fixed;
            FrameMemberType memberType = FrameMemberType.Frame;
            TensionCompressionFlag tcFlag = TensionCompressionFlag.Both;
            double startOffsetM = 0.0;
            double endOffsetM = 0.0;
            bool shearFlag = true;

            int relCount = 0;
            int offsetCount = 0;

            for (; idx < rec.Fields.Count; idx++)
            {
                string token = rec.Fields[idx].Trim();
                if (token.Length == 0)
                {
                    continue;
                }

                if (matRef is null &&
                    !IsReleaseToken(token) &&
                    !IsMemberTypeOrTcToken(token) &&
                    !TryParseDouble(token, out _) &&
                    (materials.ContainsKey(token) ||
                     (options.UseEmbeddedCatalogFallback && ShapeCatalogService.Default.TryGetMaterial(token, out _))))
                {
                    matRef = token;
                    continue;
                }

                if (relCount < 2 && TryParseReleases(token, out EndReleases parsedRel))
                {
                    if (relCount == 0)
                    {
                        startRel = parsedRel;
                    }
                    else
                    {
                        endRel = parsedRel;
                    }

                    relCount++;
                    continue;
                }

                string upper = token.ToUpperInvariant();
                if (upper is "FRAME" or "BEAM" or "COLUMN" or "BRACE")
                {
                    memberType = FrameMemberType.Frame;
                    continue;
                }

                if (upper is "TRUSS")
                {
                    memberType = FrameMemberType.Truss;
                    continue;
                }

                if (upper is "TENSIONONLY" or "TENSION_ONLY" or "TENSION")
                {
                    tcFlag = TensionCompressionFlag.TensionOnly;
                    continue;
                }

                if (upper is "COMPRESSIONONLY" or "COMPRESSION_ONLY" or "COMPRESSION")
                {
                    tcFlag = TensionCompressionFlag.CompressionOnly;
                    continue;
                }

                if (upper is "BOTH")
                {
                    tcFlag = TensionCompressionFlag.Both;
                    continue;
                }

                if (upper is "NOSHEAR" or "EULER" or "FALSE" or "NO")
                {
                    shearFlag = false;
                    continue;
                }

                if (upper is "SHEAR" or "TIMOSHENKO" or "TRUE" or "YES")
                {
                    shearFlag = true;
                    continue;
                }

                if (offsetCount < 2 && TryParseDouble(token, out double offVal) && offVal >= 0.0)
                {
                    double offM = offVal * units.CoordLengthToMeters;
                    if (offsetCount == 0)
                    {
                        startOffsetM = offM;
                    }
                    else
                    {
                        endOffsetM = offM;
                    }

                    offsetCount++;
                }
            }

            if (string.IsNullOrWhiteSpace(matRef) &&
                sectionDefaultMaterials.TryGetValue(resolvedSecId, out string? secMat))
            {
                matRef = secMat;
            }

            if (!TryResolveMaterial(matRef, options, materials, out string resolvedMatId))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_MISSING_MATERIAL", section.RawHeader,
                    $"Member '{id}' has no valid Material ('{matRef ?? "<none>"}'); skipped."));
                continue;
            }

            physicalMembers[id] = new PhysicalMemberSpec
            {
                Id = id,
                LineNumber = rec.LineNumber,
                StartNodeId = iNodeId,
                EndNodeId = jNodeId,
                MaterialId = resolvedMatId,
                CrossSectionId = resolvedSec!.Id,
                OrientationNodeId = kNodeId,
                RollAngle = Angle.FromDegrees(rollDeg),
                MemberType = memberType,
                StartReleases = startRel,
                EndReleases = endRel,
                RigidOffsets = new RigidOffsets(Length.FromMeters(startOffsetM), Length.FromMeters(endOffsetM)),
                TensionCompressionFlag = tcFlag,
                ShearDeformationFlag = shearFlag,
            };
        }
    }

    private static (
        Dictionary<string, FrameMember> Members,
        Dictionary<string, List<MeshedSubSegment>> SegmentMap,
        Dictionary<string, IReadOnlyList<string>> PublicMeshMap) BuildAndAutoMeshMembers(
        Dictionary<string, PhysicalMemberSpec> physicalMembers,
        Dictionary<string, StructuralNode> nodes,
        RisaImportOptions options)
    {
        var members = new Dictionary<string, FrameMember>(StringComparer.Ordinal);
        var segmentMap = new Dictionary<string, List<MeshedSubSegment>>(StringComparer.Ordinal);
        var publicMeshMap = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        double perpTol = Math.Max(1e-9, options.AutoMeshCollinearityToleranceMeters);

        foreach (PhysicalMemberSpec spec in physicalMembers.Values)
        {
            StructuralNode nodeI = nodes[spec.StartNodeId];
            StructuralNode nodeJ = nodes[spec.EndNodeId];
            double totalLengthM = nodeI.DistanceTo(nodeJ).Meters;

            List<(StructuralNode Node, double T)> intermediates = options.AutoMeshPhysicalMembers
                ? FindIntermediateCollinearNodes(nodeI, nodeJ, totalLengthM, nodes.Values, perpTol)
                : [];

            if (intermediates.Count == 0)
            {
                string memberId = AllocateUniqueId(spec.Id, members);
                members[memberId] = CreateFrameMember(
                    memberId, spec.StartNodeId, spec.EndNodeId, spec,
                    spec.StartReleases, spec.EndReleases, spec.RigidOffsets);
                segmentMap[spec.Id] = [new MeshedSubSegment(memberId, 0.0, 1.0, totalLengthM)];
                continue;
            }

            var chainNodes = new List<(string NodeId, double T)>(intermediates.Count + 2)
            {
                (spec.StartNodeId, 0.0),
            };
            foreach ((StructuralNode mid, double t) in intermediates)
            {
                chainNodes.Add((mid.Id, t));
            }

            chainNodes.Add((spec.EndNodeId, 1.0));

            var subSegments = new List<MeshedSubSegment>(chainNodes.Count - 1);
            var subIds = new List<string>(chainNodes.Count - 1);

            for (int i = 0; i < chainNodes.Count - 1; i++)
            {
                (string nA, double tA) = chainNodes[i];
                (string nB, double tB) = chainNodes[i + 1];
                double segLenM = nodes[nA].DistanceTo(nodes[nB]).Meters;

                string subId = AllocateUniqueId($"{spec.Id}_{i + 1}", members);
                EndReleases sRel = i == 0 ? spec.StartReleases : EndReleases.Fixed;
                EndReleases eRel = i == chainNodes.Count - 2 ? spec.EndReleases : EndReleases.Fixed;

                Length offStart = i == 0 ? spec.RigidOffsets.StartOffset : Length.Zero;
                Length offEnd = i == chainNodes.Count - 2 ? spec.RigidOffsets.EndOffset : Length.Zero;
                if (offStart.Meters + offEnd.Meters >= segLenM - GeometryGuard.DefaultLengthToleranceMeters)
                {
                    offStart = Length.Zero;
                    offEnd = Length.Zero;
                }

                members[subId] = CreateFrameMember(
                    subId, nA, nB, spec, sRel, eRel, new RigidOffsets(offStart, offEnd), label: spec.Id);

                subSegments.Add(new MeshedSubSegment(subId, tA, tB, segLenM));
                subIds.Add(subId);
            }

            segmentMap[spec.Id] = subSegments;
            publicMeshMap[spec.Id] = subIds;
        }

        return (members, segmentMap, publicMeshMap);
    }

    private static List<(StructuralNode Node, double T)> FindIntermediateCollinearNodes(
        StructuralNode nodeI,
        StructuralNode nodeJ,
        double lengthM,
        IEnumerable<StructuralNode> allNodes,
        double perpTolMeters)
    {
        double dx = nodeJ.X.Meters - nodeI.X.Meters;
        double dy = nodeJ.Y.Meters - nodeI.Y.Meters;
        double dz = nodeJ.Z.Meters - nodeI.Z.Meters;
        double lenSq = lengthM * lengthM;
        double minEndpointClearanceM = Math.Max(perpTolMeters, GeometryGuard.DefaultLengthToleranceMeters);

        var hits = new List<(StructuralNode Node, double T)>();
        foreach (StructuralNode candidate in allNodes)
        {
            if (string.Equals(candidate.Id, nodeI.Id, StringComparison.Ordinal) ||
                string.Equals(candidate.Id, nodeJ.Id, StringComparison.Ordinal))
            {
                continue;
            }

            double vx = candidate.X.Meters - nodeI.X.Meters;
            double vy = candidate.Y.Meters - nodeI.Y.Meters;
            double vz = candidate.Z.Meters - nodeI.Z.Meters;

            double t = ((vx * dx) + (vy * dy) + (vz * dz)) / lenSq;
            double distFromI = t * lengthM;
            double distFromJ = (1.0 - t) * lengthM;
            if (distFromI <= minEndpointClearanceM || distFromJ <= minEndpointClearanceM)
            {
                continue;
            }

            double px = vx - (t * dx);
            double py = vy - (t * dy);
            double pz = vz - (t * dz);
            double perpDist = Math.Sqrt((px * px) + (py * py) + (pz * pz));
            if (perpDist <= perpTolMeters)
            {
                hits.Add((candidate, t));
            }
        }

        hits.Sort((a, b) => a.T.CompareTo(b.T));

        // Filter out near-duplicate coincident intermediate nodes along the same physical line
        var filtered = new List<(StructuralNode Node, double T)>(hits.Count);
        foreach ((StructuralNode node, double t) in hits)
        {
            if (filtered.Count == 0 || (t - filtered[^1].T) * lengthM > minEndpointClearanceM)
            {
                filtered.Add((node, t));
            }
        }

        return filtered;
    }

    private static FrameMember CreateFrameMember(
        string id,
        string startNodeId,
        string endNodeId,
        PhysicalMemberSpec spec,
        EndReleases startReleases,
        EndReleases endReleases,
        RigidOffsets offsets,
        string? label = null) =>
        new(id, startNodeId, endNodeId, spec.MaterialId, spec.CrossSectionId)
        {
            OrientationNodeId = spec.OrientationNodeId,
            RollAngle = spec.RollAngle,
            MemberType = spec.MemberType,
            StartReleases = startReleases,
            EndReleases = endReleases,
            RigidOffsets = offsets,
            TensionCompressionFlag = spec.TensionCompressionFlag,
            ShearDeformationFlag = spec.ShearDeformationFlag,
            Label = label,
        };

    private static int ParsePlatesWarnings(
        RisaSectionBlock section,
        Dictionary<string, StructuralNode> nodes,
        List<ImportWarning> warnings)
    {
        int skipped = 0;
        foreach (RisaRecord rec in section.Records)
        {
            skipped++;
            string plateId = rec.Fields.Count > 0 && !string.IsNullOrWhiteSpace(rec.Fields[0])
                ? rec.Fields[0].Trim()
                : $"#{skipped}";

            var cornerNodes = new List<string>();
            for (int i = 1; i <= 4 && i < rec.Fields.Count; i++)
            {
                string n = rec.Fields[i].Trim();
                if (n.Length > 0)
                {
                    cornerNodes.Add(n);
                }
            }

            int missingNodes = cornerNodes.Count(n => !nodes.ContainsKey(n));
            string missingNote = missingNodes > 0 ? $" ({missingNodes} referenced node(s) missing)" : string.Empty;
            warnings.Add(new ImportWarning(
                rec.LineNumber,
                "RISA_UNSUPPORTED_PLATE_ELEMENT",
                section.RawHeader,
                $"Plate element '{plateId}' (nodes: {string.Join(", ", cornerNodes)}{missingNote}) was parsed, but 2D plate/shell elements are not yet supported in StructuralModel."));
        }

        return skipped;
    }

    private static void ParseJointLoads(
        RisaSectionBlock section,
        RisaFileType fileType,
        RisaUnitContext units,
        Dictionary<string, StructuralNode> nodes,
        Dictionary<string, LoadCase> loadCases,
        Dictionary<string, string> blcLookup,
        Dictionary<(string CaseId, string NodeId), NodalLoadAccumulator> accumulators,
        List<ImportWarning> warnings)
    {
        foreach (RisaRecord rec in section.Records)
        {
            if (rec.Fields.Count < 4 || string.IsNullOrWhiteSpace(rec.Fields[0]) || string.IsNullOrWhiteSpace(rec.Fields[1]))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_JOINT_LOAD", section.RawHeader,
                    "Joint load record requires Node, BLC, and load component(s); skipped."));
                continue;
            }

            string nodeId = rec.Fields[0].Trim();
            if (!nodes.ContainsKey(nodeId))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_MISSING_NODE", section.RawHeader,
                    $"Joint load references unknown node '{nodeId}'; skipped."));
                continue;
            }

            string blcRaw = rec.Fields[1].Trim();
            string caseId = ResolveOrCreateLoadCase(blcRaw, loadCases, blcLookup, rec.LineNumber, section.RawHeader, warnings);

            if (!accumulators.TryGetValue((caseId, nodeId), out NodalLoadAccumulator? acc))
            {
                acc = new NodalLoadAccumulator { LoadCaseId = caseId, NodeId = nodeId };
                accumulators[(caseId, nodeId)] = acc;
            }

            string f2 = rec.Fields[2].Trim();
            if (TryParseJointDofDirection(f2, out string dofKey))
            {
                if (!TryParseDouble(rec.Fields[3], out double mag) || !double.IsFinite(mag))
                {
                    warnings.Add(new ImportWarning(
                        rec.LineNumber, "RISA_INVALID_NUMBER", section.RawHeader,
                        $"Joint load on node '{nodeId}' has invalid magnitude '{rec.Fields[3]}'; skipped."));
                    continue;
                }

                switch (dofKey)
                {
                    case "FX": acc.FxN += mag * units.ForceToNewtons; break;
                    case "FY": acc.FyN += mag * units.ForceToNewtons; break;
                    case "FZ": acc.FzN += mag * units.ForceToNewtons; break;
                    case "MX": acc.MxNm += mag * units.MomentToNewtonMeters; break;
                    case "MY": acc.MyNm += mag * units.MomentToNewtonMeters; break;
                    case "MZ": acc.MzNm += mag * units.MomentToNewtonMeters; break;
                }
            }
            else if (fileType == RisaFileType.Risa2D && rec.Fields.Count <= 5)
            {
                // Vector 2D: Node; BLC; Fx; Fy; [Mz]
                acc.FxN += (ParseOptionalDouble(rec.Fields[2]) ?? 0.0) * units.ForceToNewtons;
                acc.FyN += (ParseOptionalDouble(rec.Fields[3]) ?? 0.0) * units.ForceToNewtons;
                if (rec.Fields.Count >= 5)
                {
                    acc.MzNm += (ParseOptionalDouble(rec.Fields[4]) ?? 0.0) * units.MomentToNewtonMeters;
                }
            }
            else
            {
                // Vector 3D: Node; BLC; Fx; Fy; Fz; [Mx; My; Mz]
                acc.FxN += (ParseOptionalDouble(rec.Fields[2]) ?? 0.0) * units.ForceToNewtons;
                acc.FyN += (ParseOptionalDouble(rec.Fields[3]) ?? 0.0) * units.ForceToNewtons;
                if (rec.Fields.Count >= 5) acc.FzN += (ParseOptionalDouble(rec.Fields[4]) ?? 0.0) * units.ForceToNewtons;
                if (rec.Fields.Count >= 6) acc.MxNm += (ParseOptionalDouble(rec.Fields[5]) ?? 0.0) * units.MomentToNewtonMeters;
                if (rec.Fields.Count >= 7) acc.MyNm += (ParseOptionalDouble(rec.Fields[6]) ?? 0.0) * units.MomentToNewtonMeters;
                if (rec.Fields.Count >= 8) acc.MzNm += (ParseOptionalDouble(rec.Fields[7]) ?? 0.0) * units.MomentToNewtonMeters;
            }
        }
    }

    private static void ParsePointLoads(
        RisaSectionBlock section,
        RisaUnitContext units,
        Dictionary<string, PhysicalMemberSpec> physicalMembers,
        Dictionary<string, List<MeshedSubSegment>> memberMeshMap,
        Dictionary<string, LoadCase> loadCases,
        Dictionary<string, string> blcLookup,
        Dictionary<string, MemberPointLoad> pointLoads,
        List<ImportWarning> warnings)
    {
        int seq = 0;
        foreach (RisaRecord rec in section.Records)
        {
            if (rec.Fields.Count < 4 || string.IsNullOrWhiteSpace(rec.Fields[0]) || string.IsNullOrWhiteSpace(rec.Fields[1]))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_POINT_LOAD", section.RawHeader,
                    "Point load record requires Member, BLC, Direction, and Magnitude; skipped."));
                continue;
            }

            string memberId = rec.Fields[0].Trim();
            if (!physicalMembers.ContainsKey(memberId) ||
                !memberMeshMap.TryGetValue(memberId, out List<MeshedSubSegment>? segments))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_MISSING_MEMBER", section.RawHeader,
                    $"Point load references unknown member '{memberId}'; skipped."));
                continue;
            }

            string blcRaw = rec.Fields[1].Trim();
            string dirRaw = rec.Fields[2].Trim();
            if (!TryMapMemberLoadDirection(dirRaw, out LoadDirection direction, out bool isMoment, out bool _))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_UNSUPPORTED_LOAD_DIR", section.RawHeader,
                    $"Point load on member '{memberId}' has unsupported direction '{dirRaw}'; skipped."));
                continue;
            }

            if (!TryParseDouble(rec.Fields[3], out double mag) || !double.IsFinite(mag))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_NUMBER", section.RawHeader,
                    $"Point load on member '{memberId}' has invalid magnitude '{rec.Fields[3]}'; skipped."));
                continue;
            }

            double totalLengthM = segments.Sum(s => s.LengthMeters);
            double totalLengthUnits = totalLengthM / units.CoordLengthToMeters;
            double relPos;
            if (rec.Fields.Count < 5 || string.IsNullOrWhiteSpace(rec.Fields[4]))
            {
                relPos = 0.5;
            }
            else if (!TryParseLocation(rec.Fields[4], totalLengthUnits, out relPos))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_LOAD_RANGE", section.RawHeader,
                    $"Point load on member '{memberId}' has invalid location '{rec.Fields[4]}'; skipped."));
                continue;
            }

            relPos = ClampSmallBoundaryNoise(relPos, 0.0, 1.0);
            if (!double.IsFinite(relPos) || relPos < 0.0 || relPos > 1.0)
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_LOAD_RANGE", section.RawHeader,
                    $"Point load on member '{memberId}' has out-of-range relative position {relPos:G4}; skipped."));
                continue;
            }

            string caseId = ResolveOrCreateLoadCase(blcRaw, loadCases, blcLookup, rec.LineNumber, section.RawHeader, warnings);
            Force forceMag = isMoment ? Force.Zero : Force.FromNewtons(mag * units.ForceToNewtons);
            Moment momentMag = isMoment ? Moment.FromNewtonMeters(mag * units.MomentToNewtonMeters) : Moment.Zero;

            MeshedSubSegment target = segments[^1];
            foreach (MeshedSubSegment seg in segments)
            {
                if (relPos <= seg.EndT + 1e-9)
                {
                    target = seg;
                    break;
                }
            }

            double span = target.EndT - target.StartT;
            double localRel = ClampSmallBoundaryNoise((relPos - target.StartT) / span, 0.0, 1.0);
            localRel = Math.Clamp(localRel, 0.0, 1.0);

            seq++;
            string loadId = $"MPL_{caseId}_{target.SubMemberId}_{seq}";
            pointLoads[loadId] = new MemberPointLoad(loadId, caseId, target.SubMemberId, direction, forceMag, localRel, momentMag);
        }
    }

    private static void ParseDistributedLoads(
        RisaSectionBlock section,
        RisaUnitContext units,
        Dictionary<string, PhysicalMemberSpec> physicalMembers,
        Dictionary<string, List<MeshedSubSegment>> memberMeshMap,
        Dictionary<string, LoadCase> loadCases,
        Dictionary<string, string> blcLookup,
        Dictionary<string, MemberDistributedLoad> distLoads,
        List<ImportWarning> warnings)
    {
        int seq = 0;
        foreach (RisaRecord rec in section.Records)
        {
            if (rec.Fields.Count < 4 || string.IsNullOrWhiteSpace(rec.Fields[0]) || string.IsNullOrWhiteSpace(rec.Fields[1]))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_DIST_LOAD", section.RawHeader,
                    "Distributed load record requires Member, BLC, Direction, and Intensity; skipped."));
                continue;
            }

            string memberId = rec.Fields[0].Trim();
            if (!physicalMembers.ContainsKey(memberId) ||
                !memberMeshMap.TryGetValue(memberId, out List<MeshedSubSegment>? segments))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_MISSING_MEMBER", section.RawHeader,
                    $"Distributed load references unknown member '{memberId}'; skipped."));
                continue;
            }

            string blcRaw = rec.Fields[1].Trim();
            string dirRaw = rec.Fields[2].Trim();
            if (!TryMapMemberLoadDirection(dirRaw, out LoadDirection direction, out bool isMoment, out bool isProjected))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_UNSUPPORTED_LOAD_DIR", section.RawHeader,
                    $"Distributed load on member '{memberId}' has unsupported direction '{dirRaw}'; skipped."));
                continue;
            }

            if (isMoment)
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_UNSUPPORTED_DISTRIBUTED_MOMENT", section.RawHeader,
                    $"Distributed moment load '{dirRaw}' on member '{memberId}' is not supported and was skipped."));
                continue;
            }

            if (!TryParseDouble(rec.Fields[3], out double wStart) || !double.IsFinite(wStart))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_NUMBER", section.RawHeader,
                    $"Distributed load on member '{memberId}' has invalid start intensity '{rec.Fields[3]}'; skipped."));
                continue;
            }

            double wEnd = wStart;
            if (rec.Fields.Count >= 5 && !string.IsNullOrWhiteSpace(rec.Fields[4]))
            {
                if (!TryParseDouble(rec.Fields[4], out wEnd) || !double.IsFinite(wEnd))
                {
                    warnings.Add(new ImportWarning(
                        rec.LineNumber, "RISA_INVALID_NUMBER", section.RawHeader,
                        $"Distributed load on member '{memberId}' has invalid end intensity '{rec.Fields[4]}'; skipped."));
                    continue;
                }
            }

            double totalLengthM = segments.Sum(s => s.LengthMeters);
            double totalLengthUnits = totalLengthM / units.CoordLengthToMeters;

            double startRel = 0.0;
            if (rec.Fields.Count >= 6 && !string.IsNullOrWhiteSpace(rec.Fields[5]))
            {
                if (!TryParseLocation(rec.Fields[5], totalLengthUnits, out startRel))
                {
                    warnings.Add(new ImportWarning(
                        rec.LineNumber, "RISA_INVALID_LOAD_RANGE", section.RawHeader,
                        $"Distributed load on member '{memberId}' has invalid start location '{rec.Fields[5]}'; skipped."));
                    continue;
                }
            }

            double endRel = 1.0;
            if (rec.Fields.Count >= 7 && !string.IsNullOrWhiteSpace(rec.Fields[6]))
            {
                if (!TryParseLocation(rec.Fields[6], totalLengthUnits, out endRel))
                {
                    warnings.Add(new ImportWarning(
                        rec.LineNumber, "RISA_INVALID_LOAD_RANGE", section.RawHeader,
                        $"Distributed load on member '{memberId}' has invalid end location '{rec.Fields[6]}'; skipped."));
                    continue;
                }

                // RISA shorthand: StartLoc=0 and EndLoc=0 means full member length [0, 1]
                if (Math.Abs(startRel) <= 1e-12 && Math.Abs(endRel) <= 1e-12 &&
                    !rec.Fields[6].Trim().Contains('%', StringComparison.Ordinal))
                {
                    endRel = 1.0;
                }
            }

            startRel = ClampSmallBoundaryNoise(startRel, 0.0, 1.0);
            endRel = ClampSmallBoundaryNoise(endRel, 0.0, 1.0);
            if (!double.IsFinite(startRel) || !double.IsFinite(endRel) ||
                startRel < 0.0 || startRel >= 1.0 || endRel <= startRel || endRel > 1.0)
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_LOAD_RANGE", section.RawHeader,
                    $"Distributed load on member '{memberId}' has invalid span [{startRel:G4}, {endRel:G4}]; skipped."));
                continue;
            }

            string caseId = ResolveOrCreateLoadCase(blcRaw, loadCases, blcLookup, rec.LineNumber, section.RawHeader, warnings);
            double wStartSi = wStart * units.DistributedLoadToNewtonsPerMeter;
            double wEndSi = wEnd * units.DistributedLoadToNewtonsPerMeter;
            double loadSpan = endRel - startRel;

            foreach (MeshedSubSegment seg in segments)
            {
                double u0 = Math.Max(startRel, seg.StartT);
                double u1 = Math.Min(endRel, seg.EndT);
                if (u1 - u0 <= 1e-9)
                {
                    continue;
                }

                double segSpan = seg.EndT - seg.StartT;
                double w0Si = wStartSi + (((u0 - startRel) / loadSpan) * (wEndSi - wStartSi));
                double w1Si = wStartSi + (((u1 - startRel) / loadSpan) * (wEndSi - wStartSi));

                double localStart = ClampSmallBoundaryNoise((u0 - seg.StartT) / segSpan, 0.0, 1.0);
                double localEnd = ClampSmallBoundaryNoise((u1 - seg.StartT) / segSpan, 0.0, 1.0);
                localStart = Math.Clamp(localStart, 0.0, 0.999999999);
                localEnd = Math.Clamp(localEnd, localStart + 1e-9, 1.0);

                seq++;
                string loadId = $"MDL_{caseId}_{seg.SubMemberId}_{seq}";
                distLoads[loadId] = new MemberDistributedLoad(
                    loadId,
                    caseId,
                    seg.SubMemberId,
                    direction,
                    DistributedLoad.FromNewtonsPerMeter(w0Si),
                    DistributedLoad.FromNewtonsPerMeter(w1Si),
                    localStart,
                    localEnd,
                    isProjected);
            }
        }
    }

    private static void ParseLoadCombinations(
        RisaSectionBlock section,
        Dictionary<string, LoadCase> loadCases,
        Dictionary<string, string> blcLookup,
        Dictionary<string, LoadCombination> combinations,
        List<ImportWarning> warnings)
    {
        var orderedNames = new List<string>();
        var builders = new Dictionary<string, ComboBuilder>(StringComparer.OrdinalIgnoreCase);

        foreach (RisaRecord rec in section.Records)
        {
            if (rec.Fields.Count < 1 || string.IsNullOrWhiteSpace(rec.Fields[0]))
            {
                warnings.Add(new ImportWarning(
                    rec.LineNumber, "RISA_INVALID_COMBINATION", section.RawHeader,
                    "Load combination record is missing Label; skipped."));
                continue;
            }

            string comboName = rec.Fields[0].Trim();
            if (!builders.TryGetValue(comboName, out ComboBuilder? cb))
            {
                cb = new ComboBuilder { Name = comboName, FirstLine = rec.LineNumber };
                builders[comboName] = cb;
                orderedNames.Add(comboName);
            }

            int i = 1;
            while (i < rec.Fields.Count)
            {
                string token = rec.Fields[i].Trim();
                if (token.Length == 0)
                {
                    i++;
                    continue;
                }

                string upper = token.ToUpperInvariant();
                if (upper is "LRFD" or "STRENGTH" or "ULS")
                {
                    cb.ExplicitType ??= LoadCombinationType.Lrfd;
                    i++;
                    continue;
                }

                if (upper is "ASD" or "ALLOWABLE")
                {
                    cb.ExplicitType ??= LoadCombinationType.Asd;
                    i++;
                    continue;
                }

                if (upper is "SERVICE" or "SERV" or "SLS")
                {
                    cb.ExplicitType ??= LoadCombinationType.Service;
                    i++;
                    continue;
                }

                if (upper is "SOLVE" or "YES" or "NO" or "TRUE" or "FALSE" or "LINEAR" or "LINEAR ADD")
                {
                    i++;
                    continue;
                }

                if (upper is "SRSS" or "CQC" or "ENVELOPE")
                {
                    warnings.Add(new ImportWarning(
                        rec.LineNumber, "RISA_NONLINEAR_COMBO_TYPE", section.RawHeader,
                        $"Combination '{comboName}' specifies '{token}'; imported as linear superposition."));
                    i++;
                    continue;
                }

                // Pair of (BLC, Factor)
                if (i + 1 < rec.Fields.Count && TryParseDouble(rec.Fields[i + 1], out double factor))
                {
                    if (!double.IsFinite(factor))
                    {
                        warnings.Add(new ImportWarning(
                            rec.LineNumber, "RISA_INVALID_NUMBER", section.RawHeader,
                            $"Combination '{comboName}' has non-finite factor for '{token}'; skipped factor."));
                        i += 2;
                        continue;
                    }

                    if (TryResolveExistingLoadCase(token, loadCases, blcLookup, out string resolvedCaseId))
                    {
                        cb.Factors.Add(new LoadCaseFactor(resolvedCaseId, factor));
                    }
                    else
                    {
                        warnings.Add(new ImportWarning(
                            rec.LineNumber, "RISA_UNKNOWN_COMBO_CASE", section.RawHeader,
                            $"Combination '{comboName}' references unknown BLC '{token}'; skipped factor."));
                    }

                    i += 2;
                    continue;
                }

                i++;
            }
        }

        foreach (string name in orderedNames)
        {
            ComboBuilder cb = builders[name];
            if (cb.Factors.Count == 0)
            {
                warnings.Add(new ImportWarning(
                    cb.FirstLine, "RISA_EMPTY_COMBINATION", section.RawHeader,
                    $"Combination '{cb.Name}' has no valid load case factors; skipped."));
                continue;
            }

            LoadCombinationType comboType = cb.ExplicitType ?? InferCombinationType(cb.Name);
            combinations[cb.Name] = new LoadCombination(cb.Name, cb.Name, comboType, cb.Factors);
        }
    }

    private static bool TryResolveCrossSection(
        string secRef,
        RisaImportOptions options,
        Dictionary<string, CrossSection> sections,
        out CrossSection? resolved,
        out string resolvedId)
    {
        if (!string.IsNullOrWhiteSpace(secRef))
        {
            if (sections.TryGetValue(secRef, out CrossSection? existing))
            {
                resolved = existing;
                resolvedId = existing.Id;
                return true;
            }

            if (options.UseEmbeddedCatalogFallback &&
                ShapeCatalogService.Default.TryCreateCrossSection(secRef, out CrossSection? catalogSec, secRef) &&
                catalogSec is not null)
            {
                sections[secRef] = catalogSec;
                resolved = catalogSec;
                resolvedId = catalogSec.Id;
                return true;
            }
        }
        else if (sections.Count == 1)
        {
            CrossSection only = sections.Values.First();
            resolved = only;
            resolvedId = only.Id;
            return true;
        }

        resolved = null;
        resolvedId = string.Empty;
        return false;
    }

    private static bool TryResolveMaterial(
        string? matRef,
        RisaImportOptions options,
        Dictionary<string, Material> materials,
        out string resolvedMatId)
    {
        if (!string.IsNullOrWhiteSpace(matRef))
        {
            if (materials.TryGetValue(matRef, out Material? existing))
            {
                resolvedMatId = existing.Id;
                return true;
            }

            if (options.UseEmbeddedCatalogFallback &&
                ShapeCatalogService.Default.TryCreateMaterial(matRef, out Material? catalogMat, matRef) &&
                catalogMat is not null)
            {
                materials[matRef] = catalogMat;
                resolvedMatId = catalogMat.Id;
                return true;
            }

            resolvedMatId = string.Empty;
            return false;
        }

        if (materials.Count > 0)
        {
            resolvedMatId = materials.Values.First().Id;
            return true;
        }

        resolvedMatId = string.Empty;
        return false;
    }

    private static bool TryCreateParametricRisaSection(
        string secId,
        string shapeLabel,
        RisaUnitContext units,
        out CrossSection? section)
    {
        section = null;
        string s = shapeLabel.Trim().ToUpperInvariant();
        if (s.StartsWith("RECT", StringComparison.Ordinal))
        {
            s = s[4..].Trim();
        }
        else if (s.StartsWith("RE", StringComparison.Ordinal))
        {
            s = s[2..].Trim();
        }
        else if (s.StartsWith('R') && s.Length > 1 && char.IsDigit(s[1]))
        {
            s = s[1..].Trim();
        }
        else
        {
            return false;
        }

        int xIdx = s.IndexOf('X', StringComparison.Ordinal);
        if (xIdx <= 0 || xIdx >= s.Length - 1)
        {
            return false;
        }

        if (TryParseDouble(s[..xIdx], out double bRaw) &&
            TryParseDouble(s[(xIdx + 1)..], out double hRaw) &&
            bRaw > 0.0 && hRaw > 0.0)
        {
            section = CrossSection.CreateRectangular(
                secId,
                shapeLabel,
                Length.FromMeters(bRaw * units.SectionDimToMeters),
                Length.FromMeters(hRaw * units.SectionDimToMeters));
            return true;
        }

        return false;
    }

    private static string ResolveOrCreateLoadCase(
        string blcRef,
        Dictionary<string, LoadCase> loadCases,
        Dictionary<string, string> blcLookup,
        int lineNumber,
        string sectionHeader,
        List<ImportWarning> warnings)
    {
        if (TryResolveExistingLoadCase(blcRef, loadCases, blcLookup, out string existingId))
        {
            return existingId;
        }

        warnings.Add(new ImportWarning(
            lineNumber, "RISA_IMPLICIT_BLC", sectionHeader,
            $"Basic load case '{blcRef}' was not defined in [.BASIC_LOAD_CASES]; auto-created as Live load case."));

        var created = new LoadCase(blcRef, blcRef, LoadCaseCategory.Live);
        loadCases[blcRef] = created;
        blcLookup[blcRef] = created.Id;
        return created.Id;
    }

    private static bool TryResolveExistingLoadCase(
        string blcRef,
        Dictionary<string, LoadCase> loadCases,
        Dictionary<string, string> blcLookup,
        out string resolvedId)
    {
        if (blcLookup.TryGetValue(blcRef, out string? mapped) && loadCases.TryGetValue(mapped, out LoadCase? lc))
        {
            resolvedId = lc.Id;
            return true;
        }

        if (loadCases.TryGetValue(blcRef, out LoadCase? direct))
        {
            resolvedId = direct.Id;
            return true;
        }

        resolvedId = string.Empty;
        return false;
    }

    private static bool TryParseJointDofDirection(string token, out string dofKey)
    {
        switch (token.Trim().ToUpperInvariant())
        {
            case "FX" or "X" or "DX":
                dofKey = "FX";
                return true;
            case "FY" or "Y" or "DY":
                dofKey = "FY";
                return true;
            case "FZ" or "Z" or "DZ":
                dofKey = "FZ";
                return true;
            case "MX" or "RX":
                dofKey = "MX";
                return true;
            case "MY" or "RY":
                dofKey = "MY";
                return true;
            case "MZ" or "RZ":
                dofKey = "MZ";
                return true;
            default:
                dofKey = string.Empty;
                return false;
        }
    }

    private static bool TryMapMemberLoadDirection(
        string rawDir,
        out LoadDirection direction,
        out bool isMoment,
        out bool isProjected)
    {
        string d = rawDir.Trim();
        isMoment = false;
        isProjected = false;

        // Exact-case RISA convention: uppercase X/Y/Z = Global, lowercase x/y/z = Local
        switch (d)
        {
            case "X": direction = LoadDirection.GlobalX; return true;
            case "Y": direction = LoadDirection.GlobalY; return true;
            case "Z": direction = LoadDirection.GlobalZ; return true;
            case "x": direction = LoadDirection.LocalX; return true;
            case "y": direction = LoadDirection.LocalY; return true;
            case "z": direction = LoadDirection.LocalZ; return true;
            case "mx": direction = LoadDirection.LocalX; isMoment = true; return true;
            case "my": direction = LoadDirection.LocalY; isMoment = true; return true;
            case "mz": direction = LoadDirection.LocalZ; isMoment = true; return true;
        }

        string u = d.ToUpperInvariant();
        if (u.StartsWith("PROJ", StringComparison.Ordinal))
        {
            isProjected = true;
            u = u[4..].Trim();
        }
        else if (u is "PX" or "PY" or "PZ")
        {
            isProjected = true;
            u = u[1..];
        }

        switch (u)
        {
            case "FX" or "GX" or "GLOBALX" or "X":
                direction = LoadDirection.GlobalX;
                return true;
            case "FY" or "GY" or "GLOBALY" or "Y" or "GRAVITY" or "GRAV":
                direction = LoadDirection.GlobalY;
                return true;
            case "FZ" or "GZ" or "GLOBALZ" or "Z":
                direction = LoadDirection.GlobalZ;
                return true;
            case "LX" or "LOCALX" or "1":
                direction = LoadDirection.LocalX;
                return true;
            case "LY" or "LOCALY" or "2":
                direction = LoadDirection.LocalY;
                return true;
            case "LZ" or "LOCALZ" or "3":
                direction = LoadDirection.LocalZ;
                return true;
            case "MX" or "GMX":
                direction = LoadDirection.GlobalX;
                isMoment = true;
                return true;
            case "MY" or "GMY":
                direction = LoadDirection.GlobalY;
                isMoment = true;
                return true;
            case "MZ" or "GMZ":
                direction = LoadDirection.GlobalZ;
                isMoment = true;
                return true;
            case "LMX" or "LOCALMX":
                direction = LoadDirection.LocalX;
                isMoment = true;
                return true;
            case "LMY" or "LOCALMY":
                direction = LoadDirection.LocalY;
                isMoment = true;
                return true;
            case "LMZ" or "LOCALMZ":
                direction = LoadDirection.LocalZ;
                isMoment = true;
                return true;
            default:
                direction = LoadDirection.GlobalY;
                return false;
        }
    }

    private static bool TryParseLocation(string rawLoc, double totalLengthUnits, out double relPos)
    {
        string s = rawLoc.Trim();
        if (s.EndsWith('%'))
        {
            if (TryParseDouble(s[..^1], out double pct))
            {
                relPos = pct / 100.0;
                return true;
            }

            relPos = 0.0;
            return false;
        }

        if (s.StartsWith('%'))
        {
            if (TryParseDouble(s[1..], out double pct))
            {
                relPos = pct / 100.0;
                return true;
            }

            relPos = 0.0;
            return false;
        }

        if (TryParseDouble(s, out double absDist) && totalLengthUnits > 0.0)
        {
            relPos = absDist / totalLengthUnits;
            return true;
        }

        relPos = 0.0;
        return false;
    }

    private static bool IsReleaseToken(string token) => TryParseReleases(token, out _);

    private static bool IsMemberTypeOrTcToken(string token)
    {
        string u = token.Trim().ToUpperInvariant();
        return u is "FRAME" or "BEAM" or "COLUMN" or "BRACE" or "TRUSS"
            or "TENSIONONLY" or "TENSION_ONLY" or "TENSION"
            or "COMPRESSIONONLY" or "COMPRESSION_ONLY" or "COMPRESSION"
            or "BOTH";
    }

    private static bool TryParseReleases(string token, out EndReleases releases)
    {
        string s = token.Trim();
        string u = s.ToUpperInvariant();

        switch (u)
        {
            case "FIXED" or "FIX" or "F" or "NONE" or "000000":
                releases = EndReleases.Fixed;
                return true;
            case "PIN" or "PINNED" or "P" or "MOMENT" or "MOMENTS" or "MYMZ" or "M2M3" or "000011" or "BENPIN":
                releases = EndReleases.PinnedMoments;
                return true;
            case "TRUSS" or "TRUSSPIN" or "MXMYMZ" or "000111":
                releases = EndReleases.TrussPin;
                return true;
            case "ALL" or "FREE" or "111111":
                releases = new EndReleases(true, true, true, true, true, true);
                return true;
        }

        // 6-character mask of 0/1 in local DOF order: Fx, Fy, Fz, Mx, My, Mz
        if (s.Length == 6 && s.All(c => c is '0' or '1'))
        {
            releases = new EndReleases(
                ReleaseFx: s[0] == '1',
                ReleaseFy: s[1] == '1',
                ReleaseFz: s[2] == '1',
                ReleaseMx: s[3] == '1',
                ReleaseMy: s[4] == '1',
                ReleaseMz: s[5] == '1');
            return true;
        }

        // Explicit DOF name list (e.g., "Mz", "My,Mz", "FxMyMz")
        if (u.Contains("FX", StringComparison.Ordinal) || u.Contains("FY", StringComparison.Ordinal) ||
            u.Contains("FZ", StringComparison.Ordinal) || u.Contains("MX", StringComparison.Ordinal) ||
            u.Contains("MY", StringComparison.Ordinal) || u.Contains("MZ", StringComparison.Ordinal))
        {
            releases = new EndReleases(
                ReleaseFx: u.Contains("FX", StringComparison.Ordinal),
                ReleaseFy: u.Contains("FY", StringComparison.Ordinal),
                ReleaseFz: u.Contains("FZ", StringComparison.Ordinal),
                ReleaseMx: u.Contains("MX", StringComparison.Ordinal),
                ReleaseMy: u.Contains("MY", StringComparison.Ordinal),
                ReleaseMz: u.Contains("MZ", StringComparison.Ordinal));
            return true;
        }

        releases = EndReleases.Fixed;
        return false;
    }

    private static MaterialCategory MapMaterialCategory(string typeRaw, string materialName)
    {
        string t = typeRaw.Trim().ToUpperInvariant();
        if (t.Contains("COLD", StringComparison.Ordinal)) return MaterialCategory.ColdFormed;
        if (t.Contains("STEEL", StringComparison.Ordinal)) return MaterialCategory.Steel;
        if (t.Contains("CONC", StringComparison.Ordinal)) return MaterialCategory.Concrete;
        if (t.Contains("WOOD", StringComparison.Ordinal) || t.Contains("TIMB", StringComparison.Ordinal) || t.Contains("GLULAM", StringComparison.Ordinal))
            return MaterialCategory.Wood;
        if (t.Contains("ALUM", StringComparison.Ordinal)) return MaterialCategory.Aluminum;
        if (t.Contains("GEN", StringComparison.Ordinal) || t.Contains("OTHER", StringComparison.Ordinal)) return MaterialCategory.Other;

        string n = materialName.ToUpperInvariant();
        if (n.Contains("CONC", StringComparison.Ordinal) || n.Contains("PSI", StringComparison.Ordinal) || n.Contains("MPA", StringComparison.Ordinal))
            return MaterialCategory.Concrete;
        if (n.Contains("WOOD", StringComparison.Ordinal) || n.Contains("FIR", StringComparison.Ordinal) || n.Contains("PINE", StringComparison.Ordinal))
            return MaterialCategory.Wood;
        if (n.Contains("ALUM", StringComparison.Ordinal) || n.Contains("6061", StringComparison.Ordinal))
            return MaterialCategory.Aluminum;

        return MaterialCategory.Steel;
    }

    private static CrossSectionShapeType InferShapeType(string shapeLabel)
    {
        string u = shapeLabel.Trim().ToUpperInvariant();
        if (u.StartsWith('W') || u.StartsWith("HP", StringComparison.Ordinal) || u.StartsWith("IPE", StringComparison.Ordinal) ||
            u.StartsWith("HE", StringComparison.Ordinal) || u.Contains("ISHAPE", StringComparison.Ordinal))
            return CrossSectionShapeType.IShape;
        if (u.StartsWith("HSS", StringComparison.Ordinal) || u.Contains("TUBE", StringComparison.Ordinal) || u.Contains("BOX", StringComparison.Ordinal))
            return CrossSectionShapeType.Tube;
        if (u.StartsWith("PIPE", StringComparison.Ordinal))
            return CrossSectionShapeType.Pipe;
        if (u.StartsWith("RE", StringComparison.Ordinal))
            return CrossSectionShapeType.Rectangular;
        if (u.StartsWith("WT", StringComparison.Ordinal) || u.Contains("TEE", StringComparison.Ordinal))
            return CrossSectionShapeType.Tee;
        if (u.StartsWith('C') || u.StartsWith("MC", StringComparison.Ordinal) || u.StartsWith("UPN", StringComparison.Ordinal))
            return CrossSectionShapeType.Channel;
        if (u.StartsWith('L') && u.Contains('X', StringComparison.Ordinal))
            return CrossSectionShapeType.Angle;

        return CrossSectionShapeType.General;
    }

    private static bool IsKnownLoadCategoryToken(string token)
    {
        string u = token.Trim().ToUpperInvariant();
        return u is "DL" or "D" or "DEAD" or "SW"
            or "LL" or "L" or "LIVE"
            or "RL" or "LR" or "RLL" or "ROOF LIVE" or "ROOFLIVE"
            or "SL" or "S" or "SNOW"
            or "WL" or "W" or "WLX" or "WLZ" or "WIND"
            or "EL" or "E" or "ELX" or "ELZ" or "SEISMIC" or "EQ"
            or "T" or "THERMAL" or "TEMP"
            or "NONE" or "OTHER";
    }

    private static LoadCaseCategory MapLoadCaseCategory(string catRaw, out bool known)
    {
        known = true;
        switch (catRaw.Trim().ToUpperInvariant())
        {
            case "DL" or "D" or "DEAD" or "SW":
                return LoadCaseCategory.Dead;
            case "LL" or "L" or "LIVE":
                return LoadCaseCategory.Live;
            case "RL" or "LR" or "RLL" or "ROOF LIVE" or "ROOFLIVE":
                return LoadCaseCategory.RoofLive;
            case "SL" or "S" or "SNOW":
                return LoadCaseCategory.Snow;
            case "WL" or "W" or "WLX" or "WLZ" or "WIND":
                return LoadCaseCategory.Wind;
            case "EL" or "E" or "ELX" or "ELZ" or "SEISMIC" or "EQ":
                return LoadCaseCategory.Seismic;
            case "T" or "THERMAL" or "TEMP":
                return LoadCaseCategory.Thermal;
            case "NONE" or "OTHER":
                return LoadCaseCategory.Live;
            default:
                known = false;
                return LoadCaseCategory.Live;
        }
    }

    private static LoadCombinationType InferCombinationType(string comboName)
    {
        string u = comboName.ToUpperInvariant();
        if (u.Contains("ASD", StringComparison.Ordinal)) return LoadCombinationType.Asd;
        if (u.Contains("SERV", StringComparison.Ordinal) || u.Contains("SLS", StringComparison.Ordinal)) return LoadCombinationType.Service;
        return LoadCombinationType.Lrfd;
    }

    private static bool IsKnownSection(string normName) =>
        normName is "RISA3D" or "RISA-3D" or "RISA2D" or "RISA-2D"
            or "TITLE" or "PROJECT" or "PROJECT_INFO" or "GLOBAL_PARAMETERS"
            or "UNITS" or "NODES" or "BOUNDARY_CONDITIONS"
            or "MATERIALS" or "SECTION_SETS" or "MEMBERS" or "PLATES"
            or "BASIC_LOAD_CASES" or "JOINT_LOADS" or "POINT_LOADS"
            or "DISTRIBUTED_LOADS" or "LOAD_COMBINATIONS" or "END";

    private static void RecordProcessed(List<string> processed, string header)
    {
        if (!processed.Contains(header, StringComparer.OrdinalIgnoreCase))
        {
            processed.Add(header);
        }
    }

    private static string AllocateUniqueId<TValue>(string desiredId, Dictionary<string, TValue> existing)
    {
        if (!existing.ContainsKey(desiredId))
        {
            return desiredId;
        }

        int suffix = 2;
        while (existing.ContainsKey($"{desiredId}_{suffix}"))
        {
            suffix++;
        }

        return $"{desiredId}_{suffix}";
    }

    private static double ClampSmallBoundaryNoise(double value, double min, double max)
    {
        if (Math.Abs(value - min) <= 1e-7) return min;
        if (Math.Abs(value - max) <= 1e-7) return max;
        return value;
    }

    private static double? GetFieldOptionalDouble(RisaRecord rec, int index) =>
        index >= 0 && index < rec.Fields.Count ? ParseOptionalDouble(rec.Fields[index]) : null;

    private static bool TryParseDouble(string raw, out double value) =>
        double.TryParse(raw.Trim(), NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out value);

    private static double? ParseOptionalDouble(string raw) =>
        TryParseDouble(raw, out double v) ? v : null;

    private static double? ParseOptionalPositive(string raw) =>
        TryParseDouble(raw, out double v) && v > 0.0 ? v : null;
}
