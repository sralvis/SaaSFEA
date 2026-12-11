using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.IO.Sap2000;

namespace SaaSFEA.IO.Staad;

/// <summary>
/// Specifies the STAAD.Pro structural header type (<c>STAAD SPACE</c>, <c>STAAD PLANE</c>, or <c>STAAD TRUSS</c>).
/// </summary>
public enum StaadStructureType
{
    /// <summary>3D space frame/truss (<c>STAAD SPACE</c>).</summary>
    Space = 0,

    /// <summary>2D planar X-Y frame (<c>STAAD PLANE</c>).</summary>
    Plane = 1,

    /// <summary>Pin-jointed truss (<c>STAAD TRUSS</c>).</summary>
    Truss = 2,
}

/// <summary>
/// Represents the result of importing a STAAD.Pro (<c>.std</c>) free-format text file,
/// pairing the canonical <see cref="StructuralModel"/> with its <see cref="ImportReport"/>
/// and STAAD structure metadata.
/// </summary>
/// <param name="Model">The imported canonical <see cref="StructuralModel"/> in SI units.</param>
/// <param name="Report">The diagnostic <see cref="ImportReport"/> summarizing mapped entities and line-level warnings.</param>
public sealed record StaadImportResult(StructuralModel Model, ImportReport Report)
{
    /// <summary>Gets the STAAD header structure type detected in the file.</summary>
    public StaadStructureType StructureType { get; init; } = StaadStructureType.Space;

    /// <summary>Gets the suggested SaaSFEA analysis dimension derived from <see cref="StructureType"/> and geometry.</summary>
    public AnalysisDimension SuggestedDimension { get; init; } = AnalysisDimension.Space3D;

    /// <summary>Gets the chronological list of <c>UNIT</c> directives encountered during import.</summary>
    public IReadOnlyList<string> UnitHistory { get; init; } = [];
}

/// <summary>
/// Configures options for importing STAAD.Pro (<c>.std</c>) text files.
/// </summary>
public sealed record StaadImportOptions
{
    /// <summary>Gets the default import options.</summary>
    public static StaadImportOptions Default { get; } = new();

    /// <summary>Gets whether to consult the embedded shape/material catalog when resolving <c>TABLE ST</c> or material names.</summary>
    public bool UseEmbeddedCatalogFallback { get; init; } = true;

    /// <summary>Gets an optional model title override when the file does not specify one.</summary>
    public string? DefaultTitle { get; init; }
}

/// <summary>
/// Configures options for exporting a <see cref="StructuralModel"/> to STAAD.Pro (<c>.std</c>) format.
/// </summary>
public sealed record StaadExportOptions
{
    /// <summary>Gets the default export options (uses the model's <see cref="StructuralModelMetadata.DisplayUnitPreset"/>).</summary>
    public static StaadExportOptions Default { get; } = new();

    /// <summary>Gets an optional unit preset override; when <c>null</c>, uses <see cref="StructuralModelMetadata.DisplayUnitPreset"/>.</summary>
    public UnitPreset? UnitPresetOverride { get; init; }

    /// <summary>Gets an optional STAAD header structure type override (<c>SPACE</c>, <c>PLANE</c>, or <c>TRUSS</c>).</summary>
    public StaadStructureType? StructureTypeOverride { get; init; }

    /// <summary>Gets whether to emit descriptive <c>*</c> comment lines in the exported <c>.std</c> file.</summary>
    public bool IncludeComments { get; init; } = true;
}
