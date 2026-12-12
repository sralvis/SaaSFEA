using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.Web.Components.Shell;
using SaaSFEA.Web.Components.Spreadsheets;
using SaaSFEA.Web.Components.Viewport;
using SaaSFEA.Web.Services;

namespace SaaSFEA.Web.Tests;

/// <summary>
/// Verifies <see cref="ModelStateService"/> reactive state, undo/redo command stack,
/// 10-step workflow badges, quick structural template wizards, and <c>.sfea.json</c> round-tripping.
/// </summary>
public sealed class ModelStateServiceTests
{
    [Fact]
    public void UndoRedo_CommandStack_RestoresExactModelAndUnits()
    {
        var state = new ModelStateService();
        int changeCount = 0;
        state.StateChanged += () => changeCount++;

        Assert.False(state.CanUndo);
        Assert.False(state.CanRedo);
        Assert.Equal(UnitPreset.KipFt, state.ActiveUnits.Preset);

        state.SetUnitPreset(UnitPreset.KnM);
        Assert.Equal(UnitPreset.KnM, state.ActiveUnits.Preset);
        Assert.True(state.CanUndo);

        var node = new StructuralNode("N1", Length.FromMeters(5.0), Length.Zero, Length.Zero);
        state.ExecuteCommand(ModelCommands.UpsertNode(node));
        Assert.Single(state.CurrentModel.Nodes);
        Assert.Equal(2, state.UndoCount);

        Assert.True(state.Undo());
        Assert.Empty(state.CurrentModel.Nodes);
        Assert.True(state.CanRedo);

        Assert.True(state.Undo());
        Assert.Equal(UnitPreset.KipFt, state.ActiveUnits.Preset);
        Assert.False(state.CanUndo);
        Assert.Equal(2, state.RedoCount);

        Assert.True(state.Redo());
        Assert.Equal(UnitPreset.KnM, state.ActiveUnits.Preset);
        Assert.True(state.Redo());
        Assert.Single(state.CurrentModel.Nodes);
        Assert.False(state.CanRedo);
        Assert.True(changeCount >= 5);
    }

    [Theory]
    [InlineData(StructuralTemplateKind.Beam2D, AnalysisDimension.PlaneXY2D)]
    [InlineData(StructuralTemplateKind.Truss2D, AnalysisDimension.PlaneXY2D)]
    [InlineData(StructuralTemplateKind.PortalFrame2D, AnalysisDimension.PlaneXY2D)]
    [InlineData(StructuralTemplateKind.SpaceFrame3D, AnalysisDimension.Space3D)]
    public void QuickTemplates_AllFourTemplates_ValidateAndSolveSuccessfully(
        StructuralTemplateKind kind,
        AnalysisDimension expectedDimension)
    {
        var state = new ModelStateService();
        state.ApplyTemplate(new StructuralTemplateParameters { Kind = kind });

        Assert.Equal(expectedDimension, state.Dimension);
        Assert.True(state.ValidationResult.IsValid);
        Assert.NotEmpty(state.CurrentModel.Nodes);
        Assert.NotEmpty(state.CurrentModel.Members);
        Assert.NotEmpty(state.CurrentModel.Supports);
        Assert.NotEmpty(state.CurrentModel.LoadCombinations);

        LinearStaticAnalysisResult result = state.RunAnalysis();
        Assert.True(result.IsSuccess);
        Assert.NotEmpty(result.LoadCaseResults);
        Assert.NotEmpty(result.LoadCombinationResults);
        Assert.Equal(WorkflowStepId.Results, state.ActiveStep);
        Assert.False(state.IsResultsStale);
    }

    [Fact]
    public void SfeaJsonSerialization_RoundTrip_PreservesModelAndDimension()
    {
        var state = new ModelStateService();
        state.ApplyTemplate(new StructuralTemplateParameters
        {
            Kind = StructuralTemplateKind.SpaceFrame3D,
            BaysX = 2,
            BaysZ = 1,
            StoriesY = 1,
            UnitPreset = UnitPreset.KnM,
        });

        string json = state.ExportSfeaJson();
        Assert.False(state.IsDirty);
        Assert.Contains("sfea-v1", json, StringComparison.Ordinal);

        var reloaded = new ModelStateService();
        reloaded.ImportSfeaJson(json, "space_frame.sfea.json");

        Assert.Equal(state.Dimension, reloaded.Dimension);
        Assert.Equal(state.CurrentModel.Metadata.Title, reloaded.CurrentModel.Metadata.Title);
        Assert.Equal(state.CurrentModel.Metadata.DisplayUnitPreset, reloaded.CurrentModel.Metadata.DisplayUnitPreset);
        Assert.Equal(state.CurrentModel.Nodes.Count, reloaded.CurrentModel.Nodes.Count);
        Assert.Equal(state.CurrentModel.Members.Count, reloaded.CurrentModel.Members.Count);
        Assert.Equal(state.CurrentModel.Supports.Count, reloaded.CurrentModel.Supports.Count);
        Assert.Equal(state.CurrentModel.LoadCombinations.Count, reloaded.CurrentModel.LoadCombinations.Count);

        LinearStaticAnalysisResult originalSolve = state.RunAnalysis();
        LinearStaticAnalysisResult reloadedSolve = reloaded.RunAnalysis();
        Assert.True(originalSolve.IsSuccess);
        Assert.True(reloadedSolve.IsSuccess);
    }

    [Fact]
    public void WorkflowCatalog_HasExactlyTenSequentialSteps_AndAccurateBadges()
    {
        Assert.Equal(10, WorkflowStepCatalog.All.Count);
        for (int i = 0; i < 10; i++)
        {
            Assert.Equal(i + 1, WorkflowStepCatalog.All[i].Number);
        }

        var state = new ModelStateService();
        (StepBadgeStatus matStatus, _) = state.GetStepBadge(WorkflowStepId.Materials);
        Assert.Equal(StepBadgeStatus.Pending, matStatus);

        state.ApplyTemplate(new StructuralTemplateParameters { Kind = StructuralTemplateKind.Beam2D });
        (StepBadgeStatus matAfter, _) = state.GetStepBadge(WorkflowStepId.Materials);
        Assert.Equal(StepBadgeStatus.Complete, matAfter);

        state.RunAnalysis();
        (StepBadgeStatus resAfter, string resText) = state.GetStepBadge(WorkflowStepId.Results);
        Assert.Equal(StepBadgeStatus.Complete, resAfter);
        Assert.Equal("Ready", resText);
    }

    [Fact]
    public void TryImportSfeaJson_HandlesValidAndInvalidPayloadsGracefully()
    {
        var state = new ModelStateService();
        long initialEpoch = state.WorkspaceLoadEpoch;

        bool badJson = state.TryImportSfeaJson("{ not valid json", "broken.sfea.json", out string? badErr);
        Assert.False(badJson);
        Assert.NotNull(badErr);
        Assert.True(state.IsStatusError);
        Assert.Equal(initialEpoch, state.WorkspaceLoadEpoch);

        bool unrelatedJson = state.TryImportSfeaJson("{\"hello\":\"world\"}", "other.json", out string? schemaErr);
        Assert.False(unrelatedJson);
        Assert.Contains("sfea", schemaErr!, StringComparison.OrdinalIgnoreCase);

        var source = new ModelStateService();
        source.ApplyTemplate(new StructuralTemplateParameters { Kind = StructuralTemplateKind.PortalFrame2D });
        string validJson = source.ExportSfeaJson();

        bool ok = state.TryImportSfeaJson(validJson, "portal.sfea.json", out string? okErr);
        Assert.True(ok);
        Assert.Null(okErr);
        Assert.False(state.IsStatusError);
        Assert.Equal(source.CurrentModel.Nodes.Count, state.CurrentModel.Nodes.Count);
        Assert.True(state.WorkspaceLoadEpoch > initialEpoch);
    }

    [Fact]
    public void ViewportOptionsAndSelection_NotifySubscribersAndClampValues()
    {
        var state = new ModelStateService();
        state.SelectNode("N1");
        Assert.Equal("N1", state.SelectedNodeId);
        Assert.Null(state.SelectedMemberId);

        state.SelectMember("M1");
        Assert.Equal("M1", state.SelectedMemberId);
        Assert.Null(state.SelectedNodeId);

        state.ClearSelection();
        Assert.Null(state.SelectedNodeId);
        Assert.Null(state.SelectedMemberId);

        state.SetActiveDiagram(ViewportDiagramKind.MomentZ);
        Assert.Equal(ViewportDiagramKind.MomentZ, state.ActiveDiagram);

        state.SetDeformedScaleMultiplier(100.0);
        Assert.Equal(20.0, state.DeformedScaleMultiplier);

        state.SetGridSpacingDisplay(5.0);
        Assert.Equal(5.0, state.GetGridSpacingDisplay(), precision: 6);
    }

    [Fact]
    public void SetActiveStep_NotifiesSubscribers_AndExpandsCollapsedDockEvenForCurrentStep()
    {
        var state = new ModelStateService();
        int notifications = 0;
        state.StateChanged += () => notifications++;

        Assert.Equal(WorkflowStepId.ProjectAndUnits, state.ActiveStep);
        Assert.Equal(PanelDockMode.Bottom, state.DockMode);

        // Navigating to the already-active step while expanded is a no-op.
        state.SetActiveStep(WorkflowStepId.ProjectAndUnits);
        Assert.Equal(0, notifications);

        // Navigating to a new step notifies subscribers.
        state.SetActiveStep(WorkflowStepId.NodesAndGrids);
        Assert.Equal(WorkflowStepId.NodesAndGrids, state.ActiveStep);
        Assert.Equal(1, notifications);

        // Collapsing and clicking a different step expands the dock panel.
        state.SetDockMode(PanelDockMode.Collapsed);
        Assert.Equal(PanelDockMode.Collapsed, state.DockMode);
        state.SetActiveStep(WorkflowStepId.MembersAndPlates);
        Assert.Equal(WorkflowStepId.MembersAndPlates, state.ActiveStep);
        Assert.Equal(PanelDockMode.Bottom, state.DockMode);
        Assert.Equal(3, notifications);

        // Collapsing and clicking the currently active step also expands the dock panel.
        state.SetDockMode(PanelDockMode.Collapsed);
        Assert.Equal(PanelDockMode.Collapsed, state.DockMode);
        state.SetActiveStep(WorkflowStepId.MembersAndPlates);
        Assert.Equal(WorkflowStepId.MembersAndPlates, state.ActiveStep);
        Assert.Equal(PanelDockMode.Bottom, state.DockMode);
        Assert.Equal(5, notifications);
    }

    [Theory]
    [InlineData(typeof(SpreadsheetDockPanel))]
    [InlineData(typeof(WorkflowRail))]
    [InlineData(typeof(TopToolbar))]
    [InlineData(typeof(StatusBar))]
    [InlineData(typeof(AnalyzePanel))]
    [InlineData(typeof(AreaLoadsSpreadsheet))]
    [InlineData(typeof(EndReleasesSpreadsheet))]
    [InlineData(typeof(LoadCasesSpreadsheet))]
    [InlineData(typeof(LoadCombinationsSpreadsheet))]
    [InlineData(typeof(MaterialsSpreadsheet))]
    [InlineData(typeof(MemberLoadsSpreadsheet))]
    [InlineData(typeof(MembersSpreadsheet))]
    [InlineData(typeof(NodalLoadsSpreadsheet))]
    [InlineData(typeof(NodesSpreadsheet))]
    [InlineData(typeof(RigidDiaphragmsSpreadsheet))]
    [InlineData(typeof(SectionsSpreadsheet))]
    [InlineData(typeof(ShellsSpreadsheet))]
    [InlineData(typeof(SupportsSpreadsheet))]
    public void ReactiveShellAndZeroParamSpreadsheets_ImplementIDisposable(Type componentType)
    {
        Assert.True(
            typeof(IDisposable).IsAssignableFrom(componentType),
            $"{componentType.Name} must implement IDisposable to unsubscribe from ModelStateService.StateChanged.");
    }
}
