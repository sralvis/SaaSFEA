namespace SaaSFEA.Web.Services;

/// <summary>
/// Identifies the 10 sequential engineering workflow steps in the SaaSFEA left navigation rail.
/// </summary>
public enum WorkflowStepId
{
    /// <summary>Step 1: Project metadata and display/input unit system configuration.</summary>
    ProjectAndUnits = 1,

    /// <summary>Step 2: Structural material definitions (steel, concrete, wood, aluminum, custom).</summary>
    Materials = 2,

    /// <summary>Step 3: Cross-section profiles and geometric/mechanical properties.</summary>
    Sections = 3,

    /// <summary>Step 4: Structural nodes (joints) and coordinate grids.</summary>
    NodesAndGrids = 4,

    /// <summary>Step 5: Nodal boundary conditions, restraints, and elastic springs.</summary>
    Supports = 5,

    /// <summary>Step 6: 1D frame/truss members, end releases, rigid offsets, and plates.</summary>
    MembersAndPlates = 6,

    /// <summary>Step 7: Primary load cases, nodal/member loads, and ASCE 7-22 load combinations.</summary>
    LoadsAndCombos = 7,

    /// <summary>Step 8: Model validation, solver options, and sparse linear static execution.</summary>
    Analyze = 8,

    /// <summary>Step 9: Nodal displacements, support reactions, and member internal force diagrams.</summary>
    Results = 9,

    /// <summary>Step 10: Structural code design checks (AISC 360, ACI 318, NDS) and calculation reports.</summary>
    Design = 10,
}

/// <summary>
/// Specifies the docking layout mode of the spreadsheet/inspector panel.
/// </summary>
public enum PanelDockMode
{
    /// <summary>Docked horizontally below the central viewport.</summary>
    Bottom = 0,

    /// <summary>Docked vertically in a split pane to the right of the central viewport.</summary>
    Right = 1,

    /// <summary>Expanded to fill the workspace area for intensive spreadsheet editing.</summary>
    Maximized = 2,

    /// <summary>Collapsed to a minimal bar to maximize viewport screen area.</summary>
    Collapsed = 3,
}

/// <summary>
/// Identifies the completion state of a workflow step badge.
/// </summary>
public enum StepBadgeStatus
{
    /// <summary>Step has not yet been populated.</summary>
    Pending = 0,

    /// <summary>Step has valid data configured.</summary>
    Complete = 1,

    /// <summary>Step has validation warnings or errors requiring attention.</summary>
    Warning = 2,

    /// <summary>Step is a future/optional phase placeholder.</summary>
    Upcoming = 3,
}

/// <summary>
/// Describes metadata for one of the 10 workflow steps in the left rail.
/// </summary>
/// <param name="Id">The step identifier (1–10).</param>
/// <param name="Number">The 1-based step number.</param>
/// <param name="Title">Full display title of the step.</param>
/// <param name="ShortLabel">Compact label used when space is constrained.</param>
/// <param name="IconGlyph">Compact monospace/Unicode glyph for the collapsed rail.</param>
/// <param name="Tooltip">Detailed engineering tooltip explaining the step's purpose.</param>
public sealed record WorkflowStepDefinition(
    WorkflowStepId Id,
    int Number,
    string Title,
    string ShortLabel,
    string IconGlyph,
    string Tooltip);

/// <summary>
/// Provides the canonical ordered definitions for the 10-step SaaSFEA engineering workflow.
/// </summary>
public static class WorkflowStepCatalog
{
    /// <summary>Gets all 10 ordered workflow steps.</summary>
    public static IReadOnlyList<WorkflowStepDefinition> All { get; } =
    [
        new(WorkflowStepId.ProjectAndUnits, 1, "Project and Units", "Units", "01",
            "Step 1: Define project title, gravity constant, 2D/3D space mode, and active display unit system (kip-ft, kN-m, etc.)."),
        new(WorkflowStepId.Materials, 2, "Materials", "Matls", "02",
            "Step 2: Define or select isotropic/orthotropic materials (ASTM A992/A36 steel, ACI concrete, wood, aluminum)."),
        new(WorkflowStepId.Sections, 3, "Sections", "Sect", "03",
            "Step 3: Define cross-section shapes (W-shapes, HSS tubes, pipes, rectangles) and section moduli."),
        new(WorkflowStepId.NodesAndGrids, 4, "Nodes and Grids", "Nodes", "04",
            "Step 4: Define structural joint coordinates (X, Y, Z) and snap grids in the active length unit."),
        new(WorkflowStepId.Supports, 5, "Supports", "Supp", "05",
            "Step 5: Assign fixed, pinned, roller, or elastic spring boundary conditions to structural nodes."),
        new(WorkflowStepId.MembersAndPlates, 6, "Members and Plates", "Memb", "06",
            "Step 6: Connect nodes with frame/truss members, end releases, rigid end offsets, and plate/shell elements."),
        new(WorkflowStepId.LoadsAndCombos, 7, "Loads and Combos", "Loads", "07",
            "Step 7: Define primary load cases (D, L, W, E, T), nodal/member loads, and ASCE 7-22 LRFD/ASD combinations."),
        new(WorkflowStepId.Analyze, 8, "Analyze", "Solve", "08",
            "Step 8: Validate model integrity and execute the pure-C# CSR sparse direct solver."),
        new(WorkflowStepId.Results, 9, "Results", "Reslt", "09",
            "Step 9: Inspect nodal deflections, support reactions, and member N/V/M/T force envelopes."),
        new(WorkflowStepId.Design, 10, "Design", "Dsgn", "10",
            "Step 10: Perform code design unity checks (AISC 360-22, ACI 318-19, NDS) and export calculation reports."),
    ];
}
