# BUGS & FEATURE REGISTRY: SaaSFEA

## Active Bug & Feature Registry
- **[BUG-001]** Clicking on sidebar navigation (`WorkflowRail.razor`) does not immediately update the expanded details panel (`SpreadsheetDockPanel.razor`) — *Root Cause:* `SpreadsheetDockPanel` has zero `[Parameter]`s and does not subscribe to `ModelStateService.StateChanged`, so Blazor skips re-rendering it on `Home.razor` updates (zero-parameter child spreadsheets also miss external state updates). Scheduled in `TODO.md` Priority 7 & `run_overnight_tasks.txt` Task 1 (`master` branch).


---

## Resolved Bugs Archive
