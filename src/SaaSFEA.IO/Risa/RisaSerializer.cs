using SaaSFEA.Core.Model;

namespace SaaSFEA.IO.Risa;

/// <summary>
/// Provides a unified bidirectional entry point for importing and exporting RISA-3D (<c>.r3d</c>)
/// and RISA-2D (<c>.r2d</c>) ASCII files 100% client-side.
/// </summary>
public static class RisaSerializer
{
    /// <summary>
    /// Parses a RISA-3D (<c>.r3d</c>) or RISA-2D (<c>.r2d</c>) ASCII text file into a canonical
    /// <see cref="StructuralModel"/> and a diagnostic <see cref="SaaSFEA.IO.Sap2000.ImportReport"/>.
    /// </summary>
    public static RisaImportResult Import(string content, RisaImportOptions? options = null) =>
        RisaImporter.Import(content, options);

    /// <summary>
    /// Parses a RISA-3D (<c>.r3d</c>) or RISA-2D (<c>.r2d</c>) ASCII reader into a canonical
    /// <see cref="StructuralModel"/> and a diagnostic <see cref="SaaSFEA.IO.Sap2000.ImportReport"/>.
    /// </summary>
    public static RisaImportResult Import(TextReader reader, RisaImportOptions? options = null) =>
        RisaImporter.Import(reader, options);

    /// <summary>
    /// Exports a canonical <see cref="StructuralModel"/> into a RISA-3D (<c>.r3d</c>) or
    /// RISA-2D (<c>.r2d</c>) ASCII text string.
    /// </summary>
    public static string Export(StructuralModel model, RisaExportOptions? options = null) =>
        RisaExporter.Export(model, options);
}
