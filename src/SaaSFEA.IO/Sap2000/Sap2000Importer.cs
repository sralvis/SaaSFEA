using System.Collections.Immutable;
using System.Globalization;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;
using SaaSFEA.IO.Catalogs;

namespace SaaSFEA.IO.Sap2000;

/// <summary>
/// Client-side parser for CSI SAP2000 text files (<c>.s2k</c> and <c>$2k</c>),
/// converting SAP2000 <c>TABLE:</c> blocks into a canonical SI <see cref="StructuralModel"/>
/// and an <see cref="ImportReport"/> with mapped entity counts and line-level warnings.
/// </summary>
public static class Sap2000Importer
{
    private const double StandardGravity = 9.80665;

    private sealed class MaterialBuilder
    {
        public required string Id { get; init; }
        public int FirstLine { get; init; }
        public string? Type { get; set; }
        public string? SymType { get; set; }
        public double? UnitWeight { get; set; }
        public double? UnitMass { get; set; }
        public double? E1 { get; set; }
        public double? E2 { get; set; }
        public double? E3 { get; set; }
        public double? U12 { get; set; }
        public double? U13 { get; set; }
        public double? U23 { get; set; }
        public double? G12 { get; set; }
        public double? G13 { get; set; }
        public double? G23 { get; set; }
        public double? A1 { get; set; }
        public double? A2 { get; set; }
        public double? A3 { get; set; }
        public double? Fy { get; set; }
        public double? Fu { get; set; }
        public double? Fc { get; set; }
    }

    private sealed class FrameBuilder
    {
        public required string Id { get; init; }
        public required int LineNumber { get; init; }
        public required string JointI { get; init; }
        public required string JointJ { get; init; }
        public string? SectionId { get; set; }
        public string? MaterialId { get; set; }
        public double RollAngleDegrees { get; set; }
        public EndReleases StartReleases { get; set; } = EndReleases.Fixed;
        public EndReleases EndReleases { get; set; } = EndReleases.Fixed;
    }

    private sealed class ComboBuilder
    {
        public required string Name { get; init; }
        public required int FirstLine { get; init; }
        public string ComboType { get; set; } = "Linear Add";
        public List<LoadCaseFactor> Factors { get; } = [];
    }

    /// <summary>
    /// Parses a SAP2000 <c>.s2k</c> or <c>$2k</c> text string into a <see cref="Sap2000ImportResult"/>.
    /// </summary>
    /// <param name="content">Full contents of the <c>.s2k</c> or <c>$2k</c> file.</param>
    /// <param name="options">Optional import configuration.</param>
    public static Sap2000ImportResult Import(string content, Sap2000ImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        using var reader = new StringReader(content);
        return Import(reader, options);
    }

    /// <summary>
    /// Parses a SAP2000 <c>.s2k</c> or <c>$2k</c> stream/reader into a <see cref="Sap2000ImportResult"/>.
    /// </summary>
    /// <param name="reader">Text reader positioned at the start of the SAP2000 text file.</param>
    /// <param name="options">Optional import configuration.</param>
    public static Sap2000ImportResult Import(TextReader reader, Sap2000ImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        options ??= Sap2000ImportOptions.Default;

        var warnings = new List<ImportWarning>();
        List<Sap2000TableBlock> tables = Sap2000TableLexer.Parse(reader, warnings);

        var tablesProcessed = new List<string>();
        var unrecognizedTables = new List<string>();

        // Pass 1: PROGRAM CONTROL & PROJECT INFORMATION
        (Sap2000UnitContext units, string? title) = ParseControlAndMetadata(
            tables, options, warnings, tablesProcessed);

        // Pass 2: Definitions (Nodes, Materials, CrossSections, LoadCases)
        var nodes = new Dictionary<string, StructuralNode>(StringComparer.Ordinal);
        var materialBuilders = new Dictionary<string, MaterialBuilder>(StringComparer.OrdinalIgnoreCase);
        var sections = new Dictionary<string, CrossSection>(StringComparer.OrdinalIgnoreCase);
        var sectionDefaultMaterials = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var loadCases = new Dictionary<string, LoadCase>(StringComparer.OrdinalIgnoreCase);

        foreach (Sap2000TableBlock table in tables)
        {
            string normName = NormalizeTableName(table.Name);
            if (IsControlOrMetadataTable(normName))
            {
                continue;
            }

            if (normName == "JOINT COORDINATES")
            {
                RecordProcessed(tablesProcessed, table.Name);
                ParseJointCoordinates(table, units, options.CoordinateMapping, nodes, warnings);
            }
            else if (IsMaterialTable(normName))
            {
                RecordProcessed(tablesProcessed, table.Name);
                AccumulateMaterialRows(table, normName, units, materialBuilders, warnings);
            }
            else if (IsFrameSectionPropertiesTable(normName))
            {
                RecordProcessed(tablesProcessed, table.Name);
                ParseFrameSections(table, units, options, sections, sectionDefaultMaterials, warnings);
            }
            else if (normName == "LOAD PATTERN DEFINITIONS")
            {
                RecordProcessed(tablesProcessed, table.Name);
                ParseLoadPatterns(table, loadCases, warnings);
            }
        }

        Dictionary<string, Material> materials = BuildMaterials(materialBuilders, warnings);

        // Pass 3: Supports, Connectivity (Frame + Area), Section/Axis Assignments, Frame Releases
        var supports = new Dictionary<string, NodalSupport>(StringComparer.Ordinal);
        var frameBuilders = new Dictionary<string, FrameBuilder>(StringComparer.Ordinal);
        int areaElementsSkipped = 0;

        foreach (Sap2000TableBlock table in tables)
        {
            string normName = NormalizeTableName(table.Name);
            if (normName == "JOINT RESTRAINT ASSIGNMENTS")
            {
                RecordProcessed(tablesProcessed, table.Name);
                ParseJointRestraints(table, options.CoordinateMapping, nodes, supports, warnings);
            }
            else if (normName == "CONNECTIVITY - FRAME")
            {
                RecordProcessed(tablesProcessed, table.Name);
                ParseFrameConnectivity(table, frameBuilders, warnings);
            }
            else if (normName == "CONNECTIVITY - AREA")
            {
                RecordProcessed(tablesProcessed, table.Name);
                areaElementsSkipped += ParseAreaConnectivityWarnings(table, nodes, warnings);
            }
        }

        foreach (Sap2000TableBlock table in tables)
        {
            string normName = NormalizeTableName(table.Name);
            if (normName == "FRAME SECTION ASSIGNMENTS")
            {
                RecordProcessed(tablesProcessed, table.Name);
                ApplyFrameSectionAssignments(table, frameBuilders, warnings);
            }
            else if (IsFrameLocalAxesTable(normName))
            {
                RecordProcessed(tablesProcessed, table.Name);
                ApplyFrameLocalAxes(table, frameBuilders, warnings);
            }
            else if (IsFrameReleasesTable(normName))
            {
                RecordProcessed(tablesProcessed, table.Name);
                ApplyFrameReleases(table, frameBuilders, warnings);
            }
        }

        Dictionary<string, FrameMember> members = BuildMembers(
            frameBuilders, nodes, materials, sections, sectionDefaultMaterials, options, warnings);

        // Pass 4: Loads & Combinations
        var nodalLoads = new Dictionary<string, NodalLoad>(StringComparer.Ordinal);
        var memberPointLoads = new Dictionary<string, MemberPointLoad>(StringComparer.Ordinal);
        var memberDistLoads = new Dictionary<string, MemberDistributedLoad>(StringComparer.Ordinal);
        var loadCombinations = new Dictionary<string, LoadCombination>(StringComparer.Ordinal);

        foreach (Sap2000TableBlock table in tables)
        {
            string normName = NormalizeTableName(table.Name);
            if (normName == "JOINT LOADS - FORCE")
            {
                RecordProcessed(tablesProcessed, table.Name);
                ParseJointLoadsForce(table, units, options.CoordinateMapping, nodes, loadCases, nodalLoads, warnings);
            }
            else if (normName == "FRAME LOADS - DISTRIBUTED")
            {
                RecordProcessed(tablesProcessed, table.Name);
                ParseFrameLoadsDistributed(
                    table, units, options.CoordinateMapping, nodes, members, loadCases, memberDistLoads, warnings);
            }
            else if (normName == "FRAME LOADS - POINT")
            {
                RecordProcessed(tablesProcessed, table.Name);
                ParseFrameLoadsPoint(
                    table, units, options.CoordinateMapping, nodes, members, loadCases, memberPointLoads, warnings);
            }
            else if (normName == "COMBINATION DEFINITIONS")
            {
                RecordProcessed(tablesProcessed, table.Name);
                ParseCombinationDefinitions(table, loadCases, loadCombinations, warnings);
            }
            else if (!IsKnownTable(normName))
            {
                if (!unrecognizedTables.Contains(table.Name, StringComparer.OrdinalIgnoreCase))
                {
                    unrecognizedTables.Add(table.Name);
                    warnings.Add(new ImportWarning(
                        table.HeaderLineNumber,
                        "SAP_UNSUPPORTED_TABLE",
                        table.Name,
                        $"Table '{table.Name}' is not supported by the SAP2000 importer and was ignored ({table.Rows.Count} row(s))."));
                }
            }
        }

        StructuralModel model = new()
        {
            Metadata = new StructuralModelMetadata
            {
                Title = string.IsNullOrWhiteSpace(title)
                    ? (options.DefaultTitle ?? "Imported SAP2000 Model")
                    : title,
                DisplayUnitPreset = units.ClosestPreset,
            },
            Nodes = nodes.ToImmutableDictionary(StringComparer.Ordinal),
            Materials = materials.ToImmutableDictionary(StringComparer.Ordinal),
            CrossSections = sections.ToImmutableDictionary(StringComparer.Ordinal),
            Members = members.ToImmutableDictionary(StringComparer.Ordinal),
            Supports = supports.ToImmutableDictionary(StringComparer.Ordinal),
            LoadCases = loadCases.ToImmutableDictionary(StringComparer.Ordinal),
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
            SourceFormat = "SAP2000 (.s2k/$2k)",
            DetectedUnits = units.CurrUnitsLabel,
            MappedUnitPreset = units.ClosestPreset,
            EntityCounts = counts,
            TablesProcessed = tablesProcessed,
            UnrecognizedTables = unrecognizedTables,
            Warnings = warnings,
        };

        return new Sap2000ImportResult(model, report);
    }

    private static (Sap2000UnitContext Units, string? Title) ParseControlAndMetadata(
        List<Sap2000TableBlock> tables,
        Sap2000ImportOptions options,
        List<ImportWarning> warnings,
        List<string> tablesProcessed)
    {
        Sap2000UnitContext? units = null;
        string? title = null;

        foreach (Sap2000TableBlock table in tables)
        {
            string norm = NormalizeTableName(table.Name);
            if (norm == "PROGRAM CONTROL")
            {
                RecordProcessed(tablesProcessed, table.Name);
                foreach (Sap2000TableRow row in table.Rows)
                {
                    if (TryGetString(row.Fields, out string rawUnits, "CurrUnits", "Units"))
                    {
                        if (Sap2000UnitContext.TryParse(rawUnits, out Sap2000UnitContext parsed))
                        {
                            units = parsed;
                        }
                        else
                        {
                            warnings.Add(new ImportWarning(
                                row.LineNumber,
                                "SAP_UNRECOGNIZED_UNITS",
                                table.Name,
                                $"Unrecognized CurrUnits '{rawUnits}'; defaulting to '{Sap2000UnitContext.Default.CurrUnitsLabel}'."));
                        }
                    }
                }
            }
            else if (norm == "PROJECT INFORMATION")
            {
                RecordProcessed(tablesProcessed, table.Name);
                foreach (Sap2000TableRow row in table.Rows)
                {
                    if (TryGetString(row.Fields, out string projTitle, "ModelName", "ProjectName", "Title"))
                    {
                        title = projTitle;
                    }
                }
            }
        }

        if (units is null)
        {
            units = Sap2000UnitContext.Default;
            warnings.Add(new ImportWarning(
                0,
                "SAP_DEFAULT_UNITS_ASSUMED",
                "PROGRAM CONTROL",
                $"No PROGRAM CONTROL CurrUnits found; assumed '{units.CurrUnitsLabel}'."));
        }

        return (units, title ?? options.DefaultTitle);
    }

    private static void ParseJointCoordinates(
        Sap2000TableBlock table,
        Sap2000UnitContext units,
        Sap2000CoordinateMapping mapping,
        Dictionary<string, StructuralNode> nodes,
        List<ImportWarning> warnings)
    {
        foreach (Sap2000TableRow row in table.Rows)
        {
            if (!TryGetString(row.Fields, out string jointId, "Joint", "Node", "ID"))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FIELD", table.Name, "JOINT COORDINATES row is missing 'Joint' identifier."));
                continue;
            }

            string coordSys = GetStringOrDefault(row.Fields, "GLOBAL", "CoordSys");
            string coordType = GetStringOrDefault(row.Fields, "Cartesian", "CoordType");

            double xSap, ySap, zSap;
            if (!coordSys.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase) &&
                TryReadDouble(row.Fields, out double gx, "GlobalX") &&
                TryReadDouble(row.Fields, out double gy, "GlobalY") &&
                TryReadDouble(row.Fields, out double gz, "GlobalZ"))
            {
                xSap = gx;
                ySap = gy;
                zSap = gz;
            }
            else
            {
                if (!coordSys.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase))
                {
                    warnings.Add(new ImportWarning(
                        row.LineNumber,
                        "SAP_NONGLOBAL_COORDSYS",
                        table.Name,
                        $"Joint '{jointId}' uses non-global CoordSys '{coordSys}' without GlobalX/Y/Z; coordinates treated as GLOBAL."));
                }

                if (coordType.Equals("Cylindrical", StringComparison.OrdinalIgnoreCase))
                {
                    if (!TryReadDouble(row.Fields, out double radius, "XorR", "R", "Radius") ||
                        !TryReadDouble(row.Fields, out double thetaDeg, "Y", "Theta", "Angle") ||
                        !TryReadDouble(row.Fields, out zSap, "Z"))
                    {
                        warnings.Add(new ImportWarning(
                            row.LineNumber,
                            "SAP_INVALID_COORDINATE",
                            table.Name,
                            $"Joint '{jointId}' has invalid cylindrical coordinates (expected XorR, Y/Theta, Z)."));
                        continue;
                    }

                    double thetaRad = thetaDeg * Math.PI / 180.0;
                    xSap = radius * Math.Cos(thetaRad);
                    ySap = radius * Math.Sin(thetaRad);
                }
                else
                {
                    if (!coordType.Equals("Cartesian", StringComparison.OrdinalIgnoreCase))
                    {
                        warnings.Add(new ImportWarning(
                            row.LineNumber,
                            "SAP_UNSUPPORTED_COORDTYPE",
                            table.Name,
                            $"Joint '{jointId}' has unsupported CoordType '{coordType}'; treating coordinates as Cartesian."));
                    }

                    double? xOpt = ReadOptionalDouble(row.Fields, "XorR", "X");
                    double? yOpt = ReadOptionalDouble(row.Fields, "Y");
                    double? zOpt = ReadOptionalDouble(row.Fields, "Z");
                    if (!xOpt.HasValue && !yOpt.HasValue && !zOpt.HasValue)
                    {
                        warnings.Add(new ImportWarning(
                            row.LineNumber,
                            "SAP_INVALID_COORDINATE",
                            table.Name,
                            $"Joint '{jointId}' is missing Cartesian coordinate fields."));
                        continue;
                    }

                    xSap = xOpt ?? 0.0;
                    ySap = yOpt ?? 0.0;
                    zSap = zOpt ?? 0.0;
                }
            }

            if (!double.IsFinite(xSap) || !double.IsFinite(ySap) || !double.IsFinite(zSap))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_INVALID_NUMBER", table.Name, $"Joint '{jointId}' has non-finite coordinates."));
                continue;
            }

            (double xM, double yM, double zM) = MapVectorToSaaSFEA(
                xSap * units.LengthToMeters,
                ySap * units.LengthToMeters,
                zSap * units.LengthToMeters,
                mapping);

            if (nodes.ContainsKey(jointId))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_DUPLICATE_JOINT", table.Name, $"Duplicate Joint '{jointId}'; later definition overwrites earlier."));
            }

            nodes[jointId] = new StructuralNode(jointId, Length.FromMeters(xM), Length.FromMeters(yM), Length.FromMeters(zM));
        }
    }

    private static void AccumulateMaterialRows(
        Sap2000TableBlock table,
        string normTableName,
        Sap2000UnitContext units,
        Dictionary<string, MaterialBuilder> builders,
        List<ImportWarning> warnings)
    {
        foreach (Sap2000TableRow row in table.Rows)
        {
            if (!TryGetString(row.Fields, out string matName, "Material", "MatName"))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FIELD", table.Name, "Material row is missing 'Material' identifier."));
                continue;
            }

            if (!builders.TryGetValue(matName, out MaterialBuilder? builder))
            {
                builder = new MaterialBuilder { Id = matName, FirstLine = row.LineNumber };
                builders[matName] = builder;
            }

            if (TryGetString(row.Fields, out string matType, "Type", "MatType"))
            {
                builder.Type = matType;
            }

            if (TryGetString(row.Fields, out string symType, "SymType"))
            {
                builder.SymType = symType;
            }

            if (ReadOptionalDouble(row.Fields, "UnitWeight") is double uw)
            {
                builder.UnitWeight = uw * units.UnitWeightToNewtonsPerCubicMeter;
            }

            if (ReadOptionalDouble(row.Fields, "UnitMass") is double um)
            {
                builder.UnitMass = um * units.UnitMassToKgPerCubicMeter;
            }

            if (ReadOptionalDouble(row.Fields, "E1", "E") is double e1)
            {
                builder.E1 = e1 * units.StressToPascals;
            }

            if (ReadOptionalDouble(row.Fields, "E2") is double e2)
            {
                builder.E2 = e2 * units.StressToPascals;
            }

            if (ReadOptionalDouble(row.Fields, "E3") is double e3)
            {
                builder.E3 = e3 * units.StressToPascals;
            }

            if (ReadOptionalDouble(row.Fields, "U12", "Nu") is double u12)
            {
                builder.U12 = u12;
            }

            if (ReadOptionalDouble(row.Fields, "U13") is double u13)
            {
                builder.U13 = u13;
            }

            if (ReadOptionalDouble(row.Fields, "U23") is double u23)
            {
                builder.U23 = u23;
            }

            if (ReadOptionalDouble(row.Fields, "G12", "G") is double g12)
            {
                builder.G12 = g12 * units.StressToPascals;
            }

            if (ReadOptionalDouble(row.Fields, "G13") is double g13)
            {
                builder.G13 = g13 * units.StressToPascals;
            }

            if (ReadOptionalDouble(row.Fields, "G23") is double g23)
            {
                builder.G23 = g23 * units.StressToPascals;
            }

            if (ReadOptionalDouble(row.Fields, "A1", "Alpha") is double a1)
            {
                builder.A1 = a1 * units.ThermalAlphaToPerKelvin;
            }

            if (ReadOptionalDouble(row.Fields, "A2") is double a2)
            {
                builder.A2 = a2 * units.ThermalAlphaToPerKelvin;
            }

            if (ReadOptionalDouble(row.Fields, "A3") is double a3)
            {
                builder.A3 = a3 * units.ThermalAlphaToPerKelvin;
            }

            if (ReadOptionalDouble(row.Fields, "Fy") is double fy)
            {
                builder.Fy = fy * units.StressToPascals;
            }

            if (ReadOptionalDouble(row.Fields, "Fu") is double fu)
            {
                builder.Fu = fu * units.StressToPascals;
            }

            if (ReadOptionalDouble(row.Fields, "Fc") is double fc)
            {
                builder.Fc = fc * units.StressToPascals;
            }

            _ = normTableName;
        }
    }

    private static Dictionary<string, Material> BuildMaterials(
        Dictionary<string, MaterialBuilder> builders,
        List<ImportWarning> warnings)
    {
        var result = new Dictionary<string, Material>(StringComparer.Ordinal);
        foreach (MaterialBuilder b in builders.Values)
        {
            MaterialCategory category = MapMaterialCategory(b.Type, b.Id);
            double density = b.UnitMass is > 0.0
                ? b.UnitMass.Value
                : (b.UnitWeight is > 0.0 ? b.UnitWeight.Value / StandardGravity : 0.0);
            if (density < 0.0 || !double.IsFinite(density))
            {
                warnings.Add(new ImportWarning(
                    b.FirstLine, "SAP_INVALID_MATERIAL_DENSITY", "MATERIAL PROPERTIES 02",
                    $"Material '{b.Id}' has negative or non-finite density; clamped to 0."));
                density = 0.0;
            }

            double e1 = b.E1 ?? 0.0;
            if (e1 <= 0.0 || !double.IsFinite(e1))
            {
                if (ShapeCatalogService.Default.TryCreateMaterial(b.Id, out Material? catalogMat, b.Id) && catalogMat is not null)
                {
                    result[b.Id] = catalogMat;
                    continue;
                }

                warnings.Add(new ImportWarning(
                    b.FirstLine, "SAP_MISSING_ELASTIC_MODULUS", "MATERIAL PROPERTIES 02",
                    $"Material '{b.Id}' is missing positive E1; skipped."));
                continue;
            }

            double defaultNu = category == MaterialCategory.Concrete ? 0.2 : 0.3;
            double nu12 = b.U12 ?? defaultNu;
            double alpha1 = Math.Max(0.0, b.A1 ?? 1.17e-5);
            Stress? fy = b.Fy is > 0.0 ? Stress.FromPascals(b.Fy.Value) : null;
            Stress? fu = b.Fu is > 0.0 ? Stress.FromPascals(b.Fu.Value) : null;
            Stress? fc = b.Fc is > 0.0 ? Stress.FromPascals(b.Fc.Value) : null;

            bool isOrthotropic = string.Equals(b.SymType, "Orthotropic", StringComparison.OrdinalIgnoreCase) ||
                                 (b.E2 is > 0.0 && Math.Abs(b.E2.Value - e1) > 1e-6 * e1) ||
                                 (b.E3 is > 0.0 && Math.Abs(b.E3.Value - e1) > 1e-6 * e1);

            if (isOrthotropic)
            {
                double e2 = b.E2 is > 0.0 ? b.E2.Value : e1;
                double e3 = b.E3 is > 0.0 ? b.E3.Value : e1;
                double u12 = ClampPoisson(nu12, -0.99, 0.98, defaultNu, b, warnings);
                double u23 = ClampPoisson(b.U23 ?? u12, -0.99, 0.98, defaultNu, b, warnings);
                double u13 = ClampPoisson(b.U13 ?? u12, -0.99, 0.98, defaultNu, b, warnings);
                double g12 = b.G12 is > 0.0 ? b.G12.Value : e1 / (2.0 * (1.0 + u12));
                double g23 = b.G23 is > 0.0 ? b.G23.Value : g12;
                double g13 = b.G13 is > 0.0 ? b.G13.Value : g12;

                result[b.Id] = new OrthotropicMaterial(
                    b.Id,
                    b.Id,
                    category,
                    Stress.FromPascals(e1),
                    Stress.FromPascals(e2),
                    Stress.FromPascals(e3),
                    u12,
                    u23,
                    u13,
                    Stress.FromPascals(g12),
                    Stress.FromPascals(g23),
                    Stress.FromPascals(g13),
                    density,
                    alpha1,
                    Math.Max(0.0, b.A2 ?? alpha1),
                    Math.Max(0.0, b.A3 ?? alpha1))
                {
                    YieldStrength = fy,
                    UltimateStrength = fu,
                    CompressiveStrength = fc,
                };
            }
            else
            {
                double u12 = ClampPoisson(nu12, -0.99, 0.499, defaultNu, b, warnings);
                Stress? explicitG = b.G12 is > 0.0 ? Stress.FromPascals(b.G12.Value) : null;

                result[b.Id] = new IsotropicMaterial(
                    b.Id,
                    b.Id,
                    category,
                    Stress.FromPascals(e1),
                    u12,
                    density,
                    alpha1,
                    explicitG)
                {
                    YieldStrength = fy,
                    UltimateStrength = fu,
                    CompressiveStrength = fc,
                };
            }
        }

        return result;
    }

    private static double ClampPoisson(
        double value,
        double min,
        double max,
        double fallback,
        MaterialBuilder builder,
        List<ImportWarning> warnings)
    {
        if (double.IsFinite(value) && value > min && value < max)
        {
            return value;
        }

        warnings.Add(new ImportWarning(
            builder.FirstLine,
            "SAP_INVALID_POISSON",
            "MATERIAL PROPERTIES 02",
            $"Material '{builder.Id}' Poisson's ratio {value} is outside valid bounds; substituted {fallback}."));
        return fallback;
    }

    private static void ParseFrameSections(
        Sap2000TableBlock table,
        Sap2000UnitContext units,
        Sap2000ImportOptions options,
        Dictionary<string, CrossSection> sections,
        Dictionary<string, string> sectionDefaultMaterials,
        List<ImportWarning> warnings)
    {
        foreach (Sap2000TableRow row in table.Rows)
        {
            if (!TryGetString(row.Fields, out string secName, "SectionName", "AnalSect", "Section"))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FIELD", table.Name, "Frame section row is missing 'SectionName'."));
                continue;
            }

            if (TryGetString(row.Fields, out string matName, "Material", "MatProp") &&
                !matName.Equals("None", StringComparison.OrdinalIgnoreCase))
            {
                sectionDefaultMaterials[secName] = matName;
            }

            string shapeRaw = GetStringOrDefault(row.Fields, "General", "Shape");
            CrossSectionShapeType shapeType = MapShapeType(shapeRaw);

            double? t3 = PositiveOptional(ReadOptionalDouble(row.Fields, "t3"), units.LengthToMeters);
            double? t2 = PositiveOptional(ReadOptionalDouble(row.Fields, "t2"), units.LengthToMeters);
            double? tf = PositiveOptional(ReadOptionalDouble(row.Fields, "tf"), units.LengthToMeters);
            double? tw = PositiveOptional(ReadOptionalDouble(row.Fields, "tw"), units.LengthToMeters);

            CrossSectionDimensions? dims = (t2.HasValue || t3.HasValue || tf.HasValue || tw.HasValue)
                ? new CrossSectionDimensions(
                    Width: t2.HasValue ? Length.FromMeters(t2.Value) : null,
                    Depth: t3.HasValue ? Length.FromMeters(t3.Value) : null,
                    WallThickness: shapeType is CrossSectionShapeType.Pipe or CrossSectionShapeType.Tube or CrossSectionShapeType.Angle
                        ? (tw ?? tf) is double wall ? Length.FromMeters(wall) : null
                        : null,
                    FlangeThickness: tf.HasValue ? Length.FromMeters(tf.Value) : null,
                    WebThickness: shapeType is CrossSectionShapeType.Pipe or CrossSectionShapeType.Tube or CrossSectionShapeType.Angle
                        ? null
                        : (tw.HasValue ? Length.FromMeters(tw.Value) : null))
                : null;

            double areaM2 = (ReadOptionalDouble(row.Fields, "Area", "A") ?? 0.0) * units.AreaToSquareMeters;
            double i33M4 = (ReadOptionalDouble(row.Fields, "I33", "Iz") ?? 0.0) * units.InertiaToMetersToFourth;
            double i22M4 = (ReadOptionalDouble(row.Fields, "I22", "Iy") ?? 0.0) * units.InertiaToMetersToFourth;
            double jM4 = Math.Max(0.0, (ReadOptionalDouble(row.Fields, "TorsConst", "J") ?? 0.0) * units.InertiaToMetersToFourth);
            double as2M2 = Math.Max(0.0, (ReadOptionalDouble(row.Fields, "AS2", "Avy") ?? 0.0) * units.AreaToSquareMeters);
            double as3M2 = Math.Max(0.0, (ReadOptionalDouble(row.Fields, "AS3", "Avz") ?? 0.0) * units.AreaToSquareMeters);
            double s33M3 = Math.Max(0.0, (ReadOptionalDouble(row.Fields, "S33", "Sz") ?? 0.0) * units.SectionModulusToCubicMeters);
            double s22M3 = Math.Max(0.0, (ReadOptionalDouble(row.Fields, "S22", "Sy") ?? 0.0) * units.SectionModulusToCubicMeters);
            double z33M3 = Math.Max(0.0, (ReadOptionalDouble(row.Fields, "Z33", "Zz") ?? 0.0) * units.SectionModulusToCubicMeters);
            double z22M3 = Math.Max(0.0, (ReadOptionalDouble(row.Fields, "Z22", "Zy") ?? 0.0) * units.SectionModulusToCubicMeters);
            double cwM6 = Math.Max(0.0, (ReadOptionalDouble(row.Fields, "Cw") ?? 0.0) * units.WarpingToMetersToSixth);

            if (areaM2 > 0.0 && i33M4 > 0.0 && i22M4 <= 0.0)
            {
                i22M4 = i33M4;
                warnings.Add(new ImportWarning(
                    row.LineNumber,
                    "SAP_DEFAULT_I22_ASSUMED",
                    table.Name,
                    $"Frame section '{secName}' omitted I22; defaulted I22 to I33."));
            }

            if (areaM2 > 0.0 && i33M4 > 0.0 && i22M4 > 0.0)
            {
                sections[secName] = new CrossSection(
                    id: secName,
                    name: secName,
                    shapeType: shapeType,
                    area: Area.FromSquareMeters(areaM2),
                    inertiaY: Inertia.FromMetersToFourth(i22M4),
                    inertiaZ: Inertia.FromMetersToFourth(i33M4),
                    torsionalConstant: Inertia.FromMetersToFourth(jM4),
                    shearAreaY: as2M2 > 0.0 ? Area.FromSquareMeters(as2M2) : Area.FromSquareMeters(areaM2),
                    shearAreaZ: as3M2 > 0.0 ? Area.FromSquareMeters(as3M2) : Area.FromSquareMeters(areaM2),
                    sectionModulusY: SectionModulus.FromCubicMeters(s22M3),
                    sectionModulusZ: SectionModulus.FromCubicMeters(s33M3),
                    plasticModulusY: SectionModulus.FromCubicMeters(z22M3 > 0.0 ? z22M3 : s22M3),
                    plasticModulusZ: SectionModulus.FromCubicMeters(z33M3 > 0.0 ? z33M3 : s33M3),
                    warpingConstantM6: cwM6)
                {
                    Dimensions = dims,
                };
                continue;
            }

            if (TryCreateParametricSection(secName, shapeRaw, shapeType, t3, t2, tf, tw, out CrossSection? parametric) &&
                parametric is not null)
            {
                sections[secName] = parametric;
                continue;
            }

            if (options.UseEmbeddedCatalogFallback &&
                ShapeCatalogService.Default.TryCreateCrossSection(secName, out CrossSection? catalogSec, secName) &&
                catalogSec is not null)
            {
                sections[secName] = catalogSec;
                continue;
            }

            warnings.Add(new ImportWarning(
                row.LineNumber,
                "SAP_INCOMPLETE_SECTION",
                table.Name,
                $"Frame section '{secName}' lacks positive Area/I33/I22 and valid parametric dimensions or catalog match; skipped."));
        }
    }

    private static bool TryCreateParametricSection(
        string secName,
        string shapeRaw,
        CrossSectionShapeType shapeType,
        double? t3,
        double? t2,
        double? tf,
        double? tw,
        out CrossSection? section)
    {
        section = null;
        try
        {
            if (shapeRaw.Equals("Circle", StringComparison.OrdinalIgnoreCase) && t3 is > 0.0)
            {
                double d = t3.Value;
                double area = Math.PI * d * d * 0.25;
                double i = Math.PI * Math.Pow(d, 4) / 64.0;
                double s = Math.PI * Math.Pow(d, 3) / 32.0;
                double z = Math.Pow(d, 3) / 6.0;
                section = new CrossSection(
                    secName, secName, CrossSectionShapeType.General,
                    Area.FromSquareMeters(area),
                    Inertia.FromMetersToFourth(i), Inertia.FromMetersToFourth(i), Inertia.FromMetersToFourth(2.0 * i),
                    Area.FromSquareMeters(0.9 * area), Area.FromSquareMeters(0.9 * area),
                    SectionModulus.FromCubicMeters(s), SectionModulus.FromCubicMeters(s),
                    SectionModulus.FromCubicMeters(z), SectionModulus.FromCubicMeters(z))
                {
                    Dimensions = new CrossSectionDimensions(Width: Length.FromMeters(d), Depth: Length.FromMeters(d)),
                };
                return true;
            }

            switch (shapeType)
            {
                case CrossSectionShapeType.Rectangular when t2 is > 0.0 && t3 is > 0.0:
                    section = CrossSection.CreateRectangular(secName, secName, Length.FromMeters(t2.Value), Length.FromMeters(t3.Value));
                    return true;
                case CrossSectionShapeType.Pipe when t3 is > 0.0 && tw is > 0.0:
                    section = CrossSection.CreatePipe(secName, secName, Length.FromMeters(t3.Value), Length.FromMeters(tw.Value));
                    return true;
                case CrossSectionShapeType.Tube when t2 is > 0.0 && t3 is > 0.0 && (tf ?? tw) is > 0.0:
                    section = CrossSection.CreateTube(secName, secName, Length.FromMeters(t2.Value), Length.FromMeters(t3.Value), Length.FromMeters((tf ?? tw)!.Value));
                    return true;
                case CrossSectionShapeType.IShape when t3 is > 0.0 && t2 is > 0.0 && tf is > 0.0 && tw is > 0.0:
                    section = CrossSection.CreateIShape(secName, secName, Length.FromMeters(t3.Value), Length.FromMeters(t2.Value), Length.FromMeters(tf.Value), Length.FromMeters(tw.Value));
                    return true;
                case CrossSectionShapeType.Channel when t3 is > 0.0 && t2 is > 0.0 && tf is > 0.0 && tw is > 0.0:
                    section = CrossSection.CreateChannel(secName, secName, Length.FromMeters(t3.Value), Length.FromMeters(t2.Value), Length.FromMeters(tf.Value), Length.FromMeters(tw.Value));
                    return true;
                case CrossSectionShapeType.Angle when t3 is > 0.0 && t2 is > 0.0 && (tf ?? tw) is > 0.0:
                    section = CrossSection.CreateAngle(secName, secName, Length.FromMeters(t3.Value), Length.FromMeters(t2.Value), Length.FromMeters((tf ?? tw)!.Value));
                    return true;
                case CrossSectionShapeType.Tee when t3 is > 0.0 && t2 is > 0.0 && tf is > 0.0 && tw is > 0.0:
                    section = CrossSection.CreateTee(secName, secName, Length.FromMeters(t3.Value), Length.FromMeters(t2.Value), Length.FromMeters(tf.Value), Length.FromMeters(tw.Value));
                    return true;
                default:
                    return false;
            }
        }
        catch (ArgumentException)
        {
            section = null;
            return false;
        }
    }

    private static void ParseLoadPatterns(
        Sap2000TableBlock table,
        Dictionary<string, LoadCase> loadCases,
        List<ImportWarning> warnings)
    {
        foreach (Sap2000TableRow row in table.Rows)
        {
            if (!TryGetString(row.Fields, out string patName, "LoadPat", "Name"))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FIELD", table.Name, "LOAD PATTERN DEFINITIONS row is missing 'LoadPat'."));
                continue;
            }

            string designType = GetStringOrDefault(row.Fields, "OTHER", "DesignType");
            LoadCaseCategory category = MapLoadCaseCategory(designType, out bool knownType);
            if (!knownType)
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber,
                    "SAP_UNKNOWN_LOAD_DESIGN_TYPE",
                    table.Name,
                    $"Load pattern '{patName}' has DesignType '{designType}'; mapped to '{category}'."));
            }

            double selfWtMult = ReadOptionalDouble(row.Fields, "SelfWtMult") ?? 0.0;
            if (!double.IsFinite(selfWtMult))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_INVALID_NUMBER", table.Name, $"Load pattern '{patName}' has non-finite SelfWtMult; defaulted to 0."));
                selfWtMult = 0.0;
            }

            if (TryGetString(row.Fields, out string autoLoad, "AutoLoad") &&
                !autoLoad.Equals("None", StringComparison.OrdinalIgnoreCase) &&
                !autoLoad.Equals("N.A.", StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber,
                    "SAP_AUTOLOAD_IGNORED",
                    table.Name,
                    $"Load pattern '{patName}' specifies AutoLoad '{autoLoad}'; automatic code load generation is not evaluated client-side."));
            }

            loadCases[patName] = new LoadCase(patName, patName, category, selfWtMult);
        }
    }

    private static void ParseJointRestraints(
        Sap2000TableBlock table,
        Sap2000CoordinateMapping mapping,
        Dictionary<string, StructuralNode> nodes,
        Dictionary<string, NodalSupport> supports,
        List<ImportWarning> warnings)
    {
        foreach (Sap2000TableRow row in table.Rows)
        {
            if (!TryGetString(row.Fields, out string jointId, "Joint", "Node"))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FIELD", table.Name, "JOINT RESTRAINT ASSIGNMENTS row is missing 'Joint'."));
                continue;
            }

            if (!nodes.ContainsKey(jointId))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_JOINT", table.Name, $"Restraint references unknown Joint '{jointId}'; skipped."));
                continue;
            }

            bool u1 = ReadBool(row.Fields, "U1");
            bool u2 = ReadBool(row.Fields, "U2");
            bool u3 = ReadBool(row.Fields, "U3");
            bool r1 = ReadBool(row.Fields, "R1");
            bool r2 = ReadBool(row.Fields, "R2");
            bool r3 = ReadBool(row.Fields, "R3");

            (bool dx, bool dy, bool dz) = mapping == Sap2000CoordinateMapping.ZUpToYUp ? (u1, u3, u2) : (u1, u2, u3);
            (bool rx, bool ry, bool rz) = mapping == Sap2000CoordinateMapping.ZUpToYUp ? (r1, r3, r2) : (r1, r2, r3);

            if (!dx && !dy && !dz && !rx && !ry && !rz)
            {
                continue;
            }

            string supId = $"SUP_{jointId}";
            supports[supId] = new NodalSupport(supId, jointId, dx, dy, dz, rx, ry, rz);
        }
    }

    private static void ParseFrameConnectivity(
        Sap2000TableBlock table,
        Dictionary<string, FrameBuilder> frameBuilders,
        List<ImportWarning> warnings)
    {
        foreach (Sap2000TableRow row in table.Rows)
        {
            if (!TryGetString(row.Fields, out string frameId, "Frame", "Member") ||
                !TryGetString(row.Fields, out string jointI, "JointI", "StartJoint", "NodeI") ||
                !TryGetString(row.Fields, out string jointJ, "JointJ", "EndJoint", "NodeJ"))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FIELD", table.Name, "CONNECTIVITY - FRAME row is missing Frame, JointI, or JointJ."));
                continue;
            }

            if (ReadBool(row.Fields, "IsCurved"))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber,
                    "SAP_CURVED_FRAME_STRAIGHTENED",
                    table.Name,
                    $"Frame '{frameId}' has IsCurved=Yes; imported as a straight member between '{jointI}' and '{jointJ}'."));
            }

            var fb = new FrameBuilder
            {
                Id = frameId,
                LineNumber = row.LineNumber,
                JointI = jointI,
                JointJ = jointJ,
                SectionId = TryGetString(row.Fields, out string inlineSec, "AnalSect", "Section", "SectionName") ? inlineSec : null,
                MaterialId = TryGetString(row.Fields, out string inlineMat, "MatProp", "Material") ? inlineMat : null,
                RollAngleDegrees = ReadOptionalDouble(row.Fields, "Angle") ?? 0.0,
            };

            frameBuilders[frameId] = fb;
        }
    }

    private static int ParseAreaConnectivityWarnings(
        Sap2000TableBlock table,
        Dictionary<string, StructuralNode> nodes,
        List<ImportWarning> warnings)
    {
        int skipped = 0;
        foreach (Sap2000TableRow row in table.Rows)
        {
            skipped++;
            string areaId = GetStringOrDefault(row.Fields, $"#{skipped}", "Area");
            var joints = new List<string>();
            for (int k = 1; k <= 8; k++)
            {
                if (TryGetString(row.Fields, out string jId, $"Joint{k}"))
                {
                    joints.Add(jId);
                }
            }

            int missingJoints = joints.Count(j => !nodes.ContainsKey(j));
            string missingNote = missingJoints > 0 ? $" ({missingJoints} referenced joint(s) missing)" : string.Empty;
            warnings.Add(new ImportWarning(
                row.LineNumber,
                "SAP_UNSUPPORTED_AREA_ELEMENT",
                table.Name,
                $"Area element '{areaId}' (joints: {string.Join(", ", joints)}{missingNote}) was parsed, but 2D plate/shell elements are not yet supported in StructuralModel."));
        }

        return skipped;
    }

    private static void ApplyFrameSectionAssignments(
        Sap2000TableBlock table,
        Dictionary<string, FrameBuilder> frameBuilders,
        List<ImportWarning> warnings)
    {
        foreach (Sap2000TableRow row in table.Rows)
        {
            if (!TryGetString(row.Fields, out string frameId, "Frame"))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FIELD", table.Name, "FRAME SECTION ASSIGNMENTS row is missing 'Frame'."));
                continue;
            }

            if (!frameBuilders.TryGetValue(frameId, out FrameBuilder? fb))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FRAME", table.Name, $"Section assignment references unknown Frame '{frameId}'; skipped."));
                continue;
            }

            if (TryGetString(row.Fields, out string analSect, "AnalSect", "SectionName") &&
                !analSect.Equals("None", StringComparison.OrdinalIgnoreCase))
            {
                fb.SectionId = analSect;
            }

            if (TryGetString(row.Fields, out string matProp, "MatProp", "Material") &&
                !matProp.Equals("Default", StringComparison.OrdinalIgnoreCase) &&
                !matProp.Equals("None", StringComparison.OrdinalIgnoreCase))
            {
                fb.MaterialId = matProp;
            }
        }
    }

    private static void ApplyFrameLocalAxes(
        Sap2000TableBlock table,
        Dictionary<string, FrameBuilder> frameBuilders,
        List<ImportWarning> warnings)
    {
        foreach (Sap2000TableRow row in table.Rows)
        {
            if (!TryGetString(row.Fields, out string frameId, "Frame"))
            {
                continue;
            }

            if (!frameBuilders.TryGetValue(frameId, out FrameBuilder? fb))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FRAME", table.Name, $"Local axes assignment references unknown Frame '{frameId}'; skipped."));
                continue;
            }

            if (ReadOptionalDouble(row.Fields, "Angle") is double angleDeg && double.IsFinite(angleDeg))
            {
                fb.RollAngleDegrees = angleDeg;
            }

            if (ReadBool(row.Fields, "AdvanceAxes"))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber,
                    "SAP_ADVANCED_LOCAL_AXES_IGNORED",
                    table.Name,
                    $"Frame '{frameId}' uses AdvanceAxes=Yes; only roll angle was applied."));
            }
        }
    }

    private static void ApplyFrameReleases(
        Sap2000TableBlock table,
        Dictionary<string, FrameBuilder> frameBuilders,
        List<ImportWarning> warnings)
    {
        foreach (Sap2000TableRow row in table.Rows)
        {
            if (!TryGetString(row.Fields, out string frameId, "Frame"))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FIELD", table.Name, "FRAME RELEASES 1 - GENERAL row is missing 'Frame'."));
                continue;
            }

            if (!frameBuilders.TryGetValue(frameId, out FrameBuilder? fb))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FRAME", table.Name, $"Frame release references unknown Frame '{frameId}'; skipped."));
                continue;
            }

            fb.StartReleases = new EndReleases(
                ReleaseFx: ReadBool(row.Fields, "PI"),
                ReleaseFy: ReadBool(row.Fields, "V2I"),
                ReleaseFz: ReadBool(row.Fields, "V3I"),
                ReleaseMx: ReadBool(row.Fields, "TI"),
                ReleaseMy: ReadBool(row.Fields, "M2I"),
                ReleaseMz: ReadBool(row.Fields, "M3I"));

            fb.EndReleases = new EndReleases(
                ReleaseFx: ReadBool(row.Fields, "PJ"),
                ReleaseFy: ReadBool(row.Fields, "V2J"),
                ReleaseFz: ReadBool(row.Fields, "V3J"),
                ReleaseMx: ReadBool(row.Fields, "TJ"),
                ReleaseMy: ReadBool(row.Fields, "M2J"),
                ReleaseMz: ReadBool(row.Fields, "M3J"));

            if (ReadBool(row.Fields, "PartialFix"))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber,
                    "SAP_PARTIAL_FIXITY_NOT_MAPPED",
                    table.Name,
                    $"Frame '{frameId}' specifies PartialFix=Yes; partial release springs are not mapped and full releases were applied."));
            }
        }
    }

    private static Dictionary<string, FrameMember> BuildMembers(
        Dictionary<string, FrameBuilder> frameBuilders,
        Dictionary<string, StructuralNode> nodes,
        Dictionary<string, Material> materials,
        Dictionary<string, CrossSection> sections,
        Dictionary<string, string> sectionDefaultMaterials,
        Sap2000ImportOptions options,
        List<ImportWarning> warnings)
    {
        var members = new Dictionary<string, FrameMember>(StringComparer.Ordinal);
        string? singleFallbackSectionId = sections.Count == 1 ? sections.Keys.First() : null;
        string? firstMaterialId = materials.Count > 0 ? materials.Keys.First() : null;

        foreach (FrameBuilder fb in frameBuilders.Values)
        {
            if (!nodes.TryGetValue(fb.JointI, out StructuralNode? nodeI))
            {
                warnings.Add(new ImportWarning(
                    fb.LineNumber, "SAP_MISSING_JOINT", "CONNECTIVITY - FRAME",
                    $"Frame '{fb.Id}' references unknown JointI '{fb.JointI}'; skipped."));
                continue;
            }

            if (!nodes.TryGetValue(fb.JointJ, out StructuralNode? nodeJ))
            {
                warnings.Add(new ImportWarning(
                    fb.LineNumber, "SAP_MISSING_JOINT", "CONNECTIVITY - FRAME",
                    $"Frame '{fb.Id}' references unknown JointJ '{fb.JointJ}'; skipped."));
                continue;
            }

            if (string.Equals(fb.JointI, fb.JointJ, StringComparison.Ordinal) ||
                nodeI.DistanceTo(nodeJ).Meters <= GeometryGuard.DefaultLengthToleranceMeters)
            {
                warnings.Add(new ImportWarning(
                    fb.LineNumber, "SAP_ZERO_LENGTH_MEMBER", "CONNECTIVITY - FRAME",
                    $"Frame '{fb.Id}' has zero length between '{fb.JointI}' and '{fb.JointJ}'; skipped."));
                continue;
            }

            string? resolvedSecId = fb.SectionId;
            if (string.IsNullOrWhiteSpace(resolvedSecId))
            {
                if (singleFallbackSectionId is not null)
                {
                    resolvedSecId = singleFallbackSectionId;
                    warnings.Add(new ImportWarning(
                        fb.LineNumber, "SAP_MISSING_SECTION_ASSIGNMENT", "CONNECTIVITY - FRAME",
                        $"Frame '{fb.Id}' has no assigned section; defaulted to '{resolvedSecId}'."));
                }
                else
                {
                    warnings.Add(new ImportWarning(
                        fb.LineNumber, "SAP_MISSING_SECTION_ASSIGNMENT", "CONNECTIVITY - FRAME",
                        $"Frame '{fb.Id}' has no assigned cross-section; skipped."));
                    continue;
                }
            }

            if (!sections.ContainsKey(resolvedSecId))
            {
                if (options.UseEmbeddedCatalogFallback &&
                    ShapeCatalogService.Default.TryCreateCrossSection(resolvedSecId, out CrossSection? catSec, resolvedSecId) &&
                    catSec is not null)
                {
                    sections[resolvedSecId] = catSec;
                }
                else
                {
                    warnings.Add(new ImportWarning(
                        fb.LineNumber, "SAP_MISSING_SECTION", "FRAME SECTION ASSIGNMENTS",
                        $"Frame '{fb.Id}' references unknown section '{resolvedSecId}'; skipped."));
                    continue;
                }
            }
            else
            {
                // Preserve exact dictionary key casing
                resolvedSecId = sections[resolvedSecId].Id;
            }

            string? resolvedMatId = fb.MaterialId;
            if (string.IsNullOrWhiteSpace(resolvedMatId) ||
                resolvedMatId.Equals("Default", StringComparison.OrdinalIgnoreCase))
            {
                if (sectionDefaultMaterials.TryGetValue(resolvedSecId, out string? secMat))
                {
                    resolvedMatId = secMat;
                }
                else if (firstMaterialId is not null)
                {
                    resolvedMatId = firstMaterialId;
                    warnings.Add(new ImportWarning(
                        fb.LineNumber, "SAP_DEFAULT_MATERIAL_USED", "FRAME SECTION ASSIGNMENTS",
                        $"Frame '{fb.Id}' uses default material '{resolvedMatId}'."));
                }
            }

            if (string.IsNullOrWhiteSpace(resolvedMatId) || !materials.ContainsKey(resolvedMatId))
            {
                if (!string.IsNullOrWhiteSpace(resolvedMatId) &&
                    options.UseEmbeddedCatalogFallback &&
                    ShapeCatalogService.Default.TryCreateMaterial(resolvedMatId, out Material? catMat, resolvedMatId) &&
                    catMat is not null)
                {
                    materials[resolvedMatId] = catMat;
                }
                else
                {
                    warnings.Add(new ImportWarning(
                        fb.LineNumber, "SAP_MISSING_MATERIAL", "FRAME SECTION ASSIGNMENTS",
                        $"Frame '{fb.Id}' references unknown material '{resolvedMatId ?? "(none)"}'; skipped."));
                    continue;
                }
            }
            else
            {
                resolvedMatId = materials[resolvedMatId].Id;
            }

            members[fb.Id] = new FrameMember(fb.Id, fb.JointI, fb.JointJ, resolvedMatId, resolvedSecId)
            {
                RollAngle = Angle.FromDegrees(fb.RollAngleDegrees),
                StartReleases = fb.StartReleases,
                EndReleases = fb.EndReleases,
            };
        }

        return members;
    }

    private static void ParseJointLoadsForce(
        Sap2000TableBlock table,
        Sap2000UnitContext units,
        Sap2000CoordinateMapping mapping,
        Dictionary<string, StructuralNode> nodes,
        Dictionary<string, LoadCase> loadCases,
        Dictionary<string, NodalLoad> nodalLoads,
        List<ImportWarning> warnings)
    {
        int seq = 0;
        foreach (Sap2000TableRow row in table.Rows)
        {
            if (!TryGetString(row.Fields, out string jointId, "Joint", "Node") ||
                !TryGetString(row.Fields, out string loadPat, "LoadPat", "LoadCase"))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FIELD", table.Name, "JOINT LOADS - FORCE row is missing Joint or LoadPat."));
                continue;
            }

            if (!nodes.ContainsKey(jointId))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_JOINT", table.Name, $"Joint load references unknown Joint '{jointId}'; skipped."));
                continue;
            }

            string caseId = EnsureLoadCase(loadPat, loadCases, row.LineNumber, table.Name, warnings);

            string coordSys = GetStringOrDefault(row.Fields, "GLOBAL", "CoordSys");
            if (!coordSys.Equals("GLOBAL", StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_NONGLOBAL_COORDSYS", table.Name,
                    $"Joint load on '{jointId}' uses CoordSys '{coordSys}'; treated as GLOBAL."));
            }

            double f1 = (ReadOptionalDouble(row.Fields, "F1") ?? 0.0) * units.ForceToNewtons;
            double f2 = (ReadOptionalDouble(row.Fields, "F2") ?? 0.0) * units.ForceToNewtons;
            double f3 = (ReadOptionalDouble(row.Fields, "F3") ?? 0.0) * units.ForceToNewtons;
            double m1 = (ReadOptionalDouble(row.Fields, "M1") ?? 0.0) * units.MomentToNewtonMeters;
            double m2 = (ReadOptionalDouble(row.Fields, "M2") ?? 0.0) * units.MomentToNewtonMeters;
            double m3 = (ReadOptionalDouble(row.Fields, "M3") ?? 0.0) * units.MomentToNewtonMeters;

            (double fx, double fy, double fz) = MapVectorToSaaSFEA(f1, f2, f3, mapping);
            (double mx, double my, double mz) = MapVectorToSaaSFEA(m1, m2, m3, mapping);

            seq++;
            string id = $"NL_{caseId}_{jointId}_{seq}";
            nodalLoads[id] = new NodalLoad(
                id,
                caseId,
                jointId,
                Force.FromNewtons(fx),
                Force.FromNewtons(fy),
                Force.FromNewtons(fz),
                Moment.FromNewtonMeters(mx),
                Moment.FromNewtonMeters(my),
                Moment.FromNewtonMeters(mz));
        }
    }

    private static void ParseFrameLoadsDistributed(
        Sap2000TableBlock table,
        Sap2000UnitContext units,
        Sap2000CoordinateMapping mapping,
        Dictionary<string, StructuralNode> nodes,
        Dictionary<string, FrameMember> members,
        Dictionary<string, LoadCase> loadCases,
        Dictionary<string, MemberDistributedLoad> distLoads,
        List<ImportWarning> warnings)
    {
        int seq = 0;
        foreach (Sap2000TableRow row in table.Rows)
        {
            if (!TryGetString(row.Fields, out string frameId, "Frame") ||
                !TryGetString(row.Fields, out string loadPat, "LoadPat", "LoadCase"))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FIELD", table.Name, "FRAME LOADS - DISTRIBUTED row is missing Frame or LoadPat."));
                continue;
            }

            if (!members.TryGetValue(frameId, out FrameMember? member))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FRAME", table.Name, $"Distributed load references unknown Frame '{frameId}'; skipped."));
                continue;
            }

            string loadType = GetStringOrDefault(row.Fields, "Force", "Type");
            if (loadType.Equals("Moment", StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_UNSUPPORTED_DISTRIBUTED_MOMENT", table.Name,
                    $"Distributed moment load on Frame '{frameId}' is not supported; skipped."));
                continue;
            }

            string coordSys = GetStringOrDefault(row.Fields, "GLOBAL", "CoordSys");
            string dirRaw = GetStringOrDefault(row.Fields, "Gravity", "Dir");
            if (!TryMapLoadDirection(coordSys, dirRaw, mapping, out LoadDirection direction, out double dirSign, out bool isProjected))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_UNSUPPORTED_LOAD_DIR", table.Name,
                    $"Distributed load on Frame '{frameId}' has unsupported CoordSys/Dir '{coordSys}/{dirRaw}'; skipped."));
                continue;
            }

            string distType = GetStringOrDefault(row.Fields, "RelDist", "DistType");
            double startRel, endRel;
            if (distType.Equals("AbsDist", StringComparison.OrdinalIgnoreCase) ||
                (!row.Fields.ContainsKey("RelDistA") && row.Fields.ContainsKey("AbsDistA")))
            {
                double lengthUnits = nodes[member.StartNodeId].DistanceTo(nodes[member.EndNodeId]).Meters / units.LengthToMeters;
                double a = ReadOptionalDouble(row.Fields, "AbsDistA") ?? 0.0;
                double b = ReadOptionalDouble(row.Fields, "AbsDistB") ?? lengthUnits;
                startRel = a / lengthUnits;
                endRel = b / lengthUnits;
            }
            else
            {
                startRel = ReadOptionalDouble(row.Fields, "RelDistA") ?? 0.0;
                endRel = ReadOptionalDouble(row.Fields, "RelDistB") ?? 1.0;
            }

            startRel = ClampSmallBoundaryNoise(startRel, 0.0, 1.0);
            endRel = ClampSmallBoundaryNoise(endRel, 0.0, 1.0);
            if (!double.IsFinite(startRel) || !double.IsFinite(endRel) ||
                startRel < 0.0 || startRel >= 1.0 || endRel <= startRel || endRel > 1.0)
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_INVALID_LOAD_RANGE", table.Name,
                    $"Distributed load on Frame '{frameId}' has invalid span [{startRel:G4}, {endRel:G4}]; skipped."));
                continue;
            }

            double fA = ReadOptionalDouble(row.Fields, "FOverLA", "ValA") ?? 0.0;
            double fB = ReadOptionalDouble(row.Fields, "FOverLB", "ValB") ?? fA;
            if (!double.IsFinite(fA) || !double.IsFinite(fB))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_INVALID_NUMBER", table.Name, $"Distributed load on Frame '{frameId}' has non-finite intensity; skipped."));
                continue;
            }

            string caseId = EnsureLoadCase(loadPat, loadCases, row.LineNumber, table.Name, warnings);
            double wStartNPerM = fA * dirSign * units.DistributedLoadToNewtonsPerMeter;
            double wEndNPerM = fB * dirSign * units.DistributedLoadToNewtonsPerMeter;

            seq++;
            string id = $"MDL_{caseId}_{frameId}_{seq}";
            distLoads[id] = new MemberDistributedLoad(
                id,
                caseId,
                member.Id,
                direction,
                DistributedLoad.FromNewtonsPerMeter(wStartNPerM),
                DistributedLoad.FromNewtonsPerMeter(wEndNPerM),
                startRel,
                endRel,
                isProjected);
        }
    }

    private static void ParseFrameLoadsPoint(
        Sap2000TableBlock table,
        Sap2000UnitContext units,
        Sap2000CoordinateMapping mapping,
        Dictionary<string, StructuralNode> nodes,
        Dictionary<string, FrameMember> members,
        Dictionary<string, LoadCase> loadCases,
        Dictionary<string, MemberPointLoad> pointLoads,
        List<ImportWarning> warnings)
    {
        int seq = 0;
        foreach (Sap2000TableRow row in table.Rows)
        {
            if (!TryGetString(row.Fields, out string frameId, "Frame") ||
                !TryGetString(row.Fields, out string loadPat, "LoadPat", "LoadCase"))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FIELD", table.Name, "FRAME LOADS - POINT row is missing Frame or LoadPat."));
                continue;
            }

            if (!members.TryGetValue(frameId, out FrameMember? member))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FRAME", table.Name, $"Point load references unknown Frame '{frameId}'; skipped."));
                continue;
            }

            string coordSys = GetStringOrDefault(row.Fields, "GLOBAL", "CoordSys");
            string dirRaw = GetStringOrDefault(row.Fields, "Gravity", "Dir");
            if (!TryMapLoadDirection(coordSys, dirRaw, mapping, out LoadDirection direction, out double dirSign, out _))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_UNSUPPORTED_LOAD_DIR", table.Name,
                    $"Point load on Frame '{frameId}' has unsupported CoordSys/Dir '{coordSys}/{dirRaw}'; skipped."));
                continue;
            }

            string distType = GetStringOrDefault(row.Fields, "RelDist", "DistType");
            double relPos;
            if (distType.Equals("AbsDist", StringComparison.OrdinalIgnoreCase) ||
                (!row.Fields.ContainsKey("RelDist") && row.Fields.ContainsKey("AbsDist")))
            {
                double lengthUnits = nodes[member.StartNodeId].DistanceTo(nodes[member.EndNodeId]).Meters / units.LengthToMeters;
                double absDist = ReadOptionalDouble(row.Fields, "AbsDist") ?? 0.0;
                relPos = absDist / lengthUnits;
            }
            else
            {
                relPos = ReadOptionalDouble(row.Fields, "RelDist") ?? 0.5;
            }

            relPos = ClampSmallBoundaryNoise(relPos, 0.0, 1.0);
            if (!double.IsFinite(relPos) || relPos < 0.0 || relPos > 1.0)
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_INVALID_LOAD_RANGE", table.Name,
                    $"Point load on Frame '{frameId}' has invalid position {relPos:G4}; skipped."));
                continue;
            }

            double val = ReadOptionalDouble(row.Fields, "Val", "Force", "Load") ?? 0.0;
            if (!double.IsFinite(val))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_INVALID_NUMBER", table.Name, $"Point load on Frame '{frameId}' has non-finite Val; skipped."));
                continue;
            }

            string caseId = EnsureLoadCase(loadPat, loadCases, row.LineNumber, table.Name, warnings);
            string loadType = GetStringOrDefault(row.Fields, "Force", "Type");
            bool isMoment = loadType.Equals("Moment", StringComparison.OrdinalIgnoreCase);

            Force forceMag = isMoment ? Force.Zero : Force.FromNewtons(val * dirSign * units.ForceToNewtons);
            Moment momentMag = isMoment ? Moment.FromNewtonMeters(val * dirSign * units.MomentToNewtonMeters) : Moment.Zero;

            seq++;
            string id = $"MPL_{caseId}_{frameId}_{seq}";
            pointLoads[id] = new MemberPointLoad(id, caseId, member.Id, direction, forceMag, relPos, momentMag);
        }
    }

    private static void ParseCombinationDefinitions(
        Sap2000TableBlock table,
        Dictionary<string, LoadCase> loadCases,
        Dictionary<string, LoadCombination> combinations,
        List<ImportWarning> warnings)
    {
        var orderedNames = new List<string>();
        var builders = new Dictionary<string, ComboBuilder>(StringComparer.OrdinalIgnoreCase);

        foreach (Sap2000TableRow row in table.Rows)
        {
            if (!TryGetString(row.Fields, out string comboName, "ComboName", "Name"))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_MISSING_FIELD", table.Name, "COMBINATION DEFINITIONS row is missing 'ComboName'."));
                continue;
            }

            if (!builders.TryGetValue(comboName, out ComboBuilder? cb))
            {
                cb = new ComboBuilder { Name = comboName, FirstLine = row.LineNumber };
                builders[comboName] = cb;
                orderedNames.Add(comboName);
            }

            if (TryGetString(row.Fields, out string comboType, "ComboType"))
            {
                cb.ComboType = comboType;
            }

            if (!TryGetString(row.Fields, out string caseName, "CaseName", "LoadPat"))
            {
                continue;
            }

            double scaleFactor = ReadOptionalDouble(row.Fields, "ScaleFactor", "SF") ?? 1.0;
            if (!double.IsFinite(scaleFactor))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_INVALID_NUMBER", table.Name,
                    $"Combination '{comboName}' has non-finite ScaleFactor for '{caseName}'; skipped factor."));
                continue;
            }

            if (!loadCases.TryGetValue(caseName, out LoadCase? resolvedCase))
            {
                warnings.Add(new ImportWarning(
                    row.LineNumber, "SAP_UNKNOWN_COMBO_CASE", table.Name,
                    $"Combination '{comboName}' references unknown CaseName '{caseName}'; skipped factor."));
                continue;
            }

            cb.Factors.Add(new LoadCaseFactor(resolvedCase.Id, scaleFactor));
        }

        foreach (string name in orderedNames)
        {
            ComboBuilder cb = builders[name];
            if (!cb.ComboType.Equals("Linear Add", StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add(new ImportWarning(
                    cb.FirstLine,
                    "SAP_NONLINEAR_COMBO_TYPE",
                    table.Name,
                    $"Combination '{cb.Name}' specifies ComboType '{cb.ComboType}'; imported as linear superposition."));
            }

            if (cb.Factors.Count == 0)
            {
                warnings.Add(new ImportWarning(
                    cb.FirstLine,
                    "SAP_EMPTY_COMBINATION",
                    table.Name,
                    $"Combination '{cb.Name}' has no valid load case factors; skipped."));
                continue;
            }

            LoadCombinationType comboCategory = InferCombinationType(cb.Name);
            combinations[cb.Name] = new LoadCombination(cb.Name, cb.Name, comboCategory, cb.Factors);
        }
    }

    private static string EnsureLoadCase(
        string loadPat,
        Dictionary<string, LoadCase> loadCases,
        int lineNumber,
        string tableName,
        List<ImportWarning> warnings)
    {
        if (loadCases.TryGetValue(loadPat, out LoadCase? existing))
        {
            return existing.Id;
        }

        warnings.Add(new ImportWarning(
            lineNumber,
            "SAP_IMPLICIT_LOAD_PATTERN",
            tableName,
            $"Load pattern '{loadPat}' was not defined in LOAD PATTERN DEFINITIONS; auto-created as Live load case."));

        var created = new LoadCase(loadPat, loadPat, LoadCaseCategory.Live);
        loadCases[loadPat] = created;
        return created.Id;
    }

    private static (double X, double Y, double Z) MapVectorToSaaSFEA(
        double xSap,
        double ySap,
        double zSap,
        Sap2000CoordinateMapping mapping) =>
        mapping == Sap2000CoordinateMapping.ZUpToYUp
            ? (xSap, zSap, -ySap)
            : (xSap, ySap, zSap);

    private static bool TryMapLoadDirection(
        string coordSys,
        string dirRaw,
        Sap2000CoordinateMapping mapping,
        out LoadDirection direction,
        out double sign,
        out bool isProjected)
    {
        string dir = dirRaw.Trim();
        isProjected = false;

        if (dir.EndsWith("Projected", StringComparison.OrdinalIgnoreCase))
        {
            isProjected = true;
            dir = dir[..^"Projected".Length].Trim();
        }
        else if (dir.StartsWith("Proj", StringComparison.OrdinalIgnoreCase))
        {
            isProjected = true;
            dir = dir[4..].Trim();
        }

        string upper = dir.ToUpperInvariant();
        if (coordSys.Equals("LOCAL", StringComparison.OrdinalIgnoreCase) || upper is "1" or "2" or "3")
        {
            switch (upper)
            {
                case "1":
                case "X":
                    direction = LoadDirection.LocalX;
                    sign = 1.0;
                    return true;
                case "2":
                case "Y":
                    direction = LoadDirection.LocalY;
                    sign = 1.0;
                    return true;
                case "3":
                case "Z":
                    direction = LoadDirection.LocalZ;
                    sign = 1.0;
                    return true;
            }
        }

        switch (upper)
        {
            case "GRAVITY":
            case "GRAV":
            case "10":
                direction = mapping == Sap2000CoordinateMapping.ZUpToYUp ? LoadDirection.GlobalY : LoadDirection.GlobalZ;
                sign = -1.0;
                return true;
            case "11":
                isProjected = true;
                direction = mapping == Sap2000CoordinateMapping.ZUpToYUp ? LoadDirection.GlobalY : LoadDirection.GlobalZ;
                sign = -1.0;
                return true;
            case "X":
            case "4":
                direction = LoadDirection.GlobalX;
                sign = 1.0;
                return true;
            case "7":
                isProjected = true;
                direction = LoadDirection.GlobalX;
                sign = 1.0;
                return true;
            case "Y":
            case "5":
                direction = mapping == Sap2000CoordinateMapping.ZUpToYUp ? LoadDirection.GlobalZ : LoadDirection.GlobalY;
                sign = mapping == Sap2000CoordinateMapping.ZUpToYUp ? -1.0 : 1.0;
                return true;
            case "8":
                isProjected = true;
                direction = mapping == Sap2000CoordinateMapping.ZUpToYUp ? LoadDirection.GlobalZ : LoadDirection.GlobalY;
                sign = mapping == Sap2000CoordinateMapping.ZUpToYUp ? -1.0 : 1.0;
                return true;
            case "Z":
            case "6":
                direction = mapping == Sap2000CoordinateMapping.ZUpToYUp ? LoadDirection.GlobalY : LoadDirection.GlobalZ;
                sign = 1.0;
                return true;
            case "9":
                isProjected = true;
                direction = mapping == Sap2000CoordinateMapping.ZUpToYUp ? LoadDirection.GlobalY : LoadDirection.GlobalZ;
                sign = 1.0;
                return true;
            default:
                direction = LoadDirection.GlobalY;
                sign = 1.0;
                return false;
        }
    }

    private static double ClampSmallBoundaryNoise(double value, double min, double max)
    {
        if (Math.Abs(value - min) <= 1e-7) return min;
        if (Math.Abs(value - max) <= 1e-7) return max;
        return value;
    }

    private static MaterialCategory MapMaterialCategory(string? sapType, string materialName)
    {
        if (!string.IsNullOrWhiteSpace(sapType))
        {
            switch (sapType.Trim().ToUpperInvariant())
            {
                case "STEEL":
                    return MaterialCategory.Steel;
                case "CONCRETE":
                    return MaterialCategory.Concrete;
                case "ALUMINUM":
                    return MaterialCategory.Aluminum;
                case "COLDFORMED":
                case "COLD FORMED":
                    return MaterialCategory.ColdFormed;
                case "WOOD":
                case "TIMBER":
                    return MaterialCategory.Wood;
                case "OTHER":
                case "REBAR":
                case "TENDON":
                case "MASONRY":
                    return MaterialCategory.Other;
            }
        }

        string upperName = materialName.ToUpperInvariant();
        if (upperName.Contains("CONC") || upperName.Contains("PSI") || upperName.Contains("MPA"))
        {
            return MaterialCategory.Concrete;
        }

        if (upperName.Contains("ALUM"))
        {
            return MaterialCategory.Aluminum;
        }

        if (upperName.Contains("WOOD") || upperName.Contains("TIMB") || upperName.Contains("FIR") || upperName.Contains("PINE"))
        {
            return MaterialCategory.Wood;
        }

        return MaterialCategory.Steel;
    }

    private static CrossSectionShapeType MapShapeType(string sapShape)
    {
        string s = sapShape.Trim().ToUpperInvariant();
        if (s.Contains("WIDE FLANGE") || s.StartsWith('I') || s == "ISHAPE")
        {
            return CrossSectionShapeType.IShape;
        }

        if (s.Contains("RECT"))
        {
            return CrossSectionShapeType.Rectangular;
        }

        if (s.Contains("PIPE"))
        {
            return CrossSectionShapeType.Pipe;
        }

        if (s.Contains("BOX") || s.Contains("TUBE") || s.Contains("HSS"))
        {
            return CrossSectionShapeType.Tube;
        }

        if (s.Contains("CHANNEL"))
        {
            return CrossSectionShapeType.Channel;
        }

        if (s.Contains("ANGLE"))
        {
            return CrossSectionShapeType.Angle;
        }

        if (s.Contains("TEE"))
        {
            return CrossSectionShapeType.Tee;
        }

        return CrossSectionShapeType.General;
    }

    private static LoadCaseCategory MapLoadCaseCategory(string designType, out bool known)
    {
        known = true;
        switch (designType.Trim().ToUpperInvariant())
        {
            case "DEAD":
            case "SUPER DEAD":
                return LoadCaseCategory.Dead;
            case "LIVE":
            case "REDUCIBLE LIVE":
            case "NOTIONAL":
                return LoadCaseCategory.Live;
            case "ROOF LIVE":
                return LoadCaseCategory.RoofLive;
            case "SNOW":
            case "ICE":
                return LoadCaseCategory.Snow;
            case "WIND":
                return LoadCaseCategory.Wind;
            case "QUAKE":
            case "SEISMIC":
                return LoadCaseCategory.Seismic;
            case "TEMPERATURE":
            case "THERMAL":
                return LoadCaseCategory.Thermal;
            case "OTHER":
                return LoadCaseCategory.Live;
            default:
                known = false;
                return LoadCaseCategory.Live;
        }
    }

    private static LoadCombinationType InferCombinationType(string comboName)
    {
        string u = comboName.ToUpperInvariant();
        if (u.Contains("ASD")) return LoadCombinationType.Asd;
        if (u.Contains("SERV") || u.Contains("SLS")) return LoadCombinationType.Service;
        return LoadCombinationType.Lrfd;
    }

    private static string NormalizeTableName(string name) =>
        string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    private static bool IsControlOrMetadataTable(string norm) =>
        norm is "PROGRAM CONTROL" or "PROJECT INFORMATION" or "ACTIVE DEGREES OF FREEDOM";

    private static bool IsMaterialTable(string norm) =>
        norm is "MATERIAL PROPERTIES 01" or "MATERIAL PROPERTIES 01 - GENERAL"
            or "MATERIAL PROPERTIES 02"
            || norm.StartsWith("MATERIAL PROPERTIES 02 -", StringComparison.Ordinal)
            || norm.StartsWith("MATERIAL PROPERTIES 03A", StringComparison.Ordinal)
            || norm.StartsWith("MATERIAL PROPERTIES 03B", StringComparison.Ordinal);

    private static bool IsFrameSectionPropertiesTable(string norm) =>
        norm == "FRAME SECTION PROPERTIES 01" ||
        norm.StartsWith("FRAME SECTION PROPERTIES 01 -", StringComparison.Ordinal);

    private static bool IsFrameLocalAxesTable(string norm) =>
        norm.StartsWith("FRAME LOCAL AXES ASSIGNMENTS", StringComparison.Ordinal);

    private static bool IsFrameReleasesTable(string norm) =>
        norm == "FRAME RELEASES 1" ||
        norm.StartsWith("FRAME RELEASES 1 -", StringComparison.Ordinal);

    private static bool IsKnownTable(string norm) =>
        IsControlOrMetadataTable(norm) ||
        IsMaterialTable(norm) ||
        IsFrameSectionPropertiesTable(norm) ||
        IsFrameLocalAxesTable(norm) ||
        IsFrameReleasesTable(norm) ||
        norm is "JOINT COORDINATES"
            or "JOINT RESTRAINT ASSIGNMENTS"
            or "CONNECTIVITY - FRAME"
            or "CONNECTIVITY - AREA"
            or "FRAME SECTION ASSIGNMENTS"
            or "LOAD PATTERN DEFINITIONS"
            or "JOINT LOADS - FORCE"
            or "FRAME LOADS - DISTRIBUTED"
            or "FRAME LOADS - POINT"
            or "COMBINATION DEFINITIONS";

    private static void RecordProcessed(List<string> processed, string tableName)
    {
        if (!processed.Contains(tableName, StringComparer.OrdinalIgnoreCase))
        {
            processed.Add(tableName);
        }
    }

    private static bool TryGetString(Dictionary<string, string> fields, out string value, params string[] keys)
    {
        foreach (string key in keys)
        {
            if (fields.TryGetValue(key, out string? raw) && !string.IsNullOrWhiteSpace(raw))
            {
                value = raw.Trim();
                return true;
            }
        }

        value = string.Empty;
        return false;
    }

    private static string GetStringOrDefault(Dictionary<string, string> fields, string fallback, params string[] keys) =>
        TryGetString(fields, out string val, keys) ? val : fallback;

    private static bool TryReadDouble(Dictionary<string, string> fields, out double value, params string[] keys)
    {
        foreach (string key in keys)
        {
            if (fields.TryGetValue(key, out string? raw) &&
                double.TryParse(raw, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out value))
            {
                return true;
            }
        }

        value = 0.0;
        return false;
    }

    private static double? ReadOptionalDouble(Dictionary<string, string> fields, params string[] keys) =>
        TryReadDouble(fields, out double val, keys) ? val : null;

    private static double? PositiveOptional(double? rawValue, double scale) =>
        rawValue is > 0.0 ? rawValue.Value * scale : null;

    private static bool ReadBool(Dictionary<string, string> fields, string key)
    {
        if (!fields.TryGetValue(key, out string? raw))
        {
            return false;
        }

        string s = raw.Trim();
        return s.Equals("Yes", StringComparison.OrdinalIgnoreCase) ||
               s.Equals("True", StringComparison.OrdinalIgnoreCase) ||
               s == "1";
    }
}
