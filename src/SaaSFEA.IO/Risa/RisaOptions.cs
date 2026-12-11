using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;
using SaaSFEA.IO.Sap2000;

namespace SaaSFEA.IO.Risa;

/// <summary>
/// Specifies the RISA ASCII file dialect (<c>.r3d</c> vs. <c>.r2d</c>).
/// </summary>
public enum RisaFileType
{
    /// <summary>Automatically detect RISA-3D vs. RISA-2D from file headers and record arity.</summary>
    Auto = 0,

    /// <summary>3D space frame/truss format (<c>.r3d</c>).</summary>
    Risa3D = 1,

    /// <summary>2D planar X-Y frame/truss format (<c>.r2d</c>).</summary>
    Risa2D = 2,
}

/// <summary>
/// Represents the result of importing a RISA-3D (<c>.r3d</c>) or RISA-2D (<c>.r2d</c>) ASCII file,
/// pairing the canonical <see cref="StructuralModel"/> with its <see cref="ImportReport"/>.
/// </summary>
/// <param name="Model">The imported canonical <see cref="StructuralModel"/> in SI units.</param>
/// <param name="Report">The diagnostic <see cref="ImportReport"/> summarizing mapped entities and warnings.</param>
public sealed record RisaImportResult(StructuralModel Model, ImportReport Report)
{
    /// <summary>
    /// Gets a map from each physical member ID that was auto-meshed at intermediate nodes
    /// to the ordered list of generated finite-element sub-member IDs.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> PhysicalMemberMeshMap { get; init; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
}

/// <summary>
/// Configures options for importing RISA-3D (<c>.r3d</c>) and RISA-2D (<c>.r2d</c>) ASCII files.
/// </summary>
public sealed record RisaImportOptions
{
    /// <summary>Gets the default import options.</summary>
    public static RisaImportOptions Default { get; } = new();

    /// <summary>Gets the RISA file dialect (defaults to <see cref="RisaFileType.Auto"/>).</summary>
    public RisaFileType FileType { get; init; } = RisaFileType.Auto;

    /// <summary>Gets whether to consult the embedded shape/material catalog when properties are omitted.</summary>
    public bool UseEmbeddedCatalogFallback { get; init; } = true;

    /// <summary>Gets whether physical members passing through intermediate nodes are automatically split into sub-elements.</summary>
    public bool AutoMeshPhysicalMembers { get; init; } = true;

    /// <summary>Gets the perpendicular distance tolerance in meters used to detect intermediate nodes along a physical member.</summary>
    public double AutoMeshCollinearityToleranceMeters { get; init; } = 1e-5;

    /// <summary>Gets an optional model title override when the file does not specify one.</summary>
    public string? DefaultTitle { get; init; }
}

/// <summary>
/// Configures options for exporting a <see cref="StructuralModel"/> to RISA-3D (<c>.r3d</c>) or RISA-2D (<c>.r2d</c>) ASCII format.
/// </summary>
public sealed record RisaExportOptions
{
    /// <summary>Gets the default export options (uses the model's <see cref="StructuralModelMetadata.DisplayUnitPreset"/>).</summary>
    public static RisaExportOptions Default { get; } = new();

    /// <summary>Gets an optional unit preset override; when <c>null</c>, uses <see cref="StructuralModelMetadata.DisplayUnitPreset"/>.</summary>
    public UnitPreset? UnitPresetOverride { get; init; }

    /// <summary>Gets the target RISA file dialect (<see cref="RisaFileType.Auto"/> selects <c>.r3d</c> when 3D features exist, or <c>.r3d</c> by default).</summary>
    public RisaFileType FileType { get; init; } = RisaFileType.Auto;

    /// <summary>Gets whether to include descriptive <c>//</c> comments in the exported file.</summary>
    public bool IncludeComments { get; init; } = true;
}
