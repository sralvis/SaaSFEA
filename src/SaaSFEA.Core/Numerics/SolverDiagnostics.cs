namespace SaaSFEA.Core.Numerics;

/// <summary>
/// Selects the symmetric sparse direct factorization algorithm.
/// </summary>
public enum SparseFactorizationMode
{
    /// <summary>
    /// Simplicial <c>L * D * L^T</c> factorization (supports SPD, symmetric indefinite, and mechanism diagnostics).
    /// </summary>
    Ldlt = 0,

    /// <summary>
    /// Cholesky factorization requiring strictly positive definite pivots (<c>D_i &gt; 0</c>).
    /// </summary>
    Cholesky = 1,
}

/// <summary>
/// Classifies numerical instability or singularity conditions detected during factorization or solve.
/// </summary>
public enum InstabilityKind
{
    /// <summary>No instability detected.</summary>
    None = 0,

    /// <summary>An exact or effectively zero pivot indicating a mechanism, unrestrained rigid-body mode, or disconnected DOF.</summary>
    ZeroPivot = 1,

    /// <summary>A severely degraded pivot relative to the original diagonal indicating near-singularity or severe ill-conditioning.</summary>
    NearZeroPivot = 2,

    /// <summary>A negative pivot encountered when positive-definiteness is required (e.g., Cholesky or buckling instability).</summary>
    NegativePivot = 3,

    /// <summary>A NaN or infinite pivot encountered during elimination.</summary>
    NonFinitePivot = 4,

    /// <summary>The right-hand side has a non-zero projection onto a zero-pivot nullspace mode (unbalanced load on a mechanism).</summary>
    InconsistentRightHandSide = 5,
}

/// <summary>
/// Describes a single numerical instability, zero pivot, or mechanism detected by the sparse solver,
/// mapped back to the originating structural node and degree of freedom when a <see cref="DofMap"/> is supplied.
/// </summary>
/// <param name="OriginalDofIndex">Zero-based DOF index in the original unpermuted system.</param>
/// <param name="PermutedDofIndex">Zero-based DOF index in the RCM-reordered system.</param>
/// <param name="NodeId">Owning structural node identifier, or <see langword="null"/> if no <see cref="DofMap"/> was provided.</param>
/// <param name="Dof">Structural degree of freedom, or <see langword="null"/> if no <see cref="DofMap"/> was provided.</param>
/// <param name="PivotValue">Computed Schur-complement pivot <c>D_k</c> at elimination step <c>k</c>.</param>
/// <param name="OriginalDiagonal">Original diagonal stiffness entry <c>A_kk</c> before elimination.</param>
/// <param name="RelativePivotRatio">Ratio <c>|D_k| / |A_kk|</c> when <c>A_kk != 0</c>, otherwise <c>0.0</c>.</param>
/// <param name="Kind">Classification of the numerical instability.</param>
/// <param name="Message">Human-readable diagnostic message suitable for engineering logs and UI banners.</param>
public sealed record SolverDiagnostic(
    int OriginalDofIndex,
    int PermutedDofIndex,
    string? NodeId,
    StructuralDof? Dof,
    double PivotValue,
    double OriginalDiagonal,
    double RelativePivotRatio,
    InstabilityKind Kind,
    string Message);

/// <summary>
/// Configuration options controlling <see cref="SparseDirectSolver"/> factorization and diagnostics.
/// </summary>
public sealed record SparseSolverOptions
{
    /// <summary>Gets the default solver options (LDL^T with RCM reordering and strict singularity failure).</summary>
    public static SparseSolverOptions Default { get; } = new();

    /// <summary>Gets the factorization mode (<see cref="SparseFactorizationMode.Ldlt"/> or <see cref="SparseFactorizationMode.Cholesky"/>).</summary>
    public SparseFactorizationMode FactorizationMode { get; init; } = SparseFactorizationMode.Ldlt;

    /// <summary>Gets whether to apply Reverse Cuthill-McKee bandwidth-reducing reordering before factorization.</summary>
    public bool UseRcmReordering { get; init; } = true;

    /// <summary>
    /// Gets the relative pivot threshold <c>|D_k| / |A_kk|</c> below which a pivot is flagged as
    /// <see cref="InstabilityKind.NearZeroPivot"/>. Default is <c>1e-12</c>.
    /// </summary>
    public double RelativePivotTolerance { get; init; } = 1e-12;

    /// <summary>
    /// Gets the absolute pivot threshold below which a pivot is flagged as
    /// <see cref="InstabilityKind.ZeroPivot"/>. Default is <c>1e-14</c>.
    /// </summary>
    public double AbsolutePivotTolerance { get; init; } = 1e-14;

    /// <summary>
    /// Gets whether negative pivots should be flagged as instabilities in <see cref="SparseFactorizationMode.Ldlt"/> mode.
    /// In <see cref="SparseFactorizationMode.Cholesky"/> mode, negative pivots are always flagged.
    /// </summary>
    public bool RequirePositiveDefinite { get; init; } = false;

    /// <summary>
    /// Gets whether the solver may compute a particular solution (<c>x_k = 0</c> on singular modes)
    /// for consistent positive semi-definite systems in <see cref="SparseFactorizationMode.Ldlt"/> mode.
    /// Diagnostics for all zero-pivot DOFs are still recorded.
    /// </summary>
    public bool AllowSemiDefiniteParticularSolution { get; init; } = false;

    /// <summary>
    /// Gets the relative tolerance used to verify right-hand-side consistency <c>|z_k| &lt;= tol * max(||b||_inf, 1)</c>
    /// when <see cref="AllowSemiDefiniteParticularSolution"/> is enabled. Default is <c>1e-10</c>.
    /// </summary>
    public double RhsConsistencyTolerance { get; init; } = 1e-10;
}

/// <summary>
/// Encapsulates the outcome of a sparse linear system solve <c>A * x = b</c>.
/// </summary>
/// <param name="IsSuccess">Whether a valid solution was computed according to the configured options.</param>
/// <param name="IsSingular">Whether one or more zero or near-zero pivots were detected.</param>
/// <param name="IsPositiveDefinite">Whether all pivots were strictly positive and finite.</param>
/// <param name="Solution">Computed solution vector <c>x</c>, or <see langword="null"/> if the solve failed.</param>
/// <param name="RelativeResidualNorm">Relative Euclidean residual norm <c>||b - A*x||_2 / ||b||_2</c> when solved.</param>
/// <param name="OriginalBandwidth">Half-bandwidth before RCM reordering.</param>
/// <param name="ReorderedBandwidth">Half-bandwidth after RCM reordering.</param>
/// <param name="FactorNonZeroCount">Number of stored off-diagonal non-zeros in the lower factor <c>L</c>.</param>
/// <param name="Diagnostics">All instability, zero-pivot, and mechanism diagnostics recorded during factorization and solve.</param>
public sealed record SparseSolveResult(
    bool IsSuccess,
    bool IsSingular,
    bool IsPositiveDefinite,
    double[]? Solution,
    double RelativeResidualNorm,
    int OriginalBandwidth,
    int ReorderedBandwidth,
    int FactorNonZeroCount,
    IReadOnlyList<SolverDiagnostic> Diagnostics);
