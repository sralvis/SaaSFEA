using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Units;
using SaaSFEA.IO.Sap2000;
using SaaSFEA.Web.Components.Viewport;

namespace SaaSFEA.Web.Services;

/// <summary>
/// Central reactive state store for the SaaSFEA Blazor WebAssembly application shell.
/// Manages the canonical SI <see cref="StructuralModel"/>, undo/redo command stack,
/// active unit system, 2D/3D mode, 10-step workflow navigation, viewport selection,
/// dock panel layout, and linear static solver execution.
/// </summary>
public sealed class ModelStateService
{
    private const int MaxUndoHistory = 100;

    private readonly List<IModelCommand> _undoStack = [];
    private readonly List<IModelCommand> _redoStack = [];
    private WorkspaceSnapshot _snapshot;

    /// <summary>Occurs whenever any reactive model, selection, or UI shell property changes.</summary>
    public event Action? StateChanged;

    /// <summary>
    /// Initializes a new <see cref="ModelStateService"/> with an empty 2D workspace in <c>kip-ft</c>.
    /// </summary>
    public ModelStateService()
    {
        _snapshot = StructuralTemplateFactory.CreateBlank(UnitPreset.KipFt, AnalysisDimension.PlaneXY2D);
        ValidationResult = _snapshot.Model.Validate();
    }

    /// <summary>Gets the current immutable <see cref="StructuralModel"/> snapshot.</summary>
    public StructuralModel CurrentModel => _snapshot.Model;

    /// <summary>Gets the current <see cref="WorkspaceSnapshot"/>.</summary>
    public WorkspaceSnapshot CurrentSnapshot => _snapshot;

    /// <summary>Gets the active analysis dimension (2D XY Plane or 3D Space).</summary>
    public AnalysisDimension Dimension => _snapshot.Dimension;

    /// <summary>Gets the active display and input <see cref="UnitSystem"/>.</summary>
    public UnitSystem ActiveUnits => UnitSystem.FromPreset(_snapshot.Model.Metadata.DisplayUnitPreset);

    /// <summary>Gets the currently selected step in the 10-step left workflow rail.</summary>
    public WorkflowStepId ActiveStep { get; private set; } = WorkflowStepId.ProjectAndUnits;

    /// <summary>Gets the current dock mode of the bottom/split spreadsheet panel.</summary>
    public PanelDockMode DockMode { get; private set; } = PanelDockMode.Bottom;

    /// <summary>Gets whether the left 10-step workflow rail is collapsed.</summary>
    public bool IsRailCollapsed { get; private set; }

    /// <summary>Gets a monotonically increasing epoch incremented whenever a new model or template is loaded.</summary>
    public long WorkspaceLoadEpoch { get; private set; }

    /// <summary>Gets whether the deformed shape overlay is enabled in the viewport.</summary>
    public bool ShowDeformedShape { get; private set; } = true;

    /// <summary>Gets whether the coordinate snap grid is visible in the viewport.</summary>
    public bool ShowGrid { get; private set; } = true;

    /// <summary>Gets whether interactive viewport drawing snaps to grid intersections.</summary>
    public bool SnapToGrid { get; private set; } = true;

    /// <summary>Gets whether extruded 3D cross-section geometry is rendered in the viewport.</summary>
    public bool ShowExtrudedSections { get; private set; } = true;

    /// <summary>Gets whether solved support reaction arrows and labels are displayed in the viewport.</summary>
    public bool ShowReactionArrows { get; private set; } = true;

    /// <summary>Gets whether applied nodal and member load arrows are displayed in the viewport.</summary>
    public bool ShowAppliedLoads { get; private set; }

    /// <summary>Gets whether node and member identifier labels are displayed in the viewport.</summary>
    public bool ShowLabels { get; private set; } = true;

    /// <summary>Gets the active internal force/moment diagram rendered in the viewport.</summary>
    public ViewportDiagramKind ActiveDiagram { get; private set; } = ViewportDiagramKind.None;

    /// <summary>Gets the user scaling multiplier applied to the deformed shape overlay.</summary>
    public double DeformedScaleMultiplier { get; private set; } = 1.0;

    /// <summary>Gets the user scaling multiplier applied to internal force/moment diagrams.</summary>
    public double DiagramScaleMultiplier { get; private set; } = 1.0;

    /// <summary>Gets the viewport grid snap spacing in canonical SI meters (null = preset default).</summary>
    private double? _gridSpacingMetersOverride;

    /// <summary>Gets the effective viewport grid snap spacing in canonical SI meters.</summary>
    public double GridSpacingMeters => _gridSpacingMetersOverride ?? GetDefaultGridSpacingMeters(ActiveUnits);

    /// <summary>Gets whether the model has unsaved modifications.</summary>
    public bool IsDirty { get; private set; }

    /// <summary>Gets whether a solver execution is currently in progress.</summary>
    public bool IsSolving { get; private set; }

    /// <summary>Gets the latest model validation result.</summary>
    public ModelValidationResult ValidationResult { get; private set; }

    /// <summary>Gets the latest linear static analysis result, or <c>null</c> if not yet run.</summary>
    public LinearStaticAnalysisResult? AnalysisResult { get; private set; }

    /// <summary>Gets whether <see cref="AnalysisResult"/> is stale due to subsequent model edits.</summary>
    public bool IsResultsStale { get; private set; }

    /// <summary>Gets the currently selected node ID in the viewport/spreadsheets.</summary>
    public string? SelectedNodeId { get; private set; }

    /// <summary>Gets the currently selected member ID in the viewport/spreadsheets.</summary>
    public string? SelectedMemberId { get; private set; }

    /// <summary>Gets the currently active load case or combination ID for load/result display.</summary>
    public string? SelectedResultCaseId { get; private set; }

    /// <summary>Gets the latest user-facing status bar message.</summary>
    public string StatusMessage { get; private set; } = "Ready — Select a Quick Structural Template or start defining Units & Materials.";

    /// <summary>Gets the latest status message error flag.</summary>
    public bool IsStatusError { get; private set; }

    /// <summary>Gets the diagnostic report from the most recent file import, if any.</summary>
    public UnifiedImportResult? LastImportDiagnostic { get; private set; }

    /// <summary>Gets whether an undo operation is available.</summary>
    public bool CanUndo => _undoStack.Count > 0;

    /// <summary>Gets whether a redo operation is available.</summary>
    public bool CanRedo => _redoStack.Count > 0;

    /// <summary>Gets the number of commands currently on the undo stack.</summary>
    public int UndoCount => _undoStack.Count;

    /// <summary>Gets the number of commands currently on the redo stack.</summary>
    public int RedoCount => _redoStack.Count;

    /// <summary>Gets the description of the next command to undo, if any.</summary>
    public string? UndoDescription => _undoStack.Count > 0 ? _undoStack[^1].Description : null;

    /// <summary>Gets the description of the next command to redo, if any.</summary>
    public string? RedoDescription => _redoStack.Count > 0 ? _redoStack[^1].Description : null;

    /// <summary>
    /// Executes a reversible <see cref="IModelCommand"/>, pushes it onto the undo stack,
    /// clears the redo stack, and notifies subscribers.
    /// </summary>
    public void ExecuteCommand(IModelCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);

        WorkspaceSnapshot next = command.Execute(_snapshot);
        if (Equals(next, _snapshot))
        {
            return;
        }

        _snapshot = next;
        _undoStack.Add(command);
        if (_undoStack.Count > MaxUndoHistory)
        {
            _undoStack.RemoveAt(0);
        }

        _redoStack.Clear();
        IsDirty = true;
        RefreshValidationAndResultsStaleness();
        SetStatus(command.Description, isError: false);
        NotifyStateChanged();
    }

    /// <summary>Undoes the most recent model command.</summary>
    public bool Undo()
    {
        if (!CanUndo)
        {
            return false;
        }

        IModelCommand cmd = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);
        _snapshot = cmd.Undo(_snapshot);
        _redoStack.Add(cmd);

        IsDirty = true;
        RefreshValidationAndResultsStaleness();
        SetStatus($"Undid: {cmd.Description}", isError: false);
        NotifyStateChanged();
        return true;
    }

    /// <summary>Redoes the most recently undone model command.</summary>
    public bool Redo()
    {
        if (!CanRedo)
        {
            return false;
        }

        IModelCommand cmd = _redoStack[^1];
        _redoStack.RemoveAt(_redoStack.Count - 1);
        _snapshot = cmd.Execute(_snapshot);
        _undoStack.Add(cmd);

        IsDirty = true;
        RefreshValidationAndResultsStaleness();
        SetStatus($"Redid: {cmd.Description}", isError: false);
        NotifyStateChanged();
        return true;
    }

    /// <summary>Resets the workspace to a blank structural model and clears undo/redo history.</summary>
    public void NewBlankModel(UnitPreset? unitPreset = null, AnalysisDimension? dimension = null)
    {
        UnitPreset preset = unitPreset ?? ActiveUnits.Preset;
        AnalysisDimension dim = dimension ?? Dimension;
        _snapshot = StructuralTemplateFactory.CreateBlank(preset, dim);
        ResetTransientSessionState($"Created new blank {(dim == AnalysisDimension.PlaneXY2D ? "2D" : "3D")} model ({UnitSystem.FromPreset(preset).Name}).");
        ActiveStep = WorkflowStepId.ProjectAndUnits;
        NotifyStateChanged();
    }

    /// <summary>Applies a Quick Structural Template wizard through the undoable command stack or fresh load.</summary>
    public void ApplyTemplate(StructuralTemplateParameters parameters, bool clearHistory = false)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        WorkspaceSnapshot templateSnapshot = StructuralTemplateFactory.CreateFromTemplate(parameters);

        if (clearHistory)
        {
            _snapshot = templateSnapshot;
            ResetTransientSessionState($"Loaded template: {templateSnapshot.Model.Metadata.Title}");
        }
        else
        {
            ExecuteCommand(ModelCommands.ReplaceWorkspace(
                $"Load template: {templateSnapshot.Model.Metadata.Title}",
                templateSnapshot.Model,
                templateSnapshot.Dimension));
            WorkspaceLoadEpoch++;
            AnalysisResult = null;
            IsResultsStale = false;
            ActiveDiagram = ViewportDiagramKind.None;
            SelectedNodeId = null;
            SelectedMemberId = null;
            SelectedResultCaseId = templateSnapshot.Model.LoadCases.Keys.OrderBy(k => k, StringComparer.Ordinal).FirstOrDefault();
        }

        ActiveStep = WorkflowStepId.LoadsAndCombos;
        NotifyStateChanged();
    }

    /// <summary>Switches the active unit preset via an undoable command.</summary>
    public void SetUnitPreset(UnitPreset preset)
    {
        if (ActiveUnits.Preset == preset)
        {
            return;
        }

        ExecuteCommand(ModelCommands.SetUnitPreset(preset));
    }

    /// <summary>Switches the active 2D/3D analysis mode via an undoable command.</summary>
    public void SetDimension(AnalysisDimension dimension)
    {
        if (Dimension == dimension)
        {
            return;
        }

        ExecuteCommand(ModelCommands.SetDimension(dimension));
    }

    /// <summary>Navigates to one of the 10 workflow steps in the left rail.</summary>
    public void SetActiveStep(WorkflowStepId step)
    {
        if (ActiveStep == step)
        {
            return;
        }

        ActiveStep = step;
        if (DockMode == PanelDockMode.Collapsed)
        {
            DockMode = PanelDockMode.Bottom;
        }

        NotifyStateChanged();
    }

    /// <summary>Sets the spreadsheet panel dock mode.</summary>
    public void SetDockMode(PanelDockMode dockMode)
    {
        if (DockMode == dockMode)
        {
            return;
        }

        DockMode = dockMode;
        NotifyStateChanged();
    }

    /// <summary>Toggles collapse/expand state of the 10-step left workflow rail.</summary>
    public void ToggleRailCollapsed()
    {
        IsRailCollapsed = !IsRailCollapsed;
        NotifyStateChanged();
    }

    /// <summary>Toggles deformed shape visualization in the viewport.</summary>
    public void ToggleDeformedShape()
    {
        ShowDeformedShape = !ShowDeformedShape;
        NotifyStateChanged();
    }

    /// <summary>Toggles the viewport snap grid.</summary>
    public void ToggleGrid()
    {
        ShowGrid = !ShowGrid;
        NotifyStateChanged();
    }

    /// <summary>Toggles pointer grid snapping during interactive drawing.</summary>
    public void ToggleSnapToGrid()
    {
        SnapToGrid = !SnapToGrid;
        NotifyStateChanged();
    }

    /// <summary>Sets the grid snap spacing from a positive value in the active length display unit.</summary>
    public void SetGridSpacingDisplay(double displaySpacing)
    {
        if (!double.IsFinite(displaySpacing) || displaySpacing <= 0.0)
        {
            return;
        }

        double meters = ActiveUnits.LengthFromDisplay(displaySpacing).Meters;
        if (meters >= 1e-4 && meters <= 1e4)
        {
            _gridSpacingMetersOverride = meters;
            NotifyStateChanged();
        }
    }

    /// <summary>Gets the current grid snap spacing converted to the active display length unit.</summary>
    public double GetGridSpacingDisplay() =>
        ActiveUnits.ToDisplay(Length.FromMeters(GridSpacingMeters));

    /// <summary>Toggles extruded 3D cross-section preview meshes in the viewport.</summary>
    public void ToggleExtrudedSections()
    {
        ShowExtrudedSections = !ShowExtrudedSections;
        NotifyStateChanged();
    }

    /// <summary>Toggles support reaction arrows in the viewport.</summary>
    public void ToggleReactionArrows()
    {
        ShowReactionArrows = !ShowReactionArrows;
        NotifyStateChanged();
    }

    /// <summary>Toggles applied load preview arrows in the viewport.</summary>
    public void ToggleAppliedLoads()
    {
        ShowAppliedLoads = !ShowAppliedLoads;
        NotifyStateChanged();
    }

    /// <summary>Toggles node and member labels in the viewport.</summary>
    public void ToggleLabels()
    {
        ShowLabels = !ShowLabels;
        NotifyStateChanged();
    }

    /// <summary>Selects the internal force/moment diagram displayed in the viewport.</summary>
    public void SetActiveDiagram(ViewportDiagramKind diagram)
    {
        if (ActiveDiagram == diagram)
        {
            return;
        }

        ActiveDiagram = diagram;
        NotifyStateChanged();
    }

    /// <summary>Sets the deformed shape display scale multiplier.</summary>
    public void SetDeformedScaleMultiplier(double multiplier)
    {
        if (!double.IsFinite(multiplier))
        {
            return;
        }

        DeformedScaleMultiplier = Math.Clamp(multiplier, 0.1, 20.0);
        NotifyStateChanged();
    }

    /// <summary>Sets the force/moment diagram amplitude multiplier.</summary>
    public void SetDiagramScaleMultiplier(double multiplier)
    {
        if (!double.IsFinite(multiplier))
        {
            return;
        }

        DiagramScaleMultiplier = Math.Clamp(multiplier, 0.1, 10.0);
        NotifyStateChanged();
    }

    /// <summary>Clears any active node or member selection.</summary>
    public void ClearSelection()
    {
        if (SelectedNodeId is null && SelectedMemberId is null)
        {
            return;
        }

        SelectedNodeId = null;
        SelectedMemberId = null;
        NotifyStateChanged();
    }

    /// <summary>Reports an error message in the shell status bar.</summary>
    public void SetStatusError(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        SetStatus(message, isError: true);
        NotifyStateChanged();
    }

    /// <summary>Selects a node in the viewport and spreadsheet inspector.</summary>
    public void SelectNode(string? nodeId)
    {
        SelectedNodeId = nodeId;
        if (nodeId is not null)
        {
            SelectedMemberId = null;
        }

        NotifyStateChanged();
    }

    /// <summary>Selects a member in the viewport and spreadsheet inspector.</summary>
    public void SelectMember(string? memberId)
    {
        SelectedMemberId = memberId;
        if (memberId is not null)
        {
            SelectedNodeId = null;
        }

        NotifyStateChanged();
    }

    /// <summary>Selects the active load case or combination for result display.</summary>
    public void SelectResultCase(string? caseOrComboId)
    {
        SelectedResultCaseId = caseOrComboId;
        NotifyStateChanged();
    }

    /// <summary>
    /// Validates and solves the current structural model using <see cref="LinearStaticSolver"/>.
    /// </summary>
    public LinearStaticAnalysisResult RunAnalysis()
    {
        IsSolving = true;
        NotifyStateChanged();

        try
        {
            LinearStaticAnalysisResult result = LinearStaticSolver.Solve(
                CurrentModel,
                new LinearStaticOptions
                {
                    Dimension = Dimension,
                    MemberStations = 11,
                });

            AnalysisResult = result;
            ValidationResult = result.ValidationResult;
            IsResultsStale = false;

            if (result.IsSuccess)
            {
                SelectedResultCaseId ??= result.LoadCombinationResults.Keys.FirstOrDefault()
                    ?? result.LoadCaseResults.Keys.FirstOrDefault();
                ActiveStep = WorkflowStepId.Results;
                SetStatus(
                    $"Analysis complete — {result.LoadCaseResults.Count} load case(s), {result.LoadCombinationResults.Count} combo(s), RCM BW {result.OriginalBandwidth}→{result.ReorderedBandwidth}.",
                    isError: false);
            }
            else
            {
                ActiveStep = WorkflowStepId.Analyze;
                string firstMsg = result.ValidationResult.Errors.FirstOrDefault()?.Message
                    ?? result.FactorizationDiagnostics.FirstOrDefault()?.Message
                    ?? "Analysis failed; inspect diagnostics.";
                SetStatus($"Analysis failed: {firstMsg}", isError: true);
            }

            return result;
        }
        finally
        {
            IsSolving = false;
            NotifyStateChanged();
        }
    }

    /// <summary>Serializes the current workspace to <c>.sfea.json</c> and marks the model clean.</summary>
    public string ExportSfeaJson()
    {
        string json = ModelSerializationService.Serialize(_snapshot);
        IsDirty = false;
        SetStatus($"Exported {GetSuggestedFileName()} ({CurrentModel.Nodes.Count} nodes, {CurrentModel.Members.Count} members).", isError: false);
        NotifyStateChanged();
        return json;
    }

    /// <summary>
    /// Exports the current structural model to the specified <see cref="ModelFileFormat"/>
    /// (<c>.sfea.json</c>, <c>.s2k</c>, <c>$2k</c>, <c>.r3d</c>, <c>.r2d</c>, or <c>.std</c>) 100% client-side.
    /// </summary>
    public UnifiedExportPayload ExportModel(
        ModelFileFormat format,
        UnitPreset? unitPresetOverride = null,
        Sap2000CoordinateMapping sapMapping = Sap2000CoordinateMapping.ZUpToYUp)
    {
        UnifiedExportPayload payload = UnifiedModelIoService.Export(
            _snapshot,
            format,
            unitPresetOverride,
            sapMapping);
        IsDirty = false;
        SetStatus(
            $"Exported {payload.FileName} ({UnifiedModelIoService.GetDisplayLabel(format)} — {CurrentModel.Nodes.Count} nodes, {CurrentModel.Members.Count} members).",
            isError: false);
        NotifyStateChanged();
        return payload;
    }

    /// <summary>
    /// Imports any supported structural model file (<c>.sfea.json</c>, <c>.s2k</c>, <c>$2k</c>,
    /// <c>.r3d</c>, <c>.r2d</c>, or <c>.std</c>) into the workspace and stores its <see cref="UnifiedImportResult"/>.
    /// </summary>
    public UnifiedImportResult ImportFile(string content, string fileName, UnifiedImportOptions? options = null)
    {
        UnifiedImportResult result = UnifiedModelIoService.Import(content, fileName, options);
        _snapshot = result.Snapshot;
        _gridSpacingMetersOverride = null;
        string warningSuffix = result.Report.HasWarnings
            ? $" — {result.Report.Warnings.Count} warning(s)"
            : string.Empty;
        ResetTransientSessionState(
            $"Imported '{result.FileName}' [{result.Report.SourceFormat}] ({result.Snapshot.Model.Nodes.Count} nodes, {result.Snapshot.Model.Members.Count} members{warningSuffix}).");
        LastImportDiagnostic = result;
        ActiveStep = WorkflowStepId.NodesAndGrids;
        NotifyStateChanged();
        return result;
    }

    /// <summary>
    /// Attempts to import any supported structural model file safely, returning diagnostics and reporting errors to the status bar.
    /// </summary>
    public bool TryImportFile(
        string content,
        string fileName,
        out UnifiedImportResult? importResult,
        out string? errorMessage,
        UnifiedImportOptions? options = null)
    {
        try
        {
            importResult = ImportFile(content, fileName, options);
            errorMessage = null;
            return true;
        }
        catch (Exception ex)
        {
            importResult = null;
            string fileLabel = string.IsNullOrWhiteSpace(fileName) ? "dropped file" : fileName;
            errorMessage = $"Unable to import '{fileLabel}': {ex.Message}";
            SetStatusError(errorMessage);
            return false;
        }
    }

    /// <summary>Imports a <c>.sfea.json</c> payload into the workspace and clears undo history.</summary>
    public void ImportSfeaJson(string json, string? sourceFileName = null)
    {
        WorkspaceSnapshot imported = ModelSerializationService.Deserialize(json);
        _snapshot = imported;
        _gridSpacingMetersOverride = null;
        string label = string.IsNullOrWhiteSpace(sourceFileName) ? imported.Model.Metadata.Title : sourceFileName;
        ResetTransientSessionState($"Opened '{label}' ({imported.Model.Nodes.Count} nodes, {imported.Model.Members.Count} members).");
        ActiveStep = WorkflowStepId.NodesAndGrids;
        NotifyStateChanged();
    }

    /// <summary>
    /// Attempts to import a <c>.sfea.json</c> payload safely, reporting validation or parse errors to the status bar
    /// instead of throwing.
    /// </summary>
    public bool TryImportSfeaJson(string json, string? sourceFileName, out string? errorMessage)
    {
        try
        {
            ImportSfeaJson(json, sourceFileName);
            errorMessage = null;
            return true;
        }
        catch (Exception ex)
        {
            string fileLabel = string.IsNullOrWhiteSpace(sourceFileName) ? "dropped file" : sourceFileName;
            errorMessage = $"Unable to load '{fileLabel}': {ex.Message}";
            SetStatusError(errorMessage);
            return false;
        }
    }

    /// <summary>Gets a sanitized <c>.sfea.json</c> download filename for the current project.</summary>
    public string GetSuggestedFileName()
    {
        string raw = string.IsNullOrWhiteSpace(CurrentModel.Metadata.Title) ? "model" : CurrentModel.Metadata.Title;
        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = new(raw.Select(ch => invalid.Contains(ch) || char.IsWhiteSpace(ch) ? '_' : ch).ToArray());
        return $"{cleaned.Trim('_').ToLowerInvariant()}.sfea.json";
    }

    /// <summary>Computes the completion badge status and compact badge text for a given workflow step.</summary>
    public (StepBadgeStatus Status, string BadgeText) GetStepBadge(WorkflowStepId step) => step switch
    {
        WorkflowStepId.ProjectAndUnits => (StepBadgeStatus.Complete, ActiveUnits.Name),
        WorkflowStepId.Materials => CurrentModel.Materials.Count > 0
            ? (StepBadgeStatus.Complete, CurrentModel.Materials.Count.ToString())
            : (StepBadgeStatus.Pending, "0"),
        WorkflowStepId.Sections => CurrentModel.CrossSections.Count > 0
            ? (StepBadgeStatus.Complete, CurrentModel.CrossSections.Count.ToString())
            : (StepBadgeStatus.Pending, "0"),
        WorkflowStepId.NodesAndGrids => CurrentModel.Nodes.Count >= 2
            ? (StepBadgeStatus.Complete, CurrentModel.Nodes.Count.ToString())
            : (StepBadgeStatus.Pending, CurrentModel.Nodes.Count.ToString()),
        WorkflowStepId.Supports => CurrentModel.Supports.Count > 0
            ? (StepBadgeStatus.Complete, CurrentModel.Supports.Count.ToString())
            : (CurrentModel.Members.Count > 0 ? StepBadgeStatus.Warning : StepBadgeStatus.Pending, "0"),
        WorkflowStepId.MembersAndPlates => CurrentModel.Members.Count > 0
            ? (StepBadgeStatus.Complete, CurrentModel.Members.Count.ToString())
            : (StepBadgeStatus.Pending, "0"),
        WorkflowStepId.LoadsAndCombos => CurrentModel.LoadCases.Count > 0
            ? (StepBadgeStatus.Complete, $"{CurrentModel.LoadCases.Count}+{CurrentModel.LoadCombinations.Count}")
            : (StepBadgeStatus.Pending, "0"),
        WorkflowStepId.Analyze => !ValidationResult.IsValid
            ? (StepBadgeStatus.Warning, $"{ValidationResult.Errors.Count}!")
            : (AnalysisResult is { IsSuccess: true } && !IsResultsStale
                ? (StepBadgeStatus.Complete, "OK")
                : (StepBadgeStatus.Pending, "Run")),
        WorkflowStepId.Results => AnalysisResult is { IsSuccess: true }
            ? (IsResultsStale ? StepBadgeStatus.Warning : StepBadgeStatus.Complete,
                IsResultsStale ? "Stale" : "Ready")
            : (StepBadgeStatus.Pending, "—"),
        WorkflowStepId.Design => (StepBadgeStatus.Upcoming, "P6"),
        _ => (StepBadgeStatus.Pending, "—"),
    };

    /// <summary>Gets the active <see cref="LoadCaseResult"/> matching <see cref="SelectedResultCaseId"/> if available.</summary>
    public LoadCaseResult? GetActiveResultCase()
    {
        if (AnalysisResult is not { IsSuccess: true })
        {
            return null;
        }

        if (!string.IsNullOrEmpty(SelectedResultCaseId))
        {
            if (AnalysisResult.LoadCombinationResults.TryGetValue(SelectedResultCaseId, out LoadCaseResult? combo))
            {
                return combo;
            }

            if (AnalysisResult.LoadCaseResults.TryGetValue(SelectedResultCaseId, out LoadCaseResult? lc))
            {
                return lc;
            }
        }

        return AnalysisResult.LoadCombinationResults.Values.FirstOrDefault()
            ?? AnalysisResult.LoadCaseResults.Values.FirstOrDefault();
    }

    private void RefreshValidationAndResultsStaleness()
    {
        ValidationResult = CurrentModel.Validate();
        if (AnalysisResult is not null)
        {
            IsResultsStale = true;
        }
    }

    private static double GetDefaultGridSpacingMeters(UnitSystem units) => units.Length switch
    {
        LengthUnit.Foot => Length.FromFeet(2.0).Meters,
        LengthUnit.Inch => Length.FromInches(24.0).Meters,
        LengthUnit.Millimeter => 1.0,
        LengthUnit.Centimeter => 1.0,
        _ => 1.0,
    };

    private void ResetTransientSessionState(string message)
    {
        WorkspaceLoadEpoch++;
        _undoStack.Clear();
        _redoStack.Clear();
        IsDirty = false;
        LastImportDiagnostic = null;
        AnalysisResult = null;
        IsResultsStale = false;
        ActiveDiagram = ViewportDiagramKind.None;
        SelectedNodeId = null;
        SelectedMemberId = null;
        SelectedResultCaseId = CurrentModel.LoadCombinations.Keys.FirstOrDefault()
            ?? CurrentModel.LoadCases.Keys.FirstOrDefault();
        ValidationResult = CurrentModel.Validate();
        SetStatus(message, isError: false);
    }

    private void SetStatus(string message, bool isError)
    {
        StatusMessage = message;
        IsStatusError = isError;
    }

    private void NotifyStateChanged() => StateChanged?.Invoke();
}
