using SaaSFEA.Core.Model;
using SaaSFEA.Core.Units;

namespace SaaSFEA.IO.Sap2000;

/// <summary>
/// Specifies how SAP2000 global coordinates map onto SaaSFEA's global coordinate system.
/// </summary>
public enum Sap2000CoordinateMapping
{
    /// <summary>
    /// Standard right-handed rotation (<c>R_x(-90°)</c>) mapping SAP2000 Z-up
    /// (<c>X, Y, Z</c>) to SaaSFEA Y-up (<c>X, Z, -Y</c>) so 2D X-Z frames land in X-Y
    /// and gravity acts downward along <c>-GlobalY</c>.
    /// </summary>
    ZUpToYUp = 0,

    /// <summary>
    /// Direct axis-for-axis mapping (<c>X→X, Y→Y, Z→Z</c>) without axis rotation.
    /// </summary>
    Identity = 1,
}

/// <summary>
/// Represents a line-level warning or diagnostic emitted while importing a structural model file.
/// </summary>
/// <param name="LineNumber">1-based source line number (<c>0</c> for file-level diagnostics).</param>
/// <param name="Code">Stable machine-readable diagnostic code (e.g., <c>SAP_UNSUPPORTED_AREA_ELEMENT</c>).</param>
/// <param name="TableName">Optional SAP2000 <c>TABLE:</c> name where the diagnostic occurred.</param>
/// <param name="Message">Human-readable diagnostic description.</param>
public sealed record ImportWarning(
    int LineNumber,
    string Code,
    string? TableName,
    string Message);

/// <summary>
/// Summarizes the count of entities mapped into a <see cref="StructuralModel"/> during import.
/// </summary>
public sealed record MappedEntityCounts
{
    /// <summary>Gets the number of imported structural nodes.</summary>
    public int Nodes { get; init; }

    /// <summary>Gets the number of imported materials.</summary>
    public int Materials { get; init; }

    /// <summary>Gets the number of imported cross-sections.</summary>
    public int CrossSections { get; init; }

    /// <summary>Gets the number of imported frame/truss members.</summary>
    public int Members { get; init; }

    /// <summary>Gets the number of imported nodal supports.</summary>
    public int Supports { get; init; }

    /// <summary>Gets the number of imported primary load cases (load patterns).</summary>
    public int LoadCases { get; init; }

    /// <summary>Gets the number of imported nodal loads.</summary>
    public int NodalLoads { get; init; }

    /// <summary>Gets the number of imported member concentrated point loads.</summary>
    public int MemberPointLoads { get; init; }

    /// <summary>Gets the number of imported member distributed loads.</summary>
    public int MemberDistributedLoads { get; init; }

    /// <summary>Gets the number of imported member thermal loads.</summary>
    public int MemberThermalLoads { get; init; }

    /// <summary>Gets the number of imported load combinations.</summary>
    public int LoadCombinations { get; init; }

    /// <summary>Gets the number of parsed area/shell elements skipped because 2D area elements are not yet supported.</summary>
    public int AreaElementsSkipped { get; init; }

    /// <summary>Gets the total number of entities mapped into the <see cref="StructuralModel"/>.</summary>
    public int TotalMappedEntities =>
        Nodes + Materials + CrossSections + Members + Supports +
        LoadCases + NodalLoads + MemberPointLoads + MemberDistributedLoads +
        MemberThermalLoads + LoadCombinations;
}

/// <summary>
/// Aggregates mapped entity counts, unit conversion details, and line-level warnings produced during file import.
/// </summary>
public sealed record ImportReport
{
    /// <summary>Gets the source format identifier (e.g., <c>SAP2000 (.s2k/$2k)</c>).</summary>
    public required string SourceFormat { get; init; }

    /// <summary>Gets the unit string detected in the source file (e.g., <c>Kip, in, F</c>).</summary>
    public required string DetectedUnits { get; init; }

    /// <summary>Gets the closest SaaSFEA <see cref="UnitPreset"/> mapped for display purposes.</summary>
    public required UnitPreset MappedUnitPreset { get; init; }

    /// <summary>Gets the mapped entity counts.</summary>
    public required MappedEntityCounts EntityCounts { get; init; }

    /// <summary>Gets the ordered list of recognized table names processed during import.</summary>
    public IReadOnlyList<string> TablesProcessed { get; init; } = [];

    /// <summary>Gets the list of table names encountered in the file that are not currently supported.</summary>
    public IReadOnlyList<string> UnrecognizedTables { get; init; } = [];

    /// <summary>Gets all line-level warnings emitted during import.</summary>
    public IReadOnlyList<ImportWarning> Warnings { get; init; } = [];

    /// <summary>Gets whether any warnings were recorded during import.</summary>
    public bool HasWarnings => Warnings.Count > 0;
}

/// <summary>
/// Represents the result of importing a SAP2000 <c>.s2k</c> or <c>$2k</c> text file,
/// pairing the canonical <see cref="StructuralModel"/> with its <see cref="ImportReport"/>.
/// </summary>
public sealed record Sap2000ImportResult(StructuralModel Model, ImportReport Report);

/// <summary>
/// Configures options for importing SAP2000 <c>.s2k</c> / <c>$2k</c> files.
/// </summary>
public sealed record Sap2000ImportOptions
{
    /// <summary>Gets the default import options.</summary>
    public static Sap2000ImportOptions Default { get; } = new();

    /// <summary>Gets the coordinate axis mapping mode (defaults to <see cref="Sap2000CoordinateMapping.ZUpToYUp"/>).</summary>
    public Sap2000CoordinateMapping CoordinateMapping { get; init; } = Sap2000CoordinateMapping.ZUpToYUp;

    /// <summary>Gets whether to consult the embedded shape/material catalog when section or material properties are omitted.</summary>
    public bool UseEmbeddedCatalogFallback { get; init; } = true;

    /// <summary>Gets an optional model title override when the file does not specify one.</summary>
    public string? DefaultTitle { get; init; }
}

/// <summary>
/// Configures options for exporting a <see cref="StructuralModel"/> to SAP2000 <c>.s2k</c> / <c>$2k</c> text format.
/// </summary>
public sealed record Sap2000ExportOptions
{
    /// <summary>Gets the default export options (uses the model's <see cref="StructuralModelMetadata.DisplayUnitPreset"/>).</summary>
    public static Sap2000ExportOptions Default { get; } = new();

    /// <summary>Gets an optional unit preset override; when <c>null</c>, uses <see cref="StructuralModelMetadata.DisplayUnitPreset"/>.</summary>
    public UnitPreset? UnitPresetOverride { get; init; }

    /// <summary>Gets an optional explicit SAP2000 <c>CurrUnits</c> string override (e.g., <c>"Kip, in, F"</c>).</summary>
    public string? CurrUnitsOverride { get; init; }

    /// <summary>Gets the coordinate axis mapping mode (defaults to <see cref="Sap2000CoordinateMapping.ZUpToYUp"/>).</summary>
    public Sap2000CoordinateMapping CoordinateMapping { get; init; } = Sap2000CoordinateMapping.ZUpToYUp;

    /// <summary>Gets the SAP2000 version string emitted in <c>PROGRAM CONTROL</c>.</summary>
    public string Sap2000Version { get; init; } = "24.0.0";
}
