using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.IO.Risa;
using SaaSFEA.IO.Sap2000;
using SaaSFEA.IO.Staad;

namespace SaaSFEA.Web.Services;

/// <summary>
/// Identifies all structural model file formats supported by SaaSFEA's 100% client-side import/export pipeline.
/// </summary>
public enum ModelFileFormat
{
    /// <summary>Canonical SaaSFEA SI JSON schema (<c>.sfea.json</c>).</summary>
    SfeaJson = 0,

    /// <summary>CSI SAP2000 text format (<c>.s2k</c>).</summary>
    Sap2000S2k = 1,

    /// <summary>CSI SAP2000 backup text format (<c>$2k</c>).</summary>
    Sap2000Dollar2k = 2,

    /// <summary>RISA-3D ASCII format (<c>.r3d</c>).</summary>
    Risa3D = 3,

    /// <summary>RISA-2D ASCII format (<c>.r2d</c>).</summary>
    Risa2D = 4,

    /// <summary>Bentley STAAD.Pro free-format command file (<c>.std</c>).</summary>
    StaadPro = 5,
}

/// <summary>
/// Configures unified client-side import behavior across all supported structural formats.
/// </summary>
public sealed record UnifiedImportOptions
{
    /// <summary>Gets the default unified import options.</summary>
    public static UnifiedImportOptions Default { get; } = new();

    /// <summary>Gets the coordinate mapping used when importing SAP2000 <c>.s2k</c> / <c>$2k</c> files.</summary>
    public Sap2000CoordinateMapping Sap2000CoordinateMapping { get; init; } = Sap2000CoordinateMapping.ZUpToYUp;

    /// <summary>Gets whether RISA physical members passing through intermediate nodes are auto-meshed.</summary>
    public bool AutoMeshRisaPhysicalMembers { get; init; } = true;

    /// <summary>Gets whether embedded AISC/CISC/EN/NDS catalogs are consulted when properties are omitted.</summary>
    public bool UseEmbeddedCatalogFallback { get; init; } = true;
}

/// <summary>
/// Represents the unified result of importing any supported structural model file,
/// pairing the workspace snapshot with format metadata and line-level <see cref="ImportReport"/> diagnostics.
/// </summary>
public sealed record UnifiedImportResult(
    WorkspaceSnapshot Snapshot,
    ModelFileFormat Format,
    string FileName,
    ImportReport Report)
{
    /// <summary>Gets optional RISA physical-member-to-sub-member mapping when auto-meshing occurred.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>>? PhysicalMemberMeshMap { get; init; }

    /// <summary>Gets optional STAAD.Pro chronological <c>UNIT</c> directive history.</summary>
    public IReadOnlyList<string>? StaadUnitHistory { get; init; }
}

/// <summary>
/// Represents an exported structural model payload ready for browser download.
/// </summary>
public sealed record UnifiedExportPayload(
    ModelFileFormat Format,
    string FileName,
    string Content,
    string MimeType);

/// <summary>
/// Provides format detection and 100% client-side bidirectional import/export routing
/// across <c>.sfea.json</c>, <c>.s2k</c>, <c>$2k</c>, <c>.r3d</c>, <c>.r2d</c>, and <c>.std</c>.
/// </summary>
public static class UnifiedModelIoService
{
    /// <summary>Comma-separated file input <c>accept</c> filter covering all supported formats.</summary>
    public const string FileAcceptFilter = ".sfea.json,.json,.s2k,.$2k,.r3d,.r2d,.std";

    /// <summary>
    /// Detects the structural file format from <paramref name="fileName"/> extension and optional <paramref name="content"/> header.
    /// </summary>
    public static ModelFileFormat DetectFormat(string? fileName, string? content = null)
    {
        if (!string.IsNullOrWhiteSpace(fileName))
        {
            string lower = fileName.Trim().ToLowerInvariant();
            if (lower.EndsWith(".sfea.json", StringComparison.Ordinal) || lower.EndsWith(".json", StringComparison.Ordinal))
            {
                return ModelFileFormat.SfeaJson;
            }

            if (lower.EndsWith(".s2k", StringComparison.Ordinal))
            {
                return ModelFileFormat.Sap2000S2k;
            }

            if (lower.EndsWith(".$2k", StringComparison.Ordinal) || lower.EndsWith("$2k", StringComparison.Ordinal))
            {
                return ModelFileFormat.Sap2000Dollar2k;
            }

            if (lower.EndsWith(".r3d", StringComparison.Ordinal))
            {
                return ModelFileFormat.Risa3D;
            }

            if (lower.EndsWith(".r2d", StringComparison.Ordinal))
            {
                return ModelFileFormat.Risa2D;
            }

            if (lower.EndsWith(".std", StringComparison.Ordinal))
            {
                return ModelFileFormat.StaadPro;
            }
        }

        if (!string.IsNullOrWhiteSpace(content))
        {
            string trimmed = content.TrimStart();
            if (trimmed.StartsWith('{'))
            {
                return ModelFileFormat.SfeaJson;
            }

            if (trimmed.Contains("TABLE:", StringComparison.OrdinalIgnoreCase))
            {
                return ModelFileFormat.Sap2000S2k;
            }

            if (trimmed.Contains("[RISA-2D]", StringComparison.OrdinalIgnoreCase))
            {
                return ModelFileFormat.Risa2D;
            }

            if (trimmed.Contains("[RISA-3D]", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("[.NODES]", StringComparison.OrdinalIgnoreCase))
            {
                return ModelFileFormat.Risa3D;
            }

            if (trimmed.Contains("STAAD ", StringComparison.OrdinalIgnoreCase))
            {
                return ModelFileFormat.StaadPro;
            }
        }

        throw new NotSupportedException(
            $"Unsupported file extension '{fileName}'. Supported formats: .sfea.json, .s2k, $2k, .r3d, .r2d, .std.");
    }

    /// <summary>
    /// Returns whether <paramref name="fileName"/> has one of the supported structural model extensions.
    /// </summary>
    public static bool IsSupportedFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        string lower = fileName.Trim().ToLowerInvariant();
        return lower.EndsWith(".sfea.json", StringComparison.Ordinal) ||
               lower.EndsWith(".json", StringComparison.Ordinal) ||
               lower.EndsWith(".s2k", StringComparison.Ordinal) ||
               lower.EndsWith(".$2k", StringComparison.Ordinal) ||
               lower.EndsWith("$2k", StringComparison.Ordinal) ||
               lower.EndsWith(".r3d", StringComparison.Ordinal) ||
               lower.EndsWith(".r2d", StringComparison.Ordinal) ||
               lower.EndsWith(".std", StringComparison.Ordinal);
    }

    /// <summary>
    /// Imports a structural model file 100% client-side and returns the canonical snapshot plus diagnostic <see cref="ImportReport"/>.
    /// </summary>
    public static UnifiedImportResult Import(
        string content,
        string fileName,
        UnifiedImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        options ??= UnifiedImportOptions.Default;

        ModelFileFormat format = DetectFormat(fileName, content);
        string safeName = string.IsNullOrWhiteSpace(fileName) ? $"imported{GetExtension(format)}" : fileName;

        switch (format)
        {
            case ModelFileFormat.SfeaJson:
            {
                WorkspaceSnapshot snapshot = ModelSerializationService.Deserialize(content);
                StructuralModel m = snapshot.Model;
                var report = new ImportReport
                {
                    SourceFormat = "SaaSFEA (.sfea.json)",
                    DetectedUnits = UnitSystem.FromPreset(m.Metadata.DisplayUnitPreset).Name,
                    MappedUnitPreset = m.Metadata.DisplayUnitPreset,
                    EntityCounts = BuildCounts(m, areaElementsSkipped: 0),
                    TablesProcessed = ["sfea-v1"],
                };
                return new UnifiedImportResult(snapshot, format, safeName, report);
            }

            case ModelFileFormat.Sap2000S2k:
            case ModelFileFormat.Sap2000Dollar2k:
            {
                Sap2000ImportResult sap = Sap2000Serializer.Import(
                    content,
                    new Sap2000ImportOptions
                    {
                        CoordinateMapping = options.Sap2000CoordinateMapping,
                        UseEmbeddedCatalogFallback = options.UseEmbeddedCatalogFallback,
                        DefaultTitle = Path.GetFileNameWithoutExtension(safeName),
                    });

                AnalysisDimension dim = InferDimension(sap.Model);
                return new UnifiedImportResult(new WorkspaceSnapshot(sap.Model, dim), format, safeName, sap.Report);
            }

            case ModelFileFormat.Risa3D:
            case ModelFileFormat.Risa2D:
            {
                RisaImportResult risa = RisaSerializer.Import(
                    content,
                    new RisaImportOptions
                    {
                        FileType = format == ModelFileFormat.Risa2D ? RisaFileType.Risa2D : RisaFileType.Auto,
                        AutoMeshPhysicalMembers = options.AutoMeshRisaPhysicalMembers,
                        UseEmbeddedCatalogFallback = options.UseEmbeddedCatalogFallback,
                        DefaultTitle = Path.GetFileNameWithoutExtension(safeName),
                    });

                AnalysisDimension dim = risa.Report.SourceFormat.Contains("RISA-2D", StringComparison.OrdinalIgnoreCase)
                    ? AnalysisDimension.PlaneXY2D
                    : AnalysisDimension.Space3D;
                return new UnifiedImportResult(new WorkspaceSnapshot(risa.Model, dim), format, safeName, risa.Report)
                {
                    PhysicalMemberMeshMap = risa.PhysicalMemberMeshMap,
                };
            }

            case ModelFileFormat.StaadPro:
            {
                StaadImportResult staad = StaadSerializer.Import(
                    content,
                    new StaadImportOptions
                    {
                        UseEmbeddedCatalogFallback = options.UseEmbeddedCatalogFallback,
                        DefaultTitle = Path.GetFileNameWithoutExtension(safeName),
                    });

                return new UnifiedImportResult(
                    new WorkspaceSnapshot(staad.Model, staad.SuggestedDimension),
                    format,
                    safeName,
                    staad.Report)
                {
                    StaadUnitHistory = staad.UnitHistory,
                };
            }

            default:
                throw new NotSupportedException($"Unsupported model format '{format}'.");
        }
    }

    /// <summary>
    /// Exports <paramref name="snapshot"/> into the requested <paramref name="format"/> 100% client-side.
    /// </summary>
    public static UnifiedExportPayload Export(
        WorkspaceSnapshot snapshot,
        ModelFileFormat format,
        UnitPreset? unitPresetOverride = null,
        Sap2000CoordinateMapping sapMapping = Sap2000CoordinateMapping.ZUpToYUp)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        StructuralModel model = snapshot.Model;
        string fileName = GetSuggestedFileName(model, format);

        switch (format)
        {
            case ModelFileFormat.SfeaJson:
            {
                WorkspaceSnapshot exportSnap = unitPresetOverride.HasValue
                    ? snapshot with
                    {
                        Model = model with
                        {
                            Metadata = model.Metadata with { DisplayUnitPreset = unitPresetOverride.Value },
                        },
                    }
                    : snapshot;

                return new UnifiedExportPayload(
                    format,
                    fileName,
                    ModelSerializationService.Serialize(exportSnap),
                    "application/json");
            }

            case ModelFileFormat.Sap2000S2k:
            case ModelFileFormat.Sap2000Dollar2k:
            {
                string content = Sap2000Serializer.Export(
                    model,
                    new Sap2000ExportOptions
                    {
                        UnitPresetOverride = unitPresetOverride,
                        CoordinateMapping = sapMapping,
                    });
                return new UnifiedExportPayload(format, fileName, content, "text/plain");
            }

            case ModelFileFormat.Risa3D:
            case ModelFileFormat.Risa2D:
            {
                string content = RisaSerializer.Export(
                    model,
                    new RisaExportOptions
                    {
                        UnitPresetOverride = unitPresetOverride,
                        FileType = format == ModelFileFormat.Risa2D ? RisaFileType.Risa2D : RisaFileType.Risa3D,
                    });
                return new UnifiedExportPayload(format, fileName, content, "text/plain");
            }

            case ModelFileFormat.StaadPro:
            {
                StaadStructureType? staadType = snapshot.Dimension == AnalysisDimension.PlaneXY2D
                    ? (model.Members.Count > 0 && model.Members.Values.All(m => m.MemberType == FrameMemberType.Truss)
                        ? StaadStructureType.Truss
                        : StaadStructureType.Plane)
                    : StaadStructureType.Space;

                string content = StaadSerializer.Export(
                    model,
                    new StaadExportOptions
                    {
                        UnitPresetOverride = unitPresetOverride,
                        StructureTypeOverride = staadType,
                    });
                return new UnifiedExportPayload(format, fileName, content, "text/plain");
            }

            default:
                throw new NotSupportedException($"Unsupported export format '{format}'.");
        }
    }

    /// <summary>
    /// Gets a sanitized filename for <paramref name="model"/> and <paramref name="format"/>.
    /// </summary>
    public static string GetSuggestedFileName(StructuralModel model, ModelFileFormat format)
    {
        ArgumentNullException.ThrowIfNull(model);
        string raw = string.IsNullOrWhiteSpace(model.Metadata.Title) ? "model" : model.Metadata.Title;
        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = new(raw.Select(ch => invalid.Contains(ch) || char.IsWhiteSpace(ch) ? '_' : ch).ToArray());
        string stem = cleaned.Trim('_').ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(stem))
        {
            stem = "model";
        }

        return $"{stem}{GetExtension(format)}";
    }

    /// <summary>Gets the canonical file extension for <paramref name="format"/>.</summary>
    public static string GetExtension(ModelFileFormat format) => format switch
    {
        ModelFileFormat.SfeaJson => ".sfea.json",
        ModelFileFormat.Sap2000S2k => ".s2k",
        ModelFileFormat.Sap2000Dollar2k => ".$2k",
        ModelFileFormat.Risa3D => ".r3d",
        ModelFileFormat.Risa2D => ".r2d",
        ModelFileFormat.StaadPro => ".std",
        _ => ".sfea.json",
    };

    /// <summary>Gets a human-readable label for <paramref name="format"/>.</summary>
    public static string GetDisplayLabel(ModelFileFormat format) => format switch
    {
        ModelFileFormat.SfeaJson => "SaaSFEA SI JSON (.sfea.json)",
        ModelFileFormat.Sap2000S2k => "CSI SAP2000 Text (.s2k)",
        ModelFileFormat.Sap2000Dollar2k => "CSI SAP2000 Backup (.$2k)",
        ModelFileFormat.Risa3D => "RISA-3D ASCII (.r3d)",
        ModelFileFormat.Risa2D => "RISA-2D ASCII (.r2d)",
        ModelFileFormat.StaadPro => "Bentley STAAD.Pro (.std)",
        _ => format.ToString(),
    };

    private static MappedEntityCounts BuildCounts(StructuralModel m, int areaElementsSkipped) => new()
    {
        Nodes = m.Nodes.Count,
        Materials = m.Materials.Count,
        CrossSections = m.CrossSections.Count,
        Members = m.Members.Count,
        Supports = m.Supports.Count,
        LoadCases = m.LoadCases.Count,
        NodalLoads = m.NodalLoads.Count,
        MemberPointLoads = m.MemberPointLoads.Count,
        MemberDistributedLoads = m.MemberDistributedLoads.Count,
        MemberThermalLoads = m.MemberThermalLoads.Count,
        LoadCombinations = m.LoadCombinations.Count,
        AreaElementsSkipped = areaElementsSkipped,
    };

    private static AnalysisDimension InferDimension(StructuralModel m)
    {
        if (m.Nodes.Count == 0)
        {
            return AnalysisDimension.Space3D;
        }

        bool planarNodes = m.Nodes.Values.All(n => Math.Abs(n.Z.Meters) < 1e-9);
        bool planarLoads = m.NodalLoads.Values.All(l =>
                               Math.Abs(l.Fz.Newtons) < 1e-9 &&
                               Math.Abs(l.Mx.NewtonMeters) < 1e-9 &&
                               Math.Abs(l.My.NewtonMeters) < 1e-9) &&
                           m.MemberPointLoads.Values.All(l =>
                               (Math.Abs(l.ForceMagnitude.Newtons) < 1e-9 || l.Direction is not (LoadDirection.GlobalZ or LoadDirection.LocalZ)) &&
                               (Math.Abs(l.MomentMagnitude.NewtonMeters) < 1e-9 || l.Direction is LoadDirection.GlobalZ or LoadDirection.LocalZ)) &&
                           m.MemberDistributedLoads.Values.All(l => l.Direction is not (LoadDirection.GlobalZ or LoadDirection.LocalZ));

        return planarNodes && planarLoads ? AnalysisDimension.PlaneXY2D : AnalysisDimension.Space3D;
    }
}
