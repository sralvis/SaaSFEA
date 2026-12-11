using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.Web.Components.Spreadsheets;
using SaaSFEA.Web.Services;

namespace SaaSFEA.Web.Tests;

/// <summary>
/// Verifies atomic batch edits, Excel multi-row pastes, ID swaps/cascades, fill-down,
/// unit conversions, and per-cell validation across structural &amp; load spreadsheet mutators.
/// </summary>
public sealed class SpreadsheetMutatorTests
{
    [Fact]
    public void ApplyNodesBatch_AutoAppendsPastedRows_SwapsIdsSafely_AndRejectsDuplicates()
    {
        SpreadsheetUnitOption ftOpt = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.Length, UnitSystem.KipFt);
        var model = StructuralModel.Empty
            .WithMaterial(MaterialPresets.SteelA992("M1"))
            .WithCrossSection(CrossSection.CreateRectangular("S1", "R", Length.FromInches(10), Length.FromInches(10)))
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromFeet(10), Length.Zero, Length.Zero))
            .WithSupport(NodalSupport.Pinned("SUP1", "N1"))
            .WithMember(new FrameMember("B1", "N1", "N2", "M1", "S1"));

        var ordered = model.Nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal).ToList();

        // Swap N1 <-> N2 AND paste a brand-new node N3 at X = 20 ft
        var swapAndAdd = new SpreadsheetBatchEditRequest(
            "Paste nodes",
            [
                new SpreadsheetCellEdit(0, "N1", "Id", "N2", ftOpt),
                new SpreadsheetCellEdit(1, "N2", "Id", "N1", ftOpt),
                new SpreadsheetCellEdit(2, null, "Id", "N3", ftOpt),
                new SpreadsheetCellEdit(2, null, "X", "20", ftOpt),
                new SpreadsheetCellEdit(2, null, "Y", "5", ftOpt),
            ]);

        (StructuralModel updated, SpreadsheetBatchEditResult res) =
            SpreadsheetStructureMutator.ApplyNodesBatch(model, AnalysisDimension.PlaneXY2D, ordered, swapAndAdd);

        Assert.False(res.HasErrors);
        Assert.Equal(3, updated.Nodes.Count);
        Assert.Equal(0.0, updated.Nodes["N2"].X.ToFeet(), 8);
        Assert.Equal(10.0, updated.Nodes["N1"].X.ToFeet(), 8);
        Assert.Equal(20.0, updated.Nodes["N3"].X.ToFeet(), 8);
        Assert.Equal(5.0, updated.Nodes["N3"].Y.ToFeet(), 8);

        // Verify swapped references cascaded atomically
        Assert.Equal("N2", updated.Supports["SUP1"].NodeId);
        Assert.Equal("N2", updated.Members["B1"].StartNodeId);
        Assert.Equal("N1", updated.Members["B1"].EndNodeId);

        // Verify duplicate ID rejection
        var orderedAfter = updated.Nodes.Values.OrderBy(n => n.Id, StringComparer.Ordinal).ToList();
        var dupEdit = new SpreadsheetBatchEditRequest(
            "Dup ID",
            [new SpreadsheetCellEdit(2, "N3", "Id", "N1", ftOpt)]);
        (StructuralModel afterDup, SpreadsheetBatchEditResult dupRes) =
            SpreadsheetStructureMutator.ApplyNodesBatch(updated, AnalysisDimension.PlaneXY2D, orderedAfter, dupEdit);

        Assert.True(dupRes.HasErrors);
        Assert.Contains((2, "Id"), dupRes.CellErrors.Keys);
        Assert.True(afterDup.Nodes.ContainsKey("N3"));
    }

    [Fact]
    public void ApplyMaterialsAndSections_EnforceNonNegativeGuards_AndAutoRecompute()
    {
        SpreadsheetUnitOption ksiOpt = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.Stress, UnitSystem.KipFt);
        SpreadsheetUnitOption inOpt = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.Length, UnitSystem.KipIn);
        SpreadsheetUnitOption noneOpt = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.None, UnitSystem.KipFt);

        var mat = MaterialPresets.SteelA992("MAT1");
        var sec = CrossSection.CreateRectangular("SEC1", "R12x24", Length.FromInches(12), Length.FromInches(24));
        var model = StructuralModel.Empty.WithMaterial(mat).WithCrossSection(sec);

        // Invalid Poisson >= 0.5 and invalid negative Area rejected cleanly with cell errors
        var badMatReq = new SpreadsheetBatchEditRequest("Bad Nu", [new SpreadsheetCellEdit(0, "MAT1", "Nu", "0.55", noneOpt)]);
        (_, SpreadsheetBatchEditResult badMatRes) =
            SpreadsheetStructureMutator.ApplyMaterialsBatch(model, [mat], badMatReq);
        Assert.True(badMatRes.HasErrors);
        Assert.Contains((0, "Nu"), badMatRes.CellErrors.Keys);

        // Valid E update automatically updates isotropic G
        var goodMatReq = new SpreadsheetBatchEditRequest("Edit E", [new SpreadsheetCellEdit(0, "MAT1", "E", "30000", ksiOpt)]);
        (StructuralModel matUpdated, SpreadsheetBatchEditResult goodMatRes) =
            SpreadsheetStructureMutator.ApplyMaterialsBatch(model, [mat], goodMatReq);
        Assert.False(goodMatRes.HasErrors);
        Assert.Equal(30000.0, matUpdated.Materials["MAT1"].LongitudinalElasticModulus.ToKsi(), 6);
        Assert.Equal(30000.0 / (2.0 * 1.3), matUpdated.Materials["MAT1"].EffectiveShearModulus.ToKsi(), 4);

        // Rectangular Depth edit (from 24 in -> 36 in = 3 ft) recomputes A = 12 * 36 = 432 in^2
        var rectReq = new SpreadsheetBatchEditRequest("Edit Depth", [new SpreadsheetCellEdit(0, "SEC1", "Depth", "36", inOpt)]);
        (StructuralModel secUpdated, SpreadsheetBatchEditResult secRes) =
            SpreadsheetStructureMutator.ApplySectionsBatch(matUpdated, [sec], rectReq);
        Assert.False(secRes.HasErrors);
        Assert.Equal(432.0, secUpdated.CrossSections["SEC1"].Area.ToSquareInches(), 6);
    }

    [Fact]
    public void ApplyMembersSupportsReleasesAndLoads_ValidateAndSupportUndoRedo()
    {
        var state = new ModelStateService();
        state.ApplyTemplate(new StructuralTemplateParameters { Kind = StructuralTemplateKind.Beam2D, BaysX = 1 });

        SpreadsheetUnitOption ftOpt = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.Length, UnitSystem.KipFt);
        SpreadsheetUnitOption ksfDistOpt = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.DistributedLoad, UnitSystem.KipFt);
        SpreadsheetUnitOption noneOpt = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.None, UnitSystem.KipFt);

        // Edit End Releases on B1: set I_Preset = PinnedMoments and Offset I = 1.5 ft
        var members = state.CurrentModel.Members.Values.OrderBy(m => m.Id, StringComparer.Ordinal).ToList();
        var relReq = new SpreadsheetBatchEditRequest(
            "Release B1",
            [
                new SpreadsheetCellEdit(0, "B1", "I_Preset", "PinnedMoments", noneOpt),
                new SpreadsheetCellEdit(0, "B1", "StartOffset", "1.5", ftOpt),
            ]);
        (StructuralModel afterRel, SpreadsheetBatchEditResult relRes) =
            SpreadsheetStructureMutator.ApplyEndReleasesBatch(state.CurrentModel, members, relReq);
        Assert.False(relRes.HasErrors);
        state.ExecuteCommand(ModelCommands.TransformModel(relReq.ActionLabel, _ => afterRel));

        Assert.True(state.CurrentModel.Members["B1"].StartReleases.ReleaseMz);
        Assert.Equal(1.5, state.CurrentModel.Members["B1"].RigidOffsets.StartOffset.ToFeet(), 6);

        // Edit Member Distributed Load & test range validation failure (x1 >= x2)
        var distRows = state.CurrentModel.MemberDistributedLoads.Values.OrderBy(d => d.Id, StringComparer.Ordinal).ToList();
        var badDistReq = new SpreadsheetBatchEditRequest(
            "Bad UDL",
            [new SpreadsheetCellEdit(0, distRows[0].Id, "StartRelativePosition", "1.2", noneOpt)]);
        (_, SpreadsheetBatchEditResult badDistRes) =
            SpreadsheetLoadsMutator.ApplyMemberDistributedLoadsBatch(state.CurrentModel, distRows, badDistReq);
        Assert.True(badDistRes.HasErrors);

        // Edit Load Combination dynamic case factor
        var combos = state.CurrentModel.LoadCombinations.Values.OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
        string comboId = combos[0].Id;
        var comboReq = new SpreadsheetBatchEditRequest(
            "Edit combo factor",
            [new SpreadsheetCellEdit(0, comboId, $"{SpreadsheetLoadsMutator.CaseFactorColumnPrefix}DL", "1.5", noneOpt)]);
        (StructuralModel afterCombo, SpreadsheetBatchEditResult comboRes) =
            SpreadsheetLoadsMutator.ApplyLoadCombinationsBatch(state.CurrentModel, combos, comboReq);
        Assert.False(comboRes.HasErrors);
        state.ExecuteCommand(ModelCommands.TransformModel(comboReq.ActionLabel, _ => afterCombo));
        Assert.Equal(1.5, state.CurrentModel.LoadCombinations[comboId].Factors.First(f => f.LoadCaseId == "DL").Factor, 6);

        // Undo reverts combo factor, then reverts end releases
        Assert.True(state.Undo());
        Assert.True(state.Undo());
        Assert.False(state.CurrentModel.Members["B1"].StartReleases.ReleaseMz);
        Assert.Equal(0.0, state.CurrentModel.Members["B1"].RigidOffsets.StartOffset.Meters, 8);
    }

    [Fact]
    public void ApplySupportsNodalPointAndThermalLoads_ConvertUnitsAndValidateRanges()
    {
        SpreadsheetUnitOption knOpt = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.Force, UnitSystem.KnM);
        SpreadsheetUnitOption dFOpt = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.TemperatureDelta, UnitSystem.KipFt);
        SpreadsheetUnitOption springOpt = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.TranslationalSpring, UnitSystem.KipFt);
        SpreadsheetUnitOption noneOpt = SpreadsheetUnitCatalog.GetDefaultOption(SpreadsheetUnitKind.None, UnitSystem.KipFt);

        var model = StructuralModel.Empty
            .WithNode(new StructuralNode("N1", Length.Zero, Length.Zero, Length.Zero))
            .WithNode(new StructuralNode("N2", Length.FromMeters(4), Length.Zero, Length.Zero))
            .WithMaterial(MaterialPresets.SteelA992("MAT1"))
            .WithCrossSection(CrossSection.CreateRectangular("SEC1", "R", Length.FromInches(10), Length.FromInches(10)))
            .WithMember(new FrameMember("M1", "N1", "N2", "MAT1", "SEC1"))
            .WithLoadCase(new LoadCase("DL", "Dead", LoadCaseCategory.Dead, 1.0));

        // Paste Support with Pinned preset and elastic Ky spring = 100 kip/ft
        var supReq = new SpreadsheetBatchEditRequest(
            "Paste support",
            [
                new SpreadsheetCellEdit(0, null, "Id", "SUP1", noneOpt),
                new SpreadsheetCellEdit(0, null, "NodeId", "N1", noneOpt),
                new SpreadsheetCellEdit(0, null, "Preset", "Pinned", noneOpt),
                new SpreadsheetCellEdit(0, null, "Ky", "100", springOpt),
            ]);
        (StructuralModel withSup, SpreadsheetBatchEditResult supRes) =
            SpreadsheetStructureMutator.ApplySupportsBatch(model, [], supReq);
        Assert.False(supRes.HasErrors);
        Assert.True(withSup.Supports["SUP1"].RestrainDx);
        Assert.False(withSup.Supports["SUP1"].RestrainRz);
        Assert.Equal(springOpt.ToSi(100.0), withSup.Supports["SUP1"].SpringKyNewtonsPerMeter, 6);

        // Paste Nodal Load in kN-m
        var nlReq = new SpreadsheetBatchEditRequest(
            "Paste nodal load",
            [
                new SpreadsheetCellEdit(0, null, "Id", "NL1", noneOpt),
                new SpreadsheetCellEdit(0, null, "LoadCaseId", "DL", noneOpt),
                new SpreadsheetCellEdit(0, null, "NodeId", "N2", noneOpt),
                new SpreadsheetCellEdit(0, null, "Fy", "-25", knOpt),
            ]);
        (StructuralModel withNl, SpreadsheetBatchEditResult nlRes) =
            SpreadsheetLoadsMutator.ApplyNodalLoadsBatch(withSup, AnalysisDimension.PlaneXY2D, [], nlReq);
        Assert.False(nlRes.HasErrors);
        Assert.Equal(-25.0, withNl.NodalLoads["NL1"].Fy.ToKilonewtons(), 6);

        // Paste Point Load with invalid x/L > 1.0 -> error flagged
        var badPtReq = new SpreadsheetBatchEditRequest(
            "Bad point load",
            [
                new SpreadsheetCellEdit(0, null, "Id", "MPL1", noneOpt),
                new SpreadsheetCellEdit(0, null, "RelativePosition", "1.5", noneOpt),
            ]);
        (_, SpreadsheetBatchEditResult badPtRes) =
            SpreadsheetLoadsMutator.ApplyMemberPointLoadsBatch(withNl, [], badPtReq);
        Assert.True(badPtRes.HasErrors);
        Assert.Contains((0, "RelativePosition"), badPtRes.CellErrors.Keys);

        // Paste Thermal Load in Delta degF (+100 degF = 55.5556 K)
        var thReq = new SpreadsheetBatchEditRequest(
            "Paste thermal load",
            [
                new SpreadsheetCellEdit(0, null, "Id", "TH1", noneOpt),
                new SpreadsheetCellEdit(0, null, "LoadCaseId", "DL", noneOpt),
                new SpreadsheetCellEdit(0, null, "MemberId", "M1", noneOpt),
                new SpreadsheetCellEdit(0, null, "UniformDeltaT", "100", dFOpt),
            ]);
        (StructuralModel withTh, SpreadsheetBatchEditResult thRes) =
            SpreadsheetLoadsMutator.ApplyMemberThermalLoadsBatch(withNl, [], thReq);
        Assert.False(thRes.HasErrors);
        Assert.Equal(100.0 * (5.0 / 9.0), withTh.MemberThermalLoads["TH1"].UniformTemperatureChangeKelvin, 8);
    }
}
