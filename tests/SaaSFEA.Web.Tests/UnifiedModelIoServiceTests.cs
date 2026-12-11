using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.Web.Services;

namespace SaaSFEA.Web.Tests;

/// <summary>
/// Verifies unified client-side format detection, round-trip export/import across
/// <c>.sfea.json</c>, <c>.s2k</c>, <c>$2k</c>, <c>.r3d</c>, <c>.r2d</c>, and <c>.std</c>,
/// and <see cref="ModelStateService.LastImportDiagnostic"/> reporting.
/// </summary>
public sealed class UnifiedModelIoServiceTests
{
    [Theory]
    [InlineData("portal.sfea.json", ModelFileFormat.SfeaJson)]
    [InlineData("portal.json", ModelFileFormat.SfeaJson)]
    [InlineData("frame.s2k", ModelFileFormat.Sap2000S2k)]
    [InlineData("tank.$2k", ModelFileFormat.Sap2000Dollar2k)]
    [InlineData("model$2k", ModelFileFormat.Sap2000Dollar2k)]
    [InlineData("bridge.r3d", ModelFileFormat.Risa3D)]
    [InlineData("truss.r2d", ModelFileFormat.Risa2D)]
    [InlineData("building.std", ModelFileFormat.StaadPro)]
    public void DetectFormat_AllSupportedExtensions_ReturnsExpectedFormat(string fileName, ModelFileFormat expected)
    {
        Assert.True(UnifiedModelIoService.IsSupportedFileName(fileName));
        Assert.Equal(expected, UnifiedModelIoService.DetectFormat(fileName));
    }

    [Theory]
    [InlineData(ModelFileFormat.SfeaJson)]
    [InlineData(ModelFileFormat.Sap2000S2k)]
    [InlineData(ModelFileFormat.Sap2000Dollar2k)]
    [InlineData(ModelFileFormat.Risa3D)]
    [InlineData(ModelFileFormat.Risa2D)]
    [InlineData(ModelFileFormat.StaadPro)]
    public void UnifiedExportAndImport_AllSixFormats_RoundTripAndSolveSuccessfully(ModelFileFormat format)
    {
        var sourceState = new ModelStateService();
        sourceState.ApplyTemplate(new StructuralTemplateParameters
        {
            Kind = format == ModelFileFormat.Risa2D ? StructuralTemplateKind.PortalFrame2D : StructuralTemplateKind.PortalFrame2D,
            UnitPreset = UnitPreset.KipFt,
        });

        UnifiedExportPayload payload = sourceState.ExportModel(format);
        Assert.False(string.IsNullOrWhiteSpace(payload.Content));
        Assert.EndsWith(UnifiedModelIoService.GetExtension(format), payload.FileName, StringComparison.Ordinal);

        var targetState = new ModelStateService();
        bool ok = targetState.TryImportFile(payload.Content, payload.FileName, out UnifiedImportResult? diag, out string? error);

        Assert.True(ok, error);
        Assert.NotNull(diag);
        Assert.Same(diag, targetState.LastImportDiagnostic);
        Assert.Equal(format, diag.Format);
        Assert.Equal(sourceState.CurrentModel.Nodes.Count, targetState.CurrentModel.Nodes.Count);
        Assert.Equal(sourceState.CurrentModel.Members.Count, targetState.CurrentModel.Members.Count);

        LinearStaticAnalysisResult solve = targetState.RunAnalysis();
        Assert.True(solve.IsSuccess);
    }

    [Fact]
    public void ImportFile_StaadWithPlateAndUnitSwitching_PopulatesLineWarningsAndUnitHistory()
    {
        const string std = """
            STAAD PLANE
            UNIT FEET KIP
            JOINT COORDINATES
            1 0 0 0; 2 0 12 0; 3 16 12 0; 4 16 0 0
            MEMBER INCIDENCES
            1 1 2; 2 2 3; 3 4 3
            ELEMENT INCIDENCES
            1 1 2 3 4
            UNIT INCHES KIP
            MEMBER PROPERTY
            1 TO 3 TABLE ST W14X90
            CONSTANTS
            E 29000 ALL
            UNIT FEET KIP
            SUPPORTS
            1 4 FIXED
            LOAD 1 LOADTYPE Live TITLE LIVE
            MEMBER LOAD
            2 UNI GY -1.5
            PERFORM ANALYSIS
            FINISH
            """;

        var state = new ModelStateService();
        UnifiedImportResult res = state.ImportFile(std, "diag_test.std");

        Assert.Equal(ModelFileFormat.StaadPro, res.Format);
        Assert.Equal(AnalysisDimension.PlaneXY2D, state.Dimension);
        Assert.Equal(["FEET KIP", "INCH KIP", "FEET KIP"], res.StaadUnitHistory);
        Assert.Equal(1, res.Report.EntityCounts.AreaElementsSkipped);
        Assert.True(res.Report.HasWarnings);
        Assert.Contains(res.Report.Warnings, w => w.Code == "STAAD_UNSUPPORTED_PLATE_ELEMENT" && w.LineNumber == 8);
    }

    [Fact]
    public void TryImportFile_UnsupportedExtension_ReturnsFalseAndSetsStatusError()
    {
        var state = new ModelStateService();
        bool ok = state.TryImportFile("random data", "model.xyz", out UnifiedImportResult? res, out string? err);

        Assert.False(ok);
        Assert.Null(res);
        Assert.NotNull(err);
        Assert.True(state.IsStatusError);
    }
}
