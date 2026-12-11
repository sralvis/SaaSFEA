using SaaSFEA.Core.Model;

namespace SaaSFEA.IO.Staad;

/// <summary>
/// Provides a unified bidirectional entry point for importing and exporting Bentley STAAD.Pro
/// (<c>.std</c>) free-format text files 100% client-side.
/// </summary>
public static class StaadSerializer
{
    /// <summary>
    /// Parses a STAAD.Pro (<c>.std</c>) text string into a canonical <see cref="StructuralModel"/>
    /// and a diagnostic <see cref="SaaSFEA.IO.Sap2000.ImportReport"/>.
    /// </summary>
    public static StaadImportResult Import(string content, StaadImportOptions? options = null) =>
        StaadImporter.Import(content, options);

    /// <summary>
    /// Parses a STAAD.Pro (<c>.std</c>) text reader into a canonical <see cref="StructuralModel"/>
    /// and a diagnostic <see cref="SaaSFEA.IO.Sap2000.ImportReport"/>.
    /// </summary>
    public static StaadImportResult Import(TextReader reader, StaadImportOptions? options = null) =>
        StaadImporter.Import(reader, options);

    /// <summary>
    /// Exports a canonical <see cref="StructuralModel"/> into a STAAD.Pro (<c>.std</c>) text string.
    /// </summary>
    public static string Export(StructuralModel model, StaadExportOptions? options = null) =>
        StaadExporter.Export(model, options);
}
