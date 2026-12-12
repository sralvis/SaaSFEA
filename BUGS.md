# BUGS & FEATURE REGISTRY: SaaSFEA

## Active Bug & Feature Registry
*(No active bugs.)*

---

## Resolved Bugs Archive
- **[BUG-001]** Clicking on sidebar navigation (`WorkflowRail.razor`) does not immediately update the expanded details panel (`SpreadsheetDockPanel.razor`) — *Resolution:* Implemented `IDisposable` and subscribed to `ModelStateService.StateChanged` (via `InvokeAsync(StateHasChanged)`) in `SpreadsheetDockPanel.razor`, `WorkflowRail.razor`, `TopToolbar.razor`, `StatusBar.razor`, and all 14 zero-parameter spreadsheet/panel components; updated `ModelStateService.SetActiveStep` so clicking any step (including the currently active step) expands a collapsed dock panel immediately; added unit and regression tests in `ModelStateServiceTests.cs`.
