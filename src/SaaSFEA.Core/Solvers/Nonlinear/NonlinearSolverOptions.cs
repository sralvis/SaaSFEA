using SaaSFEA.Core.Elements;
using SaaSFEA.Core.Model;
using SaaSFEA.Core.Numerics;

namespace SaaSFEA.Core.Solvers.Nonlinear;

/// <summary>
/// Configuration options for <see cref="NonlinearStaticSolver"/> controlling second-order P-Delta
/// iteration, tension/compression-only member and soil-spring status updates, rigid diaphragms,
/// and convergence tolerances.
/// </summary>
public sealed record NonlinearSolverOptions
{
    /// <summary>Gets the default nonlinear static solver options.</summary>
    public static NonlinearSolverOptions Default { get; } = new();

    /// <summary>Gets the active dimensional space for the analysis.</summary>
    public AnalysisDimension Dimension { get; init; } = AnalysisDimension.Space3D;

    /// <summary>Gets whether second-order P-Delta geometric stiffness (<c>K_G</c>) iteration is enabled.</summary>
    public bool EnablePDelta { get; init; } = true;

    /// <summary>Gets the geometric stiffness formulation used when <see cref="EnablePDelta"/> is enabled.</summary>
    public PDeltaFormulation PDeltaFormulation { get; init; } = PDeltaFormulation.Consistent;

    /// <summary>
    /// Gets whether iterative tension-only / compression-only member and soil-spring status updates are enabled.
    /// </summary>
    public bool EnableTensionCompressionOnly { get; init; } = true;

    /// <summary>Gets whether master-slave <see cref="RigidDiaphragm"/> constraints are enforced.</summary>
    public bool EnableRigidDiaphragms { get; init; } = true;

    /// <summary>Gets the maximum number of nonlinear iterations per load case or combination.</summary>
    public int MaxIterations { get; init; } = 50;

    /// <summary>
    /// Gets the relative L2 displacement norm convergence tolerance
    /// (<c>||d^(k) - d^(k-1)||_2 / max(||d^(k)||_2, 1e-12)</c>).
    /// </summary>
    public double DisplacementTolerance { get; init; } = 1e-6;

    /// <summary>
    /// Gets the relative maximum member axial force convergence tolerance
    /// (<c>max_e |N_e^(k) - N_e^(k-1)| / max(max_e |N_e^(k)|, 1.0)</c>).
    /// </summary>
    public double AxialForceTolerance { get; init; } = 1e-5;

    /// <summary>
    /// Gets the force deadband tolerance in Newtons around zero used when classifying
    /// tension-only / compression-only member and soil-spring active status to avoid numerical chattering.
    /// </summary>
    public double StatusZeroToleranceNewtons { get; init; } = 1e-6;

    /// <summary>
    /// Gets the stiffness multiplier applied to inactive tension-only or compression-only members.
    /// Defaults to <c>0.0</c> (exact removal from the stiffness matrix).
    /// </summary>
    public double InactiveMemberStiffnessFactor { get; init; } = 0.0;

    /// <summary>
    /// Gets the number of equally spaced evaluation stations along each member (including both ends).
    /// Must be at least 2; defaults to 11.
    /// </summary>
    public int MemberStations { get; init; } = 11;

    /// <summary>Gets the underlying sparse direct solver configuration.</summary>
    public SparseSolverOptions SparseSolverOptions { get; init; } = SparseSolverOptions.Default;

    /// <summary>
    /// Gets optional partial end-release spring stiffnesses keyed by <see cref="FrameMember.Id"/>.
    /// </summary>
    public IReadOnlyDictionary<string, (PartialEndReleaseStiffnesses Start, PartialEndReleaseStiffnesses End)>?
        PartialReleasesByMemberId { get; init; }
}

/// <summary>
/// Records convergence metrics for a single iteration of <see cref="NonlinearStaticSolver"/>.
/// </summary>
/// <param name="Iteration">1-based iteration index.</param>
/// <param name="RelativeDisplacementChange">Relative L2 displacement change from the previous iteration.</param>
/// <param name="RelativeAxialForceChange">Relative maximum member axial force change from the previous iteration.</param>
/// <param name="ActiveStatusChanges">Number of tension/compression-only members or soil springs that changed state.</param>
public sealed record NonlinearIterationRecord(
    int Iteration,
    double RelativeDisplacementChange,
    double RelativeAxialForceChange,
    int ActiveStatusChanges);

/// <summary>
/// Reports live per-iteration convergence telemetry during <see cref="NonlinearStaticSolver"/> execution.
/// </summary>
/// <param name="CaseIndex">1-based index of the active load case or combination.</param>
/// <param name="TotalCases">Total number of primary load cases and load combinations to solve.</param>
/// <param name="CaseId">Identifier of the load case or load combination currently solving.</param>
/// <param name="IsCombination">True when solving a direct <see cref="Model.LoadCombination"/>.</param>
/// <param name="Iteration">1-based nonlinear iteration index.</param>
/// <param name="MaxIterations">Maximum configured nonlinear iterations.</param>
/// <param name="RelativeDisplacementChange">Relative L2 displacement change from the previous iteration.</param>
/// <param name="RelativeAxialForceChange">Relative maximum member axial force change from the previous iteration.</param>
/// <param name="ActiveStatusChanges">Number of tension/compression-only members or soil springs that changed active state.</param>
/// <param name="Converged">True if this iteration satisfied the configured convergence tolerances.</param>
public sealed record NonlinearProgressReport(
    int CaseIndex,
    int TotalCases,
    string CaseId,
    bool IsCombination,
    int Iteration,
    int MaxIterations,
    double RelativeDisplacementChange,
    double RelativeAxialForceChange,
    int ActiveStatusChanges,
    bool Converged);

/// <summary>
/// Contains the solved nonlinear static response and convergence telemetry for a single
/// primary load case or directly solved load combination.
/// </summary>
public sealed record NonlinearLoadCaseResult(
    string LoadCaseId,
    bool IsSuccess,
    bool Converged,
    int IterationCount,
    double FinalRelativeDisplacementChange,
    double FinalRelativeAxialForceChange,
    LoadCaseResult Result,
    IReadOnlyDictionary<string, bool> MemberActiveStates,
    IReadOnlyDictionary<string, bool> SupportSpringActiveStates,
    IReadOnlyList<NonlinearIterationRecord> IterationHistory);

/// <summary>
/// Aggregates validation and solved nonlinear static responses for all primary load cases
/// and directly solved load combinations.
/// </summary>
public sealed record NonlinearAnalysisResult(
    bool IsSuccess,
    ModelValidationResult ValidationResult,
    IReadOnlyDictionary<string, NonlinearLoadCaseResult> LoadCaseResults,
    IReadOnlyDictionary<string, NonlinearLoadCaseResult> LoadCombinationResults);
