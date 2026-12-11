using SaaSFEA.Core.Model;
using SaaSFEA.Core.Solvers;
using SaaSFEA.Core.Solvers.Dynamics;
using SaaSFEA.Core.Solvers.Nonlinear;

namespace SaaSFEA.Web.Services;

/// <summary>
/// Selects the primary structural analysis solver executed locally in the dedicated Web Worker.
/// </summary>
public enum SolverRunMode
{
    /// <summary>First-order linear static finite element solver across all load cases and combinations.</summary>
    LinearStatic = 0,

    /// <summary>Iterative nonlinear static P-Delta and tension/compression-only solver with convergence logging.</summary>
    NonlinearPDelta = 1,

    /// <summary>Undamped free-vibration generalized eigenvalue modal analysis (<c>Kφ = ω²Mφ</c>).</summary>
    ModalOnly = 2,

    /// <summary>Linear elastic stability / buckling analysis (<c>(K_E + λ K_G)φ = 0</c>) under a reference load.</summary>
    BucklingOnly = 3,
}

/// <summary>
/// Reports the terminal execution status of a background worker analysis job.
/// </summary>
public enum SolverExecutionStatus
{
    /// <summary>The solver ran to completion (check solver <c>IsSuccess</c> for structural validity/convergence).</summary>
    Completed = 0,

    /// <summary>The user cancelled the analysis and the worker job was terminated cleanly.</summary>
    Cancelled = 1,

    /// <summary>An unexpected internal or protocol error prevented completion.</summary>
    Failed = 2,
}

/// <summary>
/// User-configurable nonlinear and second-order P-Delta solver settings passed to the Web Worker.
/// </summary>
public sealed record NonlinearAnalysisConfig
{
    /// <summary>Gets the default nonlinear solver settings.</summary>
    public static NonlinearAnalysisConfig Default { get; } = new();

    /// <summary>Gets whether second-order P-Delta geometric stiffness (<c>K_G</c>) iteration is enabled.</summary>
    public bool EnablePDelta { get; init; } = true;

    /// <summary>Gets the geometric stiffness formulation (consistent cubic-Hermite or string stiffness).</summary>
    public PDeltaFormulation PDeltaFormulation { get; init; } = PDeltaFormulation.Consistent;

    /// <summary>Gets whether iterative tension-only / compression-only member and soil-spring status updates are enabled.</summary>
    public bool EnableTensionCompressionOnly { get; init; } = true;

    /// <summary>Gets whether master-slave <see cref="RigidDiaphragm"/> kinematic constraints are enforced.</summary>
    public bool EnableRigidDiaphragms { get; init; } = true;

    /// <summary>Gets the maximum allowed nonlinear iterations per load case or combination.</summary>
    public int MaxIterations { get; init; } = 50;

    /// <summary>Gets the relative L2 displacement convergence tolerance.</summary>
    public double DisplacementTolerance { get; init; } = 1e-6;

    /// <summary>Gets the relative maximum member axial force convergence tolerance.</summary>
    public double AxialForceTolerance { get; init; } = 1e-5;

    /// <summary>Gets the residual stiffness factor applied to inactive tension/compression-only members.</summary>
    public double InactiveMemberStiffnessFactor { get; init; } = 0.0;

    /// <summary>Converts this UI configuration into canonical Core <see cref="NonlinearSolverOptions"/>.</summary>
    public NonlinearSolverOptions ToCoreOptions(AnalysisDimension dimension) => new()
    {
        Dimension = dimension,
        EnablePDelta = EnablePDelta,
        PDeltaFormulation = PDeltaFormulation,
        EnableTensionCompressionOnly = EnableTensionCompressionOnly,
        EnableRigidDiaphragms = EnableRigidDiaphragms,
        MaxIterations = Math.Clamp(MaxIterations, 1, 500),
        DisplacementTolerance = Math.Max(1e-12, DisplacementTolerance),
        AxialForceTolerance = Math.Max(1e-12, AxialForceTolerance),
        InactiveMemberStiffnessFactor = Math.Clamp(InactiveMemberStiffnessFactor, 0.0, 0.1),
    };
}

/// <summary>
/// User-configurable modal eigenvalue extraction options passed to the Web Worker.
/// </summary>
public sealed record ModalAnalysisConfig
{
    /// <summary>Gets the default modal solver settings (6 modes, consistent mass, Subspace Iteration).</summary>
    public static ModalAnalysisConfig Default { get; } = new();

    /// <summary>Gets the target number of lowest natural vibration modes to extract.</summary>
    public int ModeCount { get; init; } = 6;

    /// <summary>Gets the element mass discretization formulation (consistent or lumped).</summary>
    public MassFormulation MassFormulation { get; init; } = MassFormulation.Consistent;

    /// <summary>Gets the generalized eigenvalue solver algorithm.</summary>
    public EigenSolverMethod SolverMethod { get; init; } = EigenSolverMethod.SubspaceIteration;

    /// <summary>Gets whether to assemble element mass from material densities.</summary>
    public bool IncludeElementSelfMass { get; init; } = true;

    /// <summary>Gets whether diagonal rotary inertia is included under lumped mass.</summary>
    public bool IncludeLumpedRotaryInertia { get; init; }

    /// <summary>Gets whether rigid diaphragm kinematic constraints are enforced.</summary>
    public bool EnableRigidDiaphragms { get; init; } = true;

    /// <summary>Gets the maximum eigensolver iterations.</summary>
    public int MaxIterations { get; init; } = 200;

    /// <summary>Gets the relative eigenvalue convergence tolerance.</summary>
    public double ConvergenceTolerance { get; init; } = 1e-8;

    /// <summary>Converts this UI configuration into canonical Core <see cref="ModalAnalysisOptions"/>.</summary>
    public ModalAnalysisOptions ToCoreOptions(AnalysisDimension dimension) => new()
    {
        Dimension = dimension,
        ModeCount = Math.Clamp(ModeCount, 1, 48),
        MassFormulation = MassFormulation,
        SolverMethod = SolverMethod,
        IncludeElementSelfMass = IncludeElementSelfMass,
        IncludeLumpedRotaryInertia = IncludeLumpedRotaryInertia,
        EnableRigidDiaphragms = EnableRigidDiaphragms,
        MaxIterations = Math.Clamp(MaxIterations, 20, 1000),
        ConvergenceTolerance = Math.Max(1e-12, ConvergenceTolerance),
    };
}

/// <summary>
/// User-configurable linear elastic buckling options passed to the Web Worker.
/// </summary>
public sealed record BucklingAnalysisConfig
{
    /// <summary>Gets the default linear buckling settings (4 modes, consistent geometric stiffness).</summary>
    public static BucklingAnalysisConfig Default { get; } = new();

    /// <summary>Gets the optional reference load case or combination identifier (empty uses first load case).</summary>
    public string ReferenceLoadId { get; init; } = string.Empty;

    /// <summary>Gets the target number of lowest buckling modes to extract.</summary>
    public int ModeCount { get; init; } = 4;

    /// <summary>Gets the geometric stiffness formulation.</summary>
    public PDeltaFormulation GeometricStiffnessFormulation { get; init; } = PDeltaFormulation.Consistent;

    /// <summary>Gets the generalized eigenvalue algorithm.</summary>
    public EigenSolverMethod SolverMethod { get; init; } = EigenSolverMethod.SubspaceIteration;

    /// <summary>Gets whether rigid diaphragm constraints are enforced.</summary>
    public bool EnableRigidDiaphragms { get; init; } = true;

    /// <summary>Gets whether negative critical buckling factors (under reversed load) are included.</summary>
    public bool IncludeNegativeModes { get; init; }

    /// <summary>Gets the maximum eigensolver iterations.</summary>
    public int MaxIterations { get; init; } = 200;

    /// <summary>Gets the relative eigenvalue convergence tolerance.</summary>
    public double ConvergenceTolerance { get; init; } = 1e-8;

    /// <summary>Converts this UI configuration into canonical Core <see cref="LinearBucklingOptions"/>.</summary>
    public LinearBucklingOptions ToCoreOptions(AnalysisDimension dimension) => new()
    {
        Dimension = dimension,
        ModeCount = Math.Clamp(ModeCount, 1, 24),
        GeometricStiffnessFormulation = GeometricStiffnessFormulation,
        SolverMethod = SolverMethod,
        EnableRigidDiaphragms = EnableRigidDiaphragms,
        IncludeNegativeModes = IncludeNegativeModes,
        MaxIterations = Math.Clamp(MaxIterations, 20, 1000),
        ConvergenceTolerance = Math.Max(1e-12, ConvergenceTolerance),
    };
}

/// <summary>
/// Real-time progress and per-iteration telemetry streamed from the Web Worker back to the main thread.
/// </summary>
public sealed record SolverProgressUpdate(
    string JobId,
    string Stage,
    double PercentComplete,
    string CaseId,
    bool IsCombination,
    int CaseIndex,
    int TotalCases,
    int Iteration,
    int MaxIterations,
    double RelativeDisplacementChange,
    double RelativeAxialForceChange,
    int ActiveStatusChanges,
    bool Converged,
    string Message);

/// <summary>
/// Structured solver convergence log row captured during worker execution for UI inspection.
/// </summary>
public sealed record ConvergenceLogEntry(
    string CaseId,
    bool IsCombination,
    int Iteration,
    double RelativeDisplacementChange,
    double RelativeAxialForceChange,
    int ActiveStatusChanges,
    bool Converged,
    string StatusNote);

/// <summary>
/// Encapsulates a complete client-side analysis job dispatched to the Web Worker.
/// </summary>
public sealed record SolverExecutionRequest
{
    /// <summary>Gets the unique job identifier used for progress matching and cancellation.</summary>
    public required string JobId { get; init; }

    /// <summary>Gets the serialized canonical <c>.sfea.json</c> snapshot payload.</summary>
    public required string ModelJson { get; init; }

    /// <summary>Gets the active structural dimension (<c>2D XY</c> or <c>3D Space</c>).</summary>
    public AnalysisDimension Dimension { get; init; } = AnalysisDimension.Space3D;

    /// <summary>Gets the primary analysis solver mode.</summary>
    public SolverRunMode RunMode { get; init; } = SolverRunMode.LinearStatic;

    /// <summary>Gets whether modal natural vibration modes should also be computed after static/nonlinear solve.</summary>
    public bool AlsoRunModal { get; init; }

    /// <summary>Gets whether linear buckling modes should also be computed after static/nonlinear solve.</summary>
    public bool AlsoRunBuckling { get; init; }

    /// <summary>Gets the nonlinear / P-Delta solver options.</summary>
    public NonlinearAnalysisConfig NonlinearConfig { get; init; } = NonlinearAnalysisConfig.Default;

    /// <summary>Gets the modal eigensolver options.</summary>
    public ModalAnalysisConfig ModalConfig { get; init; } = ModalAnalysisConfig.Default;

    /// <summary>Gets the linear buckling eigensolver options.</summary>
    public BucklingAnalysisConfig BucklingConfig { get; init; } = BucklingAnalysisConfig.Default;
}

/// <summary>
/// Aggregated binary-decoded solver execution results returned from the Web Worker.
/// </summary>
public sealed record SolverExecutionOutcome
{
    /// <summary>Gets the originating job identifier.</summary>
    public required string JobId { get; init; }

    /// <summary>Gets the terminal job execution status.</summary>
    public SolverExecutionStatus Status { get; init; }

    /// <summary>Gets the primary solver mode that executed.</summary>
    public SolverRunMode RunMode { get; init; }

    /// <summary>Gets the wall-clock solver runtime inside the worker in milliseconds.</summary>
    public double ElapsedMilliseconds { get; init; }

    /// <summary>Gets an error or cancellation summary message when applicable.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>Gets the linear static result (also populated via active nonlinear state mapping when applicable).</summary>
    public LinearStaticAnalysisResult? LinearResult { get; init; }

    /// <summary>Gets the nonlinear P-Delta / gap result when <see cref="SolverRunMode.NonlinearPDelta"/> ran.</summary>
    public NonlinearAnalysisResult? NonlinearResult { get; init; }

    /// <summary>Gets the extracted natural vibration modes when modal analysis ran.</summary>
    public ModalAnalysisResult? ModalResult { get; init; }

    /// <summary>Gets the extracted linear buckling modes when buckling analysis ran.</summary>
    public LinearBucklingResult? BucklingResult { get; init; }

    /// <summary>Gets the ordered convergence log entries collected during the analysis.</summary>
    public IReadOnlyList<ConvergenceLogEntry> ConvergenceLogs { get; init; } = [];
}

/// <summary>
/// Abstraction bridging the Blazor UI thread to the headless structural finite element solver worker.
/// </summary>
public interface ISolverBridge
{
    /// <summary>
    /// Gets whether execution is offloaded to a dedicated browser Web Worker.
    /// </summary>
    bool UsesDedicatedWorker { get; }

    /// <summary>
    /// Executes the structural analysis job off the UI thread, streaming progress and returning transferred typed results.
    /// </summary>
    /// <param name="request">Analysis job configuration and serialized canonical model.</param>
    /// <param name="onProgress">Optional live callback invoked whenever solver progress or convergence ticks arrive.</param>
    /// <param name="cancellationToken">Cancellation token that terminates the worker job immediately when tripped.</param>
    /// <returns>The decoded analysis results and convergence log.</returns>
    Task<SolverExecutionOutcome> ExecuteAsync(
        SolverExecutionRequest request,
        Action<SolverProgressUpdate>? onProgress = null,
        CancellationToken cancellationToken = default);
}
