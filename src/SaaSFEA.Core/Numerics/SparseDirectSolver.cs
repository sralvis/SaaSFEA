using System.Buffers;
using System.Globalization;

namespace SaaSFEA.Core.Numerics;

/// <summary>
/// Reusable simplicial sparse <c>L * D * L^T</c> / Cholesky factorization of a symmetric
/// <see cref="CsrMatrix"/>. Supports fast repeated right-hand-side solves for multiple load cases
/// using <see cref="ArrayPool{T}"/> buffers.
/// </summary>
public sealed class SparseFactorization
{
    private readonly CsrMatrix _originalMatrix;
    private readonly DofOrdering _ordering;
    private readonly DofMap? _dofMap;
    private readonly SparseSolverOptions _options;
    private readonly int[] _lColPtr;
    private readonly int[] _lRowIdx;
    private readonly double[] _lValues;
    private readonly double[] _diagonal;
    private readonly bool[] _singularMask;
    private readonly SolverDiagnostic[] _diagnostics;

    internal SparseFactorization(
        CsrMatrix originalMatrix,
        DofOrdering ordering,
        DofMap? dofMap,
        SparseSolverOptions options,
        int[] lColPtr,
        int[] lRowIdx,
        double[] lValues,
        double[] diagonal,
        bool[] singularMask,
        SolverDiagnostic[] diagnostics,
        bool isPositiveDefinite,
        bool isSingular,
        bool hasFatalFailure)
    {
        _originalMatrix = originalMatrix;
        _ordering = ordering;
        _dofMap = dofMap;
        _options = options;
        _lColPtr = lColPtr;
        _lRowIdx = lRowIdx;
        _lValues = lValues;
        _diagonal = diagonal;
        _singularMask = singularMask;
        _diagnostics = diagnostics;
        IsPositiveDefinite = isPositiveDefinite;
        IsSingular = isSingular;
        HasFatalFailure = hasFatalFailure;
    }

    /// <summary>Gets the dimension of the factorized system.</summary>
    public int Dimension => _originalMatrix.Rows;

    /// <summary>Gets the factorization mode used.</summary>
    public SparseFactorizationMode Mode => _options.FactorizationMode;

    /// <summary>Gets the DOF ordering (RCM or identity) applied prior to factorization.</summary>
    public DofOrdering Ordering => _ordering;

    /// <summary>Gets the number of stored strict lower-triangle non-zeros in <c>L</c>.</summary>
    public int NonZeroCountL => _lValues.Length;

    /// <summary>Gets whether all pivots were strictly positive and finite.</summary>
    public bool IsPositiveDefinite { get; }

    /// <summary>Gets whether one or more zero or near-zero pivots were detected.</summary>
    public bool IsSingular { get; }

    /// <summary>Gets the number of zero or near-zero pivots (estimated rank deficiency).</summary>
    public int RankDeficiency
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _singularMask.Length; i++)
            {
                if (_singularMask[i])
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>Gets whether factorization encountered a fatal error preventing solve.</summary>
    public bool HasFatalFailure { get; }

    /// <summary>Gets all diagnostics recorded during factorization.</summary>
    public IReadOnlyList<SolverDiagnostic> Diagnostics => _diagnostics;

    /// <summary>
    /// Solves <c>A * x = rhs</c> using the precomputed sparse factorization and allocates a new solution array.
    /// </summary>
    /// <param name="rhs">Right-hand-side vector of length <see cref="Dimension"/>.</param>
    /// <returns>A <see cref="SparseSolveResult"/> containing the solution and diagnostics.</returns>
    public SparseSolveResult Solve(ReadOnlySpan<double> rhs)
    {
        if (rhs.Length != Dimension)
        {
            throw new ArgumentException($"Right-hand side length must equal {Dimension}.", nameof(rhs));
        }

        var solution = new double[Dimension];
        return SolveInto(rhs, solution, returnSolutionArray: true);
    }

    /// <summary>
    /// Solves <c>A * x = rhs</c> into a caller-supplied <paramref name="solution"/> span without allocating
    /// a result vector on the managed heap.
    /// </summary>
    /// <param name="rhs">Right-hand-side vector of length <see cref="Dimension"/>.</param>
    /// <param name="solution">Destination span of length <see cref="Dimension"/>.</param>
    /// <returns>A <see cref="SparseSolveResult"/> with <see cref="SparseSolveResult.Solution"/> set to <see langword="null"/> when writing in-place.</returns>
    public SparseSolveResult Solve(ReadOnlySpan<double> rhs, Span<double> solution)
    {
        if (rhs.Length != Dimension)
        {
            throw new ArgumentException($"Right-hand side length must equal {Dimension}.", nameof(rhs));
        }

        if (solution.Length != Dimension)
        {
            throw new ArgumentException($"Solution span length must equal {Dimension}.", nameof(solution));
        }

        return SolveInto(rhs, solution, returnSolutionArray: false);
    }

    private SparseSolveResult SolveInto(ReadOnlySpan<double> rhs, Span<double> solution, bool returnSolutionArray)
    {
        int n = Dimension;
        if (HasFatalFailure)
        {
            solution.Clear();
            return new SparseSolveResult(
                IsSuccess: false,
                IsSingular: IsSingular,
                IsPositiveDefinite: IsPositiveDefinite,
                Solution: null,
                RelativeResidualNorm: double.NaN,
                OriginalBandwidth: _ordering.OriginalBandwidth,
                ReorderedBandwidth: _ordering.ReorderedBandwidth,
                FactorNonZeroCount: NonZeroCountL,
                Diagnostics: _diagnostics);
        }

        if (n == 0)
        {
            return new SparseSolveResult(
                IsSuccess: true,
                IsSingular: false,
                IsPositiveDefinite: true,
                Solution: returnSolutionArray ? [] : null,
                RelativeResidualNorm: 0.0,
                OriginalBandwidth: 0,
                ReorderedBandwidth: 0,
                FactorNonZeroCount: 0,
                Diagnostics: _diagnostics);
        }

        double[] work = ArrayPool<double>.Shared.Rent(n);
        try
        {
            ReadOnlySpan<int> perm = _ordering.Permutation;
            double maxRhs = 0.0;

            for (int p = 0; p < n; p++)
            {
                double val = rhs[perm[p]];
                work[p] = val;
                double abs = Math.Abs(val);
                if (abs > maxRhs)
                {
                    maxRhs = abs;
                }
            }

            // 1. Forward substitution: L * z = P * b (L stored in CSC with implicit unit diagonal).
            for (int j = 0; j < n; j++)
            {
                double zj = work[j];
                if (zj == 0.0)
                {
                    continue;
                }

                int pEnd = _lColPtr[j + 1];
                for (int p = _lColPtr[j]; p < pEnd; p++)
                {
                    work[_lRowIdx[p]] -= _lValues[p] * zj;
                }
            }

            // 2. Diagonal solve: D * w = z, checking RHS consistency on singular modes.
            List<SolverDiagnostic>? extraDiagnostics = null;
            double consistencyTol = _options.RhsConsistencyTolerance * Math.Max(maxRhs, 1.0);

            for (int j = 0; j < n; j++)
            {
                if (_singularMask[j])
                {
                    double zj = work[j];
                    if (Math.Abs(zj) > consistencyTol)
                    {
                        extraDiagnostics ??= [.. _diagnostics];
                        int origIdx = perm[j];
                        extraDiagnostics.Add(CreateRhsInconsistencyDiagnostic(origIdx, j, zj, _dofMap));
                    }

                    work[j] = 0.0;
                }
                else
                {
                    work[j] /= _diagonal[j];
                }
            }

            if (extraDiagnostics is not null)
            {
                solution.Clear();
                return new SparseSolveResult(
                    IsSuccess: false,
                    IsSingular: true,
                    IsPositiveDefinite: IsPositiveDefinite,
                    Solution: null,
                    RelativeResidualNorm: double.NaN,
                    OriginalBandwidth: _ordering.OriginalBandwidth,
                    ReorderedBandwidth: _ordering.ReorderedBandwidth,
                    FactorNonZeroCount: NonZeroCountL,
                    Diagnostics: extraDiagnostics);
            }

            // 3. Backward substitution: L^T * y = w (row j of L^T is column j of L).
            for (int j = n - 1; j >= 0; j--)
            {
                double sum = work[j];
                int pEnd = _lColPtr[j + 1];
                for (int p = _lColPtr[j]; p < pEnd; p++)
                {
                    sum -= _lValues[p] * work[_lRowIdx[p]];
                }

                work[j] = sum;
            }

            // 4. Unpermute solution: x[perm[p]] = y[p].
            for (int p = 0; p < n; p++)
            {
                solution[perm[p]] = work[p];
            }

            double residual = _originalMatrix.ComputeRelativeResidualNorm(solution, rhs);
            double[]? solutionOut = returnSolutionArray ? solution.ToArray() : null;

            return new SparseSolveResult(
                IsSuccess: true,
                IsSingular: IsSingular,
                IsPositiveDefinite: IsPositiveDefinite,
                Solution: solutionOut,
                RelativeResidualNorm: residual,
                OriginalBandwidth: _ordering.OriginalBandwidth,
                ReorderedBandwidth: _ordering.ReorderedBandwidth,
                FactorNonZeroCount: NonZeroCountL,
                Diagnostics: _diagnostics);
        }
        finally
        {
            ArrayPool<double>.Shared.Return(work);
        }
    }

    private static SolverDiagnostic CreateRhsInconsistencyDiagnostic(
        int originalDofIndex,
        int permutedDofIndex,
        double nullspaceProjection,
        DofMap? dofMap)
    {
        string? nodeId = null;
        StructuralDof? dof = null;
        string location;

        if (dofMap is not null && dofMap.TryGetDescriptor(originalDofIndex, out DofDescriptor desc))
        {
            nodeId = desc.NodeId;
            dof = desc.Dof;
            location = string.Create(
                CultureInfo.InvariantCulture,
                $"Node '{desc.NodeId}' DOF {desc.Dof} (global DOF {originalDofIndex})");
        }
        else
        {
            location = string.Create(CultureInfo.InvariantCulture, $"global DOF {originalDofIndex}");
        }

        string msg = string.Create(
            CultureInfo.InvariantCulture,
            $"Inconsistent load vector on singular mode at {location}: nullspace residual = {nullspaceProjection:G6}.");

        return new SolverDiagnostic(
            OriginalDofIndex: originalDofIndex,
            PermutedDofIndex: permutedDofIndex,
            NodeId: nodeId,
            Dof: dof,
            PivotValue: 0.0,
            OriginalDiagonal: 0.0,
            RelativePivotRatio: 0.0,
            Kind: InstabilityKind.InconsistentRightHandSide,
            Message: msg);
    }
}

/// <summary>
/// Pure managed C# sparse symmetric direct solver implementing simplicial <c>L * D * L^T</c>
/// and Cholesky factorization with Reverse Cuthill-McKee reordering and mechanism/instability diagnostics.
/// </summary>
public static class SparseDirectSolver
{
    /// <summary>
    /// Computes the sparse symmetric factorization of <paramref name="matrix"/>.
    /// </summary>
    /// <param name="matrix">Symmetric square <see cref="CsrMatrix"/>.</param>
    /// <param name="dofMap">Optional mapping from global DOF indices to structural node/DOF labels for diagnostics.</param>
    /// <param name="options">Optional solver configuration; defaults to <see cref="SparseSolverOptions.Default"/>.</param>
    /// <returns>A reusable <see cref="SparseFactorization"/> instance.</returns>
    public static SparseFactorization Factorize(
        CsrMatrix matrix,
        DofMap? dofMap = null,
        SparseSolverOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        if (!matrix.IsSquare)
        {
            throw new ArgumentException("Matrix must be square for symmetric direct factorization.", nameof(matrix));
        }

        options ??= SparseSolverOptions.Default;
        int n = matrix.Rows;

        if (dofMap is not null && dofMap.Count != n)
        {
            throw new ArgumentException(
                $"DofMap count ({dofMap.Count}) must match matrix dimension ({n}).",
                nameof(dofMap));
        }

        if (n == 0)
        {
            return new SparseFactorization(
                matrix,
                DofOrdering.Identity(0, 0, 0),
                dofMap,
                options,
                [0],
                [],
                [],
                [],
                [],
                [],
                isPositiveDefinite: true,
                isSingular: false,
                hasFatalFailure: false);
        }

        DofOrdering ordering = options.UseRcmReordering
            ? ReverseCuthillMcKee.ComputeOrdering(matrix)
            : DofOrdering.Identity(n, matrix.ComputeHalfBandwidth(), matrix.ComputeProfile());

        CsrMatrix permuted = options.UseRcmReordering
            ? matrix.PermuteSymmetric(ordering.Permutation, ordering.InversePermutation)
            : matrix;

        int[] parent = ArrayPool<int>.Shared.Rent(n);
        int[] flag = ArrayPool<int>.Shared.Rent(n);
        int[] lNz = ArrayPool<int>.Shared.Rent(n);
        int[] pattern = ArrayPool<int>.Shared.Rent(n);
        double[] y = ArrayPool<double>.Shared.Rent(n);
        double[] origDiag = ArrayPool<double>.Shared.Rent(n);

        try
        {
            ReadOnlySpan<int> rowPtr = permuted.RowPointers;
            ReadOnlySpan<int> colIdx = permuted.ColumnIndices;
            ReadOnlySpan<double> values = permuted.Values;

            permuted.ExtractDiagonal(origDiag.AsSpan(0, n));

            // 1. Symbolic analysis: elimination tree and column non-zero counts of L.
            for (int k = 0; k < n; k++)
            {
                parent[k] = -1;
                flag[k] = k;
                lNz[k] = 0;

                int pEnd = rowPtr[k + 1];
                for (int p = rowPtr[k]; p < pEnd; p++)
                {
                    int i = colIdx[p];
                    if (i < k)
                    {
                        for (; flag[i] != k; i = parent[i])
                        {
                            if (parent[i] == -1)
                            {
                                parent[i] = k;
                            }

                            lNz[i]++;
                            flag[i] = k;
                        }
                    }
                }
            }

            var lColPtr = new int[n + 1];
            for (int j = 0; j < n; j++)
            {
                lColPtr[j + 1] = lColPtr[j] + lNz[j];
            }

            int nnzL = lColPtr[n];
            var lRowIdx = new int[nnzL];
            var lValues = new double[nnzL];
            var diagonal = new double[n];
            var singularMask = new bool[n];
            var diagnostics = new List<SolverDiagnostic>();

            // 2. Numeric factorization: A = L * D * L^T.
            Array.Clear(y, 0, n);

            bool isPositiveDefinite = true;
            bool isSingular = false;
            bool hasFatalFailure = false;
            ReadOnlySpan<int> perm = ordering.Permutation;

            for (int k = 0; k < n; k++)
            {
                y[k] = 0.0;
                int top = n;
                flag[k] = k;
                lNz[k] = 0;

                int pEnd = rowPtr[k + 1];
                for (int p = rowPtr[k]; p < pEnd; p++)
                {
                    int i = colIdx[p];
                    if (i <= k)
                    {
                        y[i] += values[p];
                        int len = 0;
                        for (; flag[i] != k; i = parent[i])
                        {
                            pattern[len++] = i;
                            flag[i] = k;
                        }

                        while (len > 0)
                        {
                            pattern[--top] = pattern[--len];
                        }
                    }
                }

                double dk = y[k];
                y[k] = 0.0;

                for (; top < n; top++)
                {
                    int i = pattern[top];
                    double yi = y[i];
                    y[i] = 0.0;

                    int lStart = lColPtr[i];
                    int lEnd = lStart + lNz[i];
                    for (int p = lStart; p < lEnd; p++)
                    {
                        y[lRowIdx[p]] -= lValues[p] * yi;
                    }

                    double lki;
                    if (singularMask[i])
                    {
                        lki = 0.0;
                    }
                    else
                    {
                        lki = yi / diagonal[i];
                        dk -= lki * yi;
                    }

                    int writePos = lStart + lNz[i];
                    lRowIdx[writePos] = k;
                    lValues[writePos] = lki;
                    lNz[i]++;
                }

                double aKK = origDiag[k];
                double absA = Math.Abs(aKK);
                double absD = Math.Abs(dk);
                double relRatio = absA > 0.0 ? absD / absA : 0.0;

                if (!double.IsFinite(dk))
                {
                    isPositiveDefinite = false;
                    isSingular = true;
                    hasFatalFailure = true;
                    singularMask[k] = true;
                    diagonal[k] = 0.0;
                    diagnostics.Add(CreatePivotDiagnostic(
                        perm[k], k, dk, aKK, relRatio, InstabilityKind.NonFinitePivot, dofMap));
                }
                else if (absD <= options.AbsolutePivotTolerance || (absA > 0.0 && relRatio <= options.RelativePivotTolerance))
                {
                    isPositiveDefinite = false;
                    isSingular = true;
                    singularMask[k] = true;
                    diagonal[k] = 0.0;

                    InstabilityKind kind = absD <= options.AbsolutePivotTolerance
                        ? InstabilityKind.ZeroPivot
                        : InstabilityKind.NearZeroPivot;

                    if (options.FactorizationMode == SparseFactorizationMode.Cholesky ||
                        !options.AllowSemiDefiniteParticularSolution)
                    {
                        hasFatalFailure = true;
                    }

                    diagnostics.Add(CreatePivotDiagnostic(perm[k], k, dk, aKK, relRatio, kind, dofMap));
                }
                else if (dk < 0.0)
                {
                    isPositiveDefinite = false;
                    diagonal[k] = dk;

                    if (options.FactorizationMode == SparseFactorizationMode.Cholesky || options.RequirePositiveDefinite)
                    {
                        hasFatalFailure = true;
                        diagnostics.Add(CreatePivotDiagnostic(
                            perm[k], k, dk, aKK, relRatio, InstabilityKind.NegativePivot, dofMap));
                    }
                }
                else
                {
                    diagonal[k] = dk;
                }
            }

            return new SparseFactorization(
                matrix,
                ordering,
                dofMap,
                options,
                lColPtr,
                lRowIdx,
                lValues,
                diagonal,
                singularMask,
                [.. diagnostics],
                isPositiveDefinite,
                isSingular,
                hasFatalFailure);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(parent);
            ArrayPool<int>.Shared.Return(flag);
            ArrayPool<int>.Shared.Return(lNz);
            ArrayPool<int>.Shared.Return(pattern);
            ArrayPool<double>.Shared.Return(y);
            ArrayPool<double>.Shared.Return(origDiag);
        }
    }

    /// <summary>
    /// Factorizes <paramref name="matrix"/> and solves <c>A * x = rhs</c> in a single call.
    /// </summary>
    /// <param name="matrix">Symmetric square <see cref="CsrMatrix"/>.</param>
    /// <param name="rhs">Right-hand-side vector of length <c>matrix.Rows</c>.</param>
    /// <param name="dofMap">Optional mapping from global DOF indices to structural node/DOF labels for diagnostics.</param>
    /// <param name="options">Optional solver configuration; defaults to <see cref="SparseSolverOptions.Default"/>.</param>
    /// <returns>A <see cref="SparseSolveResult"/> containing the solution and any diagnostics.</returns>
    public static SparseSolveResult Solve(
        CsrMatrix matrix,
        ReadOnlySpan<double> rhs,
        DofMap? dofMap = null,
        SparseSolverOptions? options = null)
    {
        SparseFactorization factor = Factorize(matrix, dofMap, options);
        return factor.Solve(rhs);
    }

    private static SolverDiagnostic CreatePivotDiagnostic(
        int originalDofIndex,
        int permutedDofIndex,
        double pivotValue,
        double originalDiagonal,
        double relativeRatio,
        InstabilityKind kind,
        DofMap? dofMap)
    {
        string? nodeId = null;
        StructuralDof? dof = null;
        string location;

        if (dofMap is not null && dofMap.TryGetDescriptor(originalDofIndex, out DofDescriptor desc))
        {
            nodeId = desc.NodeId;
            dof = desc.Dof;
            location = string.Create(
                CultureInfo.InvariantCulture,
                $"Node '{desc.NodeId}' DOF {desc.Dof} (global DOF {originalDofIndex})");
        }
        else
        {
            location = string.Create(CultureInfo.InvariantCulture, $"global DOF {originalDofIndex}");
        }

        string reason = kind switch
        {
            InstabilityKind.ZeroPivot =>
                $"Zero pivot ({pivotValue:G6}) at {location}: mechanism, unrestrained rigid-body mode, or disconnected DOF.",
            InstabilityKind.NearZeroPivot =>
                $"Near-zero pivot ({pivotValue:G6}, ratio {relativeRatio:G3} vs diagonal {originalDiagonal:G6}) at {location}: structural instability or severe ill-conditioning.",
            InstabilityKind.NegativePivot =>
                $"Negative pivot ({pivotValue:G6}) at {location}: stiffness matrix is not positive definite (buckling or instability).",
            InstabilityKind.NonFinitePivot =>
                $"Non-finite pivot ({pivotValue}) at {location}: numerical overflow during elimination.",
            _ =>
                $"Numerical instability ({kind}) at {location}.",
        };

        return new SolverDiagnostic(
            OriginalDofIndex: originalDofIndex,
            PermutedDofIndex: permutedDofIndex,
            NodeId: nodeId,
            Dof: dof,
            PivotValue: pivotValue,
            OriginalDiagonal: originalDiagonal,
            RelativePivotRatio: relativeRatio,
            Kind: kind,
            Message: reason);
    }
}
