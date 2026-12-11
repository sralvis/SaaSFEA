using SaaSFEA.Core.Model;

namespace SaaSFEA.IO.Sap2000;

/// <summary>
/// Provides a unified bidirectional entry point for importing and exporting SAP2000
/// <c>.s2k</c> and <c>$2k</c> text files 100% client-side.
/// </summary>
public static class Sap2000Serializer
{
    /// <summary>
    /// Parses a SAP2000 <c>.s2k</c> or <c>$2k</c> text file into a canonical <see cref="StructuralModel"/>
    /// and a diagnostic <see cref="ImportReport"/>.
    /// </summary>
    public static Sap2000ImportResult Import(string content, Sap2000ImportOptions? options = null) =>
        Sap2000Importer.Import(content, options);

    /// <summary>
    /// Parses a SAP2000 <c>.s2k</c> or <c>$2k</c> text reader into a canonical <see cref="StructuralModel"/>
    /// and a diagnostic <see cref="ImportReport"/>.
    /// </summary>
    public static Sap2000ImportResult Import(TextReader reader, Sap2000ImportOptions? options = null) =>
        Sap2000Importer.Import(reader, options);

    /// <summary>
    /// Exports a canonical <see cref="StructuralModel"/> into a SAP2000 <c>.s2k</c> / <c>$2k</c> text string.
    /// </summary>
    public static string Export(StructuralModel model, Sap2000ExportOptions? options = null) =>
        Sap2000Exporter.Export(model, options);
}
