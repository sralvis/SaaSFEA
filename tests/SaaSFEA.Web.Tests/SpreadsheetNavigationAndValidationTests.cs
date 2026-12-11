using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.Web.Components.Spreadsheets;

namespace SaaSFEA.Web.Tests;

/// <summary>
/// Verifies keyboard navigation cursor movement and per-cell validation mapping.
/// </summary>
public sealed class SpreadsheetNavigationAndValidationTests
{
    [Fact]
    public void MoveCursor_HandlesArrowsTabWrapEnterHomeEnd()
    {
        // Tab wraps to next row at end of row
        Assert.Equal(new SpreadsheetCellCoord(1, 0), SpreadsheetNavigationHelper.MoveCursor(0, 3, 3, 4, "Tab", shiftKey: false, ctrlKey: false));
        // Shift+Tab wraps back to previous row
        Assert.Equal(new SpreadsheetCellCoord(0, 3), SpreadsheetNavigationHelper.MoveCursor(1, 0, 3, 4, "Tab", shiftKey: true, ctrlKey: false));
        // Enter moves down; Shift+Enter moves up
        Assert.Equal(new SpreadsheetCellCoord(2, 2), SpreadsheetNavigationHelper.MoveCursor(1, 2, 3, 4, "Enter", shiftKey: false, ctrlKey: false));
        Assert.Equal(new SpreadsheetCellCoord(0, 2), SpreadsheetNavigationHelper.MoveCursor(1, 2, 3, 4, "Enter", shiftKey: true, ctrlKey: false));
        // Arrows clamp at boundaries
        Assert.Equal(new SpreadsheetCellCoord(0, 0), SpreadsheetNavigationHelper.MoveCursor(0, 0, 3, 4, "ArrowUp", shiftKey: false, ctrlKey: false));
        Assert.Equal(new SpreadsheetCellCoord(2, 3), SpreadsheetNavigationHelper.MoveCursor(2, 3, 3, 4, "ArrowRight", shiftKey: false, ctrlKey: false));
        // Ctrl+Home / Ctrl+End jump to grid corners
        Assert.Equal(new SpreadsheetCellCoord(0, 0), SpreadsheetNavigationHelper.MoveCursor(2, 3, 3, 4, "Home", shiftKey: false, ctrlKey: true));
        Assert.Equal(new SpreadsheetCellCoord(2, 3), SpreadsheetNavigationHelper.MoveCursor(0, 0, 3, 4, "End", shiftKey: false, ctrlKey: true));
    }

    [Fact]
    public void ValidationHelper_MapsReferentialAndGeometryIssuesToExactCells()
    {
        Material steel = MaterialPresets.SteelA992("MAT1");
        CrossSection sec = CrossSection.CreateRectangular("SEC1", "R", Length.FromInches(10), Length.FromInches(10));
        var model = StructuralModel.Empty
            .WithMaterial(steel)
            .WithCrossSection(sec)
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.Zero, Length.Zero, Length.Zero)) // Coincident with N1
            .WithSupport(new NodalSupport("S1", "N999")) // Missing node AND no restraints
            .WithMember(new FrameMember("M1", "N1", "N2", "BADMAT", "BADSEC")
            {
                StartReleases = new EndReleases(ReleaseFx: true, ReleaseMx: true),
                EndReleases = new EndReleases(ReleaseFx: true, ReleaseMx: true),
            })
            .WithNodalLoad(new NodalLoad("NL1", "BADLC", "N999", fy: Force.FromKips(-5)));

        ModelValidationResult validation = model.Validate();

        var nodeVals = SpreadsheetValidationHelper.ForNodes(model);
        Assert.Equal(SpreadsheetValidationSeverity.Warning, nodeVals[("N1", "X")].Severity);
        Assert.Equal(SpreadsheetValidationSeverity.Warning, nodeVals[("N2", "Y")].Severity);

        var supVals = SpreadsheetValidationHelper.ForSupports(model, validation);
        Assert.Equal(SpreadsheetValidationSeverity.Error, supVals[("S1", "NodeId")].Severity);
        Assert.Equal(SpreadsheetValidationSeverity.Warning, supVals[("S1", "Dx")].Severity);

        var memVals = SpreadsheetValidationHelper.ForMembers(validation);
        Assert.Equal(SpreadsheetValidationSeverity.Error, memVals[("M1", "MaterialId")].Severity);
        Assert.Equal(SpreadsheetValidationSeverity.Error, memVals[("M1", "CrossSectionId")].Severity);
        Assert.Equal(SpreadsheetValidationSeverity.Error, memVals[("M1", "Length")].Severity);

        var relVals = SpreadsheetValidationHelper.ForEndReleases(model, validation, AnalysisDimension.Space3D);
        Assert.Equal(SpreadsheetValidationSeverity.Warning, relVals[("M1", "I_Fx")].Severity);
        Assert.Equal(SpreadsheetValidationSeverity.Warning, relVals[("M1", "J_Mx")].Severity);

        var loadVals = SpreadsheetValidationHelper.ForNodalLoads(validation);
        Assert.Equal(SpreadsheetValidationSeverity.Error, loadVals[("NL1", "LoadCaseId")].Severity);
        Assert.Equal(SpreadsheetValidationSeverity.Error, loadVals[("NL1", "NodeId")].Severity);
    }
}
